using System.Windows;
using System.Windows.Controls;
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

    /// <summary>四枚静态图标各自的临界阻尼弹簧——与应用磁贴走同一条缓动曲线。</summary>
    private DockSpring _launcherSpring;
    private DockSpring _thisPcSpring;
    private DockSpring _desktopIconsSpring;
    private DockSpring _trashSpring;

    /// <summary>四枚静态图标按钮，按行内序号（0..2 = 三个入口，3 = 回收站）。</summary>
    private FrameworkElement[] _entryButtons = [];

    /// <summary>
    /// 图标行里每一枚静态图标（三个入口 + 回收站）的静止中心，图标行坐标系，DIP。
    /// </summary>
    /// <remarks>
    /// 基准只在<strong>四枚都没放大</strong>时采一次（<see cref="RowAtRest"/>）：放大途中邻居在让位、
    /// 坐标一直在动，拿实时位置当基准会让放大反过来喂给自己。基准固定，
    /// 指针到它的距离就只随指针变化；磁贴条长度会随悬停变化、把回收站推着走，
    /// 因此每次回到静止都重采一次，让基准始终是真正的槽位中心。
    /// </remarks>
    private readonly double[] _rowRestCenters = new double[4];
    private bool _rowRestCentersValid;

    /// <summary>指针在图标行坐标系的最近一次位置（DIP）；<c>null</c> 表示指针不在 Dock 上。</summary>
    /// <remarks>
    /// 与磁贴条一样<strong>只在鼠标事件里采一次</strong>，帧循环不重读指针：
    /// 放大让图标行重排、窗口随之重新居中，每帧重读就会把「重排造成的坐标漂移」
    /// 当成指针在动，放大目标跟着一起漂。
    /// </remarks>
    private double? _entryPointerRowX;
    private bool _entryPointerActive;

    private void InitializeEntryHover()
    {
        // 缩放挂在按钮的 **RenderTransform** 上（不改变布局尺寸），邻居让位改由
        // ApplyEntryMargins 每帧写出的「左右对称余量」完成：放大那一枚把两侧整体推开，
        // 与应用磁贴的让位是同一种排布，只是这里交给 StackPanel 重排。
        LauncherButton.RenderTransform = _launcherHoverScale;
        ThisPcButton.RenderTransform = _thisPcHoverScale;
        DesktopIconsButton.RenderTransform = _desktopIconsHoverScale;
        TrashButton.RenderTransform = _trashHoverScale;
        _entryButtons = [LauncherButton, ThisPcButton, DesktopIconsButton, TrashButton];

        _entryHoverLoop = new DockRenderLoop(deltaSeconds => AnimateEntryHoverFrame(EntryPointerOrNull(), deltaSeconds));

        // 图标行内任何鼠标进入/移动都让帧循环继续跑：缩放是「指针位置的函数」，
        // 只在进/出按钮时启动的话，同一枚图标内移动指针就不会再更新目标。
        DockRow.MouseEnter += (_, _) => CaptureEntryPointer();
        DockRow.MouseMove += (_, _) => CaptureEntryPointer();
        DockRow.MouseLeave += (_, _) => ReleaseEntryPointer();
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) ResetEntryHover(); };
        Closed += (_, _) => ResetEntryHover();
    }

    /// <summary>记下指针在图标行坐标系的位置，并让帧循环动起来。</summary>
    private void CaptureEntryPointer()
    {
        if (DockRow is { ActualWidth: > 0, ActualHeight: > 0 })
        {
            var position = Mouse.GetPosition(DockRow);

            if (!double.IsNaN(position.X) && !double.IsNaN(position.Y)
                && position.X >= 0 && position.Y >= 0
                && position.X <= DockRow.ActualWidth && position.Y <= DockRow.ActualHeight)
            {
                _entryPointerRowX = position.X;
                _entryPointerActive = true;
            }
        }

        EnsureEntryHoverAnimating();
    }

    /// <summary>指针离开图标行：四枚一起平滑收回。</summary>
    private void ReleaseEntryPointer()
    {
        _entryPointerActive = false;
        EnsureEntryHoverAnimating();
    }

    /// <summary>
    /// 按当前 Dock 尺寸重设四枚静态图标缩放的基准点（图标贴边那一侧）。
    /// </summary>
    /// <remarks>
    /// <c>ScaleTransform</c> 的基准点是元素<strong>自身</strong>坐标系（未变换的布局尺寸），
    /// 而按钮尺寸随 Dock 缩放变（<c>图标 × (图标 + 上下薄边)</c>），所以每次改尺寸都要重算。
    /// 竖向绕图标底边（顶置时上边）缩放，与磁贴条贴边生长的方向一致：
    /// 放大只朝屏幕内部长，既不会往窗口外挤，静止位置也与磁贴严格对齐。
    /// </remarks>
    internal void UpdateRowScaleCenters()
    {
        CenterOn(_launcherHoverScale, LauncherButton);
        CenterOn(_thisPcHoverScale, ThisPcButton);
        CenterOn(_desktopIconsHoverScale, DesktopIconsButton);
        CenterOn(_trashHoverScale, TrashButton);
        _rowRestCentersValid = false;
    }

    private void CenterOn(ScaleTransform transform, FrameworkElement button)
    {
        transform.CenterX = button.Width / 2;
        // 按钮里图标居中，上下各一条薄边；基准点就落在这条薄边上，
        // 于是缩放时「靠屏幕外缘」的那条边不动，只朝屏幕内部生长。
        var padding = StripVerticalPaddingDip * DockScale;
        transform.CenterY = StripAtTop ? padding : button.Height - padding;
    }

    private void OnEntryMouseEnter(object sender, MouseEventArgs e) => EnsureEntryHoverAnimating();
    private void OnEntryMouseLeave(object sender, MouseEventArgs e) => EnsureEntryHoverAnimating();

    private void EnsureEntryHoverAnimating()
    {
        if (IsVisible && !_performanceSleepRequested) _entryHoverLoop?.Start();
    }

    /// <summary>
    /// 一帧的静态图标缩放：与磁贴条共用<strong>同一条</strong>衰减曲线——
    /// 指针压住的那一枚最高，左右邻居按到指针的距离递减，四枚连成一座小丘。
    /// </summary>
    /// <param name="pointerRowX">
    /// 指针在图标行（<c>DockRow</c>）坐标系的 X，DIP；指针不在 Dock 上时为 null。
    /// </param>
    private bool AnimateEntryHoverFrame(double? pointerRowX, double deltaSeconds)
    {
        // 全体归位时采一次静止中心：此刻布局处在未放大状态，TranslatePoint 读到的是
        // 真正的槽位中心（磁贴条此刻也可能是放大的，回收站的位置会跟着变，所以每帧重采）。
        if (RowAtRest()) RefreshRowRestCenters();

        var launcherTarget = EntryTargetScale(0, pointerRowX);
        var thisPcTarget = EntryTargetScale(1, pointerRowX);
        var desktopIconsTarget = EntryTargetScale(2, pointerRowX);
        var trashTarget = EntryTargetScale(3, pointerRowX);

        ApplyEntryZOrder(launcherTarget, thisPcTarget, desktopIconsTarget, trashTarget);

        if (ThemeService.Current?.AnimationsEnabled == false)
        {
            SetScale(_launcherHoverScale, launcherTarget);
            SetScale(_thisPcHoverScale, thisPcTarget);
            SetScale(_desktopIconsHoverScale, desktopIconsTarget);
            SetScale(_trashHoverScale, trashTarget);
            ApplyEntryMargins([launcherTarget, thisPcTarget, desktopIconsTarget, trashTarget]);
            ResetEntrySprings();
            return true;
        }

        var launcherScale = _launcherSpring.Advance(
            _launcherHoverScale.ScaleX, launcherTarget, deltaSeconds, DockHoverScale.Frequency, .001);
        var thisPcScale = _thisPcSpring.Advance(
            _thisPcHoverScale.ScaleX, thisPcTarget, deltaSeconds, DockHoverScale.Frequency, .001);
        var desktopIconsScale = _desktopIconsSpring.Advance(
            _desktopIconsHoverScale.ScaleX, desktopIconsTarget, deltaSeconds, DockHoverScale.Frequency, .001);
        var trashScale = _trashSpring.Advance(
            _trashHoverScale.ScaleX, trashTarget, deltaSeconds, DockHoverScale.Frequency, .001);
        SetScale(_launcherHoverScale, launcherScale);
        SetScale(_thisPcHoverScale, thisPcScale);
        SetScale(_desktopIconsHoverScale, desktopIconsScale);
        SetScale(_trashHoverScale, trashScale);
        ApplyEntryMargins([launcherScale, thisPcScale, desktopIconsScale, trashScale]);
        return launcherScale == launcherTarget && thisPcScale == thisPcTarget
            && desktopIconsScale == desktopIconsTarget && trashScale == trashTarget;
    }

    /// <summary>
    /// 把每一枚当前的缩放写成<strong>左右对称的布局余量</strong>，让图标行按缩放后的宽度重排：
    /// 放大那一枚因此把左右邻居整体推开——连同其后的应用磁贴与回收站，
    /// 与应用磁贴的让位是同一种观感（一座向两侧铺开的小丘）。
    /// </summary>
    /// <remarks>
    /// 余量两侧相等，所以被放大那枚自身的中心不动，只有邻居朝外让位；
    /// 窗口按内容自适应，整条玻璃条随之左右延伸，放大后的图标不会被窗口裁掉一侧。
    /// 余量是缩放的纯函数，因此动画中途位置与缩放也永远自洽。
    /// </remarks>
    private void ApplyEntryMargins(ReadOnlySpan<double> scales)
    {
        var iconSize = DockSettings.FixedIconSize * DockScale;
        var spacing = DockSettings.FixedIconSpacing * DockScale;

        for (var index = 0; index < _entryButtons.Length; index++)
        {
            var scale = index < scales.Length ? Math.Max(1, scales[index]) : 1;
            var overhang = iconSize * (scale - 1) / 2;
            var margin = new Thickness(overhang, 0, spacing + overhang, 0);

            if (_entryButtons[index].Margin != margin)
            {
                _entryButtons[index].Margin = margin;
            }
        }
    }

    /// <summary>
    /// 第 <paramref name="index"/> 枚静态图标在本帧的目标缩放（小山丘曲线）。
    /// </summary>
    /// <remarks>
    /// 距离以静止中心为基准、曲线取自 <see cref="DockMagnification.Falloff"/>，
    /// 与应用磁贴共用同一条：指针从应用磁贴移到入口上时，起伏是连续的，不会突然换一种形状。
    /// </remarks>
    private double EntryTargetScale(int index, double? pointerRowX)
    {
        if (pointerRowX is not { } pointer)
        {
            return 1;
        }

        var center = RestCenterFor(index);

        if (double.IsNaN(center))
        {
            return 1;
        }

        var iconSize = DockSettings.FixedIconSize * DockScale;
        var spacing = DockSettings.FixedIconSpacing * DockScale;

        return 1 + ((Settings.MagnificationPeak - 1)
            * DockMagnification.Falloff(Math.Abs(pointer - center), iconSize, spacing));
    }

    /// <summary>
    /// 丘顶盖在邻居之上：缩放大的在上，同高时按行内序号——与磁贴条同一套规则。
    /// </summary>
    /// <remarks>
    /// 让位（<see cref="ApplyEntryMargins"/>）在动画途中才逐步到位，相邻两枚仍有短暂交叠；
    /// 不把高的那几枚提上去，交叠处就会看到小的那枚压在大的上面。
    /// </remarks>
    private void ApplyEntryZOrder(double launcher, double thisPc, double desktopIcons, double trash)
    {
        Span<double> scales = [launcher, thisPc, desktopIcons, trash];

        for (var index = 0; index < scales.Length; index++)
        {
            var zIndex = 0;

            for (var other = 0; other < scales.Length; other++)
            {
                if (other != index && (scales[other] > scales[index]
                    || (scales[other] == scales[index] && other > index)))
                {
                    zIndex++;
                }
            }

            var element = _entryButtons[index];

            if (Panel.GetZIndex(element) != zIndex)
            {
                Panel.SetZIndex(element, zIndex);
            }
        }
    }

    private void ResetEntrySprings()
    {
        _launcherSpring.Reset();
        _thisPcSpring.Reset();
        _desktopIconsSpring.Reset();
        _trashSpring.Reset();
    }

    private static void SetScale(ScaleTransform transform, double scale)
        => transform.ScaleX = transform.ScaleY = scale;

    /// <summary>四枚静态图标是否全部处在未放大的静止状态。</summary>
    private bool RowAtRest()
        => _launcherHoverScale.ScaleX == 1 && _thisPcHoverScale.ScaleX == 1
            && _desktopIconsHoverScale.ScaleX == 1 && _trashHoverScale.ScaleX == 1;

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
    /// 指针在图标行坐标系的 X；指针不在 Dock 上（或还没采到）时为 null。
    /// </summary>
    /// <remarks>
    /// 取的是 <see cref="CaptureEntryPointer"/> 在鼠标事件里存下的值，帧循环不重读指针——
    /// 指针停在原地时图标也继续保持放大，不会因为丢了一次 Move 就回缩。
    /// </remarks>
    private double? EntryPointerOrNull() => _entryPointerActive ? _entryPointerRowX : null;

    private void ResetEntryHover()
    {
        _entryHoverLoop?.Stop();
        SetScale(_launcherHoverScale, 1);
        SetScale(_thisPcHoverScale, 1);
        SetScale(_desktopIconsHoverScale, 1);
        SetScale(_trashHoverScale, 1);
        ApplyEntryZOrder(1, 1, 1, 1);
        ApplyEntryMargins([1, 1, 1, 1]);
        ResetEntrySprings();
        _rowRestCentersValid = false;
        _entryPointerActive = false;
    }
}
