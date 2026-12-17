namespace GlassDesk.Dock;

/// <summary>Identical scale response for application tiles and the fixed Dock entries.</summary>
internal static class DockHoverScale
{
    /// <summary>
    /// 缩放与沿轴位置共用的时间常数（秒）。
    /// </summary>
    /// <remarks>
    /// 两者必须一致：放大时整行同时在伸缩，缩放先到、位置后到（或反过来）都会看出
    /// 「图标长好了整条栏还在挪」。取值偏大是有意的：指数逼近在起点速度最高，
    /// 时间常数太小就像一步到位（实测观感是「生硬、发飘」），
    /// 这里让它走得更从容一些，动作才显得大气。
    /// </remarks>
    private const double TimeConstant = .1;

    internal static double Advance(double current, double target, double deltaSeconds)
    {
        var next = deltaSeconds <= 0 ? current
            : current + (target - current) * (1 - Math.Exp(-deltaSeconds / TimeConstant));
        return Math.Abs(target - next) <= .001 ? target : next;
    }

    /// <summary>
    /// Frame-rate independent easing for a tile's position along the Dock axis (DIP).
    /// </summary>
    /// <remarks>
    /// 「推开邻居」排布下整行会随指针伸缩，磁贴中心每一帧都在移动。这里用与缩放相同的
    /// 指数逼近（同一时间常数），所以位置与缩放同步到位；结算容差取像素量级（.5 DIP）
    /// 而不是缩放空间的 .001，否则中心永远差最后一丁点、动画永远停不下来。
    /// 把中心也做缓动还顺带抹平了「指针跨过两枚磁贴中点时峰值归属切换」带来的目标跳变。
    /// </remarks>
    internal static double AdvanceCenter(double current, double target, double deltaSeconds)
    {
        var next = deltaSeconds <= 0 ? current
            : current + (target - current) * (1 - Math.Exp(-deltaSeconds / TimeConstant));
        return Math.Abs(target - next) <= .5 ? target : next;
    }

    /// <summary>
    /// Frame-rate independent easing for the auto-hide slide (pixel space).
    /// </summary>
    /// <remarks>
    /// The slide used to advance by a fixed fraction per timer tick, so a late tick
    /// (loaded machine, coarse timer) made the dock travel slower than intended on the
    /// same hardware. This is the same exponential approach as the hover scale, with a
    /// slightly longer time constant so the panel reads as a deliberate slide rather
    /// than a pop, and a pixel-scale settle tolerance instead of the scale-space one.
    /// </remarks>
    internal static double AdvanceSlide(double current, double target, double deltaSeconds)
    {
        var next = deltaSeconds <= 0 ? current
            : current + (target - current) * (1 - Math.Exp(-deltaSeconds / .09));
        return Math.Abs(target - next) <= .5 ? target : next;
    }
}
