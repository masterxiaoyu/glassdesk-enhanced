using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;
using GlassDesk.Core.Input;
using GlassDesk.Core.Localization;
using GlassDesk.Core.Models;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Platform;
using GlassDesk.Platform.Installation;
using GlassDesk.Platform.Shell;
using GlassDesk.UI.Localization;
using GlassDesk.UI.Settings;
using GlassDesk.UI.Theming;

namespace GlassDesk.Settings;

public partial class SettingsWindow
{
    private bool _userDataDeletionPending;
    private InstallationInfo? _installationInfo;
    private Func<bool?>? _desktopIconsRead;
    private Func<bool, string?>? _desktopIconsSet;
    private bool _loadingTaskbarControls;
    private bool _loadingWidgetControls;
    private bool _loadingStageManagerControls;
    private bool loading_win_key_control_;

    /// <summary>应用快捷操作和显示器设置并负责持久化。返回错误说明；null 表示成功。</summary>
    public Func<ShortcutSettings, DisplaySettings, string?>? InteractionSettingsApply { get; set; }

    /// <summary>恢复完整数据后通知宿主立即结束进程，避免旧的运行时状态覆盖恢复结果。</summary>
    public event EventHandler? DataRestored;

    /// <summary>用户确认删除全部 GlassDesk 数据后请求宿主停止所有写入并执行维护。</summary>
    public event EventHandler? UserDataDeletionRequested;

    /// <summary>用户确认启动经核验的卸载程序后通知宿主。</summary>
    public event EventHandler? UninstallRequested;

    /// <summary>连接只读核验结果；设置窗口本身不读取或执行卸载登记。</summary>
    public void AttachInstallation(InstallationInfo installationInfo)
    {
        ArgumentNullException.ThrowIfNull(installationInfo);
        _installationInfo = installationInfo;
        UninstallButton.IsEnabled = installationInfo.State == InstallationState.VerifiedInstalled;
        InstallationStatus.Text = installationInfo.State switch
        {
            InstallationState.Portable => TranslationCatalog.Get("Settings.Install.Portable", "便携版"),
            InstallationState.VerifiedInstalled => TranslationCatalog.Get(
                "Settings.Install.Installed", "已安装 · 卸载时保留用户数据"),
            _ => TranslationCatalog.Get("Settings.Install.Invalid",
                     "安装登记不完整或与当前程序不匹配，已停用卸载入口。")
                 + Environment.NewLine + installationInfo.Error,
        };
    }

    /// <summary>在设置页打开前重新读取安装登记，避免沿用启动时的过期状态。</summary>
    public void RefreshInstallationStatus(Func<InstallationInfo> inspect)
    {
        ArgumentNullException.ThrowIfNull(inspect);
        AttachInstallation(inspect());
    }

    /// <summary>报告启动卸载程序失败并允许用户稍后重试。</summary>
    public void ShowUninstallLaunchError(string message)
    {
        InstallationStatus.Text = TranslationCatalog.Get(
            "Settings.Uninstall.LaunchFailed", "无法启动已核验的卸载程序：") + message;
        UninstallButton.IsEnabled = _installationInfo?.State == InstallationState.VerifiedInstalled;
    }

    /// <summary>禁用设置写入，供宿主在数据维护或退出流程开始时调用。</summary>
    public void PrepareForUserDataMaintenance()
    {
        SettingsScroll.IsEnabled = false;
        SettingsPageList.IsEnabled = false;
        ResetPageButton.IsEnabled = false;
        _dataStore = null;
    }

    /// <summary>展示运行服务发现的快捷操作状态，例如快捷键被其他程序占用。</summary>
    public void ShowInteractionStatus(string message) => InteractionSettingsStatus.Text = message ?? string.Empty;

    /// <summary>读取 Windows 桌面图标当前显示状态；null 表示不支持或不可用。</summary>
    public Func<bool?>? DesktopIconsRead
    {
        get => _desktopIconsRead;
        set { _desktopIconsRead = value; if (IsInitialized) LoadDesktopStatus(); }
    }

    /// <summary>请求 Windows 显示或隐藏桌面图标；返回错误说明，null 表示成功。</summary>
    public Func<bool, string?>? DesktopIconsSet
    {
        get => _desktopIconsSet;
        set { _desktopIconsSet = value; if (IsInitialized) LoadDesktopStatus(); }
    }

    private void LoadAppearanceControls()
    {
        if (_dataStore is null) return;
        _loadingAppearanceControls = true;
        try
        {
            var appearance = _dataStore.Settings.Current.Appearance;
            LanguageCombo.SelectedIndex = appearance.Language switch
            {
                AppLanguage.SimplifiedChinese => 1,
                AppLanguage.English => 2,
                _ => 0,
            };
            AppearanceMaterialCombo.SelectedIndex = appearance.GlassMaterial == GlassMaterialMode.FrostedGlass ? 1 : 0;
            LaunchpadIconStyleCombo.SelectedIndex = appearance.LaunchpadIconFilled ? 0 : 1;
            DockTransparencySlider.Value = appearance.DockGlassTransparency;
            LauncherTransparencySlider.Value = appearance.LauncherGlassTransparency;
            DockTransparencyValue.Text = appearance.DockGlassTransparency.ToString("P0", CultureInfo.CurrentCulture);
            LauncherTransparencyValue.Text = appearance.LauncherGlassTransparency.ToString("P0", CultureInfo.CurrentCulture);
            DockBuiltinIconBrightnessSlider.Value = appearance.DockBuiltinIconBrightness;
            LauncherTextBrightnessSlider.Value = appearance.LauncherTextBrightness;
            DockBuiltinIconBrightnessValue.Text = appearance.DockBuiltinIconBrightness.ToString("P0", CultureInfo.CurrentCulture);
            LauncherTextBrightnessValue.Text = appearance.LauncherTextBrightness.ToString("P0", CultureInfo.CurrentCulture);
            ReduceMotionCheck.IsChecked = appearance.ReduceMotion;
            AppearanceStatus.Text = "";
        }
        finally { _loadingAppearanceControls = false; }
    }

    private void OnAppearanceControlChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingAppearanceControls || _dataStore is null) return;
        var current = _dataStore.Settings.Current;
        var snapshot = SettingsPageEditor.Clone(current);
        current.Appearance.GlassMaterial = AppearanceMaterialCombo.SelectedIndex == 1
            ? GlassMaterialMode.FrostedGlass : GlassMaterialMode.AndroidLiquidGlass;
        current.Appearance.ReduceMotion = ReduceMotionCheck.IsChecked == true;
        current.Appearance.LaunchpadIconFilled = LaunchpadIconStyleCombo.SelectedIndex != 1;
        current.Appearance.Language = LanguageCombo.SelectedIndex switch
        {
            1 => AppLanguage.SimplifiedChinese,
            2 => AppLanguage.English,
            _ => AppLanguage.System,
        };
        SavePageSnapshot(snapshot, "外观", AppearanceStatus);
        // A failed save replaces Appearance; the live theme must follow the restored snapshot.
        if (ThemeService.Current is { } theme && !ReferenceEquals(theme.Appearance, current.Appearance))
            theme.Update(current.Appearance);
        // 语言按落盘后的取值生效：保存失败时已回滚，这里读到的是恢复后的值。
        // 也因此语言与当前生效值不同就意味着保存成功——用来判断状态行要不要改写。
        var languageChanged = current.Appearance.Language != TranslationCatalog.Current;
        TranslationSource.Instance.Apply(current.Appearance.Language);
        if (!languageChanged) return;
        RefreshLocalizedText();
        // 状态行是在语言生效前写入的，用新语言重写一次。
        AppearanceStatus.Text = TranslationCatalog.Get("Settings.Saved.Applied", "已保存并应用。");
    }

    private void OnAppearanceSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loadingAppearanceControls || !IsInitialized || _dataStore is null) return;
        var current = _dataStore.Settings.Current;
        var snapshot = SettingsPageEditor.Clone(current);
        if (ReferenceEquals(sender, DockTransparencySlider))
            current.Appearance.DockGlassTransparency = DockTransparencySlider.Value;
        else if (ReferenceEquals(sender, LauncherTransparencySlider))
            current.Appearance.LauncherGlassTransparency = LauncherTransparencySlider.Value;
        else if (ReferenceEquals(sender, DockBuiltinIconBrightnessSlider))
            current.Appearance.DockBuiltinIconBrightness = DockBuiltinIconBrightnessSlider.Value;
        else if (ReferenceEquals(sender, LauncherTextBrightnessSlider))
            current.Appearance.LauncherTextBrightness = LauncherTextBrightnessSlider.Value;
        else return;
        SavePageSnapshot(snapshot, "外观", AppearanceStatus);
        // Rollback replaces Appearance; refresh the preview's reference after a failed save.
        if (ThemeService.Current is { } theme && !ReferenceEquals(theme.Appearance, current.Appearance))
            theme.Update(current.Appearance);
        DockTransparencyValue.Text = current.Appearance.DockGlassTransparency.ToString("P0", CultureInfo.CurrentCulture);
        LauncherTransparencyValue.Text = current.Appearance.LauncherGlassTransparency.ToString("P0", CultureInfo.CurrentCulture);
        DockBuiltinIconBrightnessValue.Text = current.Appearance.DockBuiltinIconBrightness.ToString("P0", CultureInfo.CurrentCulture);
        LauncherTextBrightnessValue.Text = current.Appearance.LauncherTextBrightness.ToString("P0", CultureInfo.CurrentCulture);
    }

    private void LoadInteractionControls()
    {
        if (_dataStore is null) return;
        try
        {
            var current = _dataStore.Settings.Current;
            loading_win_key_control_ = true;
            WinKeyWindowSwitcherCheck.IsChecked =
                current.Shortcuts.WinKeyWindowSwitcher;
            loading_win_key_control_ = false;
            ToggleLauncherHotkeyBox.Text = HotkeyText.Format(current.Shortcuts.ToggleLauncher);
            NextPageHotkeyBox.Text = HotkeyText.Format(current.Shortcuts.NextPage);
            PreviousPageHotkeyBox.Text = HotkeyText.Format(current.Shortcuts.PreviousPage);
            ToggleDesktopIconsHotkeyBox.Text = HotkeyText.Format(current.Shortcuts.ToggleDesktopIcons);
            ToggleDockRevealLockHotkeyBox.Text = HotkeyText.Format(current.Shortcuts.ToggleDockRevealLock);
            FocusMenuBarHotkeyBox.Text = HotkeyText.Format(current.Shortcuts.FocusMenuBar);
            InteractionSettingsStatus.Text = "";
        }
        catch (Exception ex)
        {
            InteractionSettingsStatus.Text = TranslationCatalog.Get(
                "Settings.Shortcuts.ReadFailed", "读取快捷操作设置失败：") + ex.Message;
        }
    }

    private void OnApplyInteractionSettingsClick(object sender, RoutedEventArgs e)
    {
        if (_dataStore is null)
        {
            InteractionSettingsStatus.Text = TranslationCatalog.Get("Settings.Data.NotLoaded", "设置数据尚未加载。");
            return;
        }
        if (InteractionSettingsApply is null)
        {
            InteractionSettingsStatus.Text = TranslationCatalog.Get("Settings.Shortcuts.NoRuntime", "运行服务未连接，未保存更改。");
            return;
        }
        if (!TryReadHotkey(ToggleLauncherHotkeyBox, out var toggle)
            || !TryReadHotkey(NextPageHotkeyBox, out var next) || !TryReadHotkey(PreviousPageHotkeyBox, out var previous)
            || !TryReadHotkey(ToggleDesktopIconsHotkeyBox, out var icons)
            || !TryReadHotkey(ToggleDockRevealLockHotkeyBox, out var dockRevealLock)
            || !TryReadHotkey(FocusMenuBarHotkeyBox, out var focusMenuBar)) return;
        var shortcuts = new ShortcutSettings
        {
            WinKeyWindowSwitcher = WinKeyWindowSwitcherCheck.IsChecked == true,
            ToggleLauncher = toggle, HideLauncher = new(), NextPage = next, PreviousPage = previous,
            ToggleDesktopIcons = icons, ToggleDockRevealLock = dockRevealLock,
            FocusMenuBar = focusMenuBar,
        };
        var display = new DisplaySettings
        {
            DockDisplayId = _dataStore.Settings.Current.Display.DockDisplayId,
            LauncherFollowsPointer = _dataStore.Settings.Current.Display.LauncherFollowsPointer,
            SuppressTriggersWhenFullscreen = _dataStore.Settings.Current.Display.SuppressTriggersWhenFullscreen,
        };
        var candidate = SettingsPageEditor.Clone(_dataStore.Settings.Current);
        candidate.Shortcuts = shortcuts;
        candidate.Display = display;
        var validationError = SettingsPageEditor.Validate(candidate);
        if (validationError is not null)
        {
            LoadInteractionControls();
            InteractionSettingsStatus.Text = TranslationCatalog.Get("Settings.Shortcuts.Invalid", "设置无效：") + validationError;
            return;
        }
        try
        {
            var error = InteractionSettingsApply(shortcuts, display);
            if (error is not null)
            {
                LoadInteractionControls();
                InteractionSettingsStatus.Text = TranslationCatalog.Get(
                    "Settings.Shortcuts.ApplyFailed", "应用失败，已恢复原设置：") + error;
                return;
            }
            LoadInteractionControls();
            InteractionSettingsStatus.Text = TranslationCatalog.Get(
                "Settings.Shortcuts.Applied", "快捷操作设置已应用并保存。");
        }
        catch (Exception ex)
        {
            LoadInteractionControls();
            InteractionSettingsStatus.Text = TranslationCatalog.Get(
                "Settings.Shortcuts.ApplyFailed", "应用失败，已恢复原设置：") + ex.Message;
        }
    }

    private void OnShortcutRecordingCompleted(object? sender, EventArgs e)
    {
        if ((_dataStore is null || InteractionSettingsApply is null) && sender is ShortcutRecorder recorder)
            recorder.RestorePreviousBinding();
        OnApplyInteractionSettingsClick(sender ?? this, new RoutedEventArgs());
    }

    private void OnWinKeyWindowSwitcherChanged(object sender, RoutedEventArgs e)
    {
      if (loading_win_key_control_ || _dataStore is null) return;
      OnApplyInteractionSettingsClick(sender, e);
    }

    public bool TryCaptureRegisteredHotkey(nint packedChord)
    {
        var recorder = new[] { ToggleLauncherHotkeyBox, NextPageHotkeyBox,
            PreviousPageHotkeyBox, ToggleDesktopIconsHotkeyBox, ToggleDockRevealLockHotkeyBox,
            FocusMenuBarHotkeyBox }
            .FirstOrDefault(control => control.IsRecording && control.IsKeyboardFocusWithin);
        if (recorder is null) return false;
        var packed = unchecked((uint)packedChord.ToInt64());
        var modifiers = System.Windows.Input.ModifierKeys.None;
        if ((packed & 1) != 0) modifiers |= System.Windows.Input.ModifierKeys.Alt;
        if ((packed & 2) != 0) modifiers |= System.Windows.Input.ModifierKeys.Control;
        if ((packed & 4) != 0) modifiers |= System.Windows.Input.ModifierKeys.Shift;
        if ((packed & 8) != 0) modifiers |= System.Windows.Input.ModifierKeys.Windows;
        var virtualKey = (int)(packed >> 16);
        if (virtualKey is 5 or 6) recorder.CaptureMouseButton(virtualKey == 5 ? 1 : 2, modifiers);
        else if (virtualKey is 0x100 or 0x101) recorder.CaptureWheel(virtualKey == 0x100 ? 120 : -120, modifiers);
        else recorder.CaptureKey(System.Windows.Input.KeyInterop.KeyFromVirtualKey(virtualKey), modifiers);
        return true;
    }

    private bool TryReadHotkey(ShortcutRecorder box, out HotkeyDefinition value)
    {
        if (HotkeyText.TryParse(box.Text, out value, out var error)) return true;
        InteractionSettingsStatus.Text = TranslationCatalog.Format("Settings.Shortcut.CannotRecognize",
            "{0}无法识别：{1}", AutomationProperties.GetName(box), error);
        box.Focus();
        return false;
    }

    private void LoadDesktopStatus()
    {
        bool? state;
        try { state = DesktopIconsRead?.Invoke(); }
        catch (Exception ex)
        {
            DesktopIconsToggleButton.IsEnabled = false;
            DesktopSettingsStatus.Text = TranslationCatalog.Get(
                "Settings.Desktop.ReadFailed", "读取桌面图标状态失败：") + ex.Message;
            LoadTaskbarStatus();
            return;
        }
        DesktopIconsToggleButton.IsEnabled = state.HasValue && DesktopIconsSet is not null;
        DesktopSettingsStatus.Text = state.HasValue
            ? TranslationCatalog.Format("Settings.Desktop.Current", "当前桌面图标：{0}。",
                TranslationCatalog.Get(state.Value ? "Settings.Desktop.Shown" : "Settings.Desktop.Hidden",
                    state.Value ? "显示" : "隐藏"))
            : TranslationCatalog.Get("Settings.Desktop.Unsupported", "当前环境不支持读取或切换桌面图标。");
        LoadTaskbarStatus();
    }

    private void LoadTaskbarStatus()
    {
        _loadingTaskbarControls = true;
        try
        {
            var auto_hide = TaskbarSystemSettings.ReadAutoHide();
            TaskbarAutoHideCheck.IsEnabled = auto_hide.HasValue;
            TaskbarAutoHideCheck.IsChecked = auto_hide == true;
            TaskbarAutoHideStatus.Text = auto_hide.HasValue
                ? TranslationCatalog.Format("Settings.Desktop.Taskbar.AutoHideCurrent", "当前自动隐藏：{0}。",
                    TranslationCatalog.Get(auto_hide.Value ? "Settings.On" : "Settings.Off",
                        auto_hide.Value ? "开启" : "关闭"))
                : TranslationCatalog.Get("Settings.Desktop.Taskbar.NotReady",
                    "Explorer 任务栏尚未就绪，暂时无法切换自动隐藏。");

            var position = TaskbarSystemSettings.ReadPosition();
            TaskbarPositionStatus.Text = position is null
                ? TranslationCatalog.Get("Settings.Desktop.Taskbar.PositionUnknown", "当前主任务栏位置：无法读取。")
                : TranslationCatalog.Format("Settings.Desktop.Taskbar.Position", "当前主任务栏位置：{0}。", position);
            var transparent = SystemThemeReader.IsTransparencyEnabled();
            SystemTransparencyStatus.Text = TranslationCatalog.Get(
                transparent
                    ? "Settings.Desktop.Taskbar.TransparencyOn"
                    : "Settings.Desktop.Taskbar.TransparencyOff",
                transparent ? "Windows 透明效果：开启。" : "Windows 透明效果：关闭。");
        }
        finally { _loadingTaskbarControls = false; }
    }

    private void OnTaskbarAutoHideChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingTaskbarControls || !IsInitialized) return;
        var enabled = TaskbarAutoHideCheck.IsChecked == true;
        var applied = TaskbarSystemSettings.TrySetAutoHide(enabled,
            out var error);
        LoadTaskbarStatus();
        TaskbarSettingsStatus.Text = applied
            ? TranslationCatalog.Format("Settings.Desktop.Taskbar.AutoHideApplied", "已将系统任务栏自动隐藏{0}。",
                TranslationCatalog.Get(enabled ? "Settings.On" : "Settings.Off", enabled ? "开启" : "关闭"))
            : TranslationCatalog.Get("Settings.Desktop.Taskbar.AutoHideFailed", "自动隐藏设置失败：") + error;
    }

    private void OnOpenTaskbarSettingsClick(object sender, RoutedEventArgs e)
    {
        var opened = TaskbarSettingsLink.Open(out var error);
        TaskbarSettingsStatus.Text = opened
            ? TranslationCatalog.Get("Settings.Desktop.Taskbar.Opened", "已打开 Windows 任务栏设置。")
            : TranslationCatalog.Get("Settings.Desktop.Taskbar.OpenFailed", "打开 Windows 任务栏设置失败：") + error;
    }

    private void OnOpenTransparencySettingsClick(object sender,
        RoutedEventArgs e)
    {
        var opened = TaskbarSettingsLink.OpenColors(out var error);
        TaskbarSettingsStatus.Text = opened
            ? TranslationCatalog.Get("Settings.Desktop.Taskbar.TransparencyOpened", "已打开 Windows 透明效果设置。")
            : TranslationCatalog.Get("Settings.Desktop.Taskbar.TransparencyFailed", "打开 Windows 透明效果设置失败：") + error;
    }

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        // 从 Windows 设置返回时重新读取，避免把外部修改显示成旧状态。
        if (IsInitialized) LoadTaskbarStatus();
    }

    private void OnDesktopIconsToggleClick(object sender, RoutedEventArgs e)
    {
        bool? current;
        try { current = DesktopIconsRead?.Invoke(); }
        catch (Exception ex)
        {
            DesktopSettingsStatus.Text = TranslationCatalog.Get(
                "Settings.Desktop.ReadFailed", "读取桌面图标状态失败：") + ex.Message;
            return;
        }
        if (!current.HasValue || DesktopIconsSet is null) { LoadDesktopStatus(); return; }
        string? error;
        try { error = DesktopIconsSet(!current.Value); }
        catch (Exception ex) { error = ex.Message; }
        if (error is not null)
            DesktopSettingsStatus.Text = TranslationCatalog.Get(
                "Settings.Desktop.ToggleFailed", "桌面图标设置失败：") + error;
        else LoadDesktopStatus();
    }

    private void LoadWidgetControls()
    {
        if (_dataStore is null) return;
        _loadingWidgetControls = true;
        try
        {
            var widgets = _dataStore.Settings.Current.Widgets;
            WidgetEnabledCheck.IsChecked = widgets.Enabled;
            WidgetClockCheck.IsChecked = widgets.ClockEnabled;
            WidgetSystemStatusCheck.IsChecked = widgets.SystemStatusEnabled;
        }
        finally { _loadingWidgetControls = false; }
    }

    private void OnWidgetControlChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingWidgetControls || _dataStore is null) return;
        var current = _dataStore.Settings.Current;
        var snapshot = SettingsPageEditor.Clone(current);
        var enabled = WidgetEnabledCheck.IsChecked == true;
        var clock = WidgetClockCheck.IsChecked == true;
        var systemStatus = WidgetSystemStatusCheck.IsChecked == true;
        // 打开总开关却一个子项都没选时，默认补上时钟，避免「开了却什么都不显示」。
        if (enabled && !clock && !systemStatus) clock = true;
        current.Widgets.Enabled = enabled;
        current.Widgets.ClockEnabled = clock;
        current.Widgets.SystemStatusEnabled = systemStatus;
        SavePageSnapshot(snapshot, "小组件", WidgetSettingsStatus);
        LoadWidgetControls();
    }

    private void LoadStageManagerControls()
    {
        if (_dataStore is null) return;
        _loadingStageManagerControls = true;
        try { StageManagerEnabledCheck.IsChecked = _dataStore.Settings.Current.StageManager.Enabled; }
        finally { _loadingStageManagerControls = false; }
    }

    private void OnStageManagerControlChanged(object sender, RoutedEventArgs e)
    {
        if (_loadingStageManagerControls || _dataStore is null) return;
        var current = _dataStore.Settings.Current;
        var snapshot = SettingsPageEditor.Clone(current);
        current.StageManager.Enabled = StageManagerEnabledCheck.IsChecked == true;
        SavePageSnapshot(snapshot, "台前调度", StageManagerSettingsStatus);
    }

    private void OnCreateBackupClick(object sender, RoutedEventArgs e)
    {
        if (_dataStore is null)
        {
            BackupStatus.Text = TranslationCatalog.Get("Settings.Data.NotLoaded", "设置数据尚未加载。");
            return;
        }
        var dialog = new OpenFolderDialog
        {
            Title = TranslationCatalog.Get("Settings.Backup.ChooseFolder", "选择 GlassDesk 备份保存文件夹"),
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true) return;
        var result = _dataStore.Backup.BackupTo(dialog.FolderName);
        BackupStatus.Text = result.Succeeded
            ? TranslationCatalog.Format("Settings.Backup.Created", "备份已创建：{0}（{1} 个文件）。",
                result.Directory, result.Files.Count)
            : result.Error ?? TranslationCatalog.Get("Settings.Backup.CreateFailed", "备份未能完成。");
    }

    private void OnDeleteUserDataClick(object sender, RoutedEventArgs e)
    {
        if (_userDataDeletionPending || _dataStore is null) return;
        if (UserDataDeletionRequested is null)
        {
            BackupStatus.Text = TranslationCatalog.Get("Settings.Backup.NoMaintenance",
                "运行宿主未连接安全维护流程，未执行删除。");
            return;
        }

        var dataRoot = _dataStore.Paths.RootDirectory;
        var answer = MessageBox.Show(
            this,
            TranslationCatalog.Format("Settings.Backup.Delete.Confirm",
                "将删除以下目录中的全部 GlassDesk 用户数据：\n\n{0}\n\n包括设置、应用库、布局、自定义图标、"
                + "内部备份和日志。不会卸载程序、删除此目录之外的导入文件或备份，也不会更改登录启动项。"
                + "建议先使用上方“创建备份”并把备份保存到此目录之外。\n\n确认后 GlassDesk 将停止并退出。要继续吗？",
                dataRoot),
            TranslationCatalog.Get("Settings.Backup.Delete", "删除全部 GlassDesk 数据"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        _userDataDeletionPending = true;
        DeleteUserDataButton.IsEnabled = false;
        PrepareForUserDataMaintenance();
        UserDataDeletionRequested.Invoke(this, EventArgs.Empty);
    }

    private void OnUninstallClick(object sender, RoutedEventArgs e)
    {
        if (_installationInfo?.State != InstallationState.VerifiedInstalled || _userDataDeletionPending) return;
        if (UninstallRequested is null)
        {
            ShowUninstallLaunchError(TranslationCatalog.Get("Settings.Uninstall.NoHost", "运行宿主未连接卸载流程。"));
            return;
        }

        var answer = MessageBox.Show(
            this,
            TranslationCatalog.Format("Settings.Uninstall.Confirm",
                "将启动已核验的 GlassDesk 卸载程序：\n\n{0}\n\n卸载仅移除已安装的程序文件，"
                + "不会删除 GlassDesk 用户数据。要继续吗？",
                _installationInfo.UninstallerPath),
            TranslationCatalog.Get("Settings.About.Uninstall", "卸载 GlassDesk"),
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;

        UninstallButton.IsEnabled = false;
        UninstallRequested.Invoke(this, EventArgs.Empty);
    }

    private void OnRestoreBackupClick(object sender, RoutedEventArgs e)
    {
        if (_dataStore is null)
        {
            BackupStatus.Text = TranslationCatalog.Get("Settings.Data.NotLoaded", "设置数据尚未加载。");
            return;
        }
        var dialog = new OpenFolderDialog
        {
            Title = TranslationCatalog.Get("Settings.Backup.ChooseRestoreFolder", "选择 GlassDesk 备份文件夹"),
            Multiselect = false,
        };
        if (dialog.ShowDialog(this) != true) return;
        if (DataRestored is null)
        {
            BackupStatus.Text = TranslationCatalog.Get("Settings.Backup.NoRestoreHost",
                "运行宿主未连接安全退出通知，未执行恢复。");
            return;
        }
        var answer = MessageBox.Show(this,
            TranslationCatalog.Get("Settings.Backup.Restore.Confirm",
                "恢复会用所选备份替换当前 GlassDesk 数据。系统会先保存当前数据副本。"
                + "恢复后请重新启动 GlassDesk 以载入全部内容。要继续吗？"),
            TranslationCatalog.Get("Settings.Backup.Restore.Title", "恢复 GlassDesk 备份"),
            MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (answer != MessageBoxResult.Yes) return;
        var result = _dataStore.Backup.RestoreFrom(dialog.FolderName);
        if (!result.Succeeded)
        {
            BackupStatus.Text = result.Error
                ?? TranslationCatalog.Get("Settings.Backup.RestoreFailed", "恢复未能完成。");
            return;
        }
        BackupStatus.Text = TranslationCatalog.Format("Settings.Backup.Restored",
            "已从备份恢复 {0} 个文件。当前数据的安全副本位于：{1}。请重新启动 GlassDesk。设置编辑已暂停。",
            result.Files.Count, result.SafetyCopyDirectory);
        SettingsScroll.IsEnabled = false;
        SettingsPageList.IsEnabled = false;
        ResetPageButton.IsEnabled = false;
        _dataStore = null;
        DataRestored?.Invoke(this, EventArgs.Empty);
    }

    private void OnResetPageClick(object sender, RoutedEventArgs e)
    {
        if (_dataStore is null || !CanResetSelectedPage) return;
        // 页名是业务键：SettingsPageEditor.ResetPage 按它分发，不能跟随界面语言。
        var page = SelectedPageKey;
        var target = _dataStore.Settings.Current;
        var old = SettingsPageEditor.Clone(target);
        // Keep the persisted model and retained Core assembly compatible with earlier releases.
        var reset = SettingsPageEditor.ResetPage(old, page == "桌面" ? "桌面与任务栏" : page);
        var validationError = SettingsPageEditor.Validate(reset);
        if (validationError is not null)
        {
            StatusFor(page).Text = TranslationCatalog.Get("Settings.Reset.CannotReset", "无法恢复默认：") + validationError;
            return;
        }
        if (page == "快捷操作")
        {
            if (InteractionSettingsApply is null)
            {
                InteractionSettingsStatus.Text = TranslationCatalog.Get("Settings.Shortcuts.NoRuntime", "运行服务未连接，未保存更改。");
                return;
            }
            var error = InteractionSettingsApply(reset.Shortcuts, reset.Display);
            if (error is not null)
            {
                InteractionSettingsStatus.Text = TranslationCatalog.Get(
                    "Settings.Reset.Failed", "恢复默认失败，已恢复原设置：") + error;
                LoadInteractionControls();
                return;
            }
            LoadInteractionControls();
            InteractionSettingsStatus.Text = TranslationCatalog.Get("Settings.Reset.PageDone", "本页已恢复默认设置。");
            return;
        }
        try
        {
            SettingsPageEditor.Apply(target, reset);
            _dataStore.Settings.Save();
        }
        catch (Exception ex)
        {
            SettingsPageEditor.Apply(target, old);
            ReloadPage(page);
            StatusFor(page).Text = TranslationCatalog.Get(
                "Settings.Reset.Failed", "恢复默认失败，已恢复原设置：") + ex.Message;
            return;
        }
        NotifyPageApplied(page);
        ReloadPage(page);
        if (page == "桌面")
            DesktopSettingsStatus.Text += TranslationCatalog.Get("Settings.Desktop.ResetNote",
                " 本页应用内配置已恢复默认，未更改 Windows 桌面图标显示状态。");
    }

    private void SavePageSnapshot(GlassDeskSettings snapshot, string page, TextBlock status)
    {
        var validationError = SettingsPageEditor.Validate(_dataStore!.Settings.Current);
        if (validationError is not null)
        {
            SettingsPageEditor.Apply(_dataStore.Settings.Current, snapshot);
            LoadAppearanceControls();
            LoadDockControls();
            LoadWidgetControls();
            LoadStageManagerControls();
            status.Text = TranslationCatalog.Get("Settings.Invalid.Restored", "设置无效，已恢复原设置：") + validationError;
            return;
        }
        try
        {
            _dataStore!.Settings.Save();
        }
        catch (Exception ex)
        {
            SettingsPageEditor.Apply(_dataStore!.Settings.Current, snapshot);
            LoadAppearanceControls();
            LoadDockControls();
            LoadWidgetControls();
            LoadStageManagerControls();
            status.Text = TranslationCatalog.Get("Settings.SaveFailed.Restored", "保存失败，已恢复原设置：") + ex.Message;
            return;
        }
        NotifyPageApplied(page);
        status.Text = TranslationCatalog.Get("Settings.Saved.Applied", "已保存并应用。");
    }

    private void NotifyPageApplied(string page)
    {
        var current = _dataStore!.Settings.Current;
        if (page == "外观") ThemeService.Current?.Update(current.Appearance);
        if (page == "Dock")
        {
            DockSettingsHost.Current?.Update(current.Dock);
            ThemeService.Current?.Update(current.Appearance);
        }
        if (page == "启动台") LauncherSettingsChanged?.Invoke(this, current.Launcher);
        if (page == "小组件") WidgetSettingsChanged?.Invoke(this, EventArgs.Empty);
        if (page == "台前调度") StageManagerSettingsChanged?.Invoke(this, EventArgs.Empty);
        if (page == "性能") PerformanceSettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ReloadPage(string page)
    {
        switch (page)
        {
            case "外观": LoadAppearanceControls(); ThemeService.Current?.Update(_dataStore!.Settings.Current.Appearance); break;
            case "Dock": LoadDockControls(); DockSettingsHost.Current?.Update(_dataStore!.Settings.Current.Dock); break;
            case "启动台": LoadLauncherControls(); LauncherSettingsChanged?.Invoke(this, _dataStore!.Settings.Current.Launcher); break;
            case "快捷操作": LoadInteractionControls(); break;
            case "性能": LoadPerformanceControls(); break;
            case "桌面": LoadDesktopStatus(); break;
            case "小组件": LoadWidgetControls(); break;
            case "台前调度": LoadStageManagerControls(); break;
        }
    }

    private TextBlock StatusFor(string page) => page switch
    {
        "外观" => AppearanceStatus, "Dock" => DockSettingsStatus, "启动台" => LauncherSettingsStatus,
        "快捷操作" => InteractionSettingsStatus, "性能" => PerformanceSettingsStatus,
        "小组件" => WidgetSettingsStatus, "台前调度" => StageManagerSettingsStatus, _ => DesktopSettingsStatus,
    };
}
