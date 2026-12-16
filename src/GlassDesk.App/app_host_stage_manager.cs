using GlassDesk.App.StageManager;

namespace GlassDesk.App;

internal sealed partial class AppHost
{
    /// <summary>台前调度窗口栏。按设置启用时创建，关闭后置空。</summary>
    private StageManagerWindow? stage_manager_;

    private void InitializeStageManagerIntegration()
    {
        if (_settings is not null) _settings.StageManagerSettingsChanged += OnStageManagerSettingsChanged;
        ApplyStageManager();
    }

    private void OnStageManagerSettingsChanged(object? sender, EventArgs e) => ApplyStageManager();

    /// <summary>按当前设置开关台前调度；启用时按需创建、绑定主显示器并接上窗口列表数据源。</summary>
    private void ApplyStageManager()
    {
        var enabled = _data?.Settings.Current.StageManager.Enabled == true;
        if (enabled && stage_manager_ is null)
        {
            if (_primaryDisplaySession is null || _services is null) return;
            stage_manager_ = new StageManagerWindow();
            stage_manager_.BindPrimaryDisplay(_primaryDisplaySession);
            // 列表内容来自运行服务跟踪的已打开窗口，与程序坞的运行状态同源。
            stage_manager_.AttachServices(_services);
            // 窗口真正关闭（非隐藏）时清空引用，下次启用再重建。
            stage_manager_.Closed += (_, _) => stage_manager_ = null;
        }
        stage_manager_?.SetEnabled(enabled);
    }

    private void DisposeStageManagerIntegration()
    {
        if (_settings is not null) _settings.StageManagerSettingsChanged -= OnStageManagerSettingsChanged;
        stage_manager_?.Close();
        stage_manager_ = null;
    }
}
