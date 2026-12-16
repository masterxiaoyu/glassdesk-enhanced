namespace GlassDesk.Core.Models.Settings;

/// <summary>
/// 台前调度：贴在屏幕左缘的应用窗口栏。
/// </summary>
/// <remarks>
/// 窗口栏平时收在屏幕外，指针顶到左边缘时滑出，移开后自动收起；
/// 点击其中一项把对应窗口带到前台。这里只保存用户是否启用，
/// 唤出、收起与列表内容由运行时决定，不落盘。
/// </remarks>
public sealed class StageManagerSettings
{
    /// <summary>是否启用台前调度。</summary>
    public bool Enabled { get; set; }
}
