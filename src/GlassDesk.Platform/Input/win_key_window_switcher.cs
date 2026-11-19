using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using GlassDesk.Platform.Shell;

namespace GlassDesk.Platform.Input;

/// <summary>监听单击 Win：单击时打开窗口切换，按组合键时把暂扣的 Win 前缀补回去。</summary>
/// <remarks>
/// <para>
/// <b>补回的 Win 必须和真实键盘一致</b>：左 Win 不带扩展位、右 Win 带扩展位（统一走
/// <see cref="Shell.WindowsShellCommands.WindowsKey"/>）。系统按扩展位区分左右 Win；若补回的
/// 「按下」带了扩展位、而随后的真实「抬起」不带，系统会把它们当成两个键，于是有一个 Win 永远
/// 停在按下状态——窗口切换打不开，之后每次按键又都被当成 Win 组合键，Windows 快捷键等于全废。
/// </para>
/// <para>
/// <b>注入换一条线程做，不在钩子线程上就地注入。</b>WH_KEYBOARD_LL 的回调由系统派发到安装钩子的
/// 那个线程，而注入的按键要先经过同一条钩子链才能到达 Windows。若在钩子回调里调用
/// <c>SendInput</c>，这批注入就得等该线程腾出手来才会被派发，可它正卡在回调里：注入要么被丢弃，
/// 要么拖过 <c>LowLevelHooksTimeout</c>，系统随即把钩子整个摘掉。所以回调只做即时决策，真正的
/// 注入排到 <c>injector_</c> 线程上执行。
/// </para>
/// <para>
/// 另外，注入失败时<strong>绝不吞掉原始事件</strong>：宁可让这次按键按 Windows 原本的行为
/// 走完，也不能把 Win 键吞掉却什么都不做。一旦注入失败就停用整个监听、归还暂扣的 Win 键并
/// 上报，避免留下「开了这个开关，Windows 组合键就全没了」的状态。
/// </para>
/// </remarks>
public sealed class WinKeyWindowSwitcher : IDisposable
{
  internal const nuint InputMarker = 0x4744574B;
  private readonly Func<bool> switch_windows_;
  private readonly Action<string> report_failure_;
  private readonly HookProc callback_;
  private readonly WinKeyGesture gesture_ = new();
  private readonly BlockingCollection<Func<bool>> injections_ = new();
  private Thread? injector_;
  private nint hook_;
  private volatile bool broken_;
  private volatile bool stopping_;
  private volatile bool restored_;

  /// <param name="switchWindows">单击 Win 时要执行的动作；返回 false 表示没能打开窗口切换。</param>
  /// <param name="reportFailure">
  /// 注入失败导致监听自行停用时的上报入口。该回调在注入线程上触发，实现方需自行切回界面线程。
  /// </param>
  public WinKeyWindowSwitcher(Func<bool> switchWindows, Action<string> reportFailure)
  {
    switch_windows_ = switchWindows;
    report_failure_ = reportFailure;
    callback_ = OnKeyboard;
  }

  public bool TryStart(out int error)
  {
    injector_ = new Thread(PumpInjections)
    {
      IsBackground = true,
      Name = "GlassDesk Win 键注入",
    };
    injector_.Start();
    hook_ = Install();
    error = hook_ == 0 ? Marshal.GetLastWin32Error() : 0;
    if (hook_ == 0) StopInjector();
    return hook_ != 0;
  }

  private nint Install() =>
    SetWindowsHookEx(13, callback_, GetModuleHandle(null), 0);

  private nint OnKeyboard(int code, nuint message, nint data)
  {
    if (code < 0 || broken_)
      return CallNextHookEx(hook_, code, message, data);
    var input = Marshal.PtrToStructure<KeyboardInput>(data);
    // 只跳过自己重放的事件，屏幕键盘等其他输入仍遵循相同规则。
    if (input.ExtraInfo == InputMarker)
      return CallNextHookEx(hook_, code, message, data);
    var up = (input.Flags & 0x80) != 0;
    var modifiers = (GetAsyncKeyState(0x10) & 0x8000) != 0
      || (GetAsyncKeyState(0x11) & 0x8000) != 0
      || (GetAsyncKeyState(0x12) & 0x8000) != 0;
    switch (gesture_.Process(input.Key, up, modifiers))
    {
      case WinKeyDecision.Suppress:
        return 1;
      case WinKeyDecision.SwitchWindows:
        // 排队失败时不吞这个按键，让 Windows 自己处理。
        return Enqueue(() => switch_windows_()) ? 1
          : CallNextHookEx(hook_, code, message, data);
      case WinKeyDecision.ReplayChord:
        var payload = ChordPayload((ushort)input.Key, input.Flags & 1);
        return Enqueue(() => WindowsShellCommands.SendKeyboardInputs(payload)) ? 1
          : CallNextHookEx(hook_, code, message, data);
      default:
        return CallNextHookEx(hook_, code, message, data);
    }
  }

  /// <summary>重放组合键：先补回被暂扣的 Win，再补这个键，保证系统收到的先后顺序。</summary>
  private (ushort Key, uint Flags)[] ChordPayload(ushort key, uint flags)
  {
    var keys = new List<(ushort Key, uint Flags)>(3);
    // 补回的 Win 必须与真实键盘一致（见 WindowsShellCommands.WindowsKey）：
    // 左 Win 不带扩展位、右 Win 带扩展位。带错扩展位就会和随后的真实「抬起」对不上，
    // 在系统里留下一个松不开的 Win 键，Windows 快捷键随之全废。
    if ((gesture_.ForwardedWindowsKeys & 1) != 0)
      keys.Add(WindowsShellCommands.WindowsKey(right: false, up: false));
    if ((gesture_.ForwardedWindowsKeys & 2) != 0)
      keys.Add(WindowsShellCommands.WindowsKey(right: true, up: false));
    keys.Add((key, flags));
    return keys.ToArray();
  }

  private bool Enqueue(Func<bool> inject)
  {
    if (broken_ || stopping_) return false;
    try
    {
      injections_.Add(inject);
      return true;
    }
    catch (InvalidOperationException)
    {
      // 集合已经停止接受添加，说明正在关闭：这一次不吞按键。
      return false;
    }
  }

  /// <summary>常驻注入线程：钩子回调只排队，注入在这里执行。</summary>
  private void PumpInjections()
  {
    foreach (var inject in injections_.GetConsumingEnumerable())
    {
      if (broken_) continue;
      bool sent;
      try
      {
        sent = inject();
      }
      catch (Exception)
      {
        sent = false;
      }
      if (!sent)
        Disable("Win 键窗口切换无法向系统注入按键，已自动停用，Windows 快捷键恢复正常。");
    }
  }

  private void Disable(string reason)
  {
    if (broken_) return;
    broken_ = true;
    StopHook();
    RestoreForwardedWindowsKeys();
    report_failure_(reason);
  }

  /// <summary>归还已经重放过、抬起事件却还没放行的 Win，避免系统里留下按住的 Win 键。</summary>
  private void RestoreForwardedWindowsKeys()
  {
    if (restored_) return;
    restored_ = true;
    var forwarded = gesture_.ForwardedWindowsKeys;
    if ((forwarded & 1) != 0)
      _ = WindowsShellCommands.SendKeyboardInputs(
        WindowsShellCommands.WindowsKey(right: false, up: true));
    if ((forwarded & 2) != 0)
      _ = WindowsShellCommands.SendKeyboardInputs(
        WindowsShellCommands.WindowsKey(right: true, up: true));
  }

  private void StopHook()
  {
    if (hook_ == 0) return;
    _ = UnhookWindowsHookEx(hook_);
    hook_ = 0;
  }

  private void StopInjector()
  {
    stopping_ = true;
    injections_.CompleteAdding();
    var injector = injector_;
    injector_ = null;
    if (injector is not null && injector != Thread.CurrentThread)
      _ = injector.Join(TimeSpan.FromMilliseconds(500));
  }

  public void Dispose()
  {
    StopHook();
    RestoreForwardedWindowsKeys();
    StopInjector();
    GC.KeepAlive(callback_);
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct KeyboardInput
  {
    public uint Key, ScanCode, Flags, Time;
    public nuint ExtraInfo;
  }

  private delegate nint HookProc(int code, nuint message, nint data);

  [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW",
    SetLastError = true)]
  private static extern nint SetWindowsHookEx(int type, HookProc callback,
    nint module, uint thread);
  [DllImport("user32.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool UnhookWindowsHookEx(nint hook);
  [DllImport("user32.dll")]
  private static extern nint CallNextHookEx(nint hook, int code,
    nuint message, nint data);
  [DllImport("user32.dll")]
  private static extern short GetAsyncKeyState(int key);
  [DllImport("kernel32.dll", EntryPoint = "GetModuleHandleW",
    CharSet = CharSet.Unicode)]
  private static extern nint GetModuleHandle(string? name);
}
