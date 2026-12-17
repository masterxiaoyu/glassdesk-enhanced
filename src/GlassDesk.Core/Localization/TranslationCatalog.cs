using System.Globalization;
using System.Text;

namespace GlassDesk.Core.Localization;

/// <summary>
/// 界面文案的查表入口。
/// </summary>
/// <remarks>
/// <para>
/// 两种用法。代码里用 <see cref="Get(string, string)"/> 顺带传入中文原文，
/// 中文留在调用点，英文表只覆盖已经翻译过的键。XAML 里用
/// <c>{localization:Tr 键}</c> 只能带一个语义键，中文因此取自 <see cref="Chinese"/>。
/// </para>
/// <para>
/// 查不到时回落到中文，再回落到键名；所以新增界面不必等翻译补齐，
/// 缺条目时也不会把语义键显示给用户。
/// </para>
/// <para>
/// Core、界面层与服务层共用同一份，窗口标题、菜单、通知走同一条路径。
/// </para>
/// </remarks>
public static class TranslationCatalog
{
    /// <summary>英文文案表，键为语义键，值为英文原文。</summary>
    private static readonly Dictionary<string, string> English = new(StringComparer.Ordinal)
    {
        // 应用外壳菜单：托盘、Dock 空白处与磁贴共用一组入口。
        ["App.Settings"] = "Settings…",
        ["App.About"] = "About GlassDesk…",
        ["App.CheckUpdates"] = "Check for updates…",
        ["App.OpenDataFolder"] = "Open data folder",
        ["App.LaunchAtSignIn"] = "Launch at sign-in",
        ["App.LaunchAtSignIn.OtherCopy"] = "The sign-in item points to another copy; see Settings.",
        ["App.RestoreNativeTaskbar"] = "Restore the Windows taskbar",
        ["App.Quit"] = "Quit GlassDesk",
        ["App.SleepFullscreen"] = "Sleep in full screen",
        ["App.OpenLauncher"] = "Open Launchpad",
        ["App.HideLauncher"] = "Hide Launchpad",
        ["App.FailureSeparator"] = ": ",

        // Dock 磁贴与空白处的右键菜单。
        ["Dock.Open"] = "Open",
        ["Dock.RevealInExplorer"] = "Show in File Explorer",
        ["Dock.ViewContents"] = "View contents in panel",
        ["Dock.Relocate"] = "Relocate…",
        ["Dock.Remove"] = "Remove from Dock",

        // Dock 窗口、内置入口与状态行。
        ["Dock.Window.Title"] = "GlassDesk Dock",
        ["Dock.Window.AutomationName"] = "GlassDesk Dock",
        ["Dock.Entry.Launcher"] = "Launchpad",
        ["Dock.Entry.Launcher.Open"] = "Open Launchpad",
        ["Dock.Entry.ThisPc"] = "This PC",
        ["Dock.Entry.ThisPc.Open"] = "Open This PC",
        ["Dock.Entry.DesktopIcons"] = "Toggle desktop icons",
        ["Dock.TileStrip.AutomationName"] = "Pinned apps and running windows",
        ["Dock.Trash.ToolTip"] = "Trash (Windows Recycle Bin)",
        ["Dock.Trash.Open"] = "Open Recycle Bin",
        ["Dock.Notice.LayoutSaveFailed"] =
            "Could not save while cleaning up old pinned items; the on-disk layout was kept and startup continues. Check write access to the data folder.",
        ["Dock.Notice.LayoutCleaned"] =
            "Removed {0} pinned items from the layout that are not in the app library (built-in entries or stale items).",
        ["Dock.Notice.UnpinSaveFailed"] = "Could not save the unpin; the original pinned item was restored.",
        ["Dock.Notice.ImportPinSaveFailed"] =
            "The app library was imported, but the Dock pins could not be saved; the original pin order was restored.",
        ["Dock.Notice.PinnedDetailed"] = "Pinned {0} items (added {1}, already in library {2}).",
        ["Dock.Notice.PinnedWithFailures"] = "Pinned {0} items; {1} failed.",
        ["Dock.Notice.AlreadyPinned"] = "This app is already in the Dock.",
        ["Dock.Notice.AddedToDock"] = "Added to the Dock.",
        ["Dock.Notice.LayoutSaveFailedRestored"] =
            "Could not save the Dock layout; the original icon order was restored.",
        ["Dock.Tooltip.MissingTarget"] = " (target moved; relocate it from the menu)",
        ["Dock.Notice.TrashOpenFailed"] = "Could not open the Recycle Bin.",
        ["Dock.Folder.Open"] = "Open this folder",
        ["Dock.Notice.FolderOpenFailed"] = "Could not open the folder.",
        ["Dock.Folder.Empty"] = "(Empty folder, or its contents can't be read)",
        ["Dock.Notice.OpenFailed"] = "Could not open: {0}",
        ["Dock.Relocate.Title"] = "Relocate “{0}”",
        ["Dock.Window.Index"] = "Window {0}",
        ["Dock.Notice.WindowActivateFailed"] = "Could not bring that window to the front.",
        ["Dock.Surface.Acrylic"] = "Acrylic background blur",
        ["Dock.Surface.Translucent"] = "Self-drawn translucent panel (no background blur)",
        ["Dock.Surface.Summary"] = "{0} | {1}",
        ["Dock.Theme.Dark"] = "dark",
        ["Dock.Theme.Light"] = "light",
        ["Dock.Notice.ThisPcOpenFailed"] = "Could not open This PC.",
        ["Dock.Stacks.SaveFailed"] = "Could not save the group; the original arrangement was restored.",
        ["Dock.Stacks.GroupTooltip"] = "{0} ({1} apps)",
        ["Dock.Stacks.Expand"] = "Expand into the Dock",
        ["Dock.Stacks.SaveFailedShort"] = "Could not save; the original grouping was restored.",
        ["Dock.Tray.PositionSaveFailed"] =
            "Could not save the tray position; the original position was restored.",
        ["Dock.Tray.Empty"] = "No other background icons; drag a pinned icon back here.",
        ["Dock.Tray.Unavailable"] =
            "Background icons are unavailable right now; switch back to the Windows taskbar.",
        ["Dock.Taskbar.SwitchDenied"] = "Windows did not allow switching to that window.",
        ["Dock.Taskbar.SwitchToWindow"] = "Switch to this window",
        ["Dock.Taskbar.Minimize"] = "Minimize",
        ["Dock.Taskbar.CloseWindow"] = "Close window",
        ["Dock.TileStrip.SortSaveFailed"] =
            "The sort could not be saved; the data file may be temporarily unwritable. The order was restored.",

        // Dock 应用分组编辑窗口。
        ["DockEditor.Title.New"] = "New app group",
        ["DockEditor.Title.Edit"] = "Edit app group",
        ["DockEditor.GroupName"] = "Group name",
        ["DockEditor.Import"] = "Import apps…",
        ["DockEditor.Import.Automation"] = "Import apps into the library",
        ["DockEditor.ChooseApps"] = "Choose apps to add to the group",
        ["DockEditor.Cancel"] = "Cancel",
        ["DockEditor.Save"] = "Save",
        ["DockEditor.Empty"] = "No apps in the library yet. Click “Import apps” to add some.",
        ["DockEditor.Filter"] = "Programs or shortcuts|*.exe;*.lnk",
        ["DockEditor.ImportPartial"] = "Some apps could not be imported",
        ["DockEditor.ImportFailed"] = "Import failed",
        ["DockEditor.Validation"] = "Enter a group name and select at least one app.",
        ["DockEditor.Caption"] = "App group",

        // 启动台窗口外壳。
        ["Launcher.Window.Title"] = "GlassDesk Launchpad",
        ["Launcher.Window.AutomationName"] = "GlassDesk Launchpad",
        ["Launcher.Add"] = "Add",
        ["Launcher.Add.Automation"] = "Add apps",
        ["Launcher.Search.Automation"] = "Search apps",
        ["Launcher.Search.ToolTip"] = "Search by Chinese, English, pinyin or alias",
        ["Launcher.Group.Close"] = "Close",
        ["Launcher.Group.Close.Automation"] = "Close group",
        ["Launcher.Group.Rename"] = "Rename",
        ["Launcher.Group.Rename.Automation"] = "Rename folder",
        ["Launcher.Folder.Hint"] =
            "Long-press and drag to arrange · drag out of the panel to move back to the Launchpad",
        ["Launcher.Trash.ToolTip"] = "Drag here to remove from the Launchpad",
        ["Launcher.PreviousPage.Automation"] = "Previous page",
        ["Launcher.NextPage.Automation"] = "Next page",
        ["Launcher.Status.Automation"] = "Launchpad status",

        // 启动台 · 添加与编辑。
        ["Launcher.Add.FromDesktop"] = "Add several from desktop…",
        ["Launcher.Add.File"] = "File, program or shortcut…",
        ["Launcher.Add.Folder"] = "Folder…",
        ["Launcher.Add.Website"] = "Website…",
        ["Launcher.Filter.AllFiles"] = "All files|*.*",
        ["Launcher.Import.Summary"] = "Added {0} to the Launchpad, {1} already there, {2} failed.",
        ["Launcher.Import.Result"] = "Import result",
        ["Launcher.Import.SaveFailed"] =
            "Could not write to the app library; check the data folder and try again: ",
        ["Launcher.AddWebsite.Title"] = "Add website",
        ["Launcher.AddWebsite.Url"] = "Website address",
        ["Launcher.AddWebsite.Name"] = "Display name",
        ["Launcher.Website.Added"] = "Website added.",
        ["Launcher.Website.Exists"] = "This website is already in the Launchpad.",
        ["Launcher.Website.SaveFailed"] = "Could not save the website entry: ",
        ["Launcher.RenameGroup.Title"] = "Rename folder",
        ["Launcher.Field.Name"] = "Name",
        ["Launcher.EditEntry.Title"] = "Edit app",
        ["Launcher.EditEntry.Aliases"] = "Search aliases (comma-separated)",
        ["Launcher.EditEntry.Icon"] = "Custom icon path (leave blank to keep current)",
        ["Launcher.EditEntry.Invalid"] =
            "Invalid edit; the name must be 1–120 characters and the icon a readable image file.",
        ["Launcher.EditEntry.Updated"] = "App updated.",
        ["Launcher.EditEntry.SaveFailed"] = "Could not save the edit; the original entry was restored: ",
        ["Launcher.Prompt.Browse"] = "Choose…",
        ["Launcher.Prompt.Cancel"] = "Cancel",
        ["Launcher.Prompt.Save"] = "Save",
        ["Launcher.Prompt.Filter.Images"] =
            "Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.ico|All files|*.*",

        // 启动台 · 通知与右键菜单。
        ["Launcher.Notice.WindowActivateFailed"] = "The window could not be activated.",
        ["Launcher.Notice.AppOpenFailed"] = "The app could not be opened.",
        ["Launcher.Notice.NoArrangeWhileSearching"] =
            "You can't arrange apps while searching; clear the search first.",
        ["Launcher.Notice.LayoutChanged"] =
            "The app library or layout changed; please retry the arrange action.",
        ["Launcher.Notice.ArrangeSaveFailed"] =
            "The arrange was not saved; the original layout was restored: ",
        ["Launcher.Notice.DragLayoutChanged"] =
            "The layout or app library changed during the drag; please retry.",
        ["Launcher.Notice.DragSaveFailed"] =
            "The drag was not saved; the original layout was restored: ",
        ["Launcher.Notice.RemovedFromLauncher"] =
            "Removed from the Launchpad; you can add it again when needed.",
        ["Launcher.Notice.RemoveFailed"] =
            "Could not remove it from the Launchpad; the original layout was restored: ",
        ["Launcher.Notice.LayoutSaveFailed"] =
            "The Launchpad layout could not be saved; existing app library records are still there.",
        ["Launcher.Menu.OpenFolder"] = "Open folder",
        ["Launcher.Menu.RenameFolder"] = "Rename folder",
        ["Launcher.Menu.Dissolve"] = "Dissolve folder",
        ["Launcher.Menu.RemoveFromLauncher"] = "Remove from Launchpad",
        ["Launcher.Menu.Open"] = "Open",
        ["Launcher.Menu.RevealInExplorer"] = "Show in File Explorer",
        ["Launcher.Menu.Edit"] = "Edit name, icon and aliases",
        ["Launcher.Menu.Relocate"] = "Relocate…",
        ["Launcher.Menu.MoveForward"] = "Move forward in folder",
        ["Launcher.Menu.MoveBackward"] = "Move backward in folder",
        ["Launcher.Menu.RemoveFromFolder"] = "Move out of folder",

        // 启动台 · 空状态与磁贴。
        ["Launcher.Empty.NoMatch"] = "No matching apps.",
        ["Launcher.Empty.LibraryEmpty"] =
            "The app library is empty. Use “Add” to import files, folders or websites.",
        ["Launcher.Tile.NewGroup"] = "New group",
        ["Launcher.Tile.UnknownApp"] = "Unknown app",
        ["Launcher.Tile.MissingTarget"] = "{0}: target is missing. Right-click to relocate.",
        ["Launcher.Tile.MissingTarget.Automation"] = "{0}, target missing",
        ["Launcher.Folder.AppCount"] = "{0} apps · ",
        ["Launcher.Folder.ScrollHint"] = "scroll to see more · ",
        ["Launcher.Folder.ArrangeHint"] = "long-press to arrange or drag out",

        // 启动台 · 从桌面批量添加。
        ["Launcher.Desktop.Title"] = "Add several from desktop",
        ["Launcher.Desktop.Hint"] =
            "Tick the desktop files, programs, shortcuts or folders to add.",
        ["Launcher.Desktop.Search.ToolTip"] = "Search desktop items by name or path",
        ["Launcher.Desktop.Search.Automation"] = "Search desktop items",
        ["Launcher.Desktop.Search.Placeholder"] = "Search desktop items…",
        ["Launcher.Desktop.SelectAll"] = "Select all",
        ["Launcher.Desktop.ClearSelection"] = "Clear selection",
        ["Launcher.Desktop.Warnings"] =
            "Some desktop items could not be read; the rest are listed.",
        ["Launcher.Desktop.Cancel"] = "Cancel",
        ["Launcher.Desktop.List.Automation"] = "Desktop items",
        ["Launcher.Desktop.AddSelected"] = "Add selected",
        ["Launcher.Desktop.Location.Personal"] = "Personal desktop",
        ["Launcher.Desktop.Location.Public"] = "Public desktop",
        ["Launcher.Desktop.IsFolder"] = " · folder",
        ["Launcher.Desktop.Empty"] = "There are no files or shortcuts on the desktop to add.",
        ["Launcher.Desktop.NoMatch"] = "No matching desktop items.",
        ["Launcher.Desktop.SelectedAll"] = "Selected {0} / {1}",
        ["Launcher.Desktop.SelectedFiltered"] = "Selected {0} · {1} found",

        // 设置中心：窗口、页面与小节。
        ["Settings.Window.Title"] = "GlassDesk Settings",
        ["Settings.CategoryLabel"] = "Categories",
        ["Settings.Page.Appearance"] = "Appearance",
        ["Settings.Page.Dock"] = "Dock",
        ["Settings.Page.Launcher"] = "Launchpad",
        ["Settings.Page.Shortcuts"] = "Shortcuts",
        ["Settings.Page.Performance"] = "Performance",
        ["Settings.Page.Desktop"] = "Desktop",
        ["Settings.Page.Widgets"] = "Widgets",
        ["Settings.Page.StageManager"] = "Stage Manager",
        ["Settings.Page.Backup"] = "Backup & Restore",
        ["Settings.Page.Sponsorship"] = "Sponsorship",
        ["Settings.Page.About"] = "About",
        ["Settings.Section.Appearance"] = "Appearance",
        ["Settings.Section.Dock"] = "Dock",
        ["Settings.Section.Launcher"] = "Launchpad",
        ["Settings.Section.Shortcuts"] = "Shortcuts",
        ["Settings.Section.Performance"] = "Performance",
        ["Settings.Section.Desktop"] = "Desktop",
        ["Settings.Section.Widgets"] = "Desktop Widgets",
        ["Settings.Section.StageManager"] = "Stage Manager",
        ["Settings.Section.Backup"] = "Backup & Restore",
        ["Settings.Section.Sponsorship"] = "Sponsorship",
        ["Settings.Section.About"] = "About",
        ["Settings.Advanced"] = "Advanced",
        ["Settings.ResetCurrentPage"] = "Reset this page to defaults",
        ["Settings.Close"] = "Close",

        // 设置中心 · 外观。
        ["Settings.Appearance.Language"] = "Language",
        ["Settings.Language.System"] = "Follow system",
        ["Settings.Language.Chinese"] = "Chinese (Simplified)",
        ["Settings.Appearance.Language.Hint"] =
            "Applies immediately. English is still being completed; reports of untranslated text are welcome.",
        ["Settings.Appearance.Material"] = "Glass material",
        ["Settings.Appearance.Material.Liquid"] = "Liquid glass",
        ["Settings.Appearance.Material.Frosted"] = "Frosted glass",
        ["Settings.Appearance.Material.Hint"] = "The Dock and Launchpad share this background material.",
        ["Settings.Appearance.DockTransparency"] = "Dock transparency",
        ["Settings.Appearance.LauncherTransparency"] = "Launchpad transparency",
        ["Settings.Opacity.Opaque"] = "Opaque",
        ["Settings.Opacity.Transparent"] = "Transparent",
        ["Settings.Appearance.Transparency.Hint"] = "Defaults: Dock 90%, Launchpad 20%.",
        ["Settings.Appearance.LaunchpadIconStyle"] = "Launchpad icon style",
        ["Settings.IconStyle.Filled"] = "Filled",
        ["Settings.IconStyle.Outline"] = "Outline",
        ["Settings.Appearance.LaunchpadIconStyle.Hint"] = "Icon style of the Launchpad button on the Dock.",
        ["Settings.Appearance.DockIconBrightness"] = "Dock built-in icon brightness",
        ["Settings.Brightness.Black"] = "Black",
        ["Settings.Brightness.White"] = "White",
        ["Settings.Appearance.DockIconBrightness.Hint"] =
            "Color of the Launchpad, This PC and desktop-icons built-in Dock icons.",
        ["Settings.Appearance.LauncherTextBrightness"] = "Launchpad text brightness",
        ["Settings.Appearance.LauncherTextBrightness.Hint"] =
            "Color of app and group names in the Launchpad.",
        ["Settings.Appearance.ReduceMotion"] = "Reduce motion",

        // 设置中心 · Dock。
        ["Settings.Dock.Hint"] =
            "How the Dock is shown, which built-in icons it keeps, and its overall size.",
        ["Settings.Dock.DisplayMode"] = "Display mode",
        ["Settings.Dock.Mode.AlwaysVisible"] = "Always visible",
        ["Settings.Dock.Mode.AutoHide"] = "Auto-hide",
        ["Settings.Dock.DisplayMode.Hint"] =
            "Auto-hide shows the Dock while the pointer hovers and hides it after you leave.",
        ["Settings.Dock.PinnedIcons"] = "Built-in icons",
        ["Settings.Dock.Entry.Launcher"] = "Launchpad",
        ["Settings.Dock.Entry.ThisPc"] = "This PC",
        ["Settings.Dock.Entry.DesktopIcons"] = "Toggle desktop icons",
        ["Settings.Dock.PinnedIcons.Hint"] =
            "Pinned to the left of the Dock in this order; “Toggle desktop icons” shows or hides desktop icons with one click.",
        ["Settings.Dock.WindowManagement"] = "Window management",
        ["Settings.Dock.ShowRunningWindows"] = "Show unpinned running windows",
        ["Settings.Dock.TaskbarMode"] = "Taskbar mode",
        ["Settings.Dock.TaskbarMode.Native"] = "Native Windows taskbar",
        ["Settings.Dock.TaskbarMode.MenuBar"] = "macOS-style menu bar",
        ["Settings.Dock.TaskbarMode.Hint"] =
            "The menu bar mode hides the native taskbar and restores it when GlassDesk exits.",
        ["Settings.Dock.MenuBarBehavior"] = "Menu bar behavior",
        ["Settings.Dock.MenuBar.AppMenus"] = "Show the current app's menus",
        ["Settings.Dock.MenuBar.ScrollVolume"] = "Scroll on the volume icon to change volume",
        ["Settings.Dock.MenuBar.DoubleClickDesktop"] =
            "Double-click an empty part of the menu bar to show the desktop",
        ["Settings.Dock.Placement"] = "Position",
        ["Settings.Dock.Placement.BottomCenter"] = "Bottom center",
        ["Settings.Dock.Placement.BottomLeft"] = "Bottom left",
        ["Settings.Dock.Placement.BottomRight"] = "Bottom right",
        ["Settings.Dock.Placement.TopCenter"] = "Top center",
        ["Settings.Dock.Scale"] = "Scale",
        ["Settings.Dock.MagnificationPeak"] = "Magnification (1–2×)",
        ["Settings.Dock.MagnificationRange"] = "Magnification range (1–6 icons)",
        ["Settings.Dock.FrameLength"] = "Length (logical pixels)",
        ["Settings.Dock.FitContentWidth"] = "Fit content width",
        ["Settings.Dock.OffsetX"] = "Horizontal offset (logical pixels)",
        ["Settings.Dock.OffsetY"] = "Vertical offset (logical pixels)",

        // 设置中心 · 启动台。
        ["Settings.Launcher.Rows"] = "Rows (2–10)",
        ["Settings.Launcher.Columns"] = "Columns (2–12)",
        ["Settings.Launcher.FocusSearch"] = "Focus search when opening",
        ["Settings.Launcher.RememberPage"] = "Remember the current page",

        // 设置中心 · 快捷操作。
        ["Settings.Shortcuts.WinKeySwitcher"] = "Press Win to open the window switcher",
        ["Settings.Shortcuts.WinKeySwitcher.Hint"] =
            "Pick a window with the arrow keys or the mouse; press Esc to close.",
        ["Settings.Shortcuts.Recorder.Hint"] =
            "Click a shortcut to record a key chord, punctuation key, mouse side button or wheel direction; it saves automatically. Esc cancels; Backspace / Delete clears the binding.",
        ["Settings.Shortcut.ToggleLauncher"] = "Toggle Launchpad",
        ["Settings.Shortcut.NextPage"] = "Next page",
        ["Settings.Shortcut.PreviousPage"] = "Previous page",
        ["Settings.Shortcut.ToggleDesktopIcons"] = "Toggle desktop icons",
        ["Settings.Shortcut.ToggleDockRevealLock"] = "Lock Dock reveal in full screen",
        ["Settings.Shortcut.FocusMenuBar"] = "Focus the menu bar",
        ["Settings.Shortcut.FocusMenuBar.Hint"] =
            "Once focused: ← / → move between menus, Enter or the down arrow opens a menu, Esc collapses one level at a time and leaves keyboard mode.",

        // 设置中心 · 性能。
        ["Settings.Performance.AutoSuspend"] = "Sleep automatically while a full-screen app runs",
        ["Settings.Performance.AutoSuspend.Hint"] =
            "When an app goes full screen, the Dock and menu bar are collapsed and background work pauses; both resume on exit. You can also sleep manually from the tray menu.",

        // 设置中心 · 桌面。
        ["Settings.Desktop.Icons"] = "Desktop icons",
        ["Settings.Desktop.Icons.Hint"] = "Show or hide Windows desktop icons.",
        ["Settings.Desktop.ToggleIcons"] = "Toggle desktop icons",
        ["Settings.Desktop.Taskbar"] = "Windows taskbar",
        ["Settings.Desktop.Taskbar.AutoHide"] = "Auto-hide the system taskbar",
        ["Settings.Desktop.Taskbar.Hint"] = "Manage the Windows taskbar and system transparency.",
        ["Settings.Desktop.Taskbar.OpenSettings"] = "Open taskbar settings",
        ["Settings.Desktop.Taskbar.OpenTransparency"] = "Open transparency settings",

        // 设置中心 · 桌面小组件。
        ["Settings.Widgets.Title"] = "Desktop content",
        ["Settings.Widgets.Hint"] =
            "Pinned to the top-right of the desktop and always below normal windows, so it never covers your work. Choose which widgets to show.",
        ["Settings.Widgets.Enabled"] = "Show desktop widgets",
        ["Settings.Widgets.Clock"] = "Clock and lunar calendar",
        ["Settings.Widgets.SystemStatus"] = "System status (CPU, memory, disk, network, battery)",

        // 桌面小组件窗口。
        ["Widget.Window.Title"] = "GlassDesk desktop widgets",
        ["Widget.Window.AutomationName"] = "GlassDesk desktop widgets",
        ["Widget.Clock.TimeFormat"] = "HH:mm",
        ["Widget.Clock.DateFormat"] = "dddd, MMMM d",
        ["Widget.Lunar.Label"] = "Lunar",
        ["Widget.SystemStatus.Heading"] = "System status",
        ["Widget.Metric.Cpu"] = "CPU",
        ["Widget.Metric.Memory"] = "Memory",
        ["Widget.Metric.Disk"] = "Disk",
        ["Widget.Metric.Network"] = "Network",
        ["Widget.Metric.Battery"] = "Battery",
        ["Widget.Network.Wired"] = "Ethernet",
        ["Widget.Network.Wireless"] = "Wi-Fi",
        ["Widget.Network.Disconnected"] = "Disconnected",
        ["Widget.Value.Unknown"] = "—",

        // 设置中心 · 台前调度。
        ["Settings.StageManager.Strip"] = "Window strip",
        ["Settings.StageManager.Hint"] =
            "Lists the windows open on the primary display along the left edge. It normally stays off-screen and slides in when the pointer reaches the left edge, hiding again once you leave; clicking an entry brings that window to the front.",
        ["Settings.StageManager.Enabled"] = "Enable Stage Manager",

        // 设置中心 · 备份与恢复。
        ["Settings.Backup.Hint"] =
            "A backup contains GlassDesk settings, the app library, the Dock and Launchpad layout, and custom icons. A copy of the current data is saved before restoring. Pick a folder to create a backup, or pick an existing backup folder to restore from.",
        ["Settings.Backup.Create"] = "Create backup",
        ["Settings.Backup.Restore"] = "Restore from backup",
        ["Settings.Backup.Delete.Hint"] =
            "Deleting user data neither uninstalls the program nor changes the sign-in item. Save a backup outside the GlassDesk data folder first. This removes the settings, app library, layouts, custom icons, internal backups and logs inside that folder; originals of imported files and backups outside the folder are kept.",
        ["Settings.Backup.Delete"] = "Delete all GlassDesk data",
        ["Settings.Backup.ChooseFolder"] = "Choose a folder to save the GlassDesk backup",
        ["Settings.Backup.ChooseRestoreFolder"] = "Choose a GlassDesk backup folder",
        ["Settings.Backup.Created"] = "Backup created: {0} ({1} files).",
        ["Settings.Backup.CreateFailed"] = "The backup could not be completed.",
        ["Settings.Backup.NoMaintenance"] =
            "The host is not connected to the safe maintenance flow; nothing was deleted.",
        ["Settings.Backup.Delete.Confirm"] =
            "This deletes every piece of GlassDesk user data in the folder below:\n\n{0}\n\nThat includes settings, the app library, layouts, custom icons, internal backups and logs. It does not uninstall the program, delete imported files or backups outside this folder, or change the sign-in item. Use “Create backup” above and store the backup outside this folder first.\n\nGlassDesk stops and exits once you confirm. Continue?",
        ["Settings.Backup.NoRestoreHost"] =
            "The host is not connected to the safe-exit notification; the restore was not performed.",
        ["Settings.Backup.Restore.Confirm"] =
            "Restoring replaces the current GlassDesk data with the selected backup. A copy of the current data is saved first. Restart GlassDesk afterwards to load everything. Continue?",
        ["Settings.Backup.Restore.Title"] = "Restore GlassDesk backup",
        ["Settings.Backup.RestoreFailed"] = "The restore could not be completed.",
        ["Settings.Backup.Restored"] =
            "Restored {0} files from the backup. A safety copy of the current data is at: {1}. Please restart GlassDesk. Settings editing is paused.",

        // 设置中心 · 赞助支持。
        ["Settings.Sponsorship.Free"] =
            "Every GlassDesk feature is free. Sponsorship is entirely voluntary: you get all features without paying, and nothing is locked behind payment.",
        ["Settings.Sponsorship.Note"] =
            "If this modified build helps you, you may voluntarily support its maintainer; the recipient has no connection to the original author.",
        ["Settings.Sponsorship.Alipay"] = "Alipay",
        ["Settings.Sponsorship.Wechat"] = "WeChat Pay",
        ["Settings.Sponsorship.Pay"] = "Sponsor",
        ["Settings.Sponsorship.Hint"] =
            "Pick a payment method and click “Sponsor” to see the QR code; scan it to enter any amount on your phone.",

        // 赞助窗口。
        ["Settings.SponsorWindow.Title"] = "{0} sponsorship for the maintainer of this build",
        ["Settings.SponsorWindow.CodeName"] = "{0} sponsorship QR code",
        ["Settings.SponsorWindow.RecipientNotice"] =
            "The recipient is the maintainer of this unofficial build and has no connection to the original author everlosttime.",
        ["Settings.SponsorWindow.AmountNotice"] =
            "You choose the amount: enter any value on your phone after scanning; the payment app is the source of truth for the result.",
        ["Settings.SponsorWindow.FreeNotice"] =
            "The software is free and sponsorship is entirely voluntary; all features work without it.",
        ["Settings.SponsorWindow.Unavailable"] =
            "The {0} payment code is not available yet\nYou can still use every feature for free.",
        ["Settings.SponsorWindow.Closed"] =
            "{0} sponsorship is not open yet. Thank you for your support.",
        ["Settings.SponsorWindow.Instructions"] = "Open “Scan” in {0} and scan the QR code below.",

        // 设置中心 · 关于。
        ["Settings.About.Description"] =
            "This software is an unofficial modified build based on GlassDesk 1.4.0. Original author: everlosttime.",
        ["Settings.About.OriginalRepo"] = "Original product: https://github.com/everlosttime/glassdesk",
        ["Settings.About.OpenSourceRepo"] =
            "Public source code: https://github.com/everlosttime/glassdesk-open-source",
        ["Settings.About.CheckUpdate"] = "Check for updates",
        ["Settings.About.Update.Hint"] =
            "New versions are checked automatically at startup; you can also check manually.",
        ["Settings.About.Autostart"] = "Launch GlassDesk at sign-in (current user only)",
        ["Settings.About.Autostart.CurrentProgram"] = "Current program: ",
        ["Settings.About.Autostart.Unavailable"] =
            "The sign-in state for this program is not available yet.",
        ["Settings.About.Autostart.Missing"] = "Not registered; off by default.",
        ["Settings.About.Autostart.Owned"] =
            "Launches at sign-in for the current user; turn it off with this switch.",
        ["Settings.About.Autostart.OtherTarget"] =
            "A sign-in item with the same name points elsewhere; to protect the other copy, this entry will not overwrite or delete it.",
        ["Settings.About.Autostart.ReadFailed"] =
            "Could not read or verify the current user's sign-in item: ",
        ["Settings.About.Autostart.UnknownReason"] = "Reason unknown.",
        ["Settings.About.Autostart.ChangeFailed"] = "Could not change the sign-in item: ",
        ["Settings.About.Autostart.UnknownError"] = "Unknown error.",
        ["Settings.About.Autostart.ActualState"] = "Actual state: ",
        ["Settings.About.Uninstall"] = "Uninstall GlassDesk",
        ["Settings.About.Diagnostics"] = "Environment and data location",
        ["Settings.Uninstall.LaunchFailed"] = "Could not start the verified uninstaller: ",
        ["Settings.Uninstall.NoHost"] = "The host is not connected to the uninstall flow.",
        ["Settings.Uninstall.Confirm"] =
            "This starts the verified GlassDesk uninstaller:\n\n{0}\n\nUninstalling only removes the installed program files; it does not delete GlassDesk user data. Continue?",
        ["Settings.Install.Portable"] = "Portable",
        ["Settings.Install.Installed"] = "Installed · user data is kept on uninstall",
        ["Settings.Install.Invalid"] =
            "The install record is incomplete or does not match this program; the uninstall entry is disabled.",

        // 设置中心 · 状态栏与提示。
        ["Settings.Data.NotLoaded"] = "Settings data is not loaded yet.",
        ["Settings.Invalid.NotSaved"] = "Invalid settings; not saved: ",
        ["Settings.Invalid.Restored"] = "Invalid settings; the previous settings were restored: ",
        ["Settings.SaveFailed.Restored"] = "Save failed; the previous settings were restored: ",
        ["Settings.Saved.Applied"] = "Saved and applied.",
        ["Settings.Reset.CannotReset"] = "Could not reset to defaults: ",
        ["Settings.Reset.Failed"] = "Reset failed; the previous settings were restored: ",
        ["Settings.Reset.PageDone"] = "This page was reset to defaults.",
        ["Settings.Dock.OutOfRange"] =
            "The settings file has values outside the supported range; the nearest valid values are shown. Reset this page to defaults first to avoid overwriting the original data.",
        ["Settings.Dock.Scale.Readout"] = "{0} · icon {1} logical pixels",
        ["Settings.Dock.MagnificationPeak.Readout"] = "Zoom {0}×",
        ["Settings.Dock.MagnificationRange.Readout"] = "{0} icons each side",
        ["Settings.Dock.FrameLength.Readout"] = "Length: {0} logical pixels",
        ["Settings.Dock.Saved"] = "Saved · scale {0}",
        ["Settings.Launcher.OutOfRange"] =
            "The grid values in the settings file are outside the supported range; the nearest valid values are shown. Reset this page to defaults first to avoid overwriting the original data.",
        ["Settings.Launcher.SavedImmediately"] =
            "Changes are saved and applied to the Launchpad immediately.",
        ["Settings.Launcher.Saved"] = "Saved: {0} rows × {1} columns.",
        ["Settings.Shortcuts.ReadFailed"] = "Could not read shortcut settings: ",
        ["Settings.Shortcuts.NoRuntime"] =
            "The runtime service is not connected; changes were not saved.",
        ["Settings.Shortcuts.Invalid"] = "Invalid settings: ",
        ["Settings.Shortcuts.ApplyFailed"] = "Apply failed; the previous settings were restored: ",
        ["Settings.Shortcuts.Applied"] = "Shortcut settings were applied and saved.",
        ["Settings.Shortcut.CannotRecognize"] = "{0} is not recognized: {1}",
        ["Settings.Desktop.ReadFailed"] = "Could not read the desktop icon state: ",
        ["Settings.Desktop.Current"] = "Desktop icons: {0}.",
        ["Settings.Desktop.Shown"] = "shown",
        ["Settings.Desktop.Hidden"] = "hidden",
        ["Settings.Desktop.Unsupported"] =
            "This environment does not support reading or toggling desktop icons.",
        ["Settings.Desktop.ToggleFailed"] = "Could not change desktop icons: ",
        ["Settings.Desktop.ResetNote"] =
            " In-app settings for this page were reset; the Windows desktop icon state was not changed.",
        ["Settings.Desktop.Taskbar.AutoHideCurrent"] = "Auto-hide: {0}.",
        ["Settings.Desktop.Taskbar.NotReady"] =
            "The Explorer taskbar is not ready yet; auto-hide cannot be toggled right now.",
        ["Settings.Desktop.Taskbar.PositionUnknown"] = "Primary taskbar position: unavailable.",
        ["Settings.Desktop.Taskbar.Position"] = "Primary taskbar position: {0}.",
        ["Settings.Desktop.Taskbar.TransparencyOn"] = "Windows transparency: on.",
        ["Settings.Desktop.Taskbar.TransparencyOff"] = "Windows transparency: off.",
        ["Settings.Desktop.Taskbar.AutoHideApplied"] = "System taskbar auto-hide turned {0}.",
        ["Settings.Desktop.Taskbar.AutoHideFailed"] = "Could not change auto-hide: ",
        ["Settings.Desktop.Taskbar.Opened"] = "Windows taskbar settings opened.",
        ["Settings.Desktop.Taskbar.OpenFailed"] = "Could not open Windows taskbar settings: ",
        ["Settings.Desktop.Taskbar.TransparencyOpened"] = "Windows transparency settings opened.",
        ["Settings.Desktop.Taskbar.TransparencyFailed"] =
            "Could not open Windows transparency settings: ",
        ["Settings.On"] = "on",
        ["Settings.Off"] = "off",
        ["Settings.Performance.SuspendOn"] =
            "Full-screen sleep is on; it resumes automatically when the app leaves full screen.",
        ["Settings.Performance.SuspendOff"] =
            "Automatic full-screen sleep is off; you can still sleep manually from the tray.",

        // 快捷键录制控件。
        ["Settings.Recorder.PressNew"] = "Press the new shortcut…",
        ["Settings.Recorder.Unset"] = "Not set · click to record",
        ["Settings.Recorder.CancelHint"] = "Esc cancels; Backspace / Delete clears the binding",
        ["Settings.Recorder.ClickHint"] = "Click to record a shortcut",

        // 设置中心 · 运行环境报告。
        ["Settings.Diagnostics.Os"] = "Windows: {0} (Build {1})",
        ["Settings.Diagnostics.Theme"] = "Theme: {0}",
        ["Settings.Diagnostics.Dark"] = "dark",
        ["Settings.Diagnostics.Light"] = "light",
        ["Settings.Diagnostics.Panel"] = "Panels: {0}",
        ["Settings.Diagnostics.PanelOpaque"] = "opaque",
        ["Settings.Diagnostics.PanelGlass"] = "translucent glass",
        ["Settings.Diagnostics.Animation"] = "Animation: {0}",
        ["Settings.Diagnostics.AnimationOn"] = "on",
        ["Settings.Diagnostics.AnimationReduced"] = "reduced",
        ["Settings.Diagnostics.WindowMaterial"] = "Window material: {0}",
        ["Settings.Diagnostics.MaterialAcrylic"] = "acrylic background blur",
        ["Settings.Diagnostics.MaterialTranslucent"] = "translucent",
        ["Settings.Diagnostics.DataDirectory"] = "Data directory: {0}",
        ["Settings.Diagnostics.LibraryItems"] = "App library entries: {0}",
        ["Settings.Diagnostics.LoadNotices"] = "Data loading notices:",

        // 顶部菜单栏：窗口、状态按钮与自动化名称。
        ["TopBar.Window.Title"] = "GlassDesk Menu Bar",
        ["TopBar.Window.AutomationName"] = "GlassDesk Menu Bar",
        ["TopBar.Start.ToolTip"] = "Start (right-click for the Windows menu)",
        ["TopBar.Start.AutomationName"] = "Windows Start menu",
        ["TopBar.Application.ToolTip"] = "Current app",
        ["TopBar.Tray.AutomationName"] = "Menu bar background icons",
        ["TopBar.More.ToolTip"] = "More menu bar icons",
        ["TopBar.Tray.Overflow.AutomationName"] = "Menu bar overflow icons",
        ["TopBar.InputSource.ToolTip"] = "Input method",
        ["TopBar.InputSource.AutomationName"] = "Input method",
        ["TopBar.Bluetooth.ToolTip"] = "Bluetooth",
        ["TopBar.Bluetooth.AutomationName"] = "Bluetooth",
        ["TopBar.Network.ToolTip"] = "Network",
        ["TopBar.Network.AutomationName"] = "Menu bar network",
        ["TopBar.Volume.ToolTip"] = "Sound",
        ["TopBar.Volume.AutomationName"] = "Menu bar volume",
        ["TopBar.Battery.ToolTip"] = "Battery",
        ["TopBar.Battery.AutomationName"] = "Menu bar battery",
        ["TopBar.Notifications.ToolTip"] = "Notification Center",
        ["TopBar.Notifications.AutomationName"] = "Menu bar notifications",
        ["TopBar.ControlCenter.ToolTip"] = "Control Center",
        ["TopBar.ControlCenter.AutomationName"] = "Menu bar Control Center",
        ["TopBar.Calendar.ToolTip"] = "Date & calendar",
        ["TopBar.Calendar.AutomationName"] = "Menu bar calendar",

        // 顶部菜单栏 · 弹出面板标题、操作与日历定位。
        ["TopBar.Network.Heading"] = "Network",
        ["TopBar.InputSource.Heading"] = "Input method",
        ["TopBar.Bluetooth.Heading"] = "Bluetooth",
        ["TopBar.Battery.Heading"] = "Battery",
        ["TopBar.Notifications.Heading"] = "Notification Center",
        ["TopBar.Volume.Heading"] = "Sound",
        ["TopBar.ControlCenter.Heading"] = "Control Center",
        ["TopBar.Network.WifiSettings"] = "Wi-Fi settings…",
        ["TopBar.Network.Settings"] = "Network settings…",
        ["TopBar.Bluetooth.Settings"] = "Bluetooth settings…",
        ["TopBar.Battery.PowerSettings"] = "Power & battery settings…",
        ["TopBar.Notifications.Refresh"] = "Refresh",
        ["TopBar.Volume.Settings"] = "Sound settings…",
        ["TopBar.Volume.MainAutomationName"] = "System volume",
        ["TopBar.Volume.Mute"] = "Mute",
        ["TopBar.Calendar.PreviousMonth"] = "Previous month",
        ["TopBar.Calendar.NextMonth"] = "Next month",
        ["TopBar.Calendar.MonthAutomationName"] = "Menu bar month calendar",
        ["TopBar.ControlCenter.Wifi.AutomationName"] = "Control Center Wi-Fi",
        ["TopBar.ControlCenter.Bluetooth.AutomationName"] = "Control Center Bluetooth",
        ["TopBar.ControlCenter.Display"] = "Display",
        ["TopBar.ControlCenter.Brightness.AutomationName"] = "Display brightness",
        ["TopBar.ControlCenter.ShowDesktop"] = "Show desktop",
        ["TopBar.ControlCenter.TaskManager"] = "Open Task Manager",
        ["TopBar.ControlCenter.WindowsSettings"] = "Open Windows Settings",
        ["TopBar.ControlCenter.GlassDeskSettings"] = "GlassDesk Settings…",

        // 顶部菜单栏 · 时钟、当前应用、输入法、网络与蓝牙状态。
        ["TopBar.Clock.Format"] = "ddd HH:mm",
        ["TopBar.Application.Desktop"] = "Desktop",
        ["TopBar.Application.DesktopToolTip"] = "Desktop or system UI",
        ["TopBar.Application.ForegroundToolTip"] = "Current foreground app: {0}",
        ["TopBar.Application.Hide"] = "Hide {0}",
        ["TopBar.Application.HideOthers"] = "Hide others",
        ["TopBar.Application.CloseWindow"] = "Close current window",
        ["TopBar.InputSource.None"] = "The current app has no available keyboard layouts.",
        ["TopBar.InputSource.SummaryFormat"] = "Current: {0}",
        ["TopBar.InputSource.ToolTipFormat"] = "Input method: {0}",
        ["TopBar.InputSource.SwitchFormat"] = "Switch to {0}",
        ["TopBar.Network.Wired"] = "Ethernet connected",
        ["TopBar.Network.Wireless"] = "Wi-Fi connected",
        ["TopBar.Network.DisconnectedSummary"] = "Network not connected",
        ["TopBar.Network.Disconnected"] = "Not connected",
        ["TopBar.Network.Ethernet"] = "Ethernet",
        ["TopBar.Network.Connected"] = "Connected",
        ["TopBar.Volume.ToolTipFormat"] = "Volume {0:P0}",
        ["TopBar.Volume.NoDevice"] = "No playback device available",
        ["TopBar.Volume.DeviceUnavailable"] = "Audio device is no longer available",
        ["TopBar.Volume.DeviceAutomationName"] = "Output device",
        ["TopBar.Volume.SwitchFailed"] = "Could not switch the default output device",
        ["TopBar.Bluetooth.On"] = "Bluetooth on",
        ["TopBar.Bluetooth.OnSummary"] = "Bluetooth is on.",
        ["TopBar.Bluetooth.Off"] = "Bluetooth off",
        ["TopBar.Bluetooth.OffSummary"] = "Bluetooth is off.",
        ["TopBar.Bluetooth.Unavailable"] =
            "No Bluetooth adapter is available, or the system denied access.",
        ["TopBar.Common.On"] = "On",
        ["TopBar.Common.Off"] = "Off",
        ["TopBar.Common.ToggleFailed"] = "Could not switch",
        ["TopBar.Common.Unsupported"] = "Unsupported",
        ["TopBar.Common.Unavailable"] = "Unavailable",
        ["TopBar.ControlCenter.BrightnessUnsupported"] =
            "The display does not support brightness adjustment",
        ["TopBar.Calendar.HeadingFormat"] = "dddd, MMMM d",
        ["TopBar.Calendar.Weekdays"] = "SMTWTFS",
        ["TopBar.Calendar.MonthFormat"] = "MMMM yyyy",

        // 顶部菜单栏 · 电池读数。
        ["TopBar.Battery.Unreadable"] = "Battery status unavailable",
        ["TopBar.Battery.NoBattery"] = "No battery detected",
        ["TopBar.Battery.Charging"] = "Charging",
        ["TopBar.Battery.Connected"] = "Plugged in",
        ["TopBar.Battery.Discharging"] = "On battery",
        ["TopBar.Battery.EnergySaver"] = " · Energy Saver",
        ["TopBar.Battery.Remaining"] = "\nAbout {0} h {1} min remaining",
        ["TopBar.Battery.ToolTipFormat"] = "Battery {0} · {1}",

        // 顶部菜单栏 · 通知中心。
        ["TopBar.Notifications.Syncing"] = "Syncing notifications…",
        ["TopBar.Notifications.ComponentMissing"] =
            "The notification component is not installed. Re-run the GlassDesk "
            + "installer, or see INSTALL-NOTIFICATIONS.md in the install folder.",
        ["TopBar.Notifications.InstallComponent"] = "Install notification component…",
        ["TopBar.Notifications.AuthorizeAccess"] = "Authorize notification access…",
        ["TopBar.Notifications.Dismiss"] = "Dismiss this notification",
        ["TopBar.Notifications.DismissFailed"] =
            "Could not dismiss this notification; check notification access.",
        ["TopBar.Notifications.Installing"] = "Installing the notification component…",
        ["TopBar.Notifications.InstallFailed"] =
            "Could not install the notification component: {0}",

        // 顶部菜单栏 · 托盘图标位置。
        ["TopBar.Tray.PositionSaveFailed"] =
            "Could not save the menu bar icon; the original position was restored.",
    };

    /// <summary>
    /// 简体中文文案表。
    /// </summary>
    /// <remarks>只收录从 XAML 引用的键；代码调用点仍自带中文原文，不必在此重复。</remarks>
    private static readonly Dictionary<string, string> Chinese = new(StringComparer.Ordinal)
    {
        ["Dock.Window.Title"] = "GlassDesk Dock",
        ["Dock.Window.AutomationName"] = "GlassDesk 程序坞",
        ["Dock.Entry.Launcher"] = "启动台",
        ["Dock.Entry.Launcher.Open"] = "打开启动台",
        ["Dock.Entry.ThisPc"] = "此电脑",
        ["Dock.Entry.ThisPc.Open"] = "打开此电脑",
        ["Dock.Entry.DesktopIcons"] = "切换桌面图标显示",
        ["Dock.TileStrip.AutomationName"] = "固定应用和运行窗口",
        ["Dock.Trash.ToolTip"] = "废纸篓（Windows 回收站）",
        ["Dock.Trash.Open"] = "打开回收站",
        ["DockEditor.Title.Edit"] = "编辑应用分组",
        ["DockEditor.GroupName"] = "分组名称",
        ["DockEditor.Import"] = "导入软件…",
        ["DockEditor.Import.Automation"] = "导入软件到应用库",
        ["DockEditor.ChooseApps"] = "选择要加入分组的应用",
        ["DockEditor.Cancel"] = "取消",
        ["DockEditor.Save"] = "保存",
        ["Launcher.Window.Title"] = "GlassDesk 启动台",
        ["Launcher.Window.AutomationName"] = "GlassDesk 启动台",
        ["Launcher.Add"] = "添加",
        ["Launcher.Add.Automation"] = "添加应用",
        ["Launcher.Search.Automation"] = "搜索应用",
        ["Launcher.Search.ToolTip"] = "搜索中文、英文、拼音或别名",
        ["Launcher.Group.Close"] = "关闭",
        ["Launcher.Group.Close.Automation"] = "关闭分组",
        ["Launcher.Group.Rename"] = "改名",
        ["Launcher.Group.Rename.Automation"] = "重命名文件夹",
        ["Launcher.Folder.Hint"] = "长按拖动以整理 · 拖出面板可移回启动台",
        ["Launcher.Trash.ToolTip"] = "拖到这里可从启动台移除",
        ["Launcher.PreviousPage.Automation"] = "上一页",
        ["Launcher.NextPage.Automation"] = "下一页",
        ["Launcher.Status.Automation"] = "启动台状态",
        ["Settings.Window.Title"] = "GlassDesk 设置",
        ["Settings.CategoryLabel"] = "设置分类",
        ["Settings.Page.Appearance"] = "外观",
        ["Settings.Page.Dock"] = "Dock",
        ["Settings.Page.Launcher"] = "启动台",
        ["Settings.Page.Shortcuts"] = "快捷操作",
        ["Settings.Page.Performance"] = "性能",
        ["Settings.Page.Desktop"] = "桌面",
        ["Settings.Page.Widgets"] = "小组件",
        ["Settings.Page.StageManager"] = "台前调度",
        ["Settings.Page.Backup"] = "备份恢复",
        ["Settings.Page.Sponsorship"] = "赞助支持",
        ["Settings.Page.About"] = "关于",
        ["Settings.Section.Appearance"] = "外观",
        ["Settings.Section.Dock"] = "Dock",
        ["Settings.Section.Launcher"] = "启动台",
        ["Settings.Section.Shortcuts"] = "快捷操作",
        ["Settings.Section.Performance"] = "性能",
        ["Settings.Section.Desktop"] = "桌面",
        ["Settings.Section.Widgets"] = "桌面小组件",
        ["Settings.Section.StageManager"] = "台前调度",
        ["Settings.Section.Backup"] = "备份与恢复",
        ["Settings.Section.Sponsorship"] = "赞助支持",
        ["Settings.Section.About"] = "关于",
        ["Settings.Advanced"] = "高级",
        ["Settings.ResetCurrentPage"] = "恢复当前页默认",
        ["Settings.Close"] = "关闭",
        ["Settings.Appearance.Language"] = "界面语言",
        ["Settings.Language.System"] = "跟随系统",
        ["Settings.Language.Chinese"] = "简体中文",
        ["Settings.Appearance.Language.Hint"] =
            "切换后立即生效。英文界面仍在逐步完善，遇到未翻译的内容欢迎反馈。",
        ["Settings.Appearance.Material"] = "玻璃材质",
        ["Settings.Appearance.Material.Liquid"] = "液态玻璃",
        ["Settings.Appearance.Material.Frosted"] = "磨砂玻璃",
        ["Settings.Appearance.Material.Hint"] = "Dock 与启动台共用同一种背景材质。",
        ["Settings.Appearance.DockTransparency"] = "Dock 透明度",
        ["Settings.Appearance.LauncherTransparency"] = "启动台透明度",
        ["Settings.Opacity.Opaque"] = "不透明",
        ["Settings.Opacity.Transparent"] = "透明",
        ["Settings.Appearance.Transparency.Hint"] = "默认 Dock 90%、启动台 20%。",
        ["Settings.Appearance.LaunchpadIconStyle"] = "启动台图标样式",
        ["Settings.IconStyle.Filled"] = "实心",
        ["Settings.IconStyle.Outline"] = "空心",
        ["Settings.Appearance.LaunchpadIconStyle.Hint"] = "Dock 上启动台按钮的图标样式。",
        ["Settings.Appearance.DockIconBrightness"] = "Dock 常驻图标亮度",
        ["Settings.Brightness.Black"] = "黑色",
        ["Settings.Brightness.White"] = "白色",
        ["Settings.Appearance.DockIconBrightness.Hint"] =
            "启动台、此电脑与切换桌面图标三个常驻图标的颜色。",
        ["Settings.Appearance.LauncherTextBrightness"] = "启动台文本亮度",
        ["Settings.Appearance.LauncherTextBrightness.Hint"] =
            "启动台中的应用名称与分组名称颜色。",
        ["Settings.Appearance.ReduceMotion"] = "减少动画",
        ["Settings.Dock.Hint"] = "Dock 的显示方式、常驻图标与整体尺寸。",
        ["Settings.Dock.DisplayMode"] = "显示方式",
        ["Settings.Dock.Mode.AlwaysVisible"] = "常驻显示",
        ["Settings.Dock.Mode.AutoHide"] = "自动隐藏",
        ["Settings.Dock.DisplayMode.Hint"] = "自动隐藏：指针悬停时显示，离开后收起。",
        ["Settings.Dock.PinnedIcons"] = "常驻图标",
        ["Settings.Dock.Entry.Launcher"] = "启动台",
        ["Settings.Dock.Entry.ThisPc"] = "此电脑",
        ["Settings.Dock.Entry.DesktopIcons"] = "切换桌面图标",
        ["Settings.Dock.PinnedIcons.Hint"] =
            "按上述顺序固定在 Dock 左侧；「切换桌面图标」用于一键显示或隐藏桌面图标。",
        ["Settings.Dock.WindowManagement"] = "窗口管理",
        ["Settings.Dock.ShowRunningWindows"] = "显示未固定的运行窗口",
        ["Settings.Dock.TaskbarMode"] = "任务栏模式",
        ["Settings.Dock.TaskbarMode.Native"] = "Windows 原生任务栏",
        ["Settings.Dock.TaskbarMode.MenuBar"] = "macOS 风格菜单栏",
        ["Settings.Dock.TaskbarMode.Hint"] =
            "选择菜单栏模式时隐藏原生任务栏，退出 GlassDesk 后自动恢复。",
        ["Settings.Dock.MenuBarBehavior"] = "菜单栏操作",
        ["Settings.Dock.MenuBar.AppMenus"] = "显示当前应用的菜单",
        ["Settings.Dock.MenuBar.ScrollVolume"] = "在音量图标上滚动调节音量",
        ["Settings.Dock.MenuBar.DoubleClickDesktop"] = "双击菜单栏空白区域显示桌面",
        ["Settings.Dock.Placement"] = "位置",
        ["Settings.Dock.Placement.BottomCenter"] = "底部居中",
        ["Settings.Dock.Placement.BottomLeft"] = "底部左侧",
        ["Settings.Dock.Placement.BottomRight"] = "底部右侧",
        ["Settings.Dock.Placement.TopCenter"] = "顶部居中",
        ["Settings.Dock.Scale"] = "缩放比例",
        ["Settings.Dock.MagnificationPeak"] = "放大倍数（1–2 倍）",
        ["Settings.Dock.MagnificationRange"] = "放大范围（1–6 枚）",
        ["Settings.Dock.FrameLength"] = "长度（逻辑像素）",
        ["Settings.Dock.FitContentWidth"] = "自适应内容宽度",
        ["Settings.Dock.OffsetX"] = "水平偏移（逻辑像素）",
        ["Settings.Dock.OffsetY"] = "垂直偏移（逻辑像素）",
        ["Settings.Launcher.Rows"] = "行数（2–10）",
        ["Settings.Launcher.Columns"] = "列数（2–12）",
        ["Settings.Launcher.FocusSearch"] = "打开时聚焦搜索",
        ["Settings.Launcher.RememberPage"] = "记住当前浏览页",
        ["Settings.Shortcuts.WinKeySwitcher"] = "单击 Win 键打开窗口切换",
        ["Settings.Shortcuts.WinKeySwitcher.Hint"] = "使用方向键或鼠标选择窗口，按 Esc 关闭。",
        ["Settings.Shortcuts.Recorder.Hint"] =
            "点击快捷键即可录制键盘组合、标点键、鼠标侧键或滚轮方向，录制后自动保存。Esc 取消，Backspace / Delete 清除绑定。",
        ["Settings.Shortcut.ToggleLauncher"] = "打开/关闭启动台",
        ["Settings.Shortcut.NextPage"] = "下一页",
        ["Settings.Shortcut.PreviousPage"] = "上一页",
        ["Settings.Shortcut.ToggleDesktopIcons"] = "切换桌面图标",
        ["Settings.Shortcut.ToggleDockRevealLock"] = "锁定 Dock 全屏唤出",
        ["Settings.Shortcut.FocusMenuBar"] = "聚焦菜单栏",
        ["Settings.Shortcut.FocusMenuBar.Hint"] =
            "聚焦菜单栏后：← / → 在菜单间移动，回车或方向键下打开菜单，Esc 逐层收起并退出键盘模式。",
        ["Settings.Performance.AutoSuspend"] = "全屏应用运行时自动休眠",
        ["Settings.Performance.AutoSuspend.Hint"] =
            "应用全屏时自动收起 Dock 与菜单栏并暂停后台开销，退出全屏后恢复。也可通过托盘菜单手动休眠。",
        ["Settings.Desktop.Icons"] = "桌面图标",
        ["Settings.Desktop.Icons.Hint"] = "显示或隐藏 Windows 桌面图标。",
        ["Settings.Desktop.ToggleIcons"] = "切换桌面图标显示",
        ["Settings.Desktop.Taskbar"] = "Windows 任务栏",
        ["Settings.Desktop.Taskbar.AutoHide"] = "自动隐藏系统任务栏",
        ["Settings.Desktop.Taskbar.Hint"] = "管理 Windows 任务栏与系统透明效果。",
        ["Settings.Desktop.Taskbar.OpenSettings"] = "打开任务栏设置",
        ["Settings.Desktop.Taskbar.OpenTransparency"] = "打开透明效果设置",
        ["Settings.Widgets.Title"] = "显示内容",
        ["Settings.Widgets.Hint"] =
            "常驻桌面右上角，始终位于普通窗口下方，不遮挡工作内容。勾选要显示的小组件。",
        ["Settings.Widgets.Enabled"] = "显示桌面小组件",
        ["Settings.Widgets.Clock"] = "时钟与农历",
        ["Settings.Widgets.SystemStatus"] = "系统状态（CPU、内存、磁盘、网络、电池）",
        ["Widget.Window.Title"] = "GlassDesk 桌面小组件",
        ["Widget.Window.AutomationName"] = "GlassDesk 桌面小组件",
        ["Widget.Lunar.Label"] = "农历",
        ["Widget.SystemStatus.Heading"] = "系统状态",
        ["Widget.Metric.Cpu"] = "CPU",
        ["Widget.Metric.Memory"] = "内存",
        ["Widget.Metric.Disk"] = "磁盘",
        ["Widget.Metric.Network"] = "网络",
        ["Widget.Metric.Battery"] = "电池",
        ["Settings.StageManager.Strip"] = "窗口栏",
        ["Settings.StageManager.Hint"] =
            "把主屏已打开的窗口列在屏幕左缘。平时收在屏幕外，指针顶到左边缘时滑出，移开后自动收起；点击其中一项会把对应窗口带到前台。",
        ["Settings.StageManager.Enabled"] = "启用台前调度",
        ["Settings.Backup.Hint"] =
            "备份包含 GlassDesk 的设置、应用库、Dock 与启动台布局及自定义图标。恢复前会先保存一份当前数据副本。请选择一个文件夹创建备份，或选择已有备份文件夹进行恢复。",
        ["Settings.Backup.Create"] = "创建备份",
        ["Settings.Backup.Restore"] = "从备份恢复",
        ["Settings.Backup.Delete.Hint"] =
            "删除用户数据不会卸载程序，也不会更改登录启动项。建议先把备份保存到 GlassDesk 数据目录之外。此操作会删除目录内的设置、应用库、布局、自定义图标、内部备份与日志；外部导入文件原件及目录外备份会保留。",
        ["Settings.Backup.Delete"] = "删除全部 GlassDesk 数据",
        ["Settings.Sponsorship.Free"] =
            "GlassDesk 全部功能免费提供。赞助完全自愿，不赞助也能使用全部功能，无需付费解锁。",
        ["Settings.Sponsorship.Note"] =
            "如果本修改版对您有帮助，可以自愿支持本修改版维护者；收款方与原作者无关。",
        ["Settings.Sponsorship.Alipay"] = "支付宝",
        ["Settings.Sponsorship.Wechat"] = "微信支付",
        ["Settings.Sponsorship.Pay"] = "赞助",
        ["Settings.Sponsorship.Hint"] =
            "选择支付方式后点击“赞助”查看收款码，扫码后可在手机端自定义金额。",
        ["Settings.SponsorWindow.RecipientNotice"] =
            "收款方是本非官方修改版维护者，与原作者 everlosttime 无关。",
        ["Settings.SponsorWindow.AmountNotice"] =
            "赞助金额由您决定：扫码后在手机端输入任意金额，付款结果以支付应用显示为准。",
        ["Settings.SponsorWindow.FreeNotice"] = "软件免费，赞助完全自愿。不赞助也能使用全部功能。",
        ["Settings.About.Description"] =
            "本软件是基于 GlassDesk 1.4.0 的非官方修改版。原作者：everlosttime。",
        ["Settings.About.OriginalRepo"] = "原产品：https://github.com/everlosttime/glassdesk",
        ["Settings.About.OpenSourceRepo"] =
            "公开源码：https://github.com/everlosttime/glassdesk-open-source",
        ["Settings.About.CheckUpdate"] = "检查更新",
        ["Settings.About.Update.Hint"] = "启动时会自动检查新版本，也可以手动检查。",
        ["Settings.About.Autostart"] = "登录时启动 GlassDesk（仅当前用户）",
        ["Settings.About.Uninstall"] = "卸载 GlassDesk",
        ["Settings.About.Diagnostics"] = "运行环境与数据位置",
        ["TopBar.Window.Title"] = "GlassDesk 顶部菜单状态栏",
        ["TopBar.Window.AutomationName"] = "GlassDesk 顶部菜单状态栏",
        ["TopBar.Start.ToolTip"] = "开始（右键打开 Windows 快捷菜单）",
        ["TopBar.Start.AutomationName"] = "Windows 开始菜单",
        ["TopBar.Application.ToolTip"] = "当前应用",
        ["TopBar.Tray.AutomationName"] = "菜单栏常驻后台图标",
        ["TopBar.More.ToolTip"] = "更多菜单栏图标",
        ["TopBar.Tray.Overflow.AutomationName"] = "顶部栏后台图标",
        ["TopBar.InputSource.ToolTip"] = "输入法",
        ["TopBar.InputSource.AutomationName"] = "输入法",
        ["TopBar.Bluetooth.ToolTip"] = "蓝牙",
        ["TopBar.Bluetooth.AutomationName"] = "蓝牙",
        ["TopBar.Network.ToolTip"] = "网络",
        ["TopBar.Network.AutomationName"] = "顶部栏网络",
        ["TopBar.Volume.ToolTip"] = "声音",
        ["TopBar.Volume.AutomationName"] = "顶部栏音量",
        ["TopBar.Battery.ToolTip"] = "电池",
        ["TopBar.Battery.AutomationName"] = "顶部栏电池",
        ["TopBar.Notifications.ToolTip"] = "通知中心",
        ["TopBar.Notifications.AutomationName"] = "顶部栏通知",
        ["TopBar.ControlCenter.ToolTip"] = "控制中心",
        ["TopBar.ControlCenter.AutomationName"] = "顶部栏控制中心",
        ["TopBar.Calendar.ToolTip"] = "日期与日历",
        ["TopBar.Calendar.AutomationName"] = "顶部栏日历",
        ["TopBar.Network.Heading"] = "网络",
        ["TopBar.InputSource.Heading"] = "输入法",
        ["TopBar.Bluetooth.Heading"] = "蓝牙",
        ["TopBar.Battery.Heading"] = "电池",
        ["TopBar.Notifications.Heading"] = "通知中心",
        ["TopBar.Volume.Heading"] = "声音",
        ["TopBar.ControlCenter.Heading"] = "控制中心",
        ["TopBar.Network.WifiSettings"] = "Wi-Fi 设置…",
        ["TopBar.Network.Settings"] = "网络设置…",
        ["TopBar.Bluetooth.Settings"] = "蓝牙设置…",
        ["TopBar.Battery.PowerSettings"] = "电源与电池设置…",
        ["TopBar.Notifications.Refresh"] = "刷新",
        ["TopBar.Volume.Settings"] = "声音设置…",
        ["TopBar.Volume.MainAutomationName"] = "系统主音量",
        ["TopBar.Volume.DeviceAutomationName"] = "输出设备",
        ["TopBar.Volume.Mute"] = "静音",
        ["TopBar.Calendar.PreviousMonth"] = "上个月",
        ["TopBar.Calendar.NextMonth"] = "下个月",
        ["TopBar.Calendar.MonthAutomationName"] = "顶部栏月历",
        ["TopBar.Network.Disconnected"] = "未连接",
        ["TopBar.Common.Off"] = "关闭",
        ["TopBar.ControlCenter.Wifi.AutomationName"] = "控制中心 Wi-Fi",
        ["TopBar.ControlCenter.Bluetooth.AutomationName"] = "控制中心蓝牙",
        ["TopBar.ControlCenter.Display"] = "显示器",
        ["TopBar.ControlCenter.Brightness.AutomationName"] = "显示器亮度",
        ["TopBar.ControlCenter.ShowDesktop"] = "显示桌面",
        ["TopBar.ControlCenter.TaskManager"] = "打开任务管理器",
        ["TopBar.ControlCenter.WindowsSettings"] = "打开 Windows 设置",
        ["TopBar.ControlCenter.GlassDeskSettings"] = "GlassDesk 设置…",
    };

    /// <summary>当前生效的界面语言。由宿主在启动与切换时写入。</summary>
    public static AppLanguage Current { get; set; } = AppLanguage.System;

    /// <summary>按当前语言取文案；没有对应英文时返回传入的简体中文原文。</summary>
    /// <param name="key">语义键，与英文表中的键一致。</param>
    /// <param name="simplifiedChinese">英文缺失时使用的简体中文原文。</param>
    public static string Get(string key, string simplifiedChinese)
        => IsEnglish(Current) && English.TryGetValue(key, out var text) ? text : simplifiedChinese;

    /// <summary>按语义键取文案，中文取自中文表；缺表时回落到键名。</summary>
    /// <param name="key">语义键，与两张表共用。</param>
    public static string Get(string key)
    {
        if (IsEnglish(Current) && English.TryGetValue(key, out var text)) return text;
        // 英文缺失时宁可回落到中文，也不要把语义键显示给用户。
        return Chinese.TryGetValue(key, out var chinese) ? chinese : key;
    }

    /// <summary>取带占位符的文案，并按当前区域性填充参数。</summary>
    /// <param name="key">语义键，与英文表中的键一致。</param>
    /// <param name="simplifiedChinese">英文缺失时使用的简体中文模板。</param>
    /// <param name="arguments">占位符参数。</param>
    public static string Format(string key, string simplifiedChinese, params object?[] arguments)
        => string.Format(CultureInfo.CurrentCulture, Get(key, simplifiedChinese), arguments);

    /// <summary>取带占位符的文案，并按固定区域性填充参数。</summary>
    /// <remarks>
    /// 环境报告这类诊断转储含版本号、计数与路径，无论用户处于哪种区域设置下读起来都应一致，
    /// 因此不走 <see cref="Format(string, string, object?[])"/> 的当前区域性。
    /// </remarks>
    /// <param name="key">语义键，与英文表中的键一致。</param>
    /// <param name="simplifiedChinese">英文缺失时使用的简体中文模板。</param>
    /// <param name="arguments">占位符参数。</param>
    public static string FormatInvariant(string key, string simplifiedChinese, params object?[] arguments)
        => string.Format(CultureInfo.InvariantCulture, CompositeFormat.Parse(Get(key, simplifiedChinese)), arguments);

    /// <summary>指定语言是否应使用英文表。</summary>
    /// <param name="language">待判定的语言。</param>
    public static bool IsEnglish(AppLanguage language) => language switch
    {
        AppLanguage.English => true,
        AppLanguage.SimplifiedChinese => false,
        _ => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "zh",
    };
}
