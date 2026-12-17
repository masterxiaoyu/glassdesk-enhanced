using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using GlassDesk.Core.Models.Settings;
using GlassDesk.UI.Theming;

namespace GlassDesk.Dock;

public partial class DockWindow
{
    private DockRenderLoop? _entryHoverLoop;
    private readonly ScaleTransform _launcherHoverScale = new(1, 1);
    private readonly ScaleTransform _thisPcHoverScale = new(1, 1);
    private readonly ScaleTransform _desktopIconsHoverScale = new(1, 1);
    private readonly ScaleTransform _trashHoverScale = new(1, 1);

    /// <summary>
    /// 图标行里每一枚静态图标（三个入口 + 回收站）的静止中心，图标行坐标系，DIP。
    /// </summary>
    /// <remarks>
    /// 放大过程中每一枚图标都被邻居推开、位置在动，所以曲线基准必须取<strong>静止</strong>
    /// 位置——用实时位置当基准会形成「越放大越推远、越推远越缩回」的自激振荡。
    /// 静止中心在指针不在 Dock 上（全体归位）时用 <c>TranslatePoint</c> 采一次并存下来，
    /// 这样入口被隐藏、Dock 缩放变化、磁贴条长度变化都能自动跟上，不需要手算偏移。
    /// </remarks>
    private readonly double[] _rowRestCenters = new double[4];
    private bool _rowRestCentersValid;

    private void InitializeEntryHover()
    {
        // 缩放挂在**按钮的 LayoutTransform** 上，而不是内层图标的 RenderTransform。
        // LayoutTransform 参与布局：按钮的布局尺寸随放大变大，整行随之变长，
        // 内容自适应的窗口跟着变宽，右侧邻居被推开——与应用磁贴一致。
        // RenderTransform 不参与布局，图标会原地膨胀并溢出窗口被 ClipToBounds
        // 切掉，这正是「左边三个放大后显示不全」的原因。
        LauncherButton.LayoutTransform = _launcherHoverScale;
        ThisPcButton.LayoutTransform = _thisPcHoverScale;
        DesktopIconsButton.LayoutTransform = _desktopIconsHoverScale;
        TrashButton.LayoutTransform = _trashHoverScale;

        _entryHoverLoop = new DockRenderLoop(deltaSeconds => AnimateEntryHoverFrame(EntryPointerOrNull(), deltaSeconds));

        // 图标行内任何鼠标移动都让帧循环继续跑：缩放是「指针位置的函数」，
        // 只在进/出按钮时启动的话，同一枚图标内移动指针就不会再更新目标。
        DockRow.MouseMove += (_, _) => EnsureEntryHoverAnimating();
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) ResetEntryHover(); };
        Closed += (_, _) => ResetEntryHover();
    }

    /// <summary>
    /// 按当前 Dock 尺寸重设四枚静态图标缩放的基准点（按钮中心）。
    /// </summary>
    /// <remarks>
    /// <c>ScaleTransform</c> 的基准点是元素<strong>自身</strong>坐标系（未变换的布局尺寸），
    /// 而按钮尺寸随 Dock 缩放变（<c>48*scale × 64*scale</c>），所以每次改尺寸都要重算。
    /// 绕中心缩放与应用磁贴（<c>RenderTransformOrigin = 0.5,0.5</c>）一致：
    /// 默认绕左上角缩放会让图标一边长大一边往右下窜。
    /// </remarks>
    internal void UpdateRowScaleCenters()
    {
        CenterOn(_launcherHoverScale, LauncherButton);
        CenterOn(_thisPcHoverScale, ThisPcButton);
        CenterOn(_desktopIconsHoverScale, DesktopIconsButton);
        CenterOn(_trashHoverScale, TrashButton);
        _rowRestCentersValid = false;
    }

    private static void CenterOn(ScaleTransform transform, FrameworkElement button)
    {
        transform.CenterX = button.Width / 2;
        transform.CenterY = button.Height / 2;
    }

    private void OnEntryMouseEnter(object sender, MouseEventArgs e) => EnsureEntryHoverAnimating();
    private void OnEntryMouseLeave(object sender, MouseEventArgs e) => EnsureEntryHoverAnimating();

    private void EnsureEntryHoverAnimating()
    {
        if (IsVisible && !_performanceSleepRequested) _entryHoverLoop?.Start();
    }

    /// <summary>
    /// 一帧的静态图标缩放：三个内置入口与回收站都按<strong>与应用磁贴同一条</strong>
    /// 余弦钟形曲线放大——指针附近的那枚撑到峰值，邻居渐次缩小。
    /// </summary>
    /// <param name="pointerRowX">
    /// 指针在图标行（<c>DockRow</c>）坐标系的 X，DIP；指针不在 Dock 上时为 null。
    /// </param>
    /// <remarks>
    /// 这是 macOS 的观感：整排图标「指针扫过时连续地此起彼伏」，
    /// 而不是「鼠标进到哪枚，哪枚就整枚跳到最大」。曲线与磁贴共用
    /// <see cref="DockMagnification.Falloff"/>，因此入口、磁贴、回收站接得上，
    /// 整条 Dock 是一屏连续放大。
    /// </remarks>
    private bool AnimateEntryHoverFrame(double? pointerRowX, double deltaSeconds)
    {
        // 全体归位时采一次静止中心：此刻布局处在未放大状态，TranslatePoint 读到的是
        // 真正的槽位中心。放大途中绝不重采——那时读到的是被推开的实时位置。
        if (RowAtRest()) RefreshRowRestCenters();

        var launcherTarget = RowIconTargetScale(pointerRowX, 0);
        var thisPcTarget = RowIconTargetScale(pointerRowX, 1);
        var desktopIconsTarget = RowIconTargetScale(pointerRowX, 2);
        var trashTarget = RowIconTargetScale(pointerRowX, 3);

        if (ThemeService.Current?.AnimationsEnabled == false)
        {
            SetScale(_launcherHoverScale, launcherTarget);
            SetScale(_thisPcHoverScale, thisPcTarget);
            SetScale(_desktopIconsHoverScale, desktopIconsTarget);
            SetScale(_trashHoverScale, trashTarget);
            return true;
        }

        var launcherScale = DockHoverScale.Advance(_launcherHoverScale.ScaleX, launcherTarget, deltaSeconds);
        var thisPcScale = DockHoverScale.Advance(_thisPcHoverScale.ScaleX, thisPcTarget, deltaSeconds);
        var desktopIconsScale = DockHoverScale.Advance(_desktopIconsHoverScale.ScaleX, desktopIconsTarget, deltaSeconds);
        var trashScale = DockHoverScale.Advance(_trashHoverScale.ScaleX, trashTarget, deltaSeconds);
        SetScale(_launcherHoverScale, launcherScale);
        SetScale(_thisPcHoverScale, thisPcScale);
        SetScale(_desktopIconsHoverScale, desktopIconsScale);
        SetScale(_trashHoverScale, trashScale);
        return launcherScale == launcherTarget && thisPcScale == thisPcTarget
            && desktopIconsScale == desktopIconsTarget && trashScale == trashTarget;
    }

    private static void SetScale(ScaleTransform transform, double scale)
        => transform.ScaleX = transform.ScaleY = scale;

    /// <summary>四枚静态图标是否全部处在未放大的静止状态。</summary>
    private bool RowAtRest()
        => _launcherHoverScale.ScaleX == 1 && _thisPcHoverScale.ScaleX == 1
            && _desktopIconsHoverScale.ScaleX == 1 && _trashHoverScale.ScaleX == 1;

    /// <summary>第 <paramref name="index"/> 枚（三个入口 0..2、回收站 3）的目标缩放。</summary>
    private double RowIconTargetScale(double? pointerRowX, int index)
        => pointerRowX is { } pointer
            ? RowScaleAt(pointer, RestCenterFor(index), DockScale,
                Settings.MagnificationPeak, Settings.MagnificationRange)
            : 1;

    /// <summary>
    /// 指针在 <paramref name="pointerRowX"/> 处时，中心在 <paramref name="restCenter"/>
    /// 的那枚图标的目标缩放。
    /// </summary>
    /// <remarks>
    /// 独立成纯函数是为了让它与 <see cref="DockMagnification"/> 的曲线关系可被断言：
    /// 入口/回收站与磁贴必须走在<strong>同一条</strong>曲线上，整条 Dock 才连续。
    /// 峰值与放大范围都取自同一份 Dock 设置，因此设置里一改，入口与应用磁贴同步变。
    /// </remarks>
    internal static double RowScaleAt(double pointerRowX, double restCenter, double scale,
        double peak, double iconRange)
    {
        if (double.IsNaN(restCenter))
        {
            return 1;
        }

        var distance = Math.Abs(pointerRowX - restCenter);
        var falloff = DockMagnification.Falloff(
            distance, DockSettings.FixedIconSize * scale, DockSettings.FixedIconSpacing * scale, iconRange);
        return 1 + (peak - 1) * falloff;
    }

    /// <summary>取第 <paramref name="index"/> 枚图标的静止中心；取不到时为 <c>NaN</c>。</summary>
    private double RestCenterFor(int index)
        => _rowRestCentersValid ? _rowRestCenters[index] : FallbackRestCenter(index);

    /// <summary>
    /// 尚无实测布局时的退路：按「入口等宽等距、从行首起排」算出静止中心。
    /// </summary>
    /// <remarks>
    /// 只在布局还没跑起来（例如单元测试里窗口未显示）时用到；正常运行时
    /// <see cref="RefreshRowRestCenters"/> 采到的实测值优先，入口隐藏等情况也就自然正确。
    /// 回收站位在磁贴条之后，长度不稳定，退路给不出可用值。
    /// </remarks>
    private double FallbackRestCenter(int index)
        => index is >= 0 and <= 2
            ? ((index * (DockSettings.FixedIconSize + DockSettings.FixedIconSpacing))
                + (DockSettings.FixedIconSize / 2)) * DockScale
            : double.NaN;

    /// <summary>采集四枚图标的静止中心（图标行坐标系）。布局未就绪时保持无效。</summary>
    private void RefreshRowRestCenters()
    {
        if (LauncherButton.ActualWidth <= 0)
        {
            return;
        }

        _rowRestCenters[0] = RowCenterOf(LauncherButton);
        _rowRestCenters[1] = RowCenterOf(ThisPcButton);
        _rowRestCenters[2] = RowCenterOf(DesktopIconsButton);
        _rowRestCenters[3] = RowCenterOf(TrashButton);
        _rowRestCentersValid = true;
    }

    private double RowCenterOf(FrameworkElement button)
    {
        if (button.Visibility != Visibility.Visible || button.ActualWidth <= 0)
        {
            return double.NaN;
        }

        var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), DockRow);
        return double.IsNaN(center.X) ? double.NaN : center.X;
    }

    /// <summary>
    /// 指针在图标行坐标系的 X；指针不在 Dock 上（或坐标不可用）时为 null。
    /// </summary>
    /// <remarks>
    /// 每帧直接读指针，不为每条鼠标事件重建几何：鼠标事件风暴不会引起重排，
    /// 而且指针停在原地时图标也会继续保持放大，不会因为丢了一次 Move 就回缩。
    /// </remarks>
    private double? EntryPointerOrNull()
    {
        if (DockRow is not { ActualWidth: > 0, ActualHeight: > 0 })
        {
            return null;
        }

        var position = Mouse.GetPosition(DockRow);

        if (double.IsNaN(position.X) || double.IsNaN(position.Y)
            || position.X < 0 || position.Y < 0
            || position.X > DockRow.ActualWidth || position.Y > DockRow.ActualHeight)
        {
            return null;
        }

        return position.X;
    }

    private void ResetEntryHover()
    {
        _entryHoverLoop?.Stop();
        SetScale(_launcherHoverScale, 1);
        SetScale(_thisPcHoverScale, 1);
        SetScale(_desktopIconsHoverScale, 1);
        SetScale(_trashHoverScale, 1);
        _rowRestCentersValid = false;
    }
}
