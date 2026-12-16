namespace GlassDesk.Core.Models.Settings;

/// <summary>
/// 桌面小组件：贴在桌面右上角的一组小面板。
/// </summary>
/// <remarks>
/// 小组件是桌面级的：它贴在桌面工作区右上角，被其它窗口遮挡，不抢焦点也不拦截鼠标。
/// 这里只保存用户的选择；内容与位置由运行时决定，不落盘。
/// </remarks>
public sealed class WidgetSettings
{
    /// <summary>总开关：是否在桌面显示小组件。</summary>
    public bool Enabled { get; set; }

    /// <summary>显示时钟与农历日历。</summary>
    public bool ClockEnabled { get; set; } = true;

    /// <summary>显示系统状态（CPU、内存、磁盘、网络与电池）。</summary>
    public bool SystemStatusEnabled { get; set; }
}
