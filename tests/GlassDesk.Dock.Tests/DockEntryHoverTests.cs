using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using GlassDesk.AppServices;
using GlassDesk.Core.Models.Settings;
using GlassDesk.Core.Storage;
using GlassDesk.UI.Settings;

namespace GlassDesk.Dock.Tests;

public sealed class DockEntryHoverTests
{
    /// <summary>窗口未显示时的退路静止中心（等宽等距、从行首起排），图标行坐标系。</summary>
    private static double FallbackRestCenter(int slotIndex)
        => (slotIndex * (DockSettings.FixedIconSize + DockSettings.FixedIconSpacing))
            + (DockSettings.FixedIconSize / 2);

    [Theory]
    [InlineData("LauncherButton", "LaunchpadTile", 0)]
    [InlineData("ThisPcButton", "ThisPcTile", 1)]
    [InlineData("DesktopIconsButton", "DesktopIconsTile", 2)]
    public void BuiltinEntryUsesTheSameMagnificationCurveAsAppTiles(string buttonName, string iconName, int slotIndex)
    {
        StaTest.Run(() =>
        {
            var window = new DockWindow();
            try
            {
                var button = Assert.IsType<Button>(window.FindName(buttonName));
                // 缩放挂在按钮的 LayoutTransform 上（参与布局、撑大窗口），图标仍是按钮内容。
                var transform = Assert.IsType<ScaleTransform>(button.LayoutTransform);
                var icon = Assert.IsAssignableFrom<FrameworkElement>(window.FindName(iconName));
                Assert.Same(icon, button.Content);

                var step = typeof(DockWindow).GetMethod("AnimateEntryHoverFrame", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.NotNull(step);

                var restCenter = FallbackRestCenter(slotIndex);
                var iconSize = DockSettings.FixedIconSize;
                var spacing = DockSettings.FixedIconSpacing;

                foreach (var distance in new[] { 0.0, 6, 20, 34, iconSize + spacing })
                {
                    // 期望值直接取自磁贴用的那条余弦钟形曲线（DockMagnification.Falloff）。
                    var expected = 1 + (DockSettings.DefaultMagnificationPeak - 1)
                        * DockMagnification.Falloff(distance, iconSize, spacing, DockSettings.DefaultMagnificationRange);

                    for (var frame = 0; frame < 90; frame++) step.Invoke(window, [restCenter + distance, .016]);

                    Assert.Equal(expected, transform.ScaleX, 6);
                    Assert.Equal(transform.ScaleX, transform.ScaleY);

                    // 指针离开后必须回落到 1（不再「进到哪枚就一直撑大」）。
                    for (var frame = 0; frame < 90; frame++) step.Invoke(window, [(double?)null, .016]);
                    Assert.Equal(1, transform.ScaleX, 10);
                }
            }
            finally { window.Close(); }
        });
    }

    [Fact]
    public void EveryIconOnTheDockMagnifiesUnderThePointerIncludingTrash()
    {
        StaTest.Run(() =>
        {
            var root = Path.Combine(Path.GetTempPath(), "GlassDesk-entry-hover-" + Guid.NewGuid().ToString("N"));
            var window = new DockWindow();
            try
            {
                var data = new GlassDeskDataStore(new AppPaths(root));
                data.LoadAll();
                using var services = new AppServiceHost(data);
                var host = DockSettingsHost.Initialize(Dispatcher.CurrentDispatcher);
                window.AttachServices(services, host, () => { });
                window.Show();
                window.UpdateLayout();

                var names = new[] { "LauncherButton", "ThisPcButton", "DesktopIconsButton", "TrashButton" };
                var buttons = names.Select(name => Assert.IsType<Button>(window.FindName(name))).ToArray();
                var transforms = buttons
                    .Select(button => Assert.IsType<ScaleTransform>(button.LayoutTransform)).ToArray();
                // 四枚图标各挂一份独立缩放，不是共用同一个变换。
                Assert.Equal(4, transforms.Distinct().Count());

                var step = typeof(DockWindow).GetMethod("AnimateEntryHoverFrame", BindingFlags.NonPublic | BindingFlags.Instance)!;
                // 先空跑一帧，让静止中心按真实布局采一次。
                step.Invoke(window, [(double?)null, .016]);
                var centers = (double[])typeof(DockWindow)
                    .GetField("_rowRestCenters", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(window)!;

                for (var index = 0; index < centers.Length; index++)
                {
                    Assert.False(double.IsNaN(centers[index]), $"{names[index]} 应有可用的静止中心");

                    for (var frame = 0; frame < 90; frame++) step.Invoke(window, [centers[index], .016]);

                    Assert.Equal(DockSettings.DefaultMagnificationPeak, transforms[index].ScaleX, 3);
                    for (var other = 0; other < transforms.Length; other++)
                        if (other != index)
                            Assert.True(transforms[other].ScaleX < transforms[index].ScaleX,
                                $"指针在 {names[index]} 上时 {names[other]} 不该比它更大");
                }
            }
            finally
            {
                window.Close();
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        });
    }
}
