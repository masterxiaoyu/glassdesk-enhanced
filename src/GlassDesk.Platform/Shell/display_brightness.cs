using System.Runtime.InteropServices;

namespace GlassDesk.Platform.Shell;

/// <summary>
/// 读取与设置主显示器亮度。仅对支持 DDC/CI 的显示器（含多数笔记本内置屏）有效；
/// 不支持的外接显示器 <see cref="Read"/> 返回不支持。
/// </summary>
public static class DisplayBrightness
{
  /// <summary>读取主显示器亮度，返回是否支持以及当前亮度（0-100）。</summary>
  public static (bool Supported, int Level) Read()
  {
    var hMonitor = GetPrimaryMonitor();
    if (hMonitor == 0) return (false, 0);
    if (!GetMonitorBrightness(hMonitor, out var min, out var current, out var max)
      || max <= min) return (false, 0);
    var level = (int)Math.Round((current - min) * 100.0 / (max - min));
    return (true, Math.Clamp(level, 0, 100));
  }

  /// <summary>设置主显示器亮度（0-100），返回是否成功。</summary>
  public static bool Set(int level)
  {
    level = Math.Clamp(level, 0, 100);
    var hMonitor = GetPrimaryMonitor();
    if (hMonitor == 0) return false;
    if (!GetMonitorBrightness(hMonitor, out var min, out _, out var max)
      || max <= min) return false;
    var target = min + (uint)Math.Round(level * (max - min) / 100.0);
    return SetMonitorBrightness(hMonitor, target);
  }

  private static nint GetPrimaryMonitor()
  {
    var hwnd = GetDesktopWindow();
    return hwnd == 0 ? 0 : MonitorFromWindow(hwnd, MONITOR_DEFAULTTOPRIMARY);
  }

  private const uint MONITOR_DEFAULTTOPRIMARY = 1;

  [DllImport("user32.dll")]
  private static extern nint GetDesktopWindow();
  [DllImport("user32.dll")]
  private static extern nint MonitorFromWindow(nint hwnd, uint dwFlags);
  [DllImport("dxva2.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool GetMonitorBrightness(nint hMonitor,
    out uint pdwMinimumBrightness, out uint pdwCurrentBrightness,
    out uint pdwMaximumBrightness);
  [DllImport("dxva2.dll")]
  [return: MarshalAs(UnmanagedType.Bool)]
  private static extern bool SetMonitorBrightness(nint hMonitor,
    uint dwNewBrightness);
}
