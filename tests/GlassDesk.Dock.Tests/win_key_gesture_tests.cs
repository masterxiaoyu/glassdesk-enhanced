using GlassDesk.Platform.Input;
using GlassDesk.Platform.Shell;

namespace GlassDesk.Dock.Tests;

public sealed class WinKeyGestureTests
{
  [Theory]
  [InlineData(0x5Bu)]
  [InlineData(0x5Cu)]
  public void 单击左右Win只在松开时触发(uint win)
  {
    var gesture = new WinKeyGesture();
    Assert.Equal(WinKeyDecision.Suppress, gesture.Process(win, false));
    Assert.Equal(WinKeyDecision.Suppress, gesture.Process(win, false));
    Assert.Equal(WinKeyDecision.SwitchWindows, gesture.Process(win, true));
    Assert.Equal(0, gesture.ForwardedWindowsKeys);
    Assert.Equal(WinKeyDecision.PassThrough, gesture.Process(win, true));
  }

  [Theory]
  [InlineData(0x44u)] // Win+D
  [InlineData(0x45u)] // Win+E
  [InlineData(0x09u)] // Win+Tab
  [InlineData(0x20u)] // Win+Space
  public void 组合键重放前缀且松开不触发切换(uint key)
  {
    var gesture = new WinKeyGesture();
    gesture.Process(0x5B, false);
    Assert.Equal(WinKeyDecision.ReplayChord, gesture.Process(key, false));
    Assert.Equal(1, gesture.ForwardedWindowsKeys);
    Assert.Equal(WinKeyDecision.PassThrough, gesture.Process(key, false));
    Assert.Equal(WinKeyDecision.PassThrough, gesture.Process(key, true));
    Assert.Equal(WinKeyDecision.PassThrough, gesture.Process(0x5B, true));
    gesture.Process(0x5B, false);
    Assert.Equal(WinKeyDecision.SwitchWindows, gesture.Process(0x5B, true));
  }

  [Theory]
  [InlineData(0x10u)]
  [InlineData(0x11u)]
  [InlineData(0x12u)]
  public void 先按修饰键再按Win保持原顺序(uint modifier)
  {
    var gesture = new WinKeyGesture();
    gesture.Process(modifier, false);
    Assert.Equal(WinKeyDecision.PassThrough, gesture.Process(0x5B, false));
    Assert.Equal(WinKeyDecision.PassThrough, gesture.Process(0x25, false));
    gesture.Process(0x25, true);
    gesture.Process(modifier, true);
    Assert.Equal(WinKeyDecision.PassThrough, gesture.Process(0x5B, true));
  }

  [Fact]
  public void 安装监听前已按住修饰键也不作为单击()
  {
    var gesture = new WinKeyGesture();
    Assert.Equal(WinKeyDecision.PassThrough,
      gesture.Process(0x5C, false, modifiersHeld: true));
    Assert.Equal(WinKeyDecision.PassThrough, gesture.Process(0x5C, true));
  }

  [Fact]
  public void 左右Win重叠只在最后松开时触发一次()
  {
    var gesture = new WinKeyGesture();
    gesture.Process(0x5B, false);
    gesture.Process(0x5C, false);
    Assert.Equal(WinKeyDecision.Suppress, gesture.Process(0x5B, true));
    Assert.Equal(WinKeyDecision.SwitchWindows, gesture.Process(0x5C, true));
  }
}

public sealed class WindowsKeyFlagTests
{
  [Fact]
  public void 补回的Win扩展位与真实键盘一致()
  {
    // 低级钩子探针实测：真实键盘的左 Win 按下与抬起，LLKHF_EXTENDED 都是 1；左右之分只在
    // 虚键码。补回的「按下」必须和随后的真实「抬起」用同一套扩展位，否则系统会把它们当成
    // 两个键，留下一个松不开的 Win 键。
    Assert.Equal(((ushort)0x5B, 1u),
      WindowsShellCommands.WindowsKey(right: false, up: false));
    Assert.Equal(((ushort)0x5B, 3u),
      WindowsShellCommands.WindowsKey(right: false, up: true));
    Assert.Equal(((ushort)0x5C, 1u),
      WindowsShellCommands.WindowsKey(right: true, up: false));
    Assert.Equal(((ushort)0x5C, 3u),
      WindowsShellCommands.WindowsKey(right: true, up: true));
  }
}
