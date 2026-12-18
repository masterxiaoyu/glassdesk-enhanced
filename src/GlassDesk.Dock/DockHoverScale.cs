namespace GlassDesk.Dock;

/// <summary>Dock 放大动画的缓动常数：整行「撑开—收回」与自动隐藏滑出共用。</summary>
internal static class DockHoverScale
{
    /// <summary>
    /// 磁贴缩放与沿轴位置共用的弹簧角频率（rad/s）。
    /// </summary>
    /// <remarks>
    /// 用<strong>临界阻尼弹簧</strong>而不是指数逼近：指数逼近在第一帧就以最高速度起步，
    /// 读起来是「啪」地一下弹开——就是「生硬」。弹簧从静止起步、平滑加速再减速，
    /// 整条栏像被手推开一样从容撑开。
    /// 缩放与位置共用同一频率：位置的位移是整行缩放变化的线性叠加，函数形状相同，
    /// 因此两者严格同步到位，不会出现「图标长好了整条栏还在挪」。
    /// </remarks>
    internal const double Frequency = 16;

    /// <summary>
    /// Frame-rate independent easing for the auto-hide slide (pixel space).
    /// </summary>
    /// <remarks>
    /// The slide used to advance by a fixed fraction per timer tick, so a late tick
    /// (loaded machine, coarse timer) made the dock travel slower than intended on the
    /// same hardware. This is an exponential approach with a pixel-scale settle
    /// tolerance, so the panel reads as a deliberate slide rather than a pop.
    /// </remarks>
    internal static double AdvanceSlide(double current, double target, double deltaSeconds)
    {
        var next = deltaSeconds <= 0 ? current
            : current + (target - current) * (1 - Math.Exp(-deltaSeconds / .09));
        return Math.Abs(target - next) <= .5 ? target : next;
    }
}

/// <summary>
/// 临界阻尼弹簧：从静止起步，单调逼近目标，不过冲。
/// </summary>
/// <remarks>
/// 用二阶弹簧的解析解逐帧推进（而不是「每帧移动剩余距离的固定比例」），
/// 因此与帧率无关，且起步速度为零——这正是消除「生硬」的关键。
/// 位移与速度都衰减到位后吸附到目标值，调用方据此判定动画结束、停掉帧循环。
/// </remarks>
internal struct DockSpring
{
    private double _value;
    private double _velocity;
    private bool _active;

    /// <summary>
    /// 推进一步。首次调用用 <paramref name="current"/> 作为起点（速度为零），
    /// 之后状态由弹簧自身保持，<paramref name="current"/> 不再参与。
    /// </summary>
    public double Advance(double current, double target, double deltaSeconds, double frequency, double settleTolerance)
    {
        if (!_active)
        {
            _value = current;
            _velocity = 0;
            _active = true;
        }

        if (deltaSeconds > 0)
        {
            var displacement = _value - target;
            var decay = Math.Exp(-frequency * deltaSeconds);
            var impulse = _velocity + frequency * displacement;
            _value = target + decay * (displacement + impulse * deltaSeconds);
            _velocity = decay * (_velocity - frequency * impulse * deltaSeconds);
        }

        if (Math.Abs(target - _value) <= settleTolerance && Math.Abs(_velocity) <= settleTolerance * frequency * 2)
        {
            _value = target;
            _velocity = 0;
        }

        return _value;
    }

    /// <summary>丢弃状态，下一次 <see cref="Advance"/> 重新从传入的当前值起步。</summary>
    public void Reset()
    {
        _value = 0;
        _velocity = 0;
        _active = false;
    }
}
