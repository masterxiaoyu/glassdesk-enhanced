using System.Runtime.InteropServices;

namespace GlassDesk.Platform.Shell;

/// <summary>调用 Windows 原生开始菜单和系统浮层。</summary>
public static class WindowsShellCommands
{
  public static bool OpenStart()
  {
    var taskbar = WindowsTaskbar.FindExplorerWindow();
    // SC_TASKLIST 请求系统开始菜单，菜单内容与搜索框继续由 Explorer 管理。
    return taskbar != 0 && PostMessage(taskbar, 0x0112, 0xF130, 0);
  }

  public static bool OpenQuickSettings() => SendWindowsKey(0x41);
  public static bool OpenNotifications() => SendWindowsKey(0x4E);

  /// <summary>原生开始按钮右键菜单，内容与管理员入口由 Windows 管理。</summary>
  public static bool OpenPowerUserMenu() => SendWindowsKey(0x58);

  /// <summary>保持窗口缩略图界面展开，松开按键后仍可选择窗口。</summary>
  public static bool OpenWindowSwitcher() => SendKeyboardInputs(
    (0x11, 0), (0x12, 0), (0x09, 0),
    (0x09, 2), (0x12, 2), (0x11, 2));

  /// <summary>Win 键的按下或抬起事件。</summary>
  /// <remarks>
  /// 左、右 Win 都是扩展键，左右之分只在虚键码（0x5B / 0x5C）。低级钩子探针实测：真实键盘的
  /// 左 Win 按下与抬起，LLKHF_EXTENDED 都是 1。补回的扩展位必须和随后的真实「抬起」一致，
  /// 若重放出的「按下」不带扩展位、而真实「抬起」带，系统会把它们当成两个不同的键，于是一个
  /// Win 键永远停在按下状态：界面上的窗口切换打不开，之后每一次按键又都被当成 Win 组合键，
  /// Windows 快捷键也就等于全废。
  /// </remarks>
  /// <param name="right">true 表示右 Win，false 表示左 Win。</param>
  /// <param name="up">true 表示抬起，false 表示按下。</param>
  internal static (ushort Key, uint Flags) WindowsKey(bool right, bool up) =>
    (right ? (ushort)0x5C : (ushort)0x5B, (uint)(1 | (up ? 2 : 0)));

  /// <summary>
  /// 向前台窗口投递一个组合键，供兜底菜单里的编辑与视图命令使用。
  /// </summary>
  /// <remarks>
  /// 只投递完整的按下/抬起序列，不假定调用方当前按住了任何修饰键：
  /// 修饰键按 Win → Ctrl → Alt → Shift 的顺序按下，再逆序抬起，
  /// 这样即使某个程序把组合键记成“按住不放”也不残留状态。
  /// </remarks>
  public static bool SendChord(bool control, bool alt, bool shift, bool win,
    ushort key)
  {
    var keys = new List<(ushort Key, uint Flags)>(10);
    if (win) keys.Add(WindowsKey(right: false, up: false));
    if (control) keys.Add((0x11, 0));
    if (alt) keys.Add((0x12, 0));
    if (shift) keys.Add((0x10, 0));
    keys.Add((key, 0));
    keys.Add((key, 2));
    if (shift) keys.Add((0x10, 2));
    if (alt) keys.Add((0x12, 2));
    if (control) keys.Add((0x11, 2));
    if (win) keys.Add(WindowsKey(right: false, up: true));
    return SendKeyboardInputs(keys.ToArray());
  }

  private static bool SendWindowsKey(ushort key)
  {
    // 一次投递完整的按下/抬起序列，不留下按住的修饰键。
    return SendKeyboardInputs(WindowsKey(right: false, up: false),
      (key, 0), (key, 2), WindowsKey(right: false, up: true));
  }

  internal static bool SendKeyboardInputs(
    params (ushort Key, uint Flags)[] keys)
  {
    var inputs = keys.Select(key => new Input
    {
      Type = 1,
      Key = new KeyInput
      {
        VirtualKey = key.Key, Flags = key.Flags,
        ExtraInfo = GlassDesk.Platform.Input.WinKeyWindowSwitcher.InputMarker,
      },
    }).ToArray();
    return SendInput((uint)inputs.Length, inputs,
      Marshal.SizeOf<Input>()) == inputs.Length;
  }

  // INPUT 的联合体必须为 MOUSEINPUT 留足空间，兼容 x64 和 x86 对齐。
  [StructLayout(LayoutKind.Sequential)]
  private struct Input
  {
    public uint Type;
    public InputUnion Data;
    public KeyInput Key { set => Data.Keyboard = value; }
  }

  [StructLayout(LayoutKind.Explicit)]
  private struct InputUnion
  {
    [FieldOffset(0)] public KeyInput Keyboard;
    [FieldOffset(0)] public MouseInput Mouse;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct KeyInput
  {
    public ushort VirtualKey, ScanCode;
    public uint Flags, Time;
    public nuint ExtraInfo;
  }

  [StructLayout(LayoutKind.Sequential)]
  private struct MouseInput
  {
    public int X, Y;
    public uint MouseData, Flags, Time;
    public nuint ExtraInfo;
  }

  [DllImport("user32.dll")]
  private static extern uint SendInput(uint count, Input[] inputs, int size);

  [DllImport("user32.dll", EntryPoint = "PostMessageW")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool PostMessage(nint window, uint message,
    nuint wparam, nint lparam);

}
