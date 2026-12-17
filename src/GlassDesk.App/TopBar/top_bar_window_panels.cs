using System.Globalization;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using GlassDesk.Core.Localization;
using GlassDesk.Platform;
using GlassDesk.Platform.Shell;

namespace GlassDesk.App.TopBar;

public partial class TopBarWindow
{
  private SystemVolume? volume_;
  private List<AudioOutputDevice> control_devices_ = [];
  private int network_tick_;
  private bool bluetooth_querying_;
  private bool control_center_loading_;
  private bool menu_keyboard_active_;
  private nint menu_keyboard_restore_;
  private DateTime calendar_month_, calendar_selected_;

  private void CloseStatusPanels()
  {
    NetworkPopup.IsOpen = false;
    VolumePopup.IsOpen = false;
    CalendarPopup.IsOpen = false;
    ControlCenterPopup.IsOpen = false;
    BatteryPopup.IsOpen = false;
    NotificationsPopup.IsOpen = false;
    InputSourcePopup.IsOpen = false;
    BluetoothPopup.IsOpen = false;
  }

  private void OnStatusKeyDown(object sender, KeyEventArgs e)
  {
    if (!menu_keyboard_active_)
    {
      if (e.Key != Key.Escape) return;
      CloseStatusPanels();
      e.Handled = true;
      return;
    }
    switch (e.Key)
    {
      case Key.Escape:
        // 逐层收起：先关弹层，再关下拉菜单，都收完了才退出键盘模式。
        if (AnyStatusPanelOpen() || open_menu_ is not null)
        {
          CloseStatusPanels();
          CloseOpenMenu();
        }
        else ExitMenuKeyboard();
        e.Handled = true;
        return;
      case Key.Left:
        MoveMenuFocus(forward: false);
        e.Handled = true;
        return;
      case Key.Right:
        MoveMenuFocus(forward: true);
        e.Handled = true;
        return;
      case Key.Down or Key.Enter or Key.Space:
        if (Keyboard.FocusedElement is Button focused)
        {
          focused.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
          e.Handled = true;
        }
        return;
    }
  }

  /// <summary>
  /// 聚焦菜单栏，供「聚焦菜单栏」热键调用。
  /// </summary>
  /// <remarks>
  /// 菜单栏平时带 <c>WS_EX_NOACTIVATE</c>，点击都不会抢焦点；用键盘操作它
  /// 必须先临时变回可激活窗口，退出键盘模式时再还原，
  /// 否则菜单栏会从此抢走所有应用的焦点。
  /// </remarks>
  public void FocusMenuBar()
  {
    if (!IsVisible || handle_ == 0) return;
    CloseStatusPanels();
    if (!menu_keyboard_active_)
    {
      menu_keyboard_restore_ = WindowControl.GetForegroundWindow();
      if (!WindowStyles.MakeActivatable(handle_)) return;
      menu_keyboard_active_ = true;
    }
    WindowActivation.TryBringToForeground(handle_);
    Activate();
    var buttons = MenuBarButtons();
    if (buttons.Count == 0) { ExitMenuKeyboard(); return; }
    FocusMenuButton(buttons[0]);
  }

  private void ExitMenuKeyboard(bool restoreFocus = true)
  {
    if (!menu_keyboard_active_) return;
    menu_keyboard_active_ = false;
    CloseStatusPanels();
    CloseOpenMenu();
    WindowStyles.MakeNoActivate(handle_);
    var restore = menu_keyboard_restore_;
    menu_keyboard_restore_ = 0;
    if (restoreFocus && restore != 0 && restore != handle_)
      WindowActivation.TryBringToForeground(restore);
  }

  protected override void OnDeactivated(EventArgs e)
  {
    base.OnDeactivated(e);
    // 焦点被别人拿走时收起键盘模式与可激活样式；下拉菜单打开期间
    // 焦点本来就在菜单上，不能误判成「离开菜单栏」。
    if (menu_keyboard_active_ && open_menu_ is null) ExitMenuKeyboard(restoreFocus: false);
  }

  private void MoveMenuFocus(bool forward)
  {
    var buttons = MenuBarButtons();
    if (buttons.Count == 0) return;
    var current = -1;
    for (var index = 0; index < buttons.Count; index++)
      if (buttons[index].IsKeyboardFocusWithin) { current = index; break; }
    var next = current < 0
      ? (forward ? 0 : buttons.Count - 1)
      : (current + (forward ? 1 : -1) + buttons.Count) % buttons.Count;
    FocusMenuButton(buttons[next]);
  }

  private static void FocusMenuButton(Button button)
  {
    button.Focus();
    Keyboard.Focus(button);
  }

  // 菜单栏上可被键盘遍历的顶层按钮：开始、当前应用，以及应用菜单。
  private List<Button> MenuBarButtons()
  {
    var buttons = new List<Button> { StartButton, ApplicationMenuButton };
    foreach (var child in ApplicationMenus.Children)
      if (child is Button button) buttons.Add(button);
    return buttons;
  }

  private bool AnyStatusPanelOpen()
    => NetworkPopup.IsOpen || VolumePopup.IsOpen || CalendarPopup.IsOpen
      || ControlCenterPopup.IsOpen || BatteryPopup.IsOpen
      || NotificationsPopup.IsOpen || InputSourcePopup.IsOpen
      || BluetoothPopup.IsOpen;

  private void ToggleStatusPanel(Popup panel)
  {
    var opening = !panel.IsOpen;
    CloseStatusPanels();
    if (!opening) return;
    // 仅弹层交互时激活，点击外部即可收起，顶部栏平时不抢应用焦点。
    GlassDesk.Platform.WindowActivation.TryBringToForeground(handle_);
    panel.IsOpen = true;
  }

  private void RefreshNetworkStatus()
  {
    var kind = NetworkConnectionKind.Disconnected;
    try { kind = NetworkStatus.Read(); }
    catch (NetworkInformationException) { }
    var name = kind == NetworkConnectionKind.Wired ? "WiredIcon"
      : kind == NetworkConnectionKind.Wireless ? "WirelessIcon" : "OfflineIcon";
    NetworkIcon.Data = (Geometry)FindResource(name);
    NetworkIcon.Opacity = kind == NetworkConnectionKind.Disconnected ? .55 : 1;
    var text = kind == NetworkConnectionKind.Wired
      ? TranslationCatalog.Get("TopBar.Network.Wired", "以太网已连接")
      : kind == NetworkConnectionKind.Wireless
        ? TranslationCatalog.Get("TopBar.Network.Wireless", "Wi-Fi 已连接")
        : TranslationCatalog.Get("TopBar.Network.DisconnectedSummary", "网络未连接");
    NetworkSummary.Text = text;
    ControlWifiStatus.Text = kind == NetworkConnectionKind.Disconnected
      ? TranslationCatalog.Get("TopBar.Network.Disconnected", "未连接")
      : kind == NetworkConnectionKind.Wired
        ? TranslationCatalog.Get("TopBar.Network.Ethernet", "以太网")
        : TranslationCatalog.Get("TopBar.Network.Connected", "已连接");
    NetworkButton.ToolTip = text;
  }

  private void OnNetworkAddressChanged(object? sender, EventArgs e)
    => Dispatcher.BeginInvoke(RefreshNetworkStatus);

  private void OnNetwork(object sender, RoutedEventArgs e)
  {
    RefreshNetworkStatus();
    ToggleStatusPanel(NetworkPopup);
  }
  private void OnVolume(object sender, RoutedEventArgs e)
  {
    if (VolumePopup.IsOpen)
    {
      CloseStatusPanels();
      return;
    }
    CloseStatusPanels();
    var volume = SystemVolume.Open();
    var level = 0f;
    var muted = false;
    var available = volume is not null
      && volume.TryRead(out level, out muted);
    // 先初始化控件再保存会话，避免初始 ValueChanged 回写系统音量。
    if (available)
    {
      VolumeSlider.Value = level * 100;
      MuteCheck.IsChecked = muted;
      VolumeReadout.Text = $"{VolumeSlider.Value:0}%";
    }
    else VolumeReadout.Text = TranslationCatalog.Get(
      "TopBar.Volume.NoDevice", "没有可用的播放设备");
    VolumeSlider.IsEnabled = MuteCheck.IsEnabled = available;
    volume_ = volume;
    ToggleStatusPanel(VolumePopup);
  }

  private void OnVolumeChanged(object sender,
    RoutedPropertyChangedEventArgs<double> e)
  {
    if (volume_ is null) return;
    VolumeReadout.Text = volume_.SetLevel((float)(e.NewValue / 100))
      ? $"{e.NewValue:0}%"
      : TranslationCatalog.Get("TopBar.Volume.DeviceUnavailable", "音频设备已不可用");
  }

  private void OnMuteChanged(object sender, RoutedEventArgs e)
  {
    if (volume_ is not null && !volume_.SetMuted(MuteCheck.IsChecked == true))
      VolumeReadout.Text = TranslationCatalog.Get(
        "TopBar.Volume.DeviceUnavailable", "音频设备已不可用");
  }

  private void OnVolumePopupClosed(object? sender, EventArgs e)
  {
    volume_?.Dispose();
    volume_ = null;
  }

  private void OnControlCenterClosed(object? sender, EventArgs e)
  {
    volume_?.Dispose();
    volume_ = null;
  }

  private void OnCalendar(object sender, RoutedEventArgs e)
  {
    calendar_selected_ = DateTime.Today;
    calendar_month_ = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
    CalendarHeading.Text = DateTime.Today.ToString(
      TranslationCatalog.Get("TopBar.Calendar.HeadingFormat", "M月d日 dddd"),
      CultureInfo.CurrentCulture);
    var todayLunar = LunisolarCalendar.FromDateTime(DateTime.Today);
    CalendarLunarHeading.Text = $"{todayLunar.YearName} · {todayLunar.MonthName}{todayLunar.DayName}";
    WeekdayHeader.Children.Clear();
    foreach (var day in TranslationCatalog.Get(
      "TopBar.Calendar.Weekdays", "日一二三四五六"))
      WeekdayHeader.Children.Add(new TextBlock
      {
        Text = day.ToString(), Opacity = .45, FontSize = 11,
        HorizontalAlignment = HorizontalAlignment.Center,
      });
    RenderCalendarMonth();
    ToggleStatusPanel(CalendarPopup);
  }

  private void RenderCalendarMonth()
  {
    CalendarMonthTitle.Text = calendar_month_.ToString(
      TranslationCatalog.Get("TopBar.Calendar.MonthFormat", "yyyy年M月"),
      CultureInfo.CurrentCulture);
    MonthCalendar.Children.Clear();
    var first = calendar_month_.AddDays(-(int)calendar_month_.DayOfWeek);
    for (var index = 0; index < 42; index++)
    {
      var date = first.AddDays(index);
      var lunar = LunisolarCalendar.FromDateTime(date);
      var festival = LunisolarCalendar.Festival(date);
      var solarTerm = LunisolarCalendar.SolarTerm(date);
      var lunarText = festival ?? solarTerm
        ?? (lunar.Day == 1 ? lunar.MonthName : lunar.DayName);
      var highlight = festival is not null || solarTerm is not null;

      var content = new StackPanel
      {
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
      };
      content.Children.Add(new TextBlock
      {
        Text = date.Day.ToString(CultureInfo.InvariantCulture), FontSize = 12,
        HorizontalAlignment = HorizontalAlignment.Center,
        Foreground = highlight ? Brushes.OrangeRed : Brushes.White,
      });
      content.Children.Add(new TextBlock
      {
        Text = lunarText, FontSize = 8,
        HorizontalAlignment = HorizontalAlignment.Center,
        Opacity = highlight ? 1 : .5,
        Foreground = highlight ? Brushes.OrangeRed : Brushes.White,
      });

      var button = new Button
      {
        Content = content, Tag = date,
        Style = (Style)FindResource("CalendarDay"),
        Opacity = date.Month == calendar_month_.Month ? 1 : .3,
        Background = date == calendar_selected_
          ? new SolidColorBrush(Color.FromRgb(69, 122, 230))
          : Brushes.Transparent,
      };
      System.Windows.Automation.AutomationProperties.SetName(button,
        date.ToString("D", CultureInfo.CurrentCulture) + " " + lunarText);
      button.Click += (_, _) =>
      {
        calendar_selected_ = date;
        calendar_month_ = new DateTime(date.Year, date.Month, 1);
        RenderCalendarMonth();
      };
      MonthCalendar.Children.Add(button);
    }
  }

  private void OnPreviousMonth(object sender, RoutedEventArgs e)
  {
    calendar_month_ = calendar_month_.AddMonths(-1);
    RenderCalendarMonth();
  }

  private void OnNextMonth(object sender, RoutedEventArgs e)
  {
    calendar_month_ = calendar_month_.AddMonths(1);
    RenderCalendarMonth();
  }

  private void OnShowDesktop(object sender, RoutedEventArgs e)
  {
    CloseStatusPanels();
    DesktopCommands.ShowDesktop();
  }

  private void OnOpenSettings(object sender, RoutedEventArgs e)
  {
    CloseStatusPanels();
    OpenSettings?.Invoke();
  }

  private void OnOpenTaskManager(object sender, RoutedEventArgs e)
  {
    CloseStatusPanels();
    ShellExecutor.Open("taskmgr.exe");
  }

  private void OnOpenWindowsSettings(object sender, RoutedEventArgs e)
  {
    CloseStatusPanels();
    ShellExecutor.Open("ms-settings:");
  }
  private void OnWifiSettings(object sender, RoutedEventArgs e)
    => OpenStatusSettings("ms-settings:network-wifi");
  private void OnNetworkSettings(object sender, RoutedEventArgs e)
    => OpenStatusSettings("ms-settings:network-status");
  private void OnSoundSettings(object sender, RoutedEventArgs e)
    => OpenStatusSettings("ms-settings:sound");
  private void OnPowerSettings(object sender, RoutedEventArgs e)
    => OpenStatusSettings("ms-settings:powersleep");

  private void OnInputSource(object sender, RoutedEventArgs e)
  {
    RefreshInputSourceList();
    ToggleStatusPanel(InputSourcePopup);
  }

  private void RefreshInputSourceList()
  {
    var sources = InputSource.Installed();
    var current = input_source_;
    var target = application_window_;
    InputSourceSummary.Text = current is null
      ? TranslationCatalog.Get("TopBar.InputSource.None", "当前应用没有可用的键盘布局。")
      : TranslationCatalog.Format("TopBar.InputSource.SummaryFormat",
        "当前：{0}", current.Name);
    InputSourceItems.Children.Clear();
    foreach (var source in sources)
    {
      var item = source;
      var button = new Button
      {
        Content = item.Name,
        Style = (Style)FindResource("PanelAction"),
        // 切换请求只能投递给前台应用窗口；本进程窗口会让系统忽略请求。
        IsEnabled = target != 0 && item.Handle != current?.Handle,
      };
      System.Windows.Automation.AutomationProperties.SetName(button,
        TranslationCatalog.Format("TopBar.InputSource.SwitchFormat",
          "切换到 {0}", item.Name));
      button.Click += (_, _) =>
      {
        if (!InputSource.SwitchTo(target, item)) return;
        input_source_ = item;
        InputSourceTag.Text = item.Tag;
        InputSourceButton.ToolTip = TranslationCatalog.Format(
          "TopBar.InputSource.ToolTipFormat", "输入法：{0}", item.Name);
        CloseStatusPanels();
      };
      InputSourceItems.Children.Add(button);
    }
  }

  private void OnBluetooth(object sender, RoutedEventArgs e)
  {
    RefreshBluetoothStatus();
    ToggleStatusPanel(BluetoothPopup);
  }

  private async void RefreshBluetoothStatus()
  {
    // WinRT 的适配器查询可能被系统拖到数秒；同一时刻只允许一次在途查询。
    if (bluetooth_querying_) return;
    bluetooth_querying_ = true;
    BluetoothState state;
    // 菜单栏可能在消息循环启动之前就启用，此时没有同步上下文，
    // await 会在线程池上恢复；因此不能依赖隐式回到界面线程。
    try { state = await BluetoothStatus.ReadAsync().ConfigureAwait(false); }
    finally { bluetooth_querying_ = false; }
    if (Dispatcher.CheckAccess()) ApplyBluetoothState(state);
    else if (!Dispatcher.HasShutdownStarted)
      _ = Dispatcher.BeginInvoke((Action)(() => ApplyBluetoothState(state)));
  }

  private void ApplyBluetoothState(BluetoothState state)
  {
    // 蓝牙控件已移入控制中心，顶部栏不再显示蓝牙按钮；
    // 这里只同步图标的透明度与摘要，供控制中心复用状态。
    switch (state)
    {
      case BluetoothState.On:
        BluetoothIcon.Opacity = 1;
        BluetoothButton.ToolTip = TranslationCatalog.Get("TopBar.Bluetooth.On", "蓝牙已打开");
        BluetoothSummary.Text = TranslationCatalog.Get(
          "TopBar.Bluetooth.OnSummary", "蓝牙已打开。");
        break;
      case BluetoothState.Off:
        BluetoothIcon.Opacity = .55;
        BluetoothButton.ToolTip = TranslationCatalog.Get("TopBar.Bluetooth.Off", "蓝牙已关闭");
        BluetoothSummary.Text = TranslationCatalog.Get(
          "TopBar.Bluetooth.OffSummary", "蓝牙已关闭。");
        break;
      default:
        BluetoothSummary.Text = TranslationCatalog.Get(
          "TopBar.Bluetooth.Unavailable", "没有可用的蓝牙适配器，或系统拒绝了访问。");
        break;
    }
  }

  private void OnBluetoothSettings(object sender, RoutedEventArgs e)
    => OpenStatusSettings("ms-settings:bluetooth");

  private void OnControlWifi(object sender, RoutedEventArgs e)
    => OpenStatusSettings("ms-settings:network-wifi");

  private async void OnControlBluetooth(object sender, RoutedEventArgs e)
  {
    ControlBluetoothRow.IsEnabled = false;
    try
    {
      var current = await BluetoothStatus.ReadAsync();
      var target = current != BluetoothState.On;
      var ok = await BluetoothStatus.SetStateAsync(target);
      if (ok)
      {
        ApplyBluetoothState(target ? BluetoothState.On : BluetoothState.Off);
        ControlBluetoothStatus.Text = target
          ? TranslationCatalog.Get("TopBar.Common.On", "打开")
          : TranslationCatalog.Get("TopBar.Common.Off", "关闭");
      }
      else
      {
        ControlBluetoothStatus.Text = TranslationCatalog.Get(
          "TopBar.Common.ToggleFailed", "切换失败");
      }
    }
    finally { ControlBluetoothRow.IsEnabled = true; }
  }

  private void OnBrightnessChanged(object sender,
    RoutedPropertyChangedEventArgs<double> e)
  {
    if (control_center_loading_) return;
    var level = (int)Math.Round(e.NewValue);
    BrightnessReadout.Text = DisplayBrightness.Set(level)
      ? $"{level}%"
      : TranslationCatalog.Get("TopBar.Common.Unsupported", "不支持");
  }

  private void OnControlVolumeChanged(object sender,
    RoutedPropertyChangedEventArgs<double> e)
  {
    if (control_center_loading_) return;
    if (volume_ is null) return;
    ControlVolumeReadout.Text = volume_.SetLevel((float)(e.NewValue / 100))
      ? $"{e.NewValue:0}%"
      : TranslationCatalog.Get("TopBar.Volume.DeviceUnavailable", "音频设备已不可用");
  }

  private void OnControlMuteChanged(object sender, RoutedEventArgs e)
  {
    if (control_center_loading_) return;
    if (volume_ is not null
      && !volume_.SetMuted(ControlMuteCheck.IsChecked == true))
      ControlVolumeReadout.Text = TranslationCatalog.Get(
        "TopBar.Volume.DeviceUnavailable", "音频设备已不可用");
  }

  /// <summary>切换控制中心里选定的输出设备：设为系统默认输出，再接管它的音量。</summary>
  private void OnControlVolumeDeviceChanged(object sender,
    SelectionChangedEventArgs e)
  {
    if (control_center_loading_) return;
    var selected = ControlVolumeDeviceCombo.SelectedIndex;
    if (selected < 0 || selected >= control_devices_.Count) return;
    var device = control_devices_[selected];
    var switched = SystemVolume.SetDefaultOutput(device.Id);
    control_center_loading_ = true;
    try
    {
      ApplyControlVolume(device);
      if (!switched)
        ControlVolumeReadout.Text = TranslationCatalog.Get(
          "TopBar.Volume.SwitchFailed", "切换默认输出设备失败");
    }
    finally { control_center_loading_ = false; }
  }

  /// <summary>按选定的输出设备重建音量会话，并把当前音量与静音写进控制中心控件。</summary>
  private void ApplyControlVolume(AudioOutputDevice? device)
  {
    volume_?.Dispose();
    var volume = device is null ? SystemVolume.Open() : SystemVolume.Open(device.Id);
    float vol = 0f;
    bool muted = false;
    var available = volume is not null
      && volume.TryRead(out vol, out muted);
    if (available)
    {
      ControlVolumeSlider.Value = vol * 100;
      ControlMuteCheck.IsChecked = muted;
      ControlVolumeReadout.Text = $"{ControlVolumeSlider.Value:0}%";
    }
    else
    {
      ControlVolumeReadout.Text = TranslationCatalog.Get(
        "TopBar.Volume.NoDevice", "没有可用的播放设备");
    }
    ControlVolumeSlider.IsEnabled = ControlMuteCheck.IsEnabled = available;
    volume_ = volume;
  }

  /// <summary>打开控制中心时刷新所有控件状态。</summary>
  internal void RefreshControlCenterStatus()
  {
    control_center_loading_ = true;
    try
    {
      RefreshNetworkStatus();

      // 蓝牙：异步读取，不阻塞界面
      _ = RefreshBluetoothForControlCenterAsync();

      // 亮度
      var (supported, level) = DisplayBrightness.Read();
      BrightnessSlider.IsEnabled = supported;
      if (supported)
      {
        BrightnessSlider.Value = level;
        BrightnessReadout.Text = $"{level}%";
      }
      else
      {
        BrightnessReadout.Text = TranslationCatalog.Get(
          "TopBar.ControlCenter.BrightnessUnsupported", "显示器不支持亮度调节");
      }

      // 音量：枚举所有播放设备，默认选中系统当前的默认输出。
      control_devices_ = [.. SystemVolume.EnumerateOutputs()];
      ControlVolumeDeviceCombo.ItemsSource = control_devices_.Select(d => d.Name).ToArray();
      var selected = control_devices_.FindIndex(d => d.IsDefault);
      ControlVolumeDeviceCombo.SelectedIndex = selected;
      ControlVolumeDeviceCombo.IsEnabled = control_devices_.Count > 0;
      ApplyControlVolume(selected >= 0 ? control_devices_[selected] : null);
    }
    finally { control_center_loading_ = false; }
  }

  private async Task RefreshBluetoothForControlCenterAsync()
  {
    var state = await BluetoothStatus.ReadAsync().ConfigureAwait(false);
    if (Dispatcher.HasShutdownStarted) return;
    if (!Dispatcher.CheckAccess())
    {
      _ = Dispatcher.BeginInvoke((Action)(() => ApplyBluetoothForControlCenter(state)));
      return;
    }
    ApplyBluetoothForControlCenter(state);
  }

  private void ApplyBluetoothForControlCenter(BluetoothState state)
  {
    ControlBluetoothStatus.Text = state == BluetoothState.On
      ? TranslationCatalog.Get("TopBar.Common.On", "打开")
      : state == BluetoothState.Off
        ? TranslationCatalog.Get("TopBar.Common.Off", "关闭")
        : TranslationCatalog.Get("TopBar.Common.Unavailable", "不可用");
    ControlBluetoothRow.IsEnabled = state != BluetoothState.Unavailable;
    ControlBluetoothDot.Fill = state == BluetoothState.On
      ? new SolidColorBrush(Color.FromRgb(10, 132, 255))
      : new SolidColorBrush(Color.FromArgb(90, 255, 255, 255));
    // 同步顶栏蓝牙图标状态
    ApplyBluetoothState(state);
  }

  private void OpenStatusSettings(string uri)
  {
    CloseStatusPanels();
    ShellExecutor.Open(uri, null, null);
  }
}
