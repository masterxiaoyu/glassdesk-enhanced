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
    [Theory]
    [InlineData("LauncherButton", "LaunchpadTile", 0)]
    [InlineData("ThisPcButton", "ThisPcTile", 1)]
    [InlineData("DesktopIconsButton", "DesktopIconsTile", 2)]
    public void BuiltinEntryOnlyMagnifiesItselfUnderThePointer(string buttonName, string iconName, int slotIndex)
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

                var button = Assert.IsType<Button>(window.FindName(buttonName));
                // 缩放挂在 RenderTransform 上：不参与布局，放大不推开邻居、也不撑大窗口。
                var transform = Assert.IsType<ScaleTransform>(button.RenderTransform);
                var icon = Assert.IsAssignableFrom<FrameworkElement>(window.FindName(iconName));
                Assert.Same(icon, button.Content);

                var step = typeof(DockWindow).GetMethod("AnimateEntryHoverFrame", BindingFlags.NonPublic | BindingFlags.Instance);
                Assert.NotNull(step);

                // 先空跑一帧，让静止中心按真实布局采一次。
                step.Invoke(window, [(double?)null, .016]);
                var centers = (double[])typeof(DockWindow)
                    .GetField("_rowRestCenters", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .GetValue(window)!;
                var restCenter = centers[slotIndex];
                Assert.False(double.IsNaN(restCenter), "应有可用的静止中心");

                // 指针正落在这枚图标上：只有它放大到峰值，其余三枚恒为原尺寸。
                for (var frame = 0; frame < 90; frame++) step.Invoke(window, [restCenter, .016]);

                Assert.Equal(DockSettings.DefaultMagnificationPeak, transform.ScaleX, 3);
                Assert.Equal(transform.ScaleX, transform.ScaleY);

                var all = new[] { "LauncherButton", "ThisPcButton", "DesktopIconsButton", "TrashButton" }
                    .Select(name => Assert.IsType<ScaleTransform>(
                        Assert.IsType<Button>(window.FindName(name)).RenderTransform))
                    .ToArray();

                for (var index = 0; index < all.Length; index++)
                {
                    if (index != slotIndex)
                    {
                        Assert.Equal(1, all[index].ScaleX, 6);
                    }
                }

                // 指针离开后必须回落到 1（不再「进到哪枚就一直撑大」）。
                for (var frame = 0; frame < 90; frame++) step.Invoke(window, [(double?)null, .016]);
                Assert.Equal(1, transform.ScaleX, 6);
            }
            finally
            {
                window.Close();
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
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
                    .Select(button => Assert.IsType<ScaleTransform>(button.RenderTransform)).ToArray();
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
                    {
                        if (other != index)
                        {
                            Assert.True(transforms[other].ScaleX < transforms[index].ScaleX,
                                $"指针在 {names[index]} 上时 {names[other]} 不该比它更大");
                        }
                    }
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
