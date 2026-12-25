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

    public bool AutoSyncTreeToFolder { get; set; }

    public bool AutoRefreshDrives { get; set; } = true;

    public FileViewMode DefaultViewMode { get; set; } = FileViewMode.Details;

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

    public int ResolvePaneCount() => PaneLayout.Normalize(PaneCount, IsDualPaneEnabled);
}
