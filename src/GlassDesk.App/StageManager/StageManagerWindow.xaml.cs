using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GlassDesk.AppServices;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Dock;
using GlassDesk.Platform;
using GlassDesk.Platform.Displays;
using GlassDesk.Platform.Shell;
using GlassDesk.UI.Controls;
using GlassDesk.UI.Theming;

namespace GlassDesk.App.StageManager;

/// <summary>台前调度列表里的一项：主屏上一个已打开的窗口。</summary>
/// <param name="Handle">窗口句柄，点击时用来把它带到前台。</param>
/// <param name="Title">窗口标题，作为列表上显示的名字。</param>
/// <param name="Icon">窗口所属程序的图标；取不到时为 null。</param>
public sealed record StageManagerItem(nint Handle, string Title, ImageSource? Icon);

/// <summary>
/// 台前调度：贴在主屏左缘的窗口栏。
/// </summary>
/// <remarks>
/// 平时收在屏幕外，指针顶到左边缘时滑出，移开后自动收起；点击其中一项
/// 把对应窗口带到前台。内容取自 <see cref="RunningAppTracker"/> 的窗口枚举，
/// 与程序坞的运行状态指示同源，不另做窗口扫描。
/// 窗口带 <c>WS_EX_NOACTIVATE</c>：点击列表不该把焦点从用户正在用的应用上抢走。
/// </remarks>
public partial class StageManagerWindow : GlassWindow
{
    /// <summary>窗口栏宽度，逻辑像素。</summary>
    private const double StripWidthDip = 216;

    /// <summary>窗口栏最大高度，逻辑像素。</summary>
    private const double StripMaxHeightDip = 520;

    /// <summary>指针离开后收起的延迟，毫秒。与程序坞同一量级，避免掠过边缘时抖动。</summary>
    private const double LeaveDelayMilliseconds = 260;

    /// <summary>滑动与状态机的公共帧间隔。</summary>
    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds(16);

    private readonly DispatcherTimer _frameTimer;
    private readonly Dictionary<string, ImageSource?> _icons = new(StringComparer.OrdinalIgnoreCase);

    private AppServiceHost? _services;
    private AutoHideController? _autoHide;
    private PixelRect _restingRect;

    /// <summary>当前滑出量，物理像素。0 = 完全在位；<see cref="_fullyHiddenOffsetPixels"/> = 完全收起。</summary>
    private double _slideOffsetPixels;

    /// <summary>完全收起所需的物理像素偏移。</summary>
    private int _fullyHiddenOffsetPixels;

    /// <summary>刚点过一次列表项：指针还压在左缘上时不要立刻又把它滑出来。</summary>
    private bool _ignoreHotzoneUntilLeave;

    public StageManagerWindow()
    {
        InitializeComponent();

        Width = StripWidthDip;
        Height = StripMaxHeightDip;

        _frameTimer = new DispatcherTimer(DispatcherPriority.Send) { Interval = FrameInterval };
        _frameTimer.Tick += (_, _) => OnFrame();
    }

    /// <summary>窗口栏当前是否处于启用（显示）状态。</summary>
    public bool IsStageManagerEnabled { get; private set; }

    /// <summary>窗口栏用比程序坞小的圆角，避免在窄条上显得过曲。</summary>
    protected override double ResolveCornerRadius(AppearanceSettings appearance) => 18;

    /// <summary>连接运行服务：列表内容来自它跟踪的已打开窗口。</summary>
    public void AttachServices(AppServiceHost services)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (ReferenceEquals(_services, services)) return;
        if (_services is not null) _services.Running.Changed -= OnRunningWindowsChanged;
        _services = services;
        _services.Running.Changed += OnRunningWindowsChanged;
    }

    /// <summary>按设置启用或停用：启用时显示并重新落位，停用时收起。</summary>
    public void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            IsStageManagerEnabled = true;
            Show();
            RefreshPlacement();
            RefreshItems();
            RebuildAutoHide();
            _frameTimer.Start();
        }
        else
        {
            IsStageManagerEnabled = false;
            _frameTimer.Stop();
            Hide();
        }
    }

    /// <summary>把窗口栏贴到主屏工作区左缘并垂直居中。</summary>
    public void RefreshPlacement()
    {
        if (PrimaryDisplaySession is not { IsAvailable: true } session) return;

        var display = session.Display;
        var work = display.WorkArea;
        var width = display.ToPixels(StripWidthDip);
        var height = Math.Min(display.ToPixels(StripMaxHeightDip), work.Height);
        var requested = new PixelRect(work.X, work.Y + (work.Height - height) / 2, width, height);

        _restingRect = PlaceWindowWithinPrimaryWorkArea(requested);

        // 完全收起要把整条栏推出屏幕左缘，因此还要跨过工作区与显示器边缘之间的空隙。
        _fullyHiddenOffsetPixels = _restingRect.X - display.Bounds.X + _restingRect.Width + 2;
        ApplySlide();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // 必须在句柄建立之后再改扩展样式：点击窗口栏时不得把前台让给别人。
        WindowStyles.MakeNoActivate(Handle);
        RefreshPlacement();
    }

    protected override void OnClosed(EventArgs e)
    {
        _frameTimer.Stop();
        if (_services is not null) _services.Running.Changed -= OnRunningWindowsChanged;
        _services = null;
        base.OnClosed(e);
    }

    /// <summary>按当前设置重建自动隐藏状态机。状态机不可变，所以整体换。</summary>
    private void RebuildAutoHide()
    {
        _autoHide = new AutoHideController(LeaveDelayMilliseconds);
        _autoHide.ForceShown(DateTime.UtcNow);
        _ignoreHotzoneUntilLeave = false;
        _slideOffsetPixels = 0;
        _frameTimer.Interval = FrameInterval;
    }

    /// <summary>
    /// 公共帧：探测指针 → 状态机 → 滑动插值。
    /// </summary>
    /// <remarks>
    /// 全部判定用缓存的静止矩形与显示枚举，不碰 WPF 可视树；
    /// 16 毫秒一次的成本只有一次光标查询与少量算术。
    /// </remarks>
    private void OnFrame()
    {
        if (_autoHide is null || _restingRect.Width == 0) return;

        var now = DateTime.UtcNow;
        var cursor = DisplayService.GetCursorPixelPoint();
        var overHotzone = cursor is { } point && Inflate(_restingRect, 2).Contains(point.X, point.Y);
        if (!overHotzone) _ignoreHotzoneUntilLeave = false;

        if (FullscreenDetector.IsFullscreenActive())
        {
            // 全屏应用前缘不该被窗口栏盖住：抑制优先于一切唤出。
            _autoHide.ForceHide(now);
        }
        else if (overHotzone && !_ignoreHotzoneUntilLeave)
        {
            _autoHide.PointerEnter(now);
        }
        else
        {
            _autoHide.PointerLeave(now);
            _autoHide.Poll(now);
        }

        var target = _autoHide.State == AutoHideState.Hidden ? (double)_fullyHiddenOffsetPixels : 0.0;

        if (ThemeService.Current?.AnimationsEnabled == false || Math.Abs(_slideOffsetPixels - target) <= 0.5)
        {
            _slideOffsetPixels = target;
        }
        else
        {
            _slideOffsetPixels += (target - _slideOffsetPixels) * 0.25;
            if (Math.Abs(_slideOffsetPixels - target) <= 0.5) _slideOffsetPixels = target;
        }

        ApplySlide();

        _frameTimer.Interval = Math.Abs(_slideOffsetPixels - target) > 0.5
            ? FrameInterval
            : TimeSpan.FromMilliseconds(100);
    }

    /// <summary>
    /// 把窗口栏留在主屏工作区内，只在窗口剪裁范围内平移内容。
    /// </summary>
    /// <remarks>
    /// HWND 始终停在静止矩形上，滑动的是内容与共享面板几何——这与程序坞
    /// 的做法一致：完全收起时面板几何被平移到窗口之外，那里因此是真正的
    /// alpha 0，点击会穿透到下层窗口，而不是被一条看不见的栏吞掉。
    /// </remarks>
    private void ApplySlide()
    {
        if (PrimaryDisplaySession is not { IsAvailable: true } session) return;

        var resting = session.ClampWindowToWorkArea(_restingRect);
        if (DisplayService.GetWindowPixelBounds(Handle) != resting)
            _ = DisplayService.MoveWindowToPixelRect(Handle, resting);

        var scale = Math.Max(.01, session.Display.ScaleFactor);
        var offsetDip = _slideOffsetPixels / scale;
        var panelBounds = new Rect(-offsetDip, 0, ActualWidth, ActualHeight);

        StripSlideTransform.X = -offsetDip;

        if (ActualWidth > 0 && ActualHeight > 0)
        {
            SetSharedPanelClip(panelBounds, PanelCornerRadius.TopLeft);
            var strength = Math.Clamp(1 - Math.Abs(offsetDip) / Math.Max(1, ActualWidth), 0, 1);
            Rect? shadowBounds = Math.Abs(offsetDip) < .01 ? null : panelBounds;
            SetTransitionShadowShape(shadowBounds, PanelCornerRadius.TopLeft, strength);
        }
    }

    private static PixelRect Inflate(PixelRect rect, int by)
        => new(rect.X - by, rect.Y - by, rect.Width + by * 2, rect.Height + by * 2);

    private void OnStageItemClick(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: nint handle } || handle == 0) return;

        _ = WindowLocator.TryBringToForeground(handle);

        // 指针此刻还压在左缘上；先收起，等它离开之后才允许再唤出。
        _ignoreHotzoneUntilLeave = true;
        _autoHide?.ForceHide(DateTime.UtcNow);
        _slideOffsetPixels = _fullyHiddenOffsetPixels;
        ApplySlide();
    }

    private void OnRunningWindowsChanged(object? sender, EventArgs e)
    {
        if (!IsStageManagerEnabled) return;
        if (Dispatcher.CheckAccess()) RefreshItems();
        else Dispatcher.BeginInvoke(new Action(RefreshItems));
    }

    /// <summary>按最近一次窗口枚举重建列表。</summary>
    private void RefreshItems()
    {
        if (!IsStageManagerEnabled) return;

        IReadOnlyList<WindowIdentityInfo> windows = _services?.Running.LastWindows ?? [];
        var items = new List<StageManagerItem>(windows.Count);
        var ownProcess = (uint)Environment.ProcessId;

        foreach (var window in windows)
        {
            if (window.ProcessId == ownProcess || window.Title.Length == 0) continue;
            items.Add(new StageManagerItem(window.Handle, window.Title, LoadIcon(window.ImagePath)));
        }

        StageItemsHost.ItemsSource = items;
        StageEmptyHint.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>取窗口所属程序的图标。同一个映像只解码一次。</summary>
    private ImageSource? LoadIcon(string? imagePath)
    {
        if (_services is null || string.IsNullOrWhiteSpace(imagePath)) return null;
        if (_icons.TryGetValue(imagePath, out var cached)) return cached;

        var path = _services.Icons.PathFor(imagePath);
        if (!File.Exists(path)) path = _services.Icons.EnsureFor(imagePath)?.Path ?? path;
        var icon = File.Exists(path) ? LoadBitmap(path) : null;

        _icons[imagePath] = icon;
        return icon;
    }

    private static BitmapImage? LoadBitmap(string path)
    {
        try
        {
            // OnLoad：把像素读进内存就释放文件句柄，否则用户删不掉正在被显示的图标。
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is IOException or UriFormatException or System.IO.FileFormatException)
        {
            return null;
        }
    }
}
