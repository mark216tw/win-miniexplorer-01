using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.Services;

public sealed class JsonSettingsServiceTests : IDisposable
{
    private readonly string _tempDir;

    public JsonSettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "MiniExplorerTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task SaveAndLoadAsync_RoundTripsSettings()
    {
        var filePath = Path.Combine(_tempDir, "settings.json");
        var service = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, filePath);

        var original = new AppSettings
        {
            DisplayMode = AppDisplayMode.Dark,
            ThemePreset = AppThemePreset.EyeCareYellow,
            DisplayFontSize = 16,
            PaneCount = 3,
            IsDualPaneEnabled = true,
            IsPreviewPaneVisible = true,
            ShowHiddenFiles = true,
            AutoSyncTreeToFolder = true,
            AutoRefreshDrives = false,
            SidebarWidth = 248,
            PreviewPaneWidth = 340,
            ColumnWidths = new ColumnWidthsSettings
            {
                NameWidth = 360,
                DateModifiedWidth = 150,
                TypeWidth = 120,
                SizeWidth = 96,
                ColumnOrder = [FileSortColumn.Name, FileSortColumn.Size, FileSortColumn.DateModified, FileSortColumn.Type]
            },
            WindowState = new WindowStateSettings { X = 100, Y = 80, Width = 1400, Height = 900, IsMaximized = false },
            ThirdPaneTabs = [new TabSessionState { Path = @"C:\Third", IsLocked = true }],
            ThirdActiveTabIndex = 0,
            Bookmarks = [new BookmarkItem { Name = "Work", Path = @"C:\Work" }],
            DirectorySortPreferences = new Dictionary<string, DirectorySortPreference>
            {
                [@"C:\Work"] = new() { Column = FileSortColumn.DateModified, Direction = FileSortDirection.Descending }
            },
            SystemContextMenu = new SystemContextMenuSettings
            {
                FolderMenuItems = ["VSCode", "7-Zip"],
                FileMenuItems = ["7-Zip", "Notepad++"]
            }
        };

        await service.SaveAsync(original);
        var loaded = await service.LoadAsync();

        Assert.Equal(AppDisplayMode.Dark, loaded.DisplayMode);
        Assert.Equal(AppThemePreset.EyeCareYellow, loaded.ThemePreset);
        Assert.Equal(16, loaded.DisplayFontSize);
        Assert.Equal(3, loaded.PaneCount);
        Assert.True(loaded.IsDualPaneEnabled);
        Assert.Equal(3, loaded.ResolvePaneCount());
        Assert.True(loaded.IsPreviewPaneVisible);
        Assert.True(loaded.ShowHiddenFiles);
        Assert.True(loaded.AutoSyncTreeToFolder);
        Assert.False(loaded.AutoRefreshDrives);
        Assert.Equal(248, loaded.SidebarWidth);
        Assert.Equal(340, loaded.PreviewPaneWidth);
        Assert.Equal(360, loaded.ColumnWidths.NameWidth);
        Assert.Equal(150, loaded.ColumnWidths.DateModifiedWidth);
        Assert.Equal(120, loaded.ColumnWidths.TypeWidth);
        Assert.Equal(96, loaded.ColumnWidths.SizeWidth);
        Assert.Equal(
            [FileSortColumn.Name, FileSortColumn.Size, FileSortColumn.DateModified, FileSortColumn.Type],
            loaded.ColumnWidths.ColumnOrder);
        Assert.Equal(1400, loaded.WindowState.Width);
        Assert.Single(loaded.ThirdPaneTabs);
        Assert.Equal(@"C:\Third", loaded.ThirdPaneTabs[0].Path);
        Assert.True(loaded.ThirdPaneTabs[0].IsLocked);
        Assert.Single(loaded.Bookmarks);
        Assert.Equal("Work", loaded.Bookmarks[0].Name);
        Assert.True(loaded.DirectorySortPreferences.TryGetValue(@"C:\Work", out var workSort));
        Assert.Equal(FileSortColumn.DateModified, workSort.Column);
        Assert.Equal(FileSortDirection.Descending, workSort.Direction);
        Assert.Equal(["VSCode", "7-Zip"], loaded.SystemContextMenu.FolderMenuItems);
        Assert.Equal(["7-Zip", "Notepad++"], loaded.SystemContextMenu.FileMenuItems);

        // Verify synchronous Save (used during window close) and new theme presets round-trip cleanly
        original.SidebarWidth = 210;
        original.ThemePreset = AppThemePreset.MidnightIndigo;
        service.Save(original);
        var loadedSync = await service.LoadAsync();
        Assert.Equal(210, loadedSync.SidebarWidth);
        Assert.Equal(AppThemePreset.MidnightIndigo, loadedSync.ThemePreset);
    }

    [Fact]
    public async Task LoadAsync_LegacyDualPaneSetting_MigratesToTwoPanes()
    {
        var filePath = Path.Combine(_tempDir, "settings.json");
        await File.WriteAllTextAsync(filePath, """{"isDualPaneEnabled":true}""");

        var service = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, filePath);
        var loaded = await service.LoadAsync();

        Assert.Equal(0, loaded.PaneCount);
        Assert.True(loaded.IsDualPaneEnabled);
        Assert.Equal(2, loaded.ResolvePaneCount());
    }

    [Fact]
    public async Task LoadAsync_CorruptJson_ReturnsDefaultsAndBacksUpFile()
    {
        var filePath = Path.Combine(_tempDir, "settings.json");
        await File.WriteAllTextAsync(filePath, "{ invalid json !!!");

        var service = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, filePath);
        var loaded = await service.LoadAsync();

        Assert.NotNull(loaded);
        Assert.Equal(AppDisplayMode.System, loaded.DisplayMode);
        Assert.False(loaded.AutoSyncTreeToFolder);
        Assert.True(loaded.AutoRefreshDrives);
        Assert.True(Directory.GetFiles(_tempDir, "settings.json.corrupt.*.bak").Length > 0);
    }

    [Fact]
    public async Task ExportAndImportBookmarksAsync_MergeDeduplicatesAndReplaceOverwrites()
    {
        var settingsPath = Path.Combine(_tempDir, "settings.json");
        var exportPath = Path.Combine(_tempDir, "bookmarks.json");
        var service = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, settingsPath);

        var exported = new List<BookmarkItem>
        {
            new() { Name = "Alpha", Path = @"C:\Alpha" },
            new() { Name = "Beta", Path = @"C:\Beta" }
        };
        await service.ExportBookmarksAsync(exportPath, exported);

        var current = new List<BookmarkItem>
        {
            new() { Name = "AlphaOld", Path = @"c:\alpha" },
            new() { Name = "Gamma", Path = @"C:\Gamma" }
        };

        var mergeResult = await service.ImportBookmarksAsync(exportPath, current, BookmarkImportMode.Merge);
        Assert.Equal(1, mergeResult.ImportedCount);
        Assert.Equal(1, mergeResult.SkippedDuplicateCount);
        Assert.Equal(3, mergeResult.ResultingBookmarks.Count);

        var replaceResult = await service.ImportBookmarksAsync(exportPath, current, BookmarkImportMode.Replace);
        Assert.Equal(2, replaceResult.ImportedCount);
        Assert.Equal(0, replaceResult.SkippedDuplicateCount);
        Assert.Equal(2, replaceResult.ResultingBookmarks.Count);
    }

    [Fact]
    public async Task ImportBookmarksAsync_InvalidJson_Throws()
    {
        var settingsPath = Path.Combine(_tempDir, "settings.json");
        var badPath = Path.Combine(_tempDir, "bad.json");
        await File.WriteAllTextAsync(badPath, "not-json");

        var service = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, settingsPath);
        await Assert.ThrowsAnyAsync<Exception>(() =>
            service.ImportBookmarksAsync(badPath, [], BookmarkImportMode.Merge));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
