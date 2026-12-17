namespace GlassDesk.Core.Models.Settings;

/// <summary>程序坞停在哪里、以及它如何呈现。</summary>
public enum DockPlacement
{
    BottomCenter = 0,
    BottomLeft = 1,
    BottomRight = 2,
    TopCenter = 3,
}

public sealed class DockSettings
{
    public const double FixedIconSize = 48;
    public const double FixedIconSpacing = 8;

    /// <summary>光标处放大峰值与联动范围的出厂默认值（对齐 BitDock：峰值 1.2–1.5×、左右各 3 枚联动）。</summary>
    public const double DefaultMagnificationPeak = 1.5;
    public const double DefaultMagnificationRange = 3;
    public const double MinimumMagnificationPeak = 1;
    public const double MaximumMagnificationPeak = 2;
    public const double MinimumMagnificationRange = 1;
    public const double MaximumMagnificationRange = 6;

    public const double MinimumFrameLengthDip = 180;
    public const double MaximumFrameLengthDip = 10000;
    public const double MinimumSizeScale = 2d / 3;
    public const double MaximumSizeScale = 1.5;

    /// <summary>整体尺寸倍率，同时调整图标、间距与栏厚度。旧配置默认保持原尺寸。</summary>
    public double SizeScale { get; set; } = 1;

    /// <summary>内置入口固定在应用左侧；旧配置默认显示全部入口。</summary>
    public bool ShowLauncherEntry { get; set; } = true;
    public bool ShowThisPcEntry { get; set; } = true;
    public bool ShowDesktopIconsEntry { get; set; } = true;

    /// <summary>任务栏集成：未固定的运行窗口和 Windows 系统入口。</summary>
    public bool ShowRunningWindows { get; set; } = true;
    /// <summary>旧版底部系统入口字段，仅用于读取旧配置。</summary>
    public bool ShowSystemControls { get; set; }

    /// <summary>任务栏模式：true 使用顶部栏，false 使用 Windows 原生栏。</summary>
    public bool ShowTopBar { get; set; }

    /// <summary>菜单栏的可选鼠标操作，默认不更改原有点击行为。</summary>
    public bool TopBarScrollVolume { get; set; }
    public bool TopBarDoubleClickDesktop { get; set; }
    public bool TopBarShowApplicationMenus { get; set; } = true;

    /// <summary>旧配置兼容字段；加载保存时与 ShowTopBar 同步。</summary>
    public bool HideNativeTaskbar { get; set; }

    /// <summary>
    /// Dock 玻璃外框的横向长度，单位为 DIP。零表示继续按内容自动调整，
    /// 正数表示固定外框长度；图标尺寸与 Dock 厚度不受此值影响。
    /// </summary>
    public double FrameLengthDip { get; set; }

    /// <summary>图标边长，单位为 DIP。</summary>
    public double IconSize { get; set; } = FixedIconSize;

    /// <summary>图标之间的间隙，单位为 DIP。</summary>
    public double IconSpacing { get; set; } = FixedIconSpacing;

    /// <summary>光标处的放大峰值，以 <see cref="IconSize"/> 为基准的倍数。</summary>
    public double MagnificationPeak { get; set; } = DefaultMagnificationPeak;

    /// <summary>
    /// 放大沿 Dock 轴向两侧联动的图标枚数（BitDock 的「放大范围」）。
    /// 1 表示只有紧邻的一枚跟随；越大，指针周围整排的起伏越舒展。
    /// </summary>
    public double MagnificationRange { get; set; } = DefaultMagnificationRange;

    public DockPlacement Placement { get; set; } = DockPlacement.BottomCenter;

    /// <summary>相对停靠锚点的水平微调量，单位为 DIP。</summary>
    public double OffsetX { get; set; }

    /// <summary>相对停靠锚点的垂直微调量，单位为 DIP。</summary>
    public double OffsetY { get; set; }

    /// <summary>平时自动收起；鼠标移到程序坞原位置时唤出，离开后延迟收起。</summary>
    public bool AutoHide { get; set; }

    /// <summary>
    /// 自动隐藏的程序坞收起前的缓冲时间。没有它，指针划过边缘时程序坞
    /// 会来回闪烁；方案要求约 300 ms。
    /// </summary>
    public int AutoHideLeaveDelayMs { get; set; } = 300;

    /// <summary>把指针顶到屏幕边缘即可唤出程序坞。</summary>
    public bool EdgeRevealEnabled { get; set; }

    /// <summary>边缘触发条的厚度，单位为 DIP。</summary>
    public int EdgeHotzoneSize { get; set; } = 14;

    /// <summary>
    /// 旧配置兼容字段。其他窗口盖住程序坞时，鼠标悬停不再唤出 Dock；
    /// 此字段不再改变遮挡时的行为。
    /// </summary>
    public bool BlockRevealWhenCovered { get; set; } = true;

    /// <summary>
    /// 旧版本 Dock 显示器选择器的兼容字段。生产 Dock 始终使用进程启动时的 Primary Monitor，
    /// 不读取此字段进行放置。
    /// </summary>
    public string? TargetDisplayId { get; set; }

    /// <summary>在拥有运行中窗口的图标下方显示圆点。</summary>
    public bool ShowRunningIndicator { get; set; } = true;
}
