using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GlassDesk.Core.Localization;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Platform;
using GlassDesk.Platform.Displays;
using GlassDesk.UI.Theming;

namespace GlassDesk.Dock;

/// <summary>一枚磁贴在最后一次绘制帧里的<strong>实际</strong>绘制状态。</summary>
/// <param name="EntryId">条目 id。</param>
/// <param name="Scale">实际施加的缩放。</param>
/// <param name="ZIndex">实际的 <c>Panel.ZIndex</c>——越大越靠上，就是用户看到的覆盖关系。</param>
/// <param name="Left">实际的画布左缘。</param>
public readonly record struct PaintedTileState(string EntryId, double Scale, int ZIndex, double Left);

/// <summary>
/// Dock 的磁贴条：悬停放大（指针两侧连成一座小丘）、拖拽排序与溢出滚动都住在这里。
/// </summary>
/// <remarks>
/// <para>
/// <b>几何唯一来源。</b>每一帧由 <see cref="DockMagnification.Compute"/> 算出
/// 所有磁贴的位置与缩放，绘制（Canvas 定位 + 缩放变换）与命中
/// （<see cref="DockMagnification.HitTest"/>）用<strong>同一份</strong>结果；
/// 点击目标不取 WPF 的事件 sender，而是用 HitTest 的判定——
/// 这从结构上保证了「看见 A 就点中 A」，动画中途也一样（D-05）。
/// </para>
///
/// <para>
/// <b>拖拽排序（D-02/R-08）。</b>磁贴拖拽用 WPF 自己的拖放（同窗口内），
/// 手势只翻译成 <see cref="DockReorderModel"/> 的三个动作：
/// 预览只改内存顺序（插入指示线），松手提交时由状态机统一落盘<strong>一次</strong>，
/// Esc 或拖出栏外取消时绝不落盘。落盘次数可断言的性质来自状态机，
/// 不靠界面层自觉。
/// </para>
///
/// <para>
/// <b>溢出（修订计划第 6 条）。</b>固定项的总宽度封顶于可用宽度
/// （目标屏工作区减去放大余量与内边距），超出部分沿 Dock 方向滚动
/// （当前四种停靠位置全部横排，所以是横向滚），滚轮支持，滚动条隐藏，
/// 两端用渐变提示还有内容。磁贴尺寸永不整体缩小。
/// </para>
///
/// <para>
/// 命中与指针坐标一律换算到<strong>内容坐标系</strong>（滚动偏移 + 视口内位置），
/// 滚动之后点击依然正确。
/// </para>
/// </remarks>
public sealed class DockTileStrip : Border
{
    /// <summary>内部拖拽数据格式：本进程磁贴排序拖放。</summary>
    private const string TileDragFormat = "GlassDesk-TileDrag";

    /// <summary>拖出这个距离（DIP）就视为「拖出取消固定」（D-03）。</summary>
    /// <remarks>
    /// 靠近屏幕边缘的那一侧会被夹到实际可用的空隙（见 <see cref="DragEndedOutside"/>）：
    /// Dock 贴着屏幕下沿时，光标没法再往下走，这一侧必须放小才触发得了。
    /// </remarks>
    private const double UnpinDragDistance = 32;
    private readonly ScrollViewer _scroller;
    private readonly Canvas _canvas;
    private readonly Border _leadingFade;
    private readonly Border _trailingFade;

    private readonly List<DockTileModel> _models = [];
    private readonly List<Border> _tiles = [];

    private readonly DockRenderLoop _animationLoop;
    private bool _pointerActive;
    private double _pointerPosition = double.NaN;

    /// <summary>每枚磁贴的缩放临界阻尼弹簧（放大与收回都从静止起步）。</summary>
    private DockSpring[] _scaleSprings = [];

    private double _iconSize = 48;
    private double _spacing = 8;
    private double _peak = DockSettings.DefaultMagnificationPeak;
    private double _verticalPadding = 8;

    /// <summary>
    /// 磁贴贴着画布上缘还是下缘。贴底（默认）时放大向上生长，顶置 Dock 则贴顶向下生长。
    /// </summary>
    /// <remarks>
    /// 静止时图标落在玻璃条内、离外缘只留 <see cref="_verticalPadding"/> 一条薄边；
    /// 放大一律朝屏幕内部长——因此画布（进而整条玻璃）的厚度与悬停无关，
    /// 多出来的高度全部化作悬浮在玻璃之上（顶置时之下）的一截图标。
    /// </remarks>
    private bool _anchorAtTop;

    /// <summary>可用宽度上限，DIP。0 表示不限（由外层决定）。</summary>
    private double _maxContentWidth;

    /// <summary>磁贴被点击。参数是应用库条目 id。</summary>
    public event EventHandler<string>? TileClicked;

    /// <summary>磁贴被右键（D-04）。参数是应用库条目 id；内置入口不触发。</summary>
    public event EventHandler<string>? TileContextMenuRequested;

    /// <summary>拖拽提交完成（顺序已落盘）或取消，宿主应重建磁贴行。</summary>
    public event EventHandler? ReorderFinished;

    /// <summary>磁贴被拖出栏外（D-03）：请求取消固定，不删除库条目。</summary>
    public event EventHandler<string>? UnpinRequested;

    public event EventHandler<(string Source, string Target)>? StackRequested;
    private string? stack_target_;
    private DateTime stack_hover_since_;

    /// <summary>排序状态机由宿主注入：落盘委托在宿主手里（经布局存储保存一次）。</summary>
    private DockReorderModel? _reorder;
    private string? _pressedEntryId;
    private Point _pressPosition;
    private bool _dragActive;
    internal bool IsDragging => _dragActive;
    private int _dragStartIndex = -1;

    /// <summary>栏内是否收到过本次拖拽的 Drop（顺序已在那一刻提交）。</summary>
    private bool _droppedInStrip;

    /// <summary>本次拖拽的取消原因；没取消过为 <see cref="DragCancelReason.None"/>。</summary>
    private DragCancelReason _dragCancelReason;

    /// <summary>最近一次拖拽的取消原因。诊断与测试用。</summary>
    public DragCancelReason LastDragCancelReason => _dragCancelReason;

    /// <summary>
    /// 最近一次<strong>真正画到屏幕上</strong>的那一帧几何。
    /// </summary>
    /// <remarks>
    /// 命中的唯一依据（视觉即所得）：绘制用缓动后的指针位置，而点击发生在任意时刻，
    /// 若在点击时用即时指针重算一份几何，动画中途就会与屏幕上的画面分叉——
    /// 实测出现「已绘制几何命中第一枚、点击处理命中第二枚」。
    /// </remarks>
    private TileGeometry[] _paintedGeometry = [];
    private TileGeometry[] _targetGeometry = [];
    private int[] _paintOrder = [];
    private readonly IComparer<int> _paintOrderComparer;

    /// <summary>注入排序状态机并启用内部拖拽。</summary>
    public void SetReorderModel(DockReorderModel? reorder)
    {
        _reorder = reorder;
        AllowDrop = reorder is not null;
    }

    /// <summary>
    /// 参与排序的应用条目和收纳 id；运行窗口不参与。
    /// </summary>
    /// <remarks>
    /// 内置入口（启动台、显示桌面、回收站）固定在独立区域：不参与排序，
    /// 也不能被拖出移除。排序提交时写进布局的就是这个列表。
    /// </remarks>
    public IReadOnlyList<string> ReorderCandidateIds =>
        _models.Take(AppTileCount).Select(model => model.EntryId).ToList();

    /// <summary>应用磁贴的数量（磁贴行里前缀部分；其余是内置入口）。</summary>
    private int AppTileCount { get; set; }

    /// <summary>应用磁贴与内置入口之间的分隔线（视觉上把两组分开）。</summary>
    private readonly System.Windows.Shapes.Rectangle _groupDivider = new()
    {
        Width = 1,
        Fill = Brushes.Gray,
        Opacity = 0.5,
        Visibility = Visibility.Collapsed,
        IsHitTestVisible = false,
    };

    public DockTileStrip()
    {
        _paintOrderComparer = Comparer<int>.Create((left, right) =>
            DockMagnification.CompareDrawOrder(_paintedGeometry, left, right));
        Background = Brushes.Transparent;
        ClipToBounds = true;

        _canvas = new Canvas
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Background = Brushes.Transparent,
        };

        _scroller = new ScrollViewer
        {
            Content = _canvas,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Background = Brushes.Transparent,
            Focusable = false,
        };
        _scroller.ScrollChanged += (_, _) => UpdateFades();

        _leadingFade = CreateFade(0);
        _trailingFade = CreateFade(1);

        // Esc 取消的记录点：WPF 只对发起拖拽的元素触发这个事件，
        // 而 DoDragDrop 的源就是这个控件。
        AddHandler(DragDrop.QueryContinueDragEvent, new QueryContinueDragEventHandler(OnQueryContinueDrag));

        var overlay = new Grid { Background = Brushes.Transparent };
        _ = overlay.Children.Add(_scroller);
        _ = overlay.Children.Add(_leadingFade);
        _ = overlay.Children.Add(_trailingFade);

        Child = overlay;

        _animationLoop = new DockRenderLoop(OnFrame);
        Unloaded += (_, _) => ResetHover();
        IsVisibleChanged += (_, e) => { if (e.NewValue is false) ResetHover(); };
    }

    /// <summary>
    /// 整行重建。磁贴集合变化时调用；尺寸设置走 <see cref="SetMetrics"/>。
    /// </summary>
    /// <remarks>
    /// 约定：<strong>前面的都是应用磁贴，最后的若干枚内置入口</strong>
    /// （id 带 <see cref="DockLayoutPolicy.EntryTilePrefix"/>）。分组在这里算一次，
    /// 之后排序、拖拽与分隔线都以它为准。
    /// </remarks>
    public void SetTiles(IReadOnlyList<DockTileModel> tiles)
    {
        ArgumentNullException.ThrowIfNull(tiles);

        _models.Clear();
        _models.AddRange(tiles);

        // 内置入口一定在末尾（DockWindow 就是这么排的），但这里不假定——
        // 按 id 前缀数出前缀部分的应用数，遇到第一个入口就收尾。
        AppTileCount = 0;

        foreach (var model in _models)
        {
            if (DockLayoutPolicy.IsEntryTile(model.EntryId)
                || model.WindowHandle != 0)
            {
                break;
            }

            AppTileCount++;
        }

        _canvas.Children.Clear();
        _tiles.Clear();

        for (var index = 0; index < _models.Count; index++)
        {
            // 只有应用磁贴挂拖拽处理器：内置入口不参与排序，也不能被拖出移除。
            var draggable = index < AppTileCount;
            var tile = CreateTile(_models[index], draggable);
            _tiles.Add(tile);
            _ = _canvas.Children.Add(tile);
        }

        _ = _canvas.Children.Add(_groupDivider);

        _animationLoop.Stop();
        _pointerActive = false;
        _pointerPosition = double.NaN;
        UpdateTileLayout();
        PaintFrame(null);
    }

    /// <summary>应用尺寸设置并重排。滚动封顶也在这里生效。</summary>
    /// <param name="anchorAtTop">
    /// 磁贴贴画布上缘（顶置 Dock）还是下缘（其余停靠位置）。
    /// </param>
    public void SetMetrics(double iconSize, double spacing, double peak, double verticalPadding,
        double maxContentWidth, bool anchorAtTop = false)
    {
        _iconSize = Math.Max(1, iconSize);
        _spacing = Math.Max(0, spacing);
        _peak = Math.Max(1, peak);
        _verticalPadding = Math.Max(0, verticalPadding);
        _maxContentWidth = Math.Max(0, maxContentWidth);
        _anchorAtTop = anchorAtTop;

        // 封顶必须落到**实际布局**上，否则视口会随内容无限变宽：
        // 磁贴只会被窗口裁掉、滚不动也点不到。这里把上限设在控件自身的 MaxWidth 上，
        // 内部的 ScrollViewer 因此拿到有限视口，横向滚动条（隐藏样式）才真正工作。
        MaxWidth = _maxContentWidth > 0 ? _maxContentWidth : double.PositiveInfinity;

        UpdateTileLayout();
        PaintFrame(CurrentPointerOrNull());
    }

    /// <summary>指针离开磁贴条：所有磁贴平滑回到未放大。</summary>
    public void NotifyPointerLeft()
    {
        _pointerActive = false;
        EnsureAnimating();
    }

    /// <summary>当前内容总宽（DIP，含两端放大越界）。供外层决定窗口尺寸。</summary>
    public double RequiredLength =>
        DockMagnification.RequiredLength(_models.Count, _iconSize, _spacing, _peak);

    /// <summary>垂直于 Dock 轴需要的厚度（DIP，含放大空间）。</summary>
    public double RequiredThickness =>
        DockMagnification.RequiredThickness(_iconSize, _peak, _verticalPadding);

    /// <summary>
    /// 磁贴静止时的上缘（画布坐标，DIP）：贴着靠近屏幕外缘的那一侧。
    /// </summary>
    private double RestTileTop => _anchorAtTop
        ? _verticalPadding
        : _canvas.Height - _verticalPadding - _iconSize;

    /// <summary>内容是否超出了封顶宽度。</summary>
    public bool CanScroll => _maxContentWidth > 0 && RequiredLength > _maxContentWidth;

    /// <param name="draggable">
    /// 是否参与排序拖拽。内置入口传 false：它们固定在独立区域，
    /// 既不参与应用排序，也不能被拖出移除。
    /// </param>
    private Border CreateTile(DockTileModel model, bool draggable)
    {
        FrameworkElement body;

        if (model.Icon is { } iconSource)
        {
            var icon = new Image
            {
                Source = iconSource,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Center,
                Opacity = model.IsMissing ? 0.4 : 1,
            };
            Bind(icon, Image.WidthProperty, model, nameof(DockTileModel.IconSize));
            Bind(icon, Image.HeightProperty, model, nameof(DockTileModel.IconSize));
            body = icon;
        }
        else
        {
            // 内置入口（D-12/D-13/D-14）没有提取来的图标文件，
            // 用系统自带的 Segoe Fluent Icons 字形绘制，零依赖。
            body = new TextBlock
            {
                Text = model.Glyph ?? "?",
                Opacity = model.IsMissing ? 0.4 : 1,
                FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Bind(body, TextBlock.FontSizeProperty, model, nameof(DockTileModel.IconSize));
        }

        // Expose the visible body through UIA; a Border itself has no automation peer.
        System.Windows.Automation.AutomationProperties.SetName(body, model.DisplayName);
        System.Windows.Automation.AutomationProperties.SetAutomationId(body, "dock-tile:" + model.EntryId);

        var dot = new System.Windows.Shapes.Ellipse
        {
            Width = 5,
            Height = 5,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 2, 0, 0),
        };
        Bind(dot, System.Windows.Shapes.Shape.FillProperty, model, nameof(DockTileModel.DotBrush));
        Bind(dot, VisibilityProperty, model, nameof(DockTileModel.RunningVisibility));

        var content = new StackPanel();
        _ = content.Children.Add(body);
        _ = content.Children.Add(dot);

        var tile = new Border
        {
            Child = content,
            RenderTransform = new ScaleTransform(1, 1),
            RenderTransformOrigin = new Point(0.5, 0.5),
            Cursor = Cursors.Hand,
            Background = Brushes.Transparent,
            ToolTip = model.ToolTipText,
            DataContext = model,
        };

        // 拖拽处理器只挂在应用磁贴上。内置入口没有拖拽，也就没有「拖出移除」这条路。
        if (draggable)
        {
            tile.MouseLeftButtonDown += OnTileMouseDown;
            tile.MouseMove += OnTileMouseMove;
        }

        tile.MouseLeftButtonUp += OnTileMouseUp;
        tile.MouseRightButtonUp += OnTileContextMenu;
        return tile;
    }

    /// <summary>按下磁贴：记录起点与条目，等待移动阈值后才真正起拖。</summary>
    private void OnTileMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not Border { DataContext: DockTileModel model })
        {
            return;
        }

        _pressedEntryId = model.EntryId;
        _pressPosition = e.GetPosition(this);
    }

    /// <summary>按住并移动超过阈值 → 进入拖放模态循环（阻塞到松手/取消）。</summary>
    private void OnTileMouseMove(object sender, MouseEventArgs e)
    {
        if (_pressedEntryId is null || _dragActive
            || e.LeftButton != MouseButtonState.Pressed
            || _reorder is null)
        {
            return;
        }

        var position = e.GetPosition(this);
        var distance = (position - _pressPosition).Length;

        if (distance < 4)
        {
            return;
        }

        _dragActive = true;
        _droppedInStrip = false;
        _dragCancelReason = DragCancelReason.None;

        var draggedEntryId = _pressedEntryId;
        // 排序候选只有应用磁贴，固定本次拖动的起始槽位；插入边界始终
        // 依据拖动前的槽位计算，避免预览多次后目标索引跟着漂移。
        var candidateIds = ReorderCandidateIds.ToArray();
        _dragStartIndex = Array.IndexOf(candidateIds, draggedEntryId);
        _reorder.Begin(candidateIds);
        stack_target_ = null;

        var data = new DataObject(TileDragFormat, draggedEntryId);
        data.SetData(DataFormats.Serializable, draggedEntryId);

        try
        {
            // 模态循环内部：DragOver/Drop/DragLeave/QueryContinueDrag 都会回到本控件。
            // Esc 取消由 OLE 处理（此时 DoDragDrop 返回 None），取消原因经
            // QueryContinueDrag 的 EscapePressed 记下来——只看位置判定会把
            // 「拖到栏外按 Esc」误当成移出取消固定。
            _ = DragDrop.DoDragDrop(this, data, DragDropEffects.Move);

            // 手势结束了才做一次权威判定：拖拽期间一律不落盘（R-08）。
            var endedOutside = DragEndedOutside();
            var cancelled = ResolveCancelReason();

            var action = DockDragGesture.DecideEnd(_droppedInStrip, endedOutside, cancelled);

            if (action is DragEndAction.CancelOnly or DragEndAction.CancelAndUnpin && _reorder.IsActive)
            {
                _ = _reorder.Cancel();
            }

            if (action == DragEndAction.CancelAndUnpin && !string.IsNullOrEmpty(draggedEntryId))
            {
                UnpinRequested?.Invoke(this, draggedEntryId);
            }

            if (action != DragEndAction.KeepCommitted || !_reorder.IsActive)
            {
                ReorderFinished?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            _dragActive = false;
            _droppedInStrip = false;
            _pressedEntryId = null;
            _dragStartIndex = -1;
        }
    }

    /// <summary>
    /// 本次拖拽是否被取消，并记下原因。
    /// </summary>
    /// <remarks>
    /// 两路信号，取到哪个算哪个：
    /// <list type="number">
    /// <item><c>QueryContinueDrag</c> 报的 <c>EscapePressed</c>——正路；</item>
    /// <item>手势结束时鼠标主键仍按着——Esc 取消的可观测形态（正常放下必然已松手）。
    /// 这一路是兜底：万一平台上第 1 路没触发，也不会把用户取消掉的条目删掉。</item>
    /// </list>
    /// </remarks>
    private bool ResolveCancelReason()
    {
        if (_dragCancelReason != DragCancelReason.None)
        {
            return true;
        }

        if (InputState.IsPrimaryMouseButtonDown())
        {
            _dragCancelReason = DragCancelReason.PrimaryButtonStillDown;
            return true;
        }

        return false;
    }

    /// <summary>
    /// OLE 拖放循环的状态通知：这里记下 Esc。
    /// </summary>
    /// <remarks>
    /// 必须挂在拖拽源元素上——WPF 只对发起拖拽的那个元素触发这个事件。
    /// </remarks>
    private void OnQueryContinueDrag(object sender, QueryContinueDragEventArgs e)
    {
        if (e.EscapePressed)
        {
            _dragCancelReason = DragCancelReason.Escape;
        }
    }

    /// <summary>
    /// 手势结束时指针是否在栏外（含取消固定阈值）。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 用<strong>当刻光标位置</strong>判定，而不是拖拽过程中某次 <c>DragLeave</c> 的位置：
    /// 缓慢移出边界时那一次的位置未必达到阈值，同一个手势的结果会随鼠标速度而变。
    /// </para>
    /// <para>
    /// 判定走<strong>物理像素对物理像素</strong>（与自动隐藏同一套），
    /// 不再经过 <c>PointFromScreen</c>：后者要过一遍窗口的 DPI 变换，
    /// 窗口刚摆好就起拖时会与真实光标分叉。
    /// </para>
    /// <para>
    /// 每一侧的余量都会被「窗口边到屏幕边」的可用距离夹住。Dock 贴着工作区下沿时，
    /// 光标再往下就是屏幕外，底部若照样留满余量，「向下拖出」将<strong>永远</strong>触发不了——
    /// 这是「拖出取消固定不生效」的直接原因。
    /// </para>
    /// </remarks>
    private bool DragEndedOutside()
    {
        if (DisplayService.GetCursorPixelPoint() is not { } cursor)
        {
            // 读不到光标（远控会话等）：按「仍在栏内」处理，宁可不动布局。
            return false;
        }

        if (Window.GetWindow(this) is not { } window)
        {
            return false;
        }

        var handle = new WindowInteropHelper(window).Handle;
        var dock = handle == 0 ? null : DisplayService.GetWindowPixelBounds(handle);

        if (dock is not { } rect || rect.Width <= 0 || rect.Height <= 0)
        {
            return false;
        }

        var display = DisplayService.FromPixelPoint(rect.X + (rect.Width / 2), rect.Y + (rect.Height / 2));

        if (display is not { } screen)
        {
            return false;
        }

        var full = screen.ToPixels(UnpinDragDistance);

        // 每侧的余量取「阈值」与「到屏幕边的空隙」的较小值（空隙再留 1 像素），
        // 保证贴边那一侧也总能拖出去。
        var left = Math.Min(full, Math.Max(0, rect.X - screen.Bounds.X - 1));
        var right = Math.Min(full, Math.Max(0, screen.Bounds.Right - rect.Right - 1));
        var top = Math.Min(full, Math.Max(0, rect.Y - screen.Bounds.Y - 1));
        var bottom = Math.Min(full, Math.Max(0, screen.Bounds.Bottom - rect.Bottom - 1));

        return cursor.X < rect.X - left
            || cursor.X > rect.Right + right
            || cursor.Y < rect.Y - top
            || cursor.Y > rect.Bottom + bottom;
    }

    protected override void OnDragOver(DragEventArgs e)
    {
        base.OnDragOver(e);

        if (!IsInternalTileDrag(e.Data, out var entryId) || _reorder is null)
        {
            return;
        }

        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        UpdateStackTarget(e, entryId);
        PreviewReorderAtEventPoint(e, entryId);
    }

    protected override void OnDrop(DragEventArgs e)
    {
        base.OnDrop(e);

        if (!IsInternalTileDrag(e.Data, out var entryId) || _reorder is null)
        {
            return;
        }

        e.Handled = true;
        _droppedInStrip = true;

        // 中心停留后叠放；边缘继续排序，避免经过图标时误收纳。
        var target = StackTargetAt(e.GetPosition(_scroller), entryId);
        if (target is not null && target == stack_target_
            && DateTime.UtcNow - stack_hover_since_ >= TimeSpan.FromMilliseconds(400))
        {
            _ = _reorder.Cancel();
            StackRequested?.Invoke(this, (entryId, target));
            return;
        }

        // OLE 可能在松手前没有再派发一次 DragOver。Drop 自带最终指针坐标，
        // 用它刷新预览后再提交，避免把上一次 DragOver 的旧位置落盘。
        PreviewReorderAtEventPoint(e, entryId);

        // 松手 = 操作完成：状态机在这里统一落盘一次（R-08）。
        var outcome = _reorder.Commit();

        if (outcome == ReorderOutcome.SaveFailed)
        {
            // 失败已由状态机恢复原顺序；给用户一句能听懂的解释。
            System.Windows.MessageBox.Show(
                TranslationCatalog.Get("Dock.TileStrip.SortSaveFailed",
                    "排序没能保存，可能是数据文件暂时写不了。顺序已恢复原样。"),
                "GlassDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        ReorderFinished?.Invoke(this, EventArgs.Empty);
    }

    private void PreviewReorderAtEventPoint(DragEventArgs e, string entryId)
    {
        if (_dragStartIndex < 0 || _reorder?.IsActive != true)
        {
            return;
        }

        // OLE DragOver/Drop 参数携带的是本次事件的目标坐标；滚动偏移只加一次。
        var viewportX = e.GetPosition(_scroller).X;
        if (double.IsNaN(viewportX))
        {
            return;
        }

        var insertionIndex = IndexForInsert(ToContentX(viewportX));
        var targetIndex = insertionIndex > _dragStartIndex ? insertionIndex - 1 : insertionIndex;
        _reorder.PreviewMove(entryId, targetIndex);
    }

    /// <summary>
    /// 指针落在哪一枚固定应用上可以收纳：必须几乎正对该磁贴中心。
    /// </summary>
    /// <remarks>
    /// 容差取磁贴尺寸的 <c>.45</c>（差不多就是「整枚图标」的宽度）。早先的 <c>.3</c>
    /// 只覆盖中心附近很小一块，而拖动时磁贴会被放大、中心随之移动，
    /// 指针很难连续停在这个窄区里——这正是「拖拽收纳难触发」的原因。
    /// </remarks>
    public string? StackTargetAt(Point point, string source)
    {
        if (point.Y < 0 || point.Y > ActualHeight) return null;
        var hit = ResolveHitAtViewportX(point.X);
        if (hit < 0 || hit >= AppTileCount) return null;
        var tile = _models[hit];
        var geometry = _paintedGeometry[hit];
        return tile.EntryId != source
            && Math.Abs(ToContentX(point.X) - geometry.Center) < _iconSize * .45
            ? tile.EntryId : null;
    }

    private void UpdateStackTarget(DragEventArgs e, string source)
    {
        var target = StackTargetAt(e.GetPosition(_scroller), source);
        if (target == stack_target_) return;
        stack_target_ = target;
        stack_hover_since_ = DateTime.UtcNow;
        // 叠放目标出现边框，提示松手后会收纳。
        for (var index = 0; index < _tiles.Count; index++)
        {
            _tiles[index].BorderBrush = _models[index].EntryId == target
                ? Brushes.DodgerBlue : Brushes.Transparent;
            _tiles[index].BorderThickness = new Thickness(2);
        }
    }

    private bool IsInternalTileDrag(IDataObject data, out string entryId)
    {
        if (_dragActive && data.GetDataPresent(TileDragFormat))
        {
            var value = data.GetData(TileDragFormat) as string;

            if (!string.IsNullOrEmpty(value))
            {
                entryId = value;
                return true;
            }
        }

        entryId = string.Empty;
        return false;
    }

    /// <summary>
    /// 内容坐标落在哪个插入边界：每枚磁贴中心的左侧插到前面，右侧插到后面。
    /// </summary>
    /// <remarks>
    /// 只在<strong>应用磁贴</strong>范围内取值：内置入口那一侧不是排序目标，
    /// 拖到那儿也只是「插到最后一个应用之后」。
    /// </remarks>
    private int IndexForInsert(double contentPosition)
    {
        if (AppTileCount == 0)
        {
            return 0;
        }

        var geometry = DockMagnification.Compute(_models.Count, _iconSize, _spacing, _peak, null);

        for (var index = 0; index < AppTileCount; index++)
        {
            if (contentPosition < geometry[index].Center)
            {
                return index;
            }
        }

        return AppTileCount;
    }

    private void OnTileMouseUp(object sender, MouseButtonEventArgs e)
    {
        // 命中不以 sender 为准，也不在这里重算几何：用**最后一次绘制帧**做判定
        // （视觉即所得）。重算会在动画中途与屏幕上的画面分叉。
        // 换算走「视口坐标 → 内容坐标」这一条路（只加一次偏移）。
        var viewportX = PointerViewportPosition();

        if (viewportX is not { } position)
        {
            return;
        }

        var hit = ResolveHitAtViewportX(position);

        if (hit >= 0 && hit < _models.Count)
        {
            TileClicked?.Invoke(this, _models[hit].EntryId);
        }
    }

    private void OnTileContextMenu(object sender, MouseButtonEventArgs e)
    {
        if (sender is Border { DataContext: DockTileModel { EntryId: var entryId } }
            && !entryId.StartsWith("entry:", StringComparison.Ordinal))
        {
            TileContextMenuRequested?.Invoke(this, entryId);
            // 应用磁贴已打开自己的菜单，不再冒泡出 Dock 的通用菜单。
            e.Handled = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        _pointerActive = true;

        // 目标位置先记录，插值交给帧循环——鼠标事件风暴不再每条都触发重排。
        // WPF 偶尔给出 NaN 坐标（正在布局），那就保持上一个目标。
        if (PointerContentPosition() is { } contentX)
        {
            _pointerPosition = contentX;
        }

        EnsureAnimating();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        NotifyPointerLeft();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);

        if (CanScroll)
        {
            _scroller.ScrollToHorizontalOffset(_scroller.HorizontalOffset - e.Delta);
            e.Handled = true;
        }
    }

    /// <summary>
    /// 指针在<strong>视口</strong>内的位置换算到内容坐标；读不到时为 null。
    /// </summary>
    /// <remarks>
    /// <strong>换算只有这一处，也只加一次偏移。</strong>
    /// <c>Mouse.GetPosition(_canvas)</c> 拿到的已经是内容坐标——画布是滚动内容的子元素，
    /// 它的坐标空间本身已经包含了滚动位移；再走一次 <see cref="ToContentX"/>
    /// 会把偏移加两遍。实测：滚动 120 DIP、视口位置 50 时算成 290（正确是 170），
    /// 表现为滚动后的点击、放大与拖拽插入位置整体偏移。
    /// </remarks>
    private double? PointerViewportPosition()
    {
        // 相对本控件（= 视口）取坐标，不相对画布。
        var position = Mouse.GetPosition(this);

        return double.IsNaN(position.X) ? null : position.X;
    }

    /// <summary>指针在滚动画布内容坐标系内的位置，已包含实际滚动变换。</summary>
    private double? PointerContentPosition()
    {
        // 画布自身的坐标变换已经反映 ScrollViewer 偏移；这里不能再额外加偏移。
        var position = Mouse.GetPosition(_canvas);

        return double.IsNaN(position.X) ? null : position.X;
    }

    /// <summary>
    /// 把<strong>视口内</strong>的 x 换算成内容坐标（加上当前滚动偏移）。
    /// </summary>
    /// <remarks>
    /// 输入必须是视口坐标。相对画布读到的位置已经是内容坐标，不要再经过这里——
    /// 那会把偏移加两遍（见 <see cref="PointerViewportPosition"/>）。
    /// </remarks>
    public double ToContentX(double viewportX) => viewportX + _scroller.HorizontalOffset;

    /// <summary>
    /// 用<strong>视口内</strong>的坐标解析命中（滚动后仍正确）。
    /// </summary>
    /// <remarks>
    /// 点击、悬停与拖拽插入都走这一条路，因此「只加一次偏移」这条性质
    /// 在测试里覆盖的就是运行时真正执行的代码，而不是另写一份等价逻辑。
    /// </remarks>
    public int ResolveHitAtViewportX(double viewportX) => ResolveHit(ToContentX(viewportX));

    /// <summary>滚动到指定横向偏移（DIP）。诊断与测试用。</summary>
    public void ScrollToHorizontalOffset(double offset) => _scroller.ScrollToHorizontalOffset(offset);

    /// <summary>当前横向滚动偏移（DIP）。诊断与测试用。</summary>
    public double HorizontalOffset => _scroller.HorizontalOffset;

    /// <summary>当前视口宽度（DIP）。诊断与测试用。</summary>
    public double ViewportWidth => _scroller.ViewportWidth;

    /// <summary>滚到最右端。诊断与测试用。</summary>
    public void ScrollToEnd() => _scroller.ScrollToRightEnd();

    private void EnsureAnimating()
    {
        if (IsVisible) _animationLoop.Start();
        else PaintFrame(CurrentPointerOrNull());
    }

    /// <summary>动画帧：整行追着指针连成一座小丘，全部到位后停帧。</summary>
    private bool OnFrame(double deltaSeconds)
    {
        var targetPointer = CurrentPointerOrNull();

        if (ThemeService.Current?.AnimationsEnabled == false)
        {
            PaintFrame(targetPointer);
            return true;
        }
        return AnimateFrame(targetPointer, deltaSeconds);
    }

    private void ResetHover()
    {
        _animationLoop.Stop();
        _pointerActive = false;
        _pointerPosition = double.NaN;
        PaintFrame(null);
    }

    /// <summary>
    /// 按给定指针位置绘制一帧，并把这一帧的几何缓存给命中使用。
    /// </summary>
    /// <remarks>
    /// 缓动由帧循环负责；这个方法只做「给定指针 → 几何 → 屏幕」这一步，
    /// 因此可以在测试里确定性地重放某一帧，验证点击与画面一致。
    /// </remarks>
    public void PaintFrame(double? pointerPosition)
    {
        // 即时绘制（停帧、动画关闭、指针归位）不走弹簧：清掉弹簧状态，
        // 下一次动画重新从当前实际值起步，避免从残留速度「弹」一下。
        ResetSprings();
        var length = DockMagnification.ComputeInto(
            _paintedGeometry, _iconSize, _spacing, _peak, pointerPosition);
        PaintGeometry(_paintedGeometry, length);
    }

    private bool AnimateFrame(double? pointerPosition, double deltaSeconds)
    {
        // 目标缩放出小丘曲线；中心这一步不算，交给 Layout 按缩放后的宽度重排。
        var targets = _targetGeometry;
        DockMagnification.ResolveScales(targets, _iconSize, _spacing, _peak, pointerPosition);
        var geometry = _paintedGeometry;
        var settled = true;

        for (var index = 0; index < targets.Length; index++)
        {
            var tile = _tiles[index];
            var currentScale = tile.RenderTransform is ScaleTransform transform ? transform.ScaleX : 1.0;
            var targetScale = targets[index].Scale;
            var nextScale = _scaleSprings[index].Advance(
                currentScale, targetScale, deltaSeconds, DockHoverScale.Frequency, .001);

            if (nextScale != targetScale)
            {
                settled = false;
            }

            geometry[index] = new TileGeometry(0, nextScale);
        }

        // 邻居让位与整行变宽都出自同一次累加：缩放是弹簧推进中的中间值，
        // 位置是它的纯函数，因此位置与缩放在动画中途也永远自洽。
        var length = DockMagnification.Layout(geometry, _iconSize, _spacing, _peak);
        PaintGeometry(geometry, length);
        return settled;
    }

    private void ResetSprings()
    {
        for (var index = 0; index < _scaleSprings.Length; index++)
        {
            _scaleSprings[index].Reset();
        }
    }

    /// <summary>
    /// 把这一帧的几何落到屏幕上：画布长度、缩放、z 序与位置全部按 <paramref name="geometry"/> 写。
    /// </summary>
    /// <param name="geometry">本帧几何（缩放与中心）。</param>
    /// <param name="length">本帧的内容总长，DIP；画布宽度每帧跟着它变，整条玻璃面板因此左右延伸。</param>
    private void PaintGeometry(TileGeometry[] geometry, double length)
    {
        // 画布宽度每帧重设：放大让整行变长，Dock 的玻璃条随之向两侧延伸，
        // 放大的图标因此不会压住邻居。窗口按内容自适应，尺寸链路会自动跟上。
        if (!double.IsNaN(length) && _canvas.Width != length) _canvas.Width = length;

        // z 序取绘制与命中共同的那一份：缩放大的在上，重叠处可见者即被点中者。
        var order = _paintOrder;
        Array.Sort(order, _paintOrderComparer);

        for (var rank = 0; rank < order.Length; rank++)
        {
            var index = order[rank];
            var tile = _tiles[index];
            var (center, scale) = geometry[index];

            // order 的第 0 项是「最上层」，而 ZIndex 越大越靠上——所以是**取反**赋值。
            // 早先写成 Panel.SetZIndex(tile, rank) 时，递增的 rank 把最小的磁贴放到了最上层，
            // 绘制层级与命中顺序恰好相反（重叠区「看见 A 点中 B」）。
            var zIndex = order.Length - rank;
            if (Panel.GetZIndex(tile) != zIndex) Panel.SetZIndex(tile, zIndex);

            if (tile.RenderTransform is ScaleTransform transform)
            {
                if (transform.ScaleX != scale) transform.ScaleX = scale;
                if (transform.ScaleY != scale) transform.ScaleY = scale;
            }

            // 位置每帧跟着重排：山丘下邻居要按缩放后的宽度让位，中心不再是常量。
            var left = center - (_iconSize / 2);
            if (!double.IsNaN(left) && Canvas.GetLeft(tile) != left) Canvas.SetLeft(tile, left);

            // 竖直方向贴着靠屏幕外缘的那一侧生长：贴底时向上长、顶置时向下长，
            // 薄玻璃条的厚度因此恒定（见 UpdateTileLayout）。缩放绕磁贴中心，
            // 所以贴底要保持「底边不动」上缘就得抬高 (1+scale)/2 个图标高，反之亦然。
            var half = _iconSize / 2;
            var top = _anchorAtTop
                ? _verticalPadding + (half * (scale - 1))
                : _canvas.Height - _verticalPadding - (half * (1 + scale));
            if (!double.IsNaN(top) && Canvas.GetTop(tile) != top) Canvas.SetTop(tile, top);
        }
    }

    private void UpdateTileLayout()
    {
        var count = _models.Count;
        if (_paintedGeometry.Length != count)
        {
            _paintedGeometry = new TileGeometry[count];
            _targetGeometry = new TileGeometry[count];
            _paintOrder = Enumerable.Range(0, count).ToArray();
            _scaleSprings = new DockSpring[count];
        }
        ResetSprings();
        _canvas.Width = DockMagnification.ComputeInto(_paintedGeometry, _iconSize, _spacing, _peak, null);
        _canvas.Height = RequiredThickness;
        // 一律贴着靠屏幕外缘的那一侧：静止时图标就落在薄玻璃条里，放大只朝屏幕内部长。
        // 因此这条画布（进而整条玻璃）的厚度与悬停无关，永远是 RequiredThickness。
        for (var index = 0; index < count; index++)
        {
            Canvas.SetLeft(_tiles[index], _paintedGeometry[index].Center - _iconSize / 2);
            Canvas.SetTop(_tiles[index], RestTileTop);
        }
        UpdateGroupDivider(_paintedGeometry);
        UpdateFades();
    }

    /// <summary>
    /// 把分隔线放在「应用磁贴」与「内置入口」两组的中间。
    /// </summary>
    /// <remarks>
    /// 只有两组都在时才显示。位置取两组相邻两枚磁贴槽位中心的中点——
    /// 与磁贴一样落在画布坐标里，因此滚动时跟随内容。
    /// </remarks>
    private void UpdateGroupDivider(TileGeometry[] geometry)
    {
        if (AppTileCount == 0 || AppTileCount >= geometry.Length)
        {
            _groupDivider.Visibility = Visibility.Collapsed;
            return;
        }

        var lastAppCenter = geometry[AppTileCount - 1].Center;
        var firstEntryCenter = geometry[AppTileCount].Center;

        Canvas.SetLeft(_groupDivider, (lastAppCenter + firstEntryCenter) / 2);
        // 跟随磁贴的静止上缘（贴底/贴顶不同），再落到图标竖直中线附近。
        Canvas.SetTop(_groupDivider, RestTileTop + (_iconSize * 0.15));
        _groupDivider.Height = _iconSize * 0.7;
        _groupDivider.Visibility = Visibility.Visible;

        // 分隔线不参与命中的重叠归属（它不可点击），层级压在磁贴之下即可。
        Panel.SetZIndex(_groupDivider, -1);
    }

    /// <summary>
    /// 按<strong>最后一次绘制帧</strong>解析指针命中的磁贴；没有命中返回 -1。
    /// </summary>
    /// <param name="pointerPosition">指针沿 Dock 轴的位置（画布坐标，DIP）。</param>
    public int ResolveHit(double pointerPosition)
        => _paintedGeometry.Length == 0
            ? -1
            : DockMagnification.HitTest(_paintedGeometry, _iconSize, pointerPosition);

    /// <summary>最后一次绘制帧的几何快照（诊断与测试用）。</summary>
    public IReadOnlyList<TileGeometry> PaintedGeometry => _paintedGeometry.ToArray();

    /// <summary>
    /// 最后一次绘制帧里每枚磁贴的<strong>实际</strong>绘制状态（读的是可视树上的真值）。
    /// </summary>
    /// <remarks>
    /// 刻意读 <c>Panel.GetZIndex</c> 与 <c>Canvas.GetLeft</c>，而不是把算出来的数组再报一遍：
    /// 「绘制层级与命中顺序相反」这个缺陷之所以能溜过测试，正是因为当时的断言核对的是
    /// 几何顺序数组（派生量），没有核对真正生效的层级。诊断与测试要读生效值。
    /// </remarks>
    public IReadOnlyList<PaintedTileState> PaintedTiles
    {
        get
        {
            var states = new List<PaintedTileState>(_tiles.Count);

            for (var index = 0; index < _tiles.Count; index++)
            {
                var tile = _tiles[index];
                var scale = tile.RenderTransform is ScaleTransform transform ? transform.ScaleX : 1.0;
                var entryId = index < _models.Count ? _models[index].EntryId : string.Empty;

                states.Add(new PaintedTileState(entryId, scale, Panel.GetZIndex(tile), Canvas.GetLeft(tile)));
            }

            return states;
        }
    }


    private double? CurrentPointerOrNull()
        => _pointerActive && !double.IsNaN(_pointerPosition) ? _pointerPosition : null;

    /// <summary>两端渐隐提示：可滚动且还没滚到头的一侧显示。</summary>
    private void UpdateFades()
    {
        var scrollable = CanScroll;

        _leadingFade.Visibility = scrollable && _scroller.HorizontalOffset > 1
            ? Visibility.Visible
            : Visibility.Collapsed;

        var maxOffset = Math.Max(0, _scroller.ExtentWidth - _scroller.ViewportWidth);
        _trailingFade.Visibility = scrollable && _scroller.HorizontalOffset < maxOffset - 1
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private static Border CreateFade(double direction)
    {
        var gradient = new LinearGradientBrush
        {
            StartPoint = new Point(direction, 0.5),
            EndPoint = new Point(1 - direction, 0.5),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x88, 0x00, 0x00, 0x00), 0),
                new GradientStop(Color.FromArgb(0x00, 0x00, 0x00, 0x00), 1),
            },
        };

        return new Border
        {
            Background = gradient,
            Width = 28,
            HorizontalAlignment = direction < 0.5 ? HorizontalAlignment.Left : HorizontalAlignment.Right,
            Visibility = Visibility.Collapsed,
            IsHitTestVisible = false,
        };
    }

    private static void Bind(FrameworkElement element, DependencyProperty property, object source, string path)
    {
        _ = element.SetBinding(property, new System.Windows.Data.Binding
        {
            Source = source,
            Path = new PropertyPath(path),
        });
    }
}
