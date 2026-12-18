using GlassDock = GlassDesk.Dock.DockMagnification;

namespace GlassDesk.Dock.Tests;

/// <summary>
/// 放大几何的断言：只放大指针下那一枚（其余恒为原尺寸、整行长度不变）、
/// 峰值生效、命中与绘制同源（视觉即所得）。
/// 用默认参数 48 DIP / 8 DIP / 1.35×（D-21）做基线。
/// </summary>
public class DockMagnificationTests
{
    private const double Size = 48;
    private const double Spacing = 8;
    private const double Peak = 1.35;

    [Fact]
    public void 未放大时槽位中心等距排列()
    {
        var geometry = GlassDock.Compute(4, Size, Spacing, Peak, pointerPosition: null);

        Assert.Equal(4, geometry.Length);
        Assert.All(geometry, tile => Assert.Equal(1.0, tile.Scale));

        // 中心含两端预留 8.4（峰值 1.35、48 DIP 图标），节距 56。
        var padding = GlassDock.EndPadding(Size, Peak);
        Assert.Equal(padding + 24, geometry[0].Center);
        Assert.Equal(padding + 24 + Size + Spacing, geometry[1].Center);
        Assert.Equal(padding + 24 + (2 * (Size + Spacing)), geometry[2].Center);
    }

    [Fact]
    public void 峰值放大时首尾磁贴都不越出画布()
    {
        // 「只放大指针下那一枚」：放大在原槽位发生，整行长度恒定。
        // 端部预留保证首尾磁贴放到峰值时恰好贴到画布边缘，不被容器切掉一条边。
        var count = 4;
        var length = GlassDock.RequiredLength(count, Size, Spacing, Peak);

        foreach (var pointer in new double?[] { null, 0, GlassDock.SlotCenter(0, Size, Spacing, Peak), 5_000 })
        {
            var geometry = GlassDock.Compute(count, Size, Spacing, Peak, pointer);

            for (var index = 0; index < count; index++)
            {
                var (center, scale) = geometry[index];
                var half = Size * scale / 2;

                Assert.True(
                    center - half >= -0.001,
                    $"指针 {pointer}：第 {index} 枚左边缘 {center - half:F2} 为负，会被裁切");

                Assert.True(
                    center + half <= length + 0.001,
                    $"指针 {pointer}：第 {index} 枚右边缘 {center + half:F2} 超出总长 {length:F2}");
            }
        }
    }

    [Fact]
    public void 绘制顺序与命中顺序是同一份()
    {
        // 重叠归属「视觉即所得」要求绘制 z 序与命中判定顺序一致；
        // 两者共用 TopToBottomOrder，这条用例锁住的是「共用」本身。
        var pointer = GlassDock.SlotCenter(2, Size, Spacing, Peak) - 6;
        var geometry = GlassDock.Compute(5, Size, Spacing, Peak, pointer);

        var order = GlassDock.TopToBottomOrder(geometry);

        // 顺序 = 缩放降序。
        for (var index = 1; index < order.Length; index++)
        {
            Assert.True(
                geometry[order[index - 1]].Scale >= geometry[order[index]].Scale,
                "z 序不是按缩放降序");
        }

        // 命中取的就是这个顺序里的第一个命中者：放大那枚压在邻居之上，
        // 断言命中结果等于「该顺序中第一个覆盖它的索引」。
        var probe = geometry[2].Center;
        var expected = order.First(index =>
        {
            var (center, scale) = geometry[index];
            var half = Size * scale / 2;
            return probe >= center - half && probe < center + half;
        });

        Assert.Equal(expected, GlassDock.HitTest(geometry, Size, probe));
    }

    [Fact]
    public void 指针正下方的磁贴取峰值_其余保持原尺寸_D17()
    {
        var geometry = GlassDock.Compute(5, Size, Spacing, Peak, pointerPosition: GlassDock.SlotCenter(2, Size, Spacing, Peak));

        // 只有指针下那一枚放大到峰值，邻居一律保持原尺寸——不联动、不推开。
        Assert.Equal(Peak, geometry[2].Scale, 9);
        Assert.Equal(1, geometry[0].Scale);
        Assert.Equal(1, geometry[1].Scale);
        Assert.Equal(1, geometry[3].Scale);
        Assert.Equal(1, geometry[4].Scale);

        // 中心一律停在槽位上，放大不移动任何磁贴。
        for (var index = 0; index < geometry.Length; index++)
        {
            Assert.Equal(GlassDock.SlotCenter(index, Size, Spacing, Peak), geometry[index].Center, 9);
        }

        // 落在两枚槽位正中：最近的一枚（这里是第 1 枚）取峰值，其余仍为 1。
        var midpoint = (GlassDock.SlotCenter(1, Size, Spacing, Peak) + GlassDock.SlotCenter(2, Size, Spacing, Peak)) / 2;
        var between = GlassDock.Compute(5, Size, Spacing, Peak, midpoint);
        Assert.Equal(Peak, between[1].Scale, 9);
        Assert.Equal(1, between[2].Scale);
        Assert.Equal(1, between[0].Scale);
    }

    [Fact]
    public void 峰值可调_改为2时中心磁贴翻倍()
    {
        var geometry = GlassDock.Compute(5, Size, Spacing, 2.0, pointerPosition: GlassDock.SlotCenter(1, Size, Spacing, 2.0));

        Assert.Equal(2.0, geometry[1].Scale, 9);
    }

    [Fact]
    public void 命中落在指针正下方的磁贴上()
    {
        var pointer = GlassDock.SlotCenter(3, Size, Spacing, Peak);
        var geometry = GlassDock.Compute(5, Size, Spacing, Peak, pointer);

        Assert.Equal(3, GlassDock.HitTest(geometry, Size, pointer));
    }

    [Fact]
    public void 只有指针下那一枚放大_整行长度不变()
    {
        // 指针位于第 2 枚槽位上。
        var pointer = GlassDock.SlotCenter(2, Size, Spacing, Peak);
        var geometry = GlassDock.Compute(5, Size, Spacing, Peak, pointer);

        // 恰好一枚取峰值，其余恒为 1——不存在「联动/推开邻居」的中间值。
        Assert.Equal(1, geometry.Count(tile => Math.Abs(tile.Scale - Peak) < 1e-9));
        Assert.All(geometry, tile => Assert.True(tile.Scale == 1.0 || Math.Abs(tile.Scale - Peak) < 1e-9));

        // 命中就是放大那一枚。
        Assert.Equal(2, GlassDock.HitTest(geometry, Size, pointer));

        // 放大那枚会压住邻居：这是「只放大指针下那一枚」的固有形态，
        // 覆盖关系由 z 序（放大者在上）决定，命中与画面一致。
        var leftEdge = geometry[2].Center - (Size * geometry[2].Scale / 2);
        var rightNeighborStart = geometry[3].Center - (Size / 2);
        Assert.True(leftEdge < rightNeighborStart, "用例前提不成立：放大那枚没有压住右邻居");
    }

    [Fact]
    public void 命中与绘制用同一帧几何_动画中途也不偏移()
    {
        // 模拟动画中途：指针在两个槽位之间连续取 21 个位置。
        // 每一帧先算几何再命中——这正是运行时每帧做的事；
        // 命中结果必须始终是「指针压住的那一枚」（放大者在上），绝不与画面分叉。
        for (var step = 0; step <= 20; step++)
        {
            var pointer = GlassDock.SlotCenter(2, Size, Spacing, Peak)
                + ((GlassDock.SlotCenter(3, Size, Spacing, Peak) - GlassDock.SlotCenter(2, Size, Spacing, Peak)) * step / 20.0);

            var geometry = GlassDock.Compute(5, Size, Spacing, Peak, pointer);
            var hit = GlassDock.HitTest(geometry, Size, pointer);

            Assert.True(hit is 2 or 3, $"指针 {pointer:F1} 命中了第 {hit} 枚（期望 2 或 3）");
        }
    }

    [Fact]
    public void 命中落在磁贴间隙时返回无()
    {
        // 指针拉到最右端之外：没有任何磁贴接住。
        var geometry = GlassDock.Compute(3, Size, Spacing, Peak, pointerPosition: null);
        Assert.Equal(-1, GlassDock.HitTest(geometry, Size, 1000));
    }

    [Fact]
    public void 总长度恒定_首尾放大后仍严丝合缝()
    {
        // 未放大总长：3 枚 = 3*48 + 2*8 = 160。
        Assert.Equal(160, GlassDock.RequiredLength(3, Size, Spacing, 1.0));

        // 峰值 1.35 时两端各留 (1.35-1)*48/2 = 8.4：总长 = 160 + 16.8，与指针无关。
        Assert.Equal(160 + 2 * 8.4, GlassDock.RequiredLength(3, Size, Spacing, Peak), 9);

        var padding = GlassDock.EndPadding(Size, Peak);

        // 关键性质一：首枚放到峰值时左缘恒等于端部预留——不会被容器切掉一条边。
        var atFirst = GlassDock.Compute(3, Size, Spacing, Peak, GlassDock.SlotCenter(0, Size, Spacing, Peak));
        Assert.Equal(padding, atFirst[0].Center - (Size * atFirst[0].Scale / 2), 6);

        // 关键性质二：末枚放到峰值时右缘恰好落在画布右缘——总长不随放大变化。
        var length = GlassDock.RequiredLength(3, Size, Spacing, Peak);
        var atLast = GlassDock.Compute(3, Size, Spacing, Peak, GlassDock.SlotCenter(2, Size, Spacing, Peak));
        Assert.Equal(length, atLast[2].Center + (Size * atLast[2].Scale / 2) + padding, 6);
    }

    [Fact]
    public void 厚度预留放大空间_不被窗口裁切()
    {
        // 48 DIP 图标在 1.35 峰值下膨胀到 64.8；上下各留 6 DIP 内边距时
        // 容器厚度必须 >= 64.8 + 12。
        var thickness = GlassDock.RequiredThickness(Size, Peak, 6);

        Assert.True(thickness >= Size * Peak, "容器厚度没有覆盖峰值放大尺寸——图标会被裁切");
        Assert.Equal(Size * Peak + 12, thickness, 9);
    }
}
