using System.ComponentModel;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using GlassDesk.Platform;
using GlassDesk.Platform.Displays;

namespace GlassDesk.UI.Controls;

/// <summary>
/// A separate, non-activating window casts the glass shadow without extending the
/// input area of the glass itself. The complete glass interior is cut out of its drawing.
/// </summary>
public sealed class GlassShadow : IDisposable
{
    private const double Padding = 42;
    /// <summary>内容尺寸动画停帧后，再等这么久就补一帧全质量投影。</summary>
    private const int TransientSettleDelayMilliseconds = 140;
    private readonly GlassWindow _owner;
    private readonly Window _window;
    private readonly ShadowDrawing _drawing = new();
    private readonly List<DependencyPropertyDescriptor> _descriptors = [];
    private HwndSource? _ownerSource;
    private DispatcherOperation? _pendingUpdate;
    private DispatcherTimer? _qualityTimer;
    private bool _disposed;
    private bool _updating;
    private bool _inputTransparent;
    private CaptureExclusionSession? _captureExclusion = null;
    private DependencyPropertyDescriptor? _opacityDescriptor;
    private Rect? _transitionPanel;
    private double _transitionRadius;
    private double _transitionStrength = 1;
    private bool _transitionTransient;
    private int _ownerPixelWidth, _ownerPixelHeight, _paddingLeftPixels, _paddingTopPixels;
    private double _ownerScale, _shadowScale;
    private Size _shadowSize;

    public GlassShadow(GlassWindow owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        _owner = owner;
        _window = new Window
        {
            Title = "GlassDesk ambient shadow",
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Focusable = false,
            IsHitTestVisible = false,
            SizeToContent = SizeToContent.Manual,
            Content = _drawing,
            Width = 1,
            Height = 1,
        };
        _window.SourceInitialized += OnShadowSourceInitialized;
        _window.DpiChanged += OnShadowDpiChanged;
        _owner.SourceInitialized += OnOwnerSourceInitialized;
        _owner.LocationChanged += OnOwnerChanged;
        _owner.SizeChanged += OnOwnerSizeChanged;
        _owner.StateChanged += OnOwnerChanged;
        _owner.IsVisibleChanged += OnOwnerVisibilityChanged;
        _owner.Activated += OnOwnerChanged;
        _owner.Deactivated += OnOwnerChanged;
        _owner.Closed += OnOwnerClosed;
        LiquidGlassDebugState.CompositionChanged += OnCompositionChanged;
        _drawing.SetAppearance(LiquidGlassDebugState.View, LiquidGlassDebugState.FinishingParameters);
        Observe(Window.TopmostProperty);
        _opacityDescriptor = DependencyPropertyDescriptor.FromProperty(UIElement.OpacityProperty, typeof(GlassWindow));
        _opacityDescriptor?.AddValueChanged(_owner, OnOwnerOpacityChanged);
        Observe(GlassWindow.PanelCornerRadiusProperty);
        Observe(GlassWindow.ChromeInsetProperty);
        InstallOwnerHook();
        Update();
    }

    /// <summary>The independent shadow handle, or zero before creation and after disposal.</summary>
    public nint Handle => _disposed ? 0 : new WindowInteropHelper(_window).Handle;

    public bool IsVisible => !_disposed && _window.IsVisible;

    internal void SetTransitionShape(Rect? panelBounds, double radius, double strength = 1, bool transient = false)
    {
        if (_disposed) return;
        _transitionPanel = panelBounds;
        _transitionRadius = double.IsFinite(radius) ? Math.Max(0, radius) : 0;
        _transitionStrength = double.IsFinite(strength) ? Math.Clamp(strength, 0, 1) : 1;
        _window.Opacity = _owner.Opacity * _transitionStrength;
        // Sliding content does not move the fixed owner HWND, so no owner-change
        // event will reconcile a zero-opacity shadow. Hide its HWND explicitly;
        // a visible transparent shadow still blocks safe desktop sampling.
        if (_transitionStrength <= 0)
        {
            _transitionTransient = false;
            _qualityTimer?.Stop();
            Hide();
            return;
        }
        // Dock 悬停放大时内容宽度逐帧在变，投影几何也就逐帧重算：全质量是四组共
        // 一百多层超椭圆，每帧重建会明显拖慢整条栏。动画期间只画低阶轮廓，停帧后
        // 再由定时器补一帧全质量——静止状态看到的仍然是原来那一份投影。
        _transitionTransient = transient;
        if (transient) RestartQualityTimer();
        else _qualityTimer?.Stop();
        if (!_window.IsVisible) Update();
        else UpdatePanelGeometry();
    }

    /// <summary>每次内容尺寸变化都续期；连续动画期间不会触发，停帧 140ms 后补全质量。</summary>
    private void RestartQualityTimer()
    {
        if (_qualityTimer is null)
        {
            _qualityTimer = new DispatcherTimer(DispatcherPriority.Background, _owner.Dispatcher)
            { Interval = TimeSpan.FromMilliseconds(TransientSettleDelayMilliseconds) };
            _qualityTimer.Tick += (_, _) => SettleTransitionQuality();
        }
        _qualityTimer.Stop();
        _qualityTimer.Start();
    }

    private void SettleTransitionQuality()
    {
        _qualityTimer?.Stop();
        if (_disposed || !_transitionTransient) return;
        _transitionTransient = false;
        if (_window.IsVisible) UpdatePanelGeometry();
    }

    /// <summary>Synchronizes visibility, physical position, DPI, geometry, opacity, and Z order.</summary>
    public void Update()
    {
        if (_disposed || _updating || _owner.Dispatcher.HasShutdownStarted) return;
        _owner.Dispatcher.VerifyAccess();
        _updating = true;
        try
        {
            var ownerHandle = new WindowInteropHelper(_owner).Handle;
            if (!_owner.IsVisible || _owner.WindowState == WindowState.Minimized || _owner.Opacity <= 0 || _transitionStrength <= 0
                || !WindowShadowStyles.IsOwnerVisible(ownerHandle)
                || DisplayService.GetWindowPixelBounds(ownerHandle) is not { Width: > 0, Height: > 0 } bounds)
            {
                Hide();
                return;
            }

            var session = _owner.PrimaryDisplaySession;
            if (session is { IsAvailable: false })
            {
                Hide();
                return;
            }

            var display = session?.Display ?? DisplayService.Primary();
            if (display is null || !Contains(display.Bounds, bounds))
            {
                Hide();
                return;
            }

            var ownerScale = display.Dpi / 96.0;
            var paddingPixels = (int)Math.Ceiling(Padding * ownerScale);
            var expandedShadowBounds = new PixelRect(bounds.X - paddingPixels, bounds.Y - paddingPixels,
                bounds.Width + paddingPixels * 2, bounds.Height + paddingPixels * 2);
            var shadowBounds = session?.ClipToPrimaryBounds(expandedShadowBounds) ?? Clip(expandedShadowBounds, display.Bounds);
            if (shadowBounds.Width <= 0 || shadowBounds.Height <= 0)
            {
                Hide();
                return;
            }
            var handle = new WindowInteropHelper(_window).EnsureHandle();
            if (!_inputTransparent || !WindowShadowStyles.PositionBehind(handle, ownerHandle, shadowBounds))
            {
                Hide();
                return;
            }

            // Use the SHADOW's actual scale after its monitor transition has settled. This
            // window is clipped to the process Primary Monitor and uses its fixed DPI.
            _ownerPixelWidth = bounds.Width;
            _ownerPixelHeight = bounds.Height;
            _paddingLeftPixels = bounds.X - shadowBounds.X;
            _paddingTopPixels = bounds.Y - shadowBounds.Y;
            _ownerScale = ownerScale;
            _shadowScale = Math.Max(.01, display.Dpi / 96.0);
            _shadowSize = new Size(shadowBounds.Width / _shadowScale, shadowBounds.Height / _shadowScale);
            UpdatePanelGeometry();
            _window.Opacity = _owner.Opacity * _transitionStrength;
            if (!_window.IsVisible)
            {
                _window.Show();
                // Show() may restore WPF's remembered rectangle or Z order. Settle both again
                // in the same dispatcher turn before painting the first shadow frame.
                if (!WindowShadowStyles.PositionBehind(handle, ownerHandle, shadowBounds)) Hide();
            }
        }
        finally
        {
            _updating = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _owner.Dispatcher.VerifyAccess();
        _disposed = true;
        _pendingUpdate?.Abort();
        _pendingUpdate = null;
        _qualityTimer?.Stop();
        _qualityTimer = null;
        _owner.SourceInitialized -= OnOwnerSourceInitialized;
        _owner.LocationChanged -= OnOwnerChanged;
        _owner.SizeChanged -= OnOwnerSizeChanged;
        _owner.StateChanged -= OnOwnerChanged;
        _owner.IsVisibleChanged -= OnOwnerVisibilityChanged;
        _owner.Activated -= OnOwnerChanged;
        _owner.Deactivated -= OnOwnerChanged;
        _owner.Closed -= OnOwnerClosed;
        LiquidGlassDebugState.CompositionChanged -= OnCompositionChanged;
        foreach (var descriptor in _descriptors) descriptor.RemoveValueChanged(_owner, OnOwnerChanged);
        _descriptors.Clear();
        _opacityDescriptor?.RemoveValueChanged(_owner, OnOwnerOpacityChanged);
        _opacityDescriptor = null;
        if (_ownerSource is { IsDisposed: false }) _ownerSource.RemoveHook(OnOwnerMessage);
        _ownerSource = null;
        _window.SourceInitialized -= OnShadowSourceInitialized;
        _window.DpiChanged -= OnShadowDpiChanged;
        var handle = new WindowInteropHelper(_window).Handle;
        _captureExclusion?.Dispose();
        CaptureExclusionSession.Forget(handle);
        _window.Close();
    }

    private static bool Contains(PixelRect bounds, PixelRect rect) =>
        rect.Width > 0 && rect.Height > 0 && rect.X >= bounds.X && rect.Y >= bounds.Y
        && rect.Right <= bounds.Right && rect.Bottom <= bounds.Bottom;

    private static PixelRect Clip(PixelRect rect, PixelRect bounds)
    {
        var left = Math.Max(rect.X, bounds.X);
        var top = Math.Max(rect.Y, bounds.Y);
        var right = Math.Min(rect.Right, bounds.Right);
        var bottom = Math.Min(rect.Bottom, bounds.Bottom);
        return right <= left || bottom <= top
            ? new PixelRect(Math.Clamp(left, bounds.X, bounds.Right), Math.Clamp(top, bounds.Y, bounds.Bottom), 0, 0)
            : new PixelRect(left, top, right - left, bottom - top);
    }

    private void Hide()
    {
        if (_window.IsVisible) _window.Hide();
        // Drop the large layered shadow backing surface while it is not displayed.
        _window.Width = 1; _window.Height = 1;
    }

    private void Observe(DependencyProperty property)
    {
        if (DependencyPropertyDescriptor.FromProperty(property, typeof(GlassWindow)) is not { } descriptor) return;
        descriptor.AddValueChanged(_owner, OnOwnerChanged);
        _descriptors.Add(descriptor);
    }

    private void InstallOwnerHook()
    {
        if (_ownerSource is not null || PresentationSource.FromVisual(_owner) is not HwndSource source) return;
        _ownerSource = source;
        source.AddHook(OnOwnerMessage);
    }

    private void QueueUpdate()
    {
        if (_disposed || _owner.Dispatcher.HasShutdownStarted || _pendingUpdate?.Status == DispatcherOperationStatus.Pending) return;
        _pendingUpdate = _owner.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(() =>
        {
            _pendingUpdate = null;
            Update();
        }));
    }

    private nint OnOwnerMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        // Native placement and topmost changes need this too: not every Z-order operation
        // changes WPF's Left/Top or raises LocationChanged. Never consume the owner's message.
        if (message is 0x0047 or 0x0018 or 0x02E0 or 0x007E) QueueUpdate();
        return 0;
    }

    private void OnShadowSourceInitialized(object? sender, EventArgs e)
    {
        var handle = new WindowInteropHelper(_window).Handle;
        _inputTransparent = WindowShadowStyles.MakeInputTransparent(handle);
        // Independent candidate only: retain visible shadow in external captures.
    }

    private void OnOwnerSourceInitialized(object? sender, EventArgs e)
    {
        InstallOwnerHook();
        QueueUpdate();
    }

    private void OnShadowDpiChanged(object sender, DpiChangedEventArgs e) => QueueUpdate();
    private void OnOwnerChanged(object? sender, EventArgs e) => Update();
    private void OnOwnerSizeChanged(object sender, SizeChangedEventArgs e) => Update();
    private void OnOwnerVisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => Update();
    private void OnOwnerClosed(object? sender, EventArgs e) => Dispose();

    private void OnCompositionChanged(object? sender, EventArgs e)
    {
        if (_disposed || _owner.Dispatcher.HasShutdownStarted) return;
        void UpdateComposition() => _drawing.SetAppearance(
            LiquidGlassDebugState.View, LiquidGlassDebugState.FinishingParameters);
        if (_owner.Dispatcher.CheckAccess()) UpdateComposition();
        else _owner.Dispatcher.BeginInvoke(DispatcherPriority.Render, new Action(UpdateComposition));
    }

    private void OnOwnerOpacityChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        if (!_owner.IsVisible || _owner.WindowState == WindowState.Minimized || _owner.Opacity <= 0)
        {
            Hide();
            return;
        }

        if (!_window.IsVisible)
        {
            Update();
            return;
        }

        _window.Opacity = _owner.Opacity * _transitionStrength;
    }

    private void UpdatePanelGeometry()
    {
        if (_ownerScale <= 0 || _shadowScale <= 0 || _shadowSize.Width <= 0 || _shadowSize.Height <= 0) return;
        var inset = _owner.ChromeInset;
        Rect panel;
        double radius;
        if (_transitionPanel is { } transition)
        {
            panel = new Rect(
                (_paddingLeftPixels + (inset.Left + transition.X) * _ownerScale) / _shadowScale,
                (_paddingTopPixels + (inset.Top + transition.Y) * _ownerScale) / _shadowScale,
                Math.Max(0, transition.Width * _ownerScale / _shadowScale),
                Math.Max(0, transition.Height * _ownerScale / _shadowScale));
            radius = _transitionRadius * _ownerScale / _shadowScale;
        }
        else
        {
            panel = new Rect(
                (_paddingLeftPixels + inset.Left * _ownerScale) / _shadowScale,
                (_paddingTopPixels + inset.Top * _ownerScale) / _shadowScale,
                Math.Max(0, _ownerPixelWidth - (inset.Left + inset.Right) * _ownerScale) / _shadowScale,
                Math.Max(0, _ownerPixelHeight - (inset.Top + inset.Bottom) * _ownerScale) / _shadowScale);
            var corners = _owner.PanelCornerRadius;
            radius = Math.Max(Math.Max(corners.TopLeft, corners.TopRight), Math.Max(corners.BottomLeft, corners.BottomRight))
                * _ownerScale / _shadowScale;
        }

        _drawing.SetCompactShape(_transitionPanel is not null && _owner.UsesSquirclePanelGeometry);
        _drawing.SetGeometry(_owner, panel, radius, _shadowSize, _ownerScale / _shadowScale, _transitionTransient);
    }

    private sealed class ShadowDrawing : FrameworkElement
    {
        /// <summary>静止时的嵌套轮廓层数：这一份才是最终观感。</summary>
        private const int Steps = 32;
        /// <summary>内容尺寸动画中途的层数。总和不变，只是轮廓更粗。</summary>
        private const int TransientSteps = 8;
        private GlassWindow? _owner;
        private Rect _panel;
        private double _radius;
        private Size _size;
        private double _scale = 1;
        private DrawingGroup? _drawing;
        private bool _compactShape;
        private bool _transient;
        private LiquidGlassDebugView _view;
        private LiquidGlassFinishingParameters _finishingParameters = LiquidGlassFinishingParameters.Default;

        internal void SetGeometry(GlassWindow owner, Rect panel, double radius, Size size, double scale, bool transient)
        {
            if (ReferenceEquals(_owner, owner) && _panel == panel && _radius == radius && _size == size
                && _scale == scale && _transient == transient) return;
            _owner = owner;
            _panel = panel;
            _radius = radius;
            _size = size;
            _scale = scale;
            _transient = transient;
            _drawing = null;
            InvalidateVisual();
        }

        internal void SetCompactShape(bool compact)
        {
            if (_compactShape == compact) return;
            _compactShape = compact;
            _drawing = null;
            InvalidateVisual();
        }

        internal void SetAppearance(LiquidGlassDebugView view, LiquidGlassFinishingParameters parameters)
        {
            parameters = parameters.Normalize();
            if (_view == view && _finishingParameters == parameters) return;
            _view = view;
            _finishingParameters = parameters;
            _drawing = null;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            if (_panel.Width <= 0 || _panel.Height <= 0 || _size.Width <= 0 || _size.Height <= 0) return;
            if (_drawing is null)
            {
                _drawing = new DrawingGroup();
                using (var context = _drawing.Open())
                {
                    var outside = new CombinedGeometry(GeometryCombineMode.Exclude,
                        new RectangleGeometry(new Rect(_size)), CreatePanel(_panel, _radius));
                    outside.Freeze();
                    context.PushClip(outside);
                    if (LiquidGlassFinishComposer.IncludesBaselineShadow(_view))
                    {
                        // Keep the pre-Chapter-08 shadow as the zero-addition fallback so
                        // Tint=0 and Shadow=0 reproduce the established Chapter 07 look.
                        DrawSoftShadow(context, 34 * _scale, 8 * _scale, .15,
                            Color.FromRgb(18, 24, 36));
                        DrawSoftShadow(context, 10 * _scale, 2 * _scale, .10,
                            Color.FromRgb(18, 24, 36));
                    }
                    var (ambient, contact) = LiquidGlassFinishComposer.ShadowSelection(_view);
                    if (ambient && _finishingParameters.AmbientShadowOpacity > 0)
                        DrawSoftShadow(context,
                            _finishingParameters.AmbientShadowExtentDip * _scale,
                            _finishingParameters.AmbientShadowOffsetDip * _scale,
                            _finishingParameters.AmbientShadowOpacity,
                            Color.FromRgb(18, 24, 36));
                    if (contact && _finishingParameters.ContactShadowOpacity > 0)
                        DrawSoftShadow(context,
                            _finishingParameters.ContactShadowExtentDip * _scale,
                            _finishingParameters.ContactShadowOffsetDip * _scale,
                            _finishingParameters.ContactShadowOpacity,
                            Color.FromRgb(12, 17, 27));
                    context.Pop();
                }
                _drawing.Freeze();
            }

            drawingContext.DrawDrawing(_drawing);
        }

        private void DrawSoftShadow(DrawingContext context, double extent, double offset, double opacity, Color color)
        {
            // 内容尺寸动画中途用低阶轮廓：整条栏正在滑动，少一半以上的嵌套层看不出来，
            // 却把这一帧要新建的超椭圆几何砍到四分之一。停帧后定时器会补一帧全质量。
            var steps = _transient ? TransientSteps : Steps;
            for (var step = steps; step >= 1; step--)
            {
                var distance = extent * step / steps;
                var previous = extent * (step - 1) / steps;
                // Nested translucent contours integrate the Gaussian falloff without an
                // opaque source shape or an effect that could spill back into the glass.
                var alpha = opacity * (Math.Exp(-4.5 * previous * previous / (extent * extent))
                    - Math.Exp(-4.5 * distance * distance / (extent * extent)));
                var shape = _panel;
                shape.Offset(0, offset);
                shape.Inflate(distance, distance);
                var brush = new SolidColorBrush(color) { Opacity = alpha };
                brush.Freeze();
                context.DrawGeometry(brush, null, CreatePanel(shape, _radius + distance));
            }
        }

        private Geometry CreatePanel(Rect bounds, double radius) => _compactShape
            ? SquircleGlassGeometry.CreateCompact(bounds, radius)
            : _owner?.CreateGlassPanelGeometry(bounds, radius) ?? SquircleGlassGeometry.Create(bounds, radius);
    }
}
