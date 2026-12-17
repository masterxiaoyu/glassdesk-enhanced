using System.ComponentModel;
using System.Globalization;
using System.Text;
using System.Windows;
using System.Windows.Input;
using GlassDesk.Core.Localization;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;
using GlassDesk.Platform;
using GlassDesk.Platform.Displays;
using GlassDesk.Platform.Startup;
using GlassDesk.UI.Controls;
using GlassDesk.UI.Settings;
using GlassDesk.UI.Theming;

namespace GlassDesk.Settings;

/// <summary>
/// 设置中心。
/// </summary>
/// <remarks>
/// 阶段 1 展示页面结构与实时环境报告。这份报告不是
/// 装饰：在具体某台机器上，它是确认解析出哪个主题、
/// 系统材质是否被接受、数据写在哪里最快的方式——而这些
/// 阶段 2 都必须记录。
/// </remarks>
public partial class SettingsWindow : GlassWindow
{
    protected override bool UseOpaquePanel => true;

    public static readonly DependencyProperty PlannedPagesProperty = DependencyProperty.Register(
        nameof(PlannedPages),
        typeof(IReadOnlyList<SettingsPageItem>),
        typeof(SettingsWindow),
        new PropertyMetadata(Array.Empty<SettingsPageItem>()));

    private GlassDeskDataStore? _dataStore;
    private StartupRegistration? _startupRegistration;
    private string _startupExecutablePath = string.Empty;
    private bool _loadingStartupRegistration;
    private bool _loadingDockControls;
    private bool _loadingLauncherControls;
    private bool _loadingAppearanceControls;
    private bool _dockValuesOutOfRange;
    private bool _launcherValuesOutOfRange;
    private readonly FrameworkElement[] _sectionHeadings;
    private bool _syncingCategoryFromScroll;
    private bool _sectionNavigationPending;
    private int _sectionNavigationVersion;

    public event EventHandler<LauncherSettings>? LauncherSettingsChanged;

    /// <summary>桌面小组件开关变化后通知宿主立即显示或隐藏窗口。</summary>
    public event EventHandler? WidgetSettingsChanged;

    /// <summary>台前调度开关变化后通知宿主立即显示或隐藏窗口栏。</summary>
    public event EventHandler? StageManagerSettingsChanged;

    public SettingsWindow()
    {
        _loadingAppearanceControls = true;
        try
        {
            InitializeComponent();
            AutostartCheck.IsEnabled = false;
        }
        finally
        {
            _loadingAppearanceControls = false;
        }

        _sectionHeadings = [AppearanceSectionHeading, DockSectionHeading, LauncherSectionHeading,
            ShortcutsSectionHeading, PerformanceSectionHeading, DesktopSectionHeading, WidgetSectionHeading,
            StageManagerSectionHeading, BackupSectionHeading, SponsorshipSectionHeading, AboutSectionHeading];
        PlannedPages =
        [
            new SettingsPageItem("外观", "Settings.Page.Appearance"),
            new SettingsPageItem("Dock", "Settings.Page.Dock"),
            new SettingsPageItem("启动台", "Settings.Page.Launcher"),
            new SettingsPageItem("快捷操作", "Settings.Page.Shortcuts"),
            new SettingsPageItem("性能", "Settings.Page.Performance"),
            new SettingsPageItem("桌面", "Settings.Page.Desktop"),
            new SettingsPageItem("小组件", "Settings.Page.Widgets"),
            new SettingsPageItem("台前调度", "Settings.Page.StageManager"),
            new SettingsPageItem("备份恢复", "Settings.Page.Backup"),
            new SettingsPageItem("赞助支持", "Settings.Page.Sponsorship"),
            new SettingsPageItem("关于", "Settings.Page.About"),
        ];
        ResetPageButton.IsEnabled = false;
        LoadSponsorshipCodes();
    }

    private void OnSettingsWindowLoaded(object sender, RoutedEventArgs e) => SyncCategoryFromScroll();

    /// <summary>左侧选中页的业务键；非可重置页时为空串。</summary>
    private string SelectedPageKey => SettingsPageList.SelectedItem is SettingsPageItem page ? page.Key : "";

    private bool CanResetSelectedPage => SelectedPageKey
        is "外观" or "Dock" or "启动台" or "快捷操作" or "性能" or "桌面" or "小组件" or "台前调度";

    private void UpdateResetPageButton() => ResetPageButton.IsEnabled = SettingsPageList.IsEnabled
        && _dataStore is not null && CanResetSelectedPage;

    /// <summary>计划书为设置中心固定的页面名称。业务键固定，显示名跟随界面语言。</summary>
    public IReadOnlyList<SettingsPageItem> PlannedPages
    {
        get => (IReadOnlyList<SettingsPageItem>)GetValue(PlannedPagesProperty);
        private set => SetValue(PlannedPagesProperty, value);
    }

    /// <summary>设置窗口使用紧凑圆角，避免沿用启动台的大曲率裁切正文。</summary>
    protected override double ResolveCornerRadius(AppearanceSettings appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        return 20;
    }

    /// <summary>把数据存储交给窗口，让它能报告数据存放的位置。</summary>
    public void AttachDataStore(GlassDeskDataStore dataStore, DataLoadReport? loadReport)
    {
        ArgumentNullException.ThrowIfNull(dataStore);
        _dataStore = dataStore;
        LoadDockControls();
        LoadLauncherControls();
        LoadAppearanceControls();
        LoadInteractionControls();
        LoadPerformanceControls();
        LoadDesktopStatus();
        LoadWidgetControls();
        LoadStageManagerControls();
        RefreshDiagnostics(loadReport);
    }

    /// <summary>连接真实当前用户登录项；界面只显示当前进程路径对应的注册状态。</summary>
    public void AttachStartupRegistration(StartupRegistration registration, string executablePath)
    {
        ArgumentNullException.ThrowIfNull(registration);
        ArgumentNullException.ThrowIfNull(executablePath);

        _startupRegistration = registration;
        _startupExecutablePath = executablePath;
        AutostartExecutableText.Text = TranslationCatalog.Get(
            "Settings.About.Autostart.CurrentProgram", "当前程序：") + executablePath;
        RefreshStartupRegistration();
    }

    /// <summary>重新读取注册表，不使用设置文件中的缓存值。</summary>
    public void RefreshStartupRegistration()
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(RefreshStartupRegistration);
            return;
        }

        _loadingStartupRegistration = true;
        try
        {
            if (_startupRegistration is null)
            {
                AutostartCheck.IsChecked = false;
                AutostartCheck.IsEnabled = false;
                AutostartStatus.Text = TranslationCatalog.Get(
                    "Settings.About.Autostart.Unavailable", "当前程序的启动注册状态尚不可用。");
                return;
            }

            var status = _startupRegistration.Query(_startupExecutablePath);
            AutostartCheck.IsChecked = status.State == StartupRegistrationState.Owned;
            AutostartCheck.IsEnabled = status.State is StartupRegistrationState.Missing or StartupRegistrationState.Owned;
            AutostartStatus.Text = status.State switch
            {
                StartupRegistrationState.Missing => TranslationCatalog.Get(
                    "Settings.About.Autostart.Missing", "未注册；默认关闭。"),
                StartupRegistrationState.Owned => TranslationCatalog.Get(
                    "Settings.About.Autostart.Owned", "已启用当前用户登录启动；可通过此开关关闭。"),
                StartupRegistrationState.OtherTarget => TranslationCatalog.Get(
                    "Settings.About.Autostart.OtherTarget",
                    "同名启动项指向其它位置；为保护其它副本，此处不会覆盖或删除它。"),
                _ => TranslationCatalog.Get("Settings.About.Autostart.ReadFailed", "无法读取或校验当前用户登录项：")
                    + (status.Error ?? TranslationCatalog.Get("Settings.About.Autostart.UnknownReason", "原因未知。")),
            };
        }
        finally
        {
            _loadingStartupRegistration = false;
        }
    }

    public void PositionOnPrimary() => CenterOnPrimaryWorkArea();

    /// <summary>外部入口复用设置页，加载后再定位，避免首次打开定位失效。</summary>
    public void ShowAboutPage()
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
            new Action(() =>
            {
                SettingsPageList.SelectedIndex = PlannedPages.Count - 1;
                ScrollToSection(AboutSectionHeading);
            }));
    }

    private void OnAutostartClick(object sender, RoutedEventArgs e)
    {
        if (_loadingStartupRegistration || _startupRegistration is null) return;

        var enabled = AutostartCheck.IsChecked == true;
        var result = _startupRegistration.SetEnabled(_startupExecutablePath, enabled);
        RefreshStartupRegistration();
        if (!result.Succeeded)
        {
            AutostartStatus.Text = TranslationCatalog.Get(
                    "Settings.About.Autostart.ChangeFailed", "未能更改登录启动项：")
                + (result.Error ?? TranslationCatalog.Get("Settings.About.Autostart.UnknownError", "未知错误。"))
                + Environment.NewLine
                + TranslationCatalog.Get("Settings.About.Autostart.ActualState", "当前实际状态：")
                + AutostartStatus.Text;
        }
    }

    private void LoadDockControls()
    {
        if (_dataStore is null) return;
        _loadingDockControls = true;
        try
        {
            var current = _dataStore.Settings.Current;
            var dock = current.Dock;
            DockDisplayModeCombo.SelectedIndex = dock.AutoHide ? 1 : 0;
            ShowLauncherEntryCheckBox.IsChecked = dock.ShowLauncherEntry;
            ShowThisPcEntryCheckBox.IsChecked = dock.ShowThisPcEntry;
            ShowDesktopIconsEntryCheckBox.IsChecked = dock.ShowDesktopIconsEntry;
            ShowRunningWindowsCheck.IsChecked = dock.ShowRunningWindows;
            TaskbarModeCombo.SelectedIndex = dock.ShowTopBar ? 1 : 0;
            TopBarScrollVolumeCheck.IsChecked = dock.TopBarScrollVolume;
            TopBarDoubleClickDesktopCheck.IsChecked = dock.TopBarDoubleClickDesktop;
            TopBarApplicationMenusCheck.IsChecked = dock.TopBarShowApplicationMenus;
            DockScaleSlider.Value = dock.SizeScale;
            DockScaleReadout.Text = TranslationCatalog.Format("Settings.Dock.Scale.Readout",
                "{0} · 图标 {1} 逻辑像素",
                dock.SizeScale.ToString("P0", CultureInfo.CurrentCulture),
                (48 * dock.SizeScale).ToString("0", CultureInfo.CurrentCulture));
            DockMagnificationPeakSlider.Value = Coerce(dock.MagnificationPeak,
                DockSettings.MinimumMagnificationPeak, DockSettings.MaximumMagnificationPeak);
            DockMagnificationPeakReadout.Text = TranslationCatalog.Format("Settings.Dock.MagnificationPeak.Readout",
                "放大 {0}×", DockMagnificationPeakSlider.Value.ToString("0.00", CultureInfo.CurrentCulture));
            DockMagnificationRangeSlider.Value = Coerce(dock.MagnificationRange,
                DockSettings.MinimumMagnificationRange, DockSettings.MaximumMagnificationRange);
            DockMagnificationRangeReadout.Text = TranslationCatalog.Format("Settings.Dock.MagnificationRange.Readout",
                "左右各 {0} 枚", DockMagnificationRangeSlider.Value.ToString("0", CultureInfo.CurrentCulture));
            DockPlacementCombo.SelectedIndex = (int)dock.Placement;
            var display = PrimaryDisplaySession is { IsAvailable: true } session
                ? session.Display
                : PrimaryDisplaySession is null ? DisplayService.Primary() : null;
            var availableWidthDip = display is null
                ? DockSettings.MaximumFrameLengthDip
                : display.ToDips((int)display.WorkArea.Width) - 32;
            var maximum = Math.Min(DockSettings.MaximumFrameLengthDip, Math.Max(64, availableWidthDip));
            // 工具栏入口始终显示，固定外框的最小宽度也要为它留位。
            var entryCount = 1 + (dock.ShowLauncherEntry ? 1 : 0)
                + (dock.ShowThisPcEntry ? 1 : 0)
                + (dock.ShowDesktopIconsEntry ? 1 : 0);
            var minimum = Math.Min(Math.Max(DockSettings.MinimumFrameLengthDip,
                22 + (DockSettings.FixedIconSize + DockSettings.FixedIconSpacing) * entryCount
                + 14) * dock.SizeScale, maximum);
            DockFrameLengthSlider.Minimum = minimum;
            DockFrameLengthSlider.Maximum = maximum;
            var frameLengthValid = dock.FrameLengthDip == 0
                || Within(dock.FrameLengthDip, 64, DockSettings.MaximumFrameLengthDip);
            DockFrameLengthSlider.Value = dock.FrameLengthDip > 0
                ? Math.Clamp(dock.FrameLengthDip, minimum, maximum)
                : minimum;
            DockFrameLengthReadout.Text = dock.FrameLengthDip > 0
                ? TranslationCatalog.Format("Settings.Dock.FrameLength.Readout", "长度：{0} 逻辑像素",
                    DockFrameLengthSlider.Value.ToString("0", CultureInfo.CurrentCulture))
                : TranslationCatalog.Get("Settings.Dock.FitContentWidth", "自适应内容宽度");
            _dockValuesOutOfRange = !Enum.IsDefined(dock.Placement)
                || !Within(dock.MagnificationPeak, DockSettings.MinimumMagnificationPeak, DockSettings.MaximumMagnificationPeak)
                || !Within(dock.MagnificationRange, DockSettings.MinimumMagnificationRange, DockSettings.MaximumMagnificationRange)
                || !Within(dock.OffsetX, -200, 200) || !Within(dock.OffsetY, -200, 200)
                || !frameLengthValid;
            DockOffsetXSlider.Value = Coerce(dock.OffsetX, -200, 200);
            DockOffsetYSlider.Value = Coerce(dock.OffsetY, -200, 200);
            DockSettingsStatus.Text = _dockValuesOutOfRange
                ? TranslationCatalog.Get("Settings.Dock.OutOfRange",
                    "配置文件中有超出支持范围的数值，已显示为最近的可用值；请先恢复当前页默认，避免覆盖原数据。")
                : "";
        }
        finally { _loadingDockControls = false; }
    }

    private static bool Within(double value, double minimum, double maximum) => double.IsFinite(value) && value >= minimum && value <= maximum;
    private static double Coerce(double value, double minimum, double maximum) => double.IsFinite(value) ? Math.Clamp(value, minimum, maximum) : minimum;

    private void LoadLauncherControls()
    {
        if (_dataStore is null) return;
        _loadingLauncherControls = true;
        try
        {
            var settings = _dataStore.Settings.Current.Launcher;
            _launcherValuesOutOfRange = settings.Rows is < 2 or > 10 || settings.Columns is < 2 or > 12;
            LauncherRowsSlider.Value = Math.Clamp(settings.Rows, 2, 10);
            LauncherColumnsSlider.Value = Math.Clamp(settings.Columns, 2, 12);
            LauncherFocusSearchCheck.IsChecked = settings.FocusSearchOnOpen;
            LauncherRememberPageCheck.IsChecked = settings.RememberLastPage;
            LauncherSettingsStatus.Text = _launcherValuesOutOfRange
                ? TranslationCatalog.Get("Settings.Launcher.OutOfRange",
                    "配置文件中的网格数值超出支持范围，已显示为最近的可用值；请先恢复当前页默认，避免覆盖原数据。")
                : TranslationCatalog.Get("Settings.Launcher.SavedImmediately", "修改后立即保存并应用到启动台。");
        }
        finally { _loadingLauncherControls = false; }
    }

    private void OnLauncherControlChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingLauncherControls || _dataStore is null) return;
        if (_launcherValuesOutOfRange) { LoadLauncherControls(); return; }
        var current = _dataStore.Settings.Current;
        var old = current.Launcher;
        var next = new LauncherSettings
        {
            Rows = (int)LauncherRowsSlider.Value,
            Columns = (int)LauncherColumnsSlider.Value,
            WindowWorkAreaRatio = old.WindowWorkAreaRatio,
            FullscreenMode = false,
            FocusSearchOnOpen = LauncherFocusSearchCheck.IsChecked == true,
            RememberLastPage = LauncherRememberPageCheck.IsChecked == true,
        };
        var candidate = SettingsPageEditor.Clone(current);
        candidate.Launcher = next;
        var validationError = SettingsPageEditor.Validate(candidate);
        if (validationError is not null)
        {
            LoadLauncherControls();
            LauncherSettingsStatus.Text = TranslationCatalog.Get("Settings.Invalid.NotSaved", "设置无效，未保存：") + validationError;
            return;
        }
        if (old.Rows == next.Rows && old.Columns == next.Columns && old.FullscreenMode == next.FullscreenMode
            && old.FocusSearchOnOpen == next.FocusSearchOnOpen && old.RememberLastPage == next.RememberLastPage) return;
        try
        {
            current.Launcher = next;
            _dataStore.Settings.Save();
            LauncherSettingsChanged?.Invoke(this, next);
            LauncherSettingsStatus.Text = TranslationCatalog.Format("Settings.Launcher.Saved",
                "已保存：{0} 行 × {1} 列。", next.Rows, next.Columns);
        }
        catch (Exception ex)
        {
            current.Launcher = old;
            LoadLauncherControls();
            LauncherSettingsStatus.Text = TranslationCatalog.Get(
                "Settings.SaveFailed.Restored", "保存失败，已恢复原设置：") + ex.Message;
        }
    }

    private void OnSettingsPageSelected(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateResetPageButton();
        if (_syncingCategoryFromScroll || SettingsPageList.SelectedIndex < 0) return;
        ScrollToSection(_sectionHeadings[SettingsPageList.SelectedIndex]);
    }

    private void OnSettingsScrollChanged(object sender, System.Windows.Controls.ScrollChangedEventArgs e)
    {
        if (!IsLoaded || _sectionNavigationPending || !ReferenceEquals(e.OriginalSource, SettingsScroll)) return;
        if (e.VerticalChange != 0 || e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0)
            SyncCategoryFromScroll();
    }

    private void SyncCategoryFromScroll()
    {
        var index = 0;
        for (var i = 1; i < _sectionHeadings.Length; i++)
        {
            if (_sectionHeadings[i].TranslatePoint(new Point(), SettingsScroll).Y > 13) break;
            index = i;
        }
        if (SettingsScroll.ScrollableHeight > 0
            && SettingsScroll.VerticalOffset >= SettingsScroll.ScrollableHeight - .5)
            index = _sectionHeadings.Length - 1;
        _syncingCategoryFromScroll = true;
        try { SettingsPageList.SelectedIndex = index; }
        finally { _syncingCategoryFromScroll = false; }
        UpdateResetPageButton();
    }

    private void ScrollToSection(FrameworkElement heading)
    {
        var version = ++_sectionNavigationVersion;
        _sectionNavigationPending = true;
        Dispatcher.BeginInvoke(() =>
        {
            if (version != _sectionNavigationVersion) return;
            var relative = heading.TranslatePoint(new Point(0, 0), SettingsScroll);
            SettingsScroll.ScrollToVerticalOffset(SettingsScroll.VerticalOffset + relative.Y - 12);
            // ScrollViewer processes the queued offset during layout. Keep that event from
            // changing an explicitly selected category when its heading is near the bottom.
            Dispatcher.BeginInvoke(() =>
            {
                if (version == _sectionNavigationVersion) _sectionNavigationPending = false;
            }, System.Windows.Threading.DispatcherPriority.Background);
        }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void OnDockControlChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingDockControls || _dataStore is null || DockPlacementCombo.SelectedIndex < 0
            || DockDisplayModeCombo.SelectedIndex < 0) return;
        if (_dockValuesOutOfRange) { LoadDockControls(); return; }

        var current = _dataStore.Settings.Current;
        var previousDock = current.Dock;
        var previousCorner = current.Appearance.DockCornerRadius;
        var next = new DockSettings
        {
            SizeScale = DockScaleSlider.Value,
            ShowLauncherEntry = ShowLauncherEntryCheckBox.IsChecked == true,
            ShowThisPcEntry = ShowThisPcEntryCheckBox.IsChecked == true,
            ShowDesktopIconsEntry = ShowDesktopIconsEntryCheckBox.IsChecked == true,
            ShowRunningWindows = ShowRunningWindowsCheck.IsChecked == true,
            ShowSystemControls = previousDock.ShowSystemControls,
            ShowTopBar = TaskbarModeCombo.SelectedIndex == 1,
            HideNativeTaskbar = TaskbarModeCombo.SelectedIndex == 1,
            TopBarScrollVolume = TopBarScrollVolumeCheck.IsChecked == true,
            TopBarDoubleClickDesktop = TopBarDoubleClickDesktopCheck.IsChecked == true,
            TopBarShowApplicationMenus = TopBarApplicationMenusCheck.IsChecked == true,
            IconSize = DockSettings.FixedIconSize,
            IconSpacing = DockSettings.FixedIconSpacing,
            MagnificationPeak = DockMagnificationPeakSlider.Value,
            MagnificationRange = DockMagnificationRangeSlider.Value,
            FrameLengthDip = ReferenceEquals(sender, DockFrameLengthSlider)
                ? DockFrameLengthSlider.Value
                : previousDock.FrameLengthDip,
            Placement = (DockPlacement)DockPlacementCombo.SelectedIndex,
            OffsetX = DockOffsetXSlider.Value,
            OffsetY = DockOffsetYSlider.Value,
            AutoHide = DockDisplayModeCombo.SelectedIndex == 1,
            AutoHideLeaveDelayMs = previousDock.AutoHideLeaveDelayMs,
            EdgeRevealEnabled = false,
            EdgeHotzoneSize = previousDock.EdgeHotzoneSize,
            BlockRevealWhenCovered = previousDock.BlockRevealWhenCovered,
            TargetDisplayId = previousDock.TargetDisplayId,
            ShowRunningIndicator = previousDock.ShowRunningIndicator,
        };

        var candidate = SettingsPageEditor.Clone(current);
        candidate.Dock = next;
        candidate.Appearance.DockCornerRadius = 40;
        var validationError = SettingsPageEditor.Validate(candidate);
        if (validationError is not null)
        {
            LoadDockControls();
            DockSettingsStatus.Text = TranslationCatalog.Get("Settings.Invalid.NotSaved", "设置无效，未保存：") + validationError;
            return;
        }

        try
        {
            current.Dock = next;
            current.Appearance.DockCornerRadius = 40;
            _dataStore.Settings.Save();
            DockSettingsHost.Current?.Update(next);
            if (Math.Abs(previousCorner - current.Appearance.DockCornerRadius) > 0.001)
                ThemeService.Current?.Update(current.Appearance);
            DockFrameLengthReadout.Text = next.FrameLengthDip > 0
                ? TranslationCatalog.Format("Settings.Dock.FrameLength.Readout", "长度：{0} 逻辑像素",
                    DockFrameLengthSlider.Value.ToString("0", CultureInfo.CurrentCulture))
                : TranslationCatalog.Get("Settings.Dock.FitContentWidth", "自适应内容宽度");
            LoadDockControls();
            DockSettingsStatus.Text = TranslationCatalog.Format("Settings.Dock.Saved",
                "已保存 · 缩放比例 {0}", next.SizeScale.ToString("P0", CultureInfo.CurrentCulture));
        }
        catch (Exception ex)
        {
            current.Dock = previousDock;
            current.Appearance.DockCornerRadius = previousCorner;
            LoadDockControls();
            DockSettingsStatus.Text = TranslationCatalog.Get(
                "Settings.SaveFailed.Restored", "保存失败，已恢复原设置：") + ex.Message;
        }
    }

    private void OnDockAutoLengthClick(object sender, RoutedEventArgs e)
    {
        if (_dataStore is null || _dockValuesOutOfRange) return;
        var snapshot = SettingsPageEditor.Clone(_dataStore.Settings.Current);
        _dataStore.Settings.Current.Dock.FrameLengthDip = 0;
        SavePageSnapshot(snapshot, "Dock", DockSettingsStatus);
    }

    /// <summary>重建环境报告。</summary>
    public void RefreshDiagnostics(DataLoadReport? loadReport = null)
    {
        var theme = ThemeService.Current;

        // 全程使用固定区域性：这是一份含版本号、
        // 计数与路径的诊断转储，无论用户处于哪种区域设置下读起来都应一致。
        var culture = CultureInfo.InvariantCulture;
        var builder = new StringBuilder();

        builder.AppendLine(TranslationCatalog.FormatInvariant(
            "Settings.Diagnostics.Os", "Windows：{0}（Build {1}）",
            WindowsCapabilities.OsVersion, WindowsCapabilities.BuildNumber));

        if (theme is not null)
        {
            builder.AppendLine(TranslationCatalog.FormatInvariant("Settings.Diagnostics.Theme", "主题：{0}",
                TranslationCatalog.Get(theme.IsDark ? "Settings.Diagnostics.Dark" : "Settings.Diagnostics.Light",
                    theme.IsDark ? "深色" : "浅色")));
            builder.AppendLine(TranslationCatalog.FormatInvariant("Settings.Diagnostics.Panel", "面板：{0}",
                TranslationCatalog.Get(theme.UseOpaquePanels ? "Settings.Diagnostics.PanelOpaque" : "Settings.Diagnostics.PanelGlass",
                    theme.UseOpaquePanels ? "不透明" : "半透明玻璃")));
            builder.AppendLine(TranslationCatalog.FormatInvariant("Settings.Diagnostics.Animation", "动画：{0}",
                TranslationCatalog.Get(theme.AnimationsEnabled ? "Settings.Diagnostics.AnimationOn" : "Settings.Diagnostics.AnimationReduced",
                    theme.AnimationsEnabled ? "开启" : "已减少")));
        }

        builder.AppendLine(TranslationCatalog.FormatInvariant("Settings.Diagnostics.WindowMaterial", "窗口材质：{0}",
            TranslationCatalog.Get(SurfaceMode == GlassSurfaceMode.Acrylic
                    ? "Settings.Diagnostics.MaterialAcrylic" : "Settings.Diagnostics.MaterialTranslucent",
                SurfaceMode == GlassSurfaceMode.Acrylic ? "亚克力背景模糊" : "半透明")));

        if (_dataStore is not null)
        {
            builder.AppendLine(TranslationCatalog.FormatInvariant("Settings.Diagnostics.DataDirectory", "数据目录：{0}",
                _dataStore.Paths.RootDirectory));
            builder.AppendLine(TranslationCatalog.FormatInvariant("Settings.Diagnostics.LibraryItems", "应用库条目：{0}",
                _dataStore.Library.Items.Count));

            if (loadReport?.HasNotices == true)
            {
                builder.AppendLine();
                builder.AppendLine(TranslationCatalog.Get("Settings.Diagnostics.LoadNotices", "数据加载提示："));
                foreach (var notice in loadReport.Notices)
                {
                    builder.AppendLine(culture, $"· {notice}");
                }
            }
        }

        DiagnosticsText.Text = builder.ToString().TrimEnd();
    }

    /// <summary>
    /// 界面语言切换后刷新由代码写入的文案。XAML 里 <c>{localization:Tr}</c> 生成的绑定会自行刷新，
    /// 这里只补上代码赋值的部分：导航页名、启动项状态、环境报告与各处读值。
    /// </summary>
    public void RefreshLocalizedText()
    {
        foreach (var page in PlannedPages) page.RefreshDisplayName();
        RefreshStartupRegistration();
        RefreshDiagnostics();
        LoadDockControls();
        LoadLauncherControls();
        LoadDesktopStatus();
        if (_installationInfo is not null) AttachInstallation(_installationInfo);
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        RefreshDiagnostics();
        RefreshStartupRegistration();
    }

    private void OnDragArea(object sender, MouseButtonEventArgs e)
    {
        // 标题和四周留白共用拖动区，正文控件保留各自的鼠标操作。
        if (e.ChangedButton == MouseButton.Left && Mouse.LeftButton == MouseButtonState.Pressed)
        {
            e.Handled = true;
            DragMove();
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e) => Close();
}

/// <summary>
/// 设置中心左侧导航的一项。<see cref="Key"/> 是业务页键，设置页编辑逻辑按它比较；
/// <see cref="DisplayName"/> 跟随界面语言，只用于显示。
/// </summary>
public sealed class SettingsPageItem : INotifyPropertyChanged
{
    private readonly string _translationKey;

    internal SettingsPageItem(string key, string translationKey)
    {
        Key = key;
        _translationKey = translationKey;
    }

    /// <summary>业务页键，不随界面语言变化。</summary>
    public string Key { get; }

    /// <summary>列表显示的页面名，跟随界面语言。</summary>
    public string DisplayName => TranslationCatalog.Get(_translationKey);

    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>界面语言变化后让绑定重新取值。</summary>
    internal void RefreshDisplayName()
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayName)));
}
