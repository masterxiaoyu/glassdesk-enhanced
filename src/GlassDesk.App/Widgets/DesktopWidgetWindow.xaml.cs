using System.Globalization;
using System.Windows;
using System.Windows.Threading;
using GlassDesk.Core.Localization;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Platform;
using GlassDesk.Platform.Displays;
using GlassDesk.Platform.Shell;
using GlassDesk.UI.Controls;

namespace GlassDesk.App.Widgets;

/// <summary>
/// 桌面小组件：贴在桌面上的时钟、农历与系统状态。
/// </summary>
/// <remarks>
/// 桌面级：不置顶、不抢焦点、不进任务栏与 Alt+Tab，点击也穿透到桌面，
/// 因此它只是「看得见」的一层表面，普通窗口会自然盖住它。
/// 时钟与系统状态两段可按设置独立显示，窗口高度随可见内容变化。
/// 农历内容复用 <see cref="LunisolarCalendar"/>，与顶部菜单栏的日历同源；
/// 系统状态复用 <see cref="SystemMetricsSampler"/>、<see cref="NetworkStatus"/>
/// 与 <see cref="SystemBattery"/>。
/// </remarks>
public partial class DesktopWidgetWindow : GlassWindow
{
    private const double WidgetWidthDip = 220;
    private const double DefaultHeightDip = 188;
    private const double EdgeMarginDip = 16;
    private const string ChargingGlyph = " ⚡";

    private readonly DispatcherTimer _contentTimer;
    private readonly DispatcherTimer _zOrderTimer;
    private readonly SystemMetricsSampler _metrics = new();

    private bool _clockEnabled = true;
    private bool _systemStatusEnabled;

    public DesktopWidgetWindow()
    {
        InitializeComponent();

        // 宽度固定；高度由可见内容决定，见 RefreshPlacement。
        Width = WidgetWidthDip;
        Height = DefaultHeightDip;

        _contentTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _contentTimer.Tick += (_, _) => RefreshContent();
        // 新窗口出现后会把小组件盖到下面；周期性压回 Z 序底部，保持「贴桌面」。
        _zOrderTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _zOrderTimer.Tick += (_, _) => SendToDesktopLevel();

        ApplySections();
        RefreshContent();
    }

    /// <summary>小组件当前是否处于启用（显示）状态。</summary>
    public bool IsWidgetEnabled { get; private set; }

    /// <summary>设置窗口用更紧凑的圆角，避免沿用 Dock 的大曲率。</summary>
    protected override double ResolveCornerRadius(AppearanceSettings appearance) => 24;

    /// <summary>按设置决定显示哪些小组件。</summary>
    public void ApplySettings(WidgetSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _clockEnabled = settings.ClockEnabled;
        _systemStatusEnabled = settings.SystemStatusEnabled;
        ApplySections();
        RefreshContent();
    }

    /// <summary>显示或隐藏小组件；显示时重新定位并压回桌面层。</summary>
    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            IsWidgetEnabled = true;
            RefreshContent();
            Show();
            RefreshPlacement();
            _contentTimer.Start();
            _zOrderTimer.Start();
            SendToDesktopLevel();
        }
        else
        {
            IsWidgetEnabled = false;
            _contentTimer.Stop();
            _zOrderTimer.Stop();
            Hide();
        }
    }

    /// <summary>把小组件摆到主屏工作区右上角，高度随可见内容变化。</summary>
    public void RefreshPlacement()
    {
        if (PrimaryDisplaySession is not { IsAvailable: true } session) return;
        var display = session.Display;
        var width = display.ToPixels(WidgetWidthDip);
        var height = display.ToPixels(MeasureHeightDip());
        var margin = display.ToPixels(EdgeMarginDip);
        var work = display.WorkArea;
        var requested = new PixelRect(work.Right - width - margin, work.Y + margin, width, height);
        PlaceWindowWithinPrimaryWorkArea(requested);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // 桌面级表面：不抢焦点、不进任务栏与 Alt+Tab，且整窗点击穿透。
        WindowShadowStyles.MakeInputTransparent(Handle);
        RefreshPlacement();
        SendToDesktopLevel();
    }

    protected override void OnClosed(EventArgs e)
    {
        _contentTimer.Stop();
        _zOrderTimer.Stop();
        base.OnClosed(e);
    }

    /// <summary>按开关切换两段内容的可见性；可见时同步重排窗口。</summary>
    private void ApplySections()
    {
        ClockSection.Visibility = _clockEnabled ? Visibility.Visible : Visibility.Collapsed;
        SystemSection.Visibility = _systemStatusEnabled ? Visibility.Visible : Visibility.Collapsed;
        InvalidateMeasure();
        if (IsVisible)
        {
            UpdateLayout();
            RefreshPlacement();
        }
    }

    /// <summary>量出当前内容需要的自然高度（DIP）；量不到时回落到默认高度。</summary>
    private double MeasureHeightDip()
    {
        if (Content is not FrameworkElement root) return DefaultHeightDip;
        root.Measure(new Size(WidgetWidthDip, double.PositiveInfinity));
        var desired = root.DesiredSize.Height;
        return desired > 1 ? desired : DefaultHeightDip;
    }

    private void SendToDesktopLevel()
    {
        if (IsVisible) WindowStyles.SendToBottomWithoutActivation(Handle);
    }

    private void RefreshContent()
    {
        if (_clockEnabled) RefreshClock();
        if (_systemStatusEnabled) RefreshSystemStatus();
    }

    private void RefreshClock()
    {
        var now = DateTime.Now;
        ClockTimeText.Text = now.ToString(TranslationCatalog.Get("Widget.Clock.TimeFormat", "HH:mm"),
            CultureInfo.CurrentCulture);
        ClockDateText.Text = now.ToString(TranslationCatalog.Get("Widget.Clock.DateFormat", "M月d日 dddd"),
                CultureInfo.CurrentCulture)
            .Replace("星期", "周", StringComparison.Ordinal);

        var lunar = LunisolarCalendar.FromDateTime(now);
        LunarDateText.Text = lunar.MonthName + lunar.DayName;
        var special = LunisolarCalendar.Festival(now) ?? LunisolarCalendar.SolarTerm(now);
        LunarDetailText.Text = special is null ? lunar.YearName : $"{special} · {lunar.YearName}";
    }

    private void RefreshSystemStatus()
    {
        var usage = _metrics.Read();
        CpuValueText.Text = FormatPercent(usage.CpuPercent);
        MemoryValueText.Text = FormatPercent(usage.MemoryPercent);
        DiskValueText.Text = FormatPercent(usage.DiskPercent);
        NetworkValueText.Text = NetworkStatus.Read() switch
        {
            NetworkConnectionKind.Wired => TranslationCatalog.Get("Widget.Network.Wired", "以太网"),
            NetworkConnectionKind.Wireless => TranslationCatalog.Get("Widget.Network.Wireless", "Wi-Fi"),
            _ => TranslationCatalog.Get("Widget.Network.Disconnected", "未连接"),
        };
        BatteryValueText.Text = ReadBattery();
    }

    private static string FormatPercent(double? value) => value is { } percent
        ? percent.ToString("0", CultureInfo.CurrentCulture) + "%"
        : TranslationCatalog.Get("Widget.Value.Unknown", "—");

    private static string ReadBattery()
    {
        var battery = SystemBattery.Read();
        if (battery is not { HasBattery: true, Percent: { } percent })
            return TranslationCatalog.Get("Widget.Value.Unknown", "—");
        var text = percent.ToString(CultureInfo.CurrentCulture) + "%";
        return battery.Charging ? text + ChargingGlyph : text;
    }
}
