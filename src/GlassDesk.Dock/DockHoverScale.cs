namespace GlassDesk.Dock;

/// <summary>Identical scale response for application tiles and the fixed Dock entries.</summary>
internal static class DockHoverScale
{
    internal static double Advance(double current, double target, double deltaSeconds)
    {
        var next = deltaSeconds <= 0 ? current
            : current + (target - current) * (1 - Math.Exp(-deltaSeconds / .075));
        return Math.Abs(target - next) <= .001 ? target : next;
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
