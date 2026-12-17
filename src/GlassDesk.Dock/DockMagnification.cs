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
/// <b>槽位模型：推开邻居。</b>指针附近的磁贴按 <see cref="Falloff"/> 放大，
/// 同时把它<strong>右侧</strong>的磁贴整体向右推开，整行长度随放大实时增长；
/// 没有放大时每枚磁贴仍落在固定的槽位中心（见 <see cref="SlotCenter"/>）。
/// 指针移动时整条 Dock 随之伸缩，这是 macOS 的观感——
/// 早先的「固定槽位」模型让放大的磁贴原地膨胀、把邻居压在身下，所以看起来生硬。
/// </para>
///
/// <para>
/// <b>视觉即所得。</b>命中判定使用与绘制<strong>同一份</strong>几何结果
/// （<see cref="Compute"/> 的输出同时喂绘制与 <see cref="HitTest"/>）。
/// 推开排布下相邻磁贴之间始终保留 <c>spacing</c>，不会重叠；指针落在
/// 两枚磁贴之间的空档时没有磁贴被命中（返回 -1），与未放大时一致。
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
    /// 计算每个磁贴的瞬时几何。返回的中心已含两端预留（见 <see cref="EndPadding"/>），
    /// 因此可直接当作画布坐标用于摆放与命中。
    /// </summary>
    /// <param name="count">磁贴数量。</param>
    /// <param name="iconSize">未放大图标边长，DIP。</param>
    /// <param name="spacing">图标间距，DIP。</param>
    /// <param name="peak">放大峰值倍数（D-17）。1 表示不放大。</param>
    /// <param name="pointerPosition">指针沿 Dock 轴的位置（画布坐标，DIP）；指针不在栏上时传 null。</param>
    /// <param name="iconRange">
    /// 衰减沿轴向覆盖的图标枚数（D-22「放大范围」）。1 = 只影响紧邻的一枚。
    /// </param>
    public static TileGeometry[] Compute(
        int count,
        double iconSize,
        double spacing,
        double peak,
        double? pointerPosition,
        double iconRange = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        var geometry = new TileGeometry[count];
        _ = ComputeInto(geometry, iconSize, spacing, peak, pointerPosition, -1, iconRange);
        return geometry;
    }

    /// <summary>
    /// <see cref="Compute"/> 的就地版本，额外返回这一帧需要的<strong>内容总长</strong>。
    /// </summary>
    /// <param name="peakIndex">
    /// 强制取峰值的那一枚（指针正下方的那枚，-1 表示没有）。命中它的几何由
    /// 缩放曲线之外单独指定，保证「指针指着谁，谁就撑到峰值」。
    /// </param>
    /// <remarks>
    /// 先算缩放，再按缩放后的宽度从左往右累加中心——推开排布就是这个累加的结果。
    /// 两遍都在传入的 <see cref="Span{T}"/> 上做，不产生新分配：帧循环里每帧都要调。
    /// </remarks>
    internal static double ComputeInto(Span<TileGeometry> geometry, double iconSize, double spacing,
        double peak, double? pointerPosition, int peakIndex = -1, double iconRange = 1)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iconSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(spacing, 0);
        ArgumentOutOfRangeException.ThrowIfLessThan(peak, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(iconRange, 1);

        for (var index = 0; index < geometry.Length; index++)
        {
            var scale = 1.0;

            if (pointerPosition is { } pointer)
            {
                var distance = Math.Abs(pointer - SlotCenter(index, iconSize, spacing, peak));
                scale = 1 + (peak - 1) * Falloff(distance, iconSize, spacing, iconRange);
            }

            if (index == peakIndex)
            {
                scale = peak;
            }

            geometry[index] = new TileGeometry(0, scale);
        }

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
    /// 沿 Dock 轴两端的预留量（DIP）：峰值放大时首尾磁贴各向外膨胀这么多。
    /// </summary>
    /// <remarks>
    /// 必须真的把磁贴<strong>向内</strong>让出这份余量，而不只是把总长度算大一点。
    /// 推开排布下首枚磁贴的左缘恒等于这份预留，放大后不会被容器切掉一条边。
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
    /// 等于「未放大总长 + 两端预留」，也就是 <see cref="Compute"/> 在
    /// <paramref name="peak"/> 生效但指针为 null 时的总长；放大后会超过这个值，
    /// 当时的总长由 <see cref="Length"/> 从实际几何读回。
    /// 首枚磁贴放大后的左边缘恰好在预留处，末枚的右边缘恰好等于这个长度减去预留。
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
    /// 给定一帧几何时，画布需要的内容总长（DIP）——放大推开邻居后比
    /// <see cref="RequiredLength"/> 更长，窗口宽度按它变化。
    /// </summary>
    public static double Length(TileGeometry[] geometry, double iconSize, double peak)
    {
        ArgumentNullException.ThrowIfNull(geometry);

        if (geometry.Length == 0)
        {
            return 0;
        }

        var right = 0.0;

        foreach (var tile in geometry)
        {
            right = Math.Max(right, tile.Center + (iconSize * tile.Scale / 2));
        }

        return right + EndPadding(iconSize, peak);
    }

    /// <summary>
    /// 垂直于 Dock 轴需要的总厚度（DIP）：未放大厚度 + 放大膨胀。
    /// </summary>
    /// <remarks>
    /// 容器按这个厚度预留空间（修订 3：封顶时预留放大空间），
    /// 保证峰值放大时图标不被窗口裁切。
    /// </remarks>
    public static double RequiredThickness(double iconSize, double peak, double verticalPadding)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(iconSize, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(peak, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(verticalPadding, 0);

        return iconSize * peak + verticalPadding * 2;
    }

    /// <summary>
    /// 第 <paramref name="index"/> 枚磁贴的静止中心（<strong>画布坐标</strong>，DIP）。
    /// </summary>
    /// <remarks>
    /// 含两端预留（<see cref="EndPadding"/>）：先把整行向内让「端部预留」，
    /// 首尾磁贴峰值放大后才不会越出画布。没有放大时它就是实际中心；
    /// 放大时它仍然是<strong>缩放的基准位置</strong>——衰减曲线按它算，
    /// 所以指针坐标到磁贴的映射不会随排布漂移。
    /// </remarks>
    public static double SlotCenter(int index, double iconSize, double spacing, double peak)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        return EndPadding(iconSize, peak) + (index * (iconSize + spacing)) + (iconSize / 2);
    }

    /// <summary>
    /// 缩放衰减曲线：距离 0 处取 1（全额放大），<paramref name="iconRange"/> 个节距外平滑衰减到 0。
    /// </summary>
    /// <remarks>
    /// <para>
    /// 用余弦钟形而不是线性三角：衰减平滑，动画不会在相邻磁贴之间出现折角。
    /// 影响半径是「节距 × 放大范围」——范围为 1 时指针正对某枚磁贴、紧邻那枚回到原尺寸；
    /// 范围 3（BitDock 默认）时左右各三枚渐次跟上，整排起伏更舒展。
    /// 节距相同的余弦钟形在范围为 1 时构成单位分解（和恒为 1），所以整行的增量长度有上界。
    /// </para>
    /// <para>
    /// 公开给内置入口（启动台/此电脑/桌面图标）复用：它们不是磁贴条里的磁贴，
    /// 但必须与磁贴走向<strong>同一条</strong>曲线，整条 Dock 才是一屏连续放大
    /// 而不是「进到哪枚，哪枚整枚跳到最大」。
    /// </para>
    /// </remarks>
    public static double Falloff(double distance, double iconSize, double spacing, double iconRange = 1)
    {
        var pitch = iconSize + spacing;
        var radius = pitch * Math.Max(1, iconRange);

        if (distance >= radius)
        {
            return 0;
        }

        var t = distance / radius;
        return 0.5 * (1 + Math.Cos(t * Math.PI));
    }
}
