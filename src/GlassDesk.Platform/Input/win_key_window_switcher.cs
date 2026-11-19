using System.Runtime.InteropServices;
using GlassDesk.Platform.Shell;

namespace GlassDesk.Platform.Input;

/// <summary>在消息循环线程上监听单击 Win；退出时卸载钩子。</summary>
/// <remarks>
/// <para>
/// <b>绝不在钩子回调里注入按键。</b>WH_KEYBOARD_LL 的回调由系统<strong>同步</strong>派发到
/// 安装钩子的那个线程（也就是消息循环线程）上；回调还没返回时，线程无法再处理输入。
/// 若在回调里调用 <c>SendInput</c>，注入的事件要重新走一遍输入链、又一次落到同一个
/// 尚未返回的线程上，于是 SendInput 拿不到结果：轻则返回 0（组合键只剩字母、单击 Win
/// 毫无反应），重则卡满 <c>LowLevelHooksTimeout</c> 让系统把钩子整个摘掉。
/// </para>
/// <para>
/// 因此所有注入都<strong>丢给消息循环异步执行</strong>：回调只负责即时决策与
/// 「吞掉原始事件」，真正的重放等回调返回后在 <paramref name="post"/> 指定的线程上跑。
/// 单击 Win 与组合键重放走的是同一条路，行为一致。
/// </para>
/// </remarks>
public sealed class WinKeyWindowSwitcher : IDisposable
{
  internal const nuint InputMarker = 0x4744574B;
  private readonly Action switch_windows_;
  private readonly Action<Action> post_;
  private readonly HookProc callback_;
  private readonly WinKeyGesture gesture_ = new();
  private nint hook_;

  /// <param name="switchWindows">单击 Win 时要执行的动作（打开窗口切换）。</param>
  /// <param name="post">
  /// 把工作排到消息循环线程（安装钩子的那个线程）异步执行。
  /// 注入按键与打开切换都必须走这里，不能在钩子回调内直接执行。
  /// </param>
  public WinKeyWindowSwitcher(Action switchWindows, Action<Action> post)
  {
    switch_windows_ = switchWindows;
    post_ = post;
    callback_ = OnKeyboard;
  }

  public bool TryStart(out int error)
  {
    hook_ = SetWindowsHookEx(13, callback_, GetModuleHandle(null), 0);
    error = hook_ == 0 ? Marshal.GetLastWin32Error() : 0;
    return hook_ != 0;
  }

  private nint OnKeyboard(int code, nuint message, nint data)
  {
    if (code < 0) return CallNextHookEx(hook_, code, message, data);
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
        // 回调内只排队，注入等回调返回后再做（见类型注释里的死锁说明）。
        post_(switch_windows_);
        return 1;
      case WinKeyDecision.ReplayChord:
        var keys = new List<(ushort Key, uint Flags)>();
        if ((gesture_.ForwardedWindowsKeys & 1) != 0)
          keys.Add((0x5B, 1));
        if ((gesture_.ForwardedWindowsKeys & 2) != 0)
          keys.Add((0x5C, 1));
        keys.Add(((ushort)input.Key, input.Flags & 1));
        var payload = keys.ToArray();
        post_(() => WindowsShellCommands.SendKeyboardInputs(payload));
        return 1;
      default:
        return CallNextHookEx(hook_, code, message, data);
    }
  }

  public void Dispose()
  {
    if (hook_ == 0) return;
    UnhookWindowsHookEx(hook_);
    hook_ = 0;
    // 开关关闭时若组合键尚未松开，归还已经重放过的 Win 状态。
    if ((gesture_.ForwardedWindowsKeys & 1) != 0)
      WindowsShellCommands.SendKeyboardInputs((0x5B, 3));
    if ((gesture_.ForwardedWindowsKeys & 2) != 0)
      WindowsShellCommands.SendKeyboardInputs((0x5C, 3));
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
