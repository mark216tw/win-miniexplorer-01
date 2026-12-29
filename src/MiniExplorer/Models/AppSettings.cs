namespace Com.MiniExplorer.Models;

public sealed class AppSettings
{
    public AppDisplayMode DisplayMode { get; set; } = AppDisplayMode.System;

    public AppThemePreset ThemePreset { get; set; } = AppThemePreset.ClassicBlue;

    public double DisplayFontSize { get; set; } = 13;

    public WindowStateSettings WindowState { get; set; } = new();

    public double SidebarWidth { get; set; } = 204;

    public double PreviewPaneWidth { get; set; } = 280;

    public double LeftPaneWeight { get; set; } = 1.0;

    public double RightPaneWeight { get; set; } = 1.0;

    public double ThirdPaneWeight { get; set; } = 1.0;

    public ColumnWidthsSettings ColumnWidths { get; set; } = new();

    public ColumnWidthsSettings? RightPaneColumnWidths { get; set; }

    public ColumnWidthsSettings? ThirdPaneColumnWidths { get; set; }

    public int PaneCount { get; set; }

    public bool IsDualPaneEnabled { get; set; }

    public bool IsPreviewPaneVisible { get; set; }

    public bool IsSidebarVisible { get; set; } = true;

    public bool ShowHiddenFiles { get; set; }

    /// <summary>True when a plain right-click opens the app's menu and Shift+right-click the Windows one.</summary>
    public bool PreferAppContextMenu { get; set; }

    public bool AutoSyncTreeToFolder { get; set; }

    public bool AutoRefreshDrives { get; set; } = true;

    public FileViewMode DefaultViewMode { get; set; } = FileViewMode.Details;

    /// <summary>The tab list shared by all panes; the ActiveTabIndex values point into it.</summary>
    public List<TabSessionState> Tabs { get; set; } = [];

    // LeftPaneTabs, RightPaneTabs and ThirdPaneTabs are only read, from settings saved before 1.9.
    public List<TabSessionState> LeftPaneTabs { get; set; } = [];

    public int LeftActiveTabIndex { get; set; }

    public List<TabSessionState> RightPaneTabs { get; set; } = [];

    public int RightActiveTabIndex { get; set; }

    public List<TabSessionState> ThirdPaneTabs { get; set; } = [];

    public int ThirdActiveTabIndex { get; set; }

    public List<BookmarkItem> Bookmarks { get; set; } = [];

    public Dictionary<string, DirectorySortPreference> DirectorySortPreferences { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    public SystemContextMenuSettings SystemContextMenu { get; set; } = new();

    /// <summary>The shared tabs and which one each pane shows; -1 means none.</summary>
    public (IReadOnlyList<TabSessionState> Tabs, int LeftIndex, int RightIndex, int ThirdIndex) ResolveTabSession()
    {
        if (Tabs.Count > 0)
        {
            return (Tabs, LeftActiveTabIndex, RightActiveTabIndex, ThirdActiveTabIndex);
        }

        static int Offset(List<TabSessionState> tabs, int index, int start) =>
            tabs.Count == 0 ? -1 : start + Math.Clamp(index, 0, tabs.Count - 1);

        return (
            [.. LeftPaneTabs, .. RightPaneTabs, .. ThirdPaneTabs],
            Offset(LeftPaneTabs, LeftActiveTabIndex, 0),
            Offset(RightPaneTabs, RightActiveTabIndex, LeftPaneTabs.Count),
            Offset(ThirdPaneTabs, ThirdActiveTabIndex, LeftPaneTabs.Count + RightPaneTabs.Count));
    }

    public int ResolvePaneCount() => PaneLayout.Normalize(PaneCount, IsDualPaneEnabled);
}
