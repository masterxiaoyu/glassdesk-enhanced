using GlassDesk.App.Widgets;

namespace GlassDesk.App;

internal sealed partial class AppHost
{
    /// <summary>桌面小组件窗口。按设置启用时创建，关闭后置空。</summary>
    private DesktopWidgetWindow? widget_;

    private void InitializeWidgetIntegration()
    {
        if (_settings is not null) _settings.WidgetSettingsChanged += OnWidgetSettingsChanged;
        ApplyWidgets();
    }

    private void OnWidgetSettingsChanged(object? sender, EventArgs e) => ApplyWidgets();

    /// <summary>按当前设置开关小组件；启用时按需创建并绑定主显示器。</summary>
    private void ApplyWidgets()
    {
        var widgets = _data?.Settings.Current.Widgets;
        var enabled = widgets is { Enabled: true } && (widgets.ClockEnabled || widgets.SystemStatusEnabled);
        if (enabled && widget_ is null)
        {
            if (_primaryDisplaySession is null) return;
            widget_ = new DesktopWidgetWindow();
            widget_.BindPrimaryDisplay(_primaryDisplaySession);
            // 窗口真正关闭（非隐藏）时清空引用，下次启用再重建。
            widget_.Closed += (_, _) => widget_ = null;
        }
        if (widget_ is not null && widgets is not null) widget_.ApplySettings(widgets);
        widget_?.SetEnabled(enabled);
    }

    private void DisposeWidgetIntegration()
    {
        if (_settings is not null) _settings.WidgetSettingsChanged -= OnWidgetSettingsChanged;
        widget_?.Close();
        widget_ = null;
    }
}
