namespace GlassDesk.Dock;

/// <summary>一枚磁贴在 Dock 轴向上的瞬时几何。</summary>
/// <param name="Center">磁贴中心沿 Dock 轴的位置（DIP，内容坐标系）。</param>
/// <param name="Scale">当前缩放。1 = 不放大。</param>
public readonly record struct TileGeometry(double Center, double Scale);

/// <summary>
/// 放大动画的几何计算——绘制与命中共用的唯一来源（D-05）。
/// </summary>
/// <remarks>
/// <para>
/// <b>小山丘。</b>指针压住的那一枚最高，左右邻居按到指针的距离平滑递减，
/// 若干枚一起连成一座小丘。放大后的磁贴变宽，右侧的磁贴按缩放后的宽度依次让位，
/// 整行长度随放大实时增长——就是 macOS 程序坞的观感。
/// </para>
///
/// <para>
/// <b>视觉即所得。</b>命中判定使用与绘制<strong>同一份</strong>几何结果
/// （<see cref="Compute"/> 的输出同时喂绘制与 <see cref="HitTest"/>）。
/// 动画过程中两者也保持一致：几何是「当前指针位置」的纯函数，
/// 每一帧绘制与命中都用同一帧的计算结果。
/// </para>
///
/// <para>
/// 所有坐标沿 Dock 轴向（横排 Dock 是 X，竖排是 Y），单位 DIP。
/// 与垂直轴无关——垂直方向的放大膨胀由容器预留的厚度承担
/// （见 <see cref="RequiredThickness"/>）。
/// </para>
/// </remarks>
public static class DockMagnification
{
    /// <summary>
    /// 缩放衰减在指针两侧覆盖的节距数。2.5 表示指针正对某枚时，左右各一枚明显抬高、
    /// 第二枚轻轻跟上，合起来是一座小丘（不是一根孤立的尖峰）。
    /// </summary>
    private const double FalloffRadiusInPitches = 2.5;

    /// <summary>
    /// 计算每个磁贴的瞬时几何。返回的中心已含两端预留（见 <see cref="EndPadding"/>），
    /// 因此可直接当作画布坐标用于摆放与命中。
    /// </summary>
    /// <param name="count">磁贴数量。</param>
    /// <param name="iconSize">未放大图标边长，DIP。</param>
    /// <param name="spacing">图标间距，DIP。</param>
    /// <param name="peak">放大峰值倍数（D-17）。1 表示不放大。</param>
    /// <param name="pointerPosition">指针沿 Dock 轴的位置（画布坐标，DIP）；指针不在栏上时传 null。</param>
    public static TileGeometry[] Compute(
        int count,
        double iconSize,
        double spacing,
        double peak,
        double? pointerPosition)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var geometry = new TileGeometry[count];
        _ = ComputeInto(geometry, iconSize, spacing, peak, pointerPosition);
        return geometry;
    }

    /// <summary>
    /// <see cref="Compute"/> 的就地版本，额外返回这一帧需要的<strong>内容总长</strong>。
    /// </summary>
    /// <remarks>
    /// 先按指针位置定每枚的缩放，再从左往右按缩放后的宽度累加中心——让位排布就是这个累加的结果。
    /// 两遍都在传入的 <see cref="Span{T}"/> 上做，不产生新分配：帧循环里每帧都要调。
    /// </remarks>
    internal static double ComputeInto(Span<TileGeometry> geometry, double iconSize, double spacing,
        double peak, double? pointerPosition)
    {
        ResolveScales(geometry, iconSize, spacing, peak, pointerPosition);
        return Layout(geometry, iconSize, spacing, peak);
    }

    /// <summary>
    /// 按指针位置决定每一枚的缩放（小山丘曲线），中心暂时留空、交给 <see cref="Layout"/> 排。
    /// </summary>
    /// <remarks>
    /// 距离以<strong>静止槽位</strong>（<see cref="SlotCenter"/>）为基准：传入的指针位置是
    /// 静止布局里的坐标，与它比较的槽位就不能随让位漂移——否则放大本身会改变「谁在指针下」，
    /// 出现指针指着 A、最高那枚却跳到 B 的自激。
    /// </remarks>
    internal static void ResolveScales(Span<TileGeometry> geometry, double iconSize, double spacing,
        double peak, double? pointerPosition)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iconSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(spacing, 0);
        ArgumentOutOfRangeException.ThrowIfLessThan(peak, 1);

        for (var index = 0; index < geometry.Length; index++)
        {
            var scale = 1.0;

            if (pointerPosition is { } pointer)
            {
                var distance = Math.Abs(pointer - SlotCenter(index, iconSize, spacing, peak));
                scale = 1 + ((peak - 1) * Falloff(distance, iconSize, spacing));
            }

            geometry[index] = new TileGeometry(0, scale);
        }
    }

    /// <summary>
    /// 把已经定好的缩放排成一行：从左往右按缩放后的宽度累加中心，邻居因此让位；
    /// 返回这一帧的内容总长（DIP）。
    /// </summary>
    /// <remarks>
    /// 缩放是入参（可以是弹簧推进中的中间值），排布是它的纯函数——因此画布宽度、
    /// 邻居位置与绘制出的缩放永远自洽，不需要再单独给位置做一套缓动。
    /// </remarks>
    internal static double Layout(Span<TileGeometry> geometry, double iconSize, double spacing, double peak)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iconSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(spacing, 0);
        ArgumentOutOfRangeException.ThrowIfLessThan(peak, 1);

        if (geometry.Length == 0)
        {
            return 0;
        }

        var padding = EndPadding(iconSize, peak);
        var cursor = padding;

        for (var index = 0; index < geometry.Length; index++)
        {
            var scale = geometry[index].Scale;
            var scaledSize = iconSize * scale;
            geometry[index] = new TileGeometry(cursor + (scaledSize / 2), scale);
            cursor += scaledSize + spacing;
        }

        // 末枚之后再补一份对称预留：不放大时总长恰好等于 RequiredLength。
        return cursor - spacing + padding;
    }

    internal static int CompareDrawOrder(TileGeometry[] geometry, int left, int right)
    {
        var scaleOrder = geometry[right].Scale.CompareTo(geometry[left].Scale);
        return scaleOrder != 0 ? scaleOrder : left.CompareTo(right);
    }

    /// <summary>
    /// 绘制与命中<strong>共用</strong>的 z 序：缩放大的在上，同缩放时按索引。
    /// </summary>
    /// <remarks>
    /// 绘制侧拿它设 <c>Panel.ZIndex</c>，命中侧按同一顺序找第一个接住指针的磁贴。
    /// 两边共用这个函数，而不是各自写一遍排序——「看见谁就点中谁」才是结构上成立的，
    /// 而不是靠两处约定一致。
    /// </remarks>
    public static int[] TopToBottomOrder(TileGeometry[] geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        var order = Enumerable.Range(0, geometry.Length).ToArray();
        Array.Sort(order, Comparer<int>.Create((left, right) => CompareDrawOrder(geometry, left, right)));
        return order;
    }

    /// <summary>
    /// 命中测试：指针落在哪枚磁贴上（视觉即所得）。
    /// </summary>
    /// <remarks>
    /// 按 <see cref="TopToBottomOrder"/> 的顺序找第一个包含指针的磁贴。
    /// <paramref name="geometry"/> 必须是<strong>最后一次实际绘制</strong>的那一份
    /// （<c>DockTileStrip</c> 缓存绘制帧正是为此）——拿即时指针位置重算一份新的，
    /// 会在动画中途与屏幕上的画面分叉，出现「看见 A 点中 B」。
    /// 没有任何磁贴接住指针（落在磁贴之间的空档上）返回 -1。
    /// </remarks>
    public static int HitTest(TileGeometry[] geometry, double iconSize, double pointerPosition)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        foreach (var index in TopToBottomOrder(geometry))
        {
            var (center, scale) = geometry[index];
            var half = iconSize * scale / 2;

            if (pointerPosition >= center - half && pointerPosition < center + half)
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>
    /// 缩放衰减曲线：距离 0 处取 1（全额放大），<see cref="FalloffRadiusInPitches"/> 个节距外平滑归零。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 用余弦钟形而不是线性三角：衰减平滑，相邻磁贴之间不会出现折角，动画读起来是一座圆丘。
    /// 影响半径是「节距 × 覆盖节距数」——指针正对某枚时，紧邻那枚回到半程、次邻几乎回到原状。
    /// </para>
    /// <para>
    /// 公开给内置入口（启动台/此电脑/桌面图标/回收站）复用：它们不是磁贴条里的磁贴，
    /// 但必须与磁贴走向<strong>同一条</strong>曲线，整条 Dock 才是一屏连续的起伏
    /// 而不是「进到哪枚，哪枚整枚跳到最大」。
    /// </para>
    /// </remarks>
    public static double Falloff(double distance, double iconSize, double spacing)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iconSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(spacing, 0);

        var radius = (iconSize + spacing) * FalloffRadiusInPitches;

        if (distance >= radius)
        {
            return 0;
        }

        var t = distance / radius;
        return 0.5 * (1 + Math.Cos(t * Math.PI));
    }

    /// <summary>
    /// 沿 Dock 轴两端的预留量（DIP）：峰值放大时首尾磁贴各向外膨胀这么多。
    /// </summary>
    /// <remarks>
    /// 槽位中心把这份余量让在两端，首末磁贴放大后恰好贴到画布边缘，不会被容器切掉一条边。
    /// </remarks>
    public static double EndPadding(double iconSize, double peak)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iconSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(peak, 1);

        return (peak - 1) * iconSize / 2;
    }

    /// <summary>
    /// 一行磁贴<strong>不放大</strong>时需要的总长度（沿 Dock 轴，DIP）。
    /// </summary>
    /// <remarks>
    /// 等于「未放大总长 + 两端预留」。放大后整行长于这个值，那一帧的实际长度由
    /// <see cref="Layout"/> 返回，窗口宽度按它变化。
    /// </remarks>
    public static double RequiredLength(int count, double iconSize, double spacing, double peak)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);

        if (count == 0)
        {
            return 0;
        }

        return count * iconSize + (count - 1) * spacing + (2 * EndPadding(iconSize, peak));
    }

    /// <summary>
    /// 垂直于 Dock 轴需要的总厚度（DIP）：未放大厚度 + 放大膨胀。
    /// </summary>
    /// <remarks>
    /// 容器按这个厚度预留空间，保证峰值放大时图标不被窗口裁切。与悬停无关，是常量，
    /// 因此 Dock 高度不会随放大变化。
    /// </remarks>
    public static double RequiredThickness(double iconSize, double peak, double verticalPadding)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iconSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(peak, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(verticalPadding, 0);

        return iconSize * peak + verticalPadding * 2;
    }

    /// <summary>
    /// 第 <paramref name="index"/> 枚磁贴的<strong>静止</strong>中心（画布坐标，DIP）。
    /// </summary>
    /// <remarks>
    /// 含两端预留（<see cref="EndPadding"/>）。没有放大时它就是实际中心；放大时它仍然是
    /// 衰减曲线的基准位置——指针坐标到磁贴的映射不会随让位漂移。
    /// </remarks>
    public static double SlotCenter(int index, double iconSize, double spacing, double peak)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        return EndPadding(iconSize, peak) + (index * (iconSize + spacing)) + (iconSize / 2);
    }
}
