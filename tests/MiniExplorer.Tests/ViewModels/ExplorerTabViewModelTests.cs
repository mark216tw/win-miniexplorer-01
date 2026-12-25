using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class ExplorerTabViewModelTests : IDisposable
{
    private readonly string _root;
    private readonly string _subDir;
    private readonly FileSystemService _fs;

    public ExplorerTabViewModelTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "MiniExplorerTabTests_" + Guid.NewGuid().ToString("N"));
        _subDir = Path.Combine(_root, "SubFolder");
        Directory.CreateDirectory(_subDir);
        File.WriteAllText(Path.Combine(_root, "alpha.txt"), "12345");
        File.WriteAllText(Path.Combine(_root, "zeta.log"), "1");
        _fs = new FileSystemService(NullLogger<FileSystemService>.Instance);
    }

    [Fact]
    public async Task NavigationHistory_BackForwardAndUpWorkCorrectly()
    {
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);
        await tab.NavigateAsync(_subDir);

        Assert.True(tab.CanGoBack);
        Assert.False(tab.CanGoForward);
        Assert.True(tab.CanGoUp);

        await tab.GoBackAsync();
        Assert.Equal(_root, tab.CurrentPath);
        Assert.True(tab.CanGoForward);

        await tab.GoForwardAsync();
        Assert.Equal(_subDir, tab.CurrentPath);

        await tab.GoUpAsync();
        Assert.Equal(_root, tab.CurrentPath);
    }

    [Fact]
    public async Task FilterAndSort_UpdatesItemsInstantly()
    {
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);

        Assert.Equal(3, tab.Items.Count);
        Assert.True(tab.Items[0].IsDirectory);

        tab.FilterText = "zeta";
        Assert.Single(tab.Items);
        Assert.Equal("zeta.log", tab.Items[0].Name);

        tab.FilterText = string.Empty;
        tab.SortBy(FileSortColumn.Size);
        // Ascending: directory stays first, then smallest file (zeta.log) before alpha.txt
        Assert.Equal(FileSortColumn.Size, tab.SortColumn);
        Assert.Equal(FileSortDirection.Ascending, tab.SortDirection);
        Assert.Equal("SubFolder", tab.Items[0].Name);
        Assert.Equal("zeta.log", tab.Items[1].Name);
        Assert.Equal("alpha.txt", tab.Items[2].Name);

        // Descending: files come first (largest to smallest), then directories
        tab.SortBy(FileSortColumn.Size);
        Assert.Equal(FileSortDirection.Descending, tab.SortDirection);
        Assert.Equal("alpha.txt", tab.Items[0].Name);
        Assert.Equal("zeta.log", tab.Items[1].Name);
        Assert.Equal("SubFolder", tab.Items[2].Name);

        // Third click: unsorted (None)
        tab.SortBy(FileSortColumn.Size);
        Assert.Equal(FileSortDirection.None, tab.SortDirection);
        Assert.Equal(3, tab.Items.Count);
    }

    [Fact]
    public async Task SortByNameAndDate_AscendingFoldersFirst_DescendingFilesFirst()
    {
        var secondDir = Path.Combine(_root, "ZDir");
        Directory.CreateDirectory(secondDir);
        var older = new DateTime(2024, 1, 1, 10, 0, 0);
        var newer = new DateTime(2025, 6, 1, 10, 0, 0);
        File.SetLastWriteTime(Path.Combine(_root, "alpha.txt"), older);
        File.SetLastWriteTime(Path.Combine(_root, "zeta.log"), newer);

        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);

        // Default is Name Ascending -> folders first (SubFolder, ZDir), then files (alpha.txt, zeta.log)
        Assert.Equal(FileSortColumn.Name, tab.SortColumn);
        Assert.Equal(FileSortDirection.Ascending, tab.SortDirection);
        Assert.True(tab.Items[0].IsDirectory);
        Assert.True(tab.Items[1].IsDirectory);
        Assert.False(tab.Items[2].IsDirectory);
        Assert.False(tab.Items[3].IsDirectory);

        // Name Descending -> files first (zeta.log, alpha.txt), then folders (ZDir, SubFolder)
        tab.SortBy(FileSortColumn.Name);
        Assert.Equal(FileSortDirection.Descending, tab.SortDirection);
        Assert.Equal("zeta.log", tab.Items[0].Name);
        Assert.Equal("alpha.txt", tab.Items[1].Name);
        Assert.Equal("ZDir", tab.Items[2].Name);
        Assert.Equal("SubFolder", tab.Items[3].Name);

        // DateModified Ascending -> folders first, then older file before newer file
        tab.SortBy(FileSortColumn.DateModified);
        Assert.Equal(FileSortDirection.Ascending, tab.SortDirection);
        Assert.True(tab.Items[0].IsDirectory);
        Assert.True(tab.Items[1].IsDirectory);
        Assert.Equal("alpha.txt", tab.Items[2].Name);
        Assert.Equal("zeta.log", tab.Items[3].Name);

        // DateModified Descending -> files first (newer before older), then folders
        tab.SortBy(FileSortColumn.DateModified);
        Assert.Equal(FileSortDirection.Descending, tab.SortDirection);
        Assert.Equal("zeta.log", tab.Items[0].Name);
        Assert.Equal("alpha.txt", tab.Items[1].Name);
        Assert.True(tab.Items[2].IsDirectory);
        Assert.True(tab.Items[3].IsDirectory);
    }

    [Fact]
    public async Task SilentRefresh_UpdatesItemMetadataInPlaceWithoutReplacingInstance()
    {
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);

        var originalSubDir = tab.Items.Single(i => i.Name == "SubFolder");
        var collectionChangedCount = 0;
        tab.Items.CollectionChanged += (_, _) => collectionChangedCount++;

        // Touch the subdirectory timestamp (simulating frequent writes inside D:\TEMP).
        var newTime = DateTime.Now.AddMinutes(5);
        Directory.SetLastWriteTime(_subDir, newTime);

        await tab.RefreshAsync();

        var refreshedSubDir = tab.Items.Single(i => i.Name == "SubFolder");
        Assert.Same(originalSubDir, refreshedSubDir);
        Assert.Equal(0, collectionChangedCount);
        Assert.Equal(newTime.ToString("yyyy/MM/dd HH:mm"), refreshedSubDir.DateModifiedDisplay);
    }

    [Fact]
    public async Task NavigateToAnotherDirectory_FiresSingleCollectionResetNotification()
    {
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);

        for (var i = 0; i < 20; i++)
        {
            File.WriteAllText(Path.Combine(_subDir, $"file_{i:D2}.txt"), "data");
        }

        var eventCount = 0;
        tab.Items.CollectionChanged += (_, _) => eventCount++;

        await tab.NavigateAsync(_subDir);

        Assert.Equal(20, tab.Items.Count);
        Assert.Equal(1, eventCount);
    }

    [Fact]
    public async Task DirectorySortPreference_RemembersAndRestoresSortPerDirectory()
    {
        var sortService = new DirectorySortService();
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance, null, sortService);

        await tab.NavigateAsync(_root);
        Assert.Equal(FileSortColumn.Name, tab.SortColumn);
        Assert.Equal(FileSortDirection.Ascending, tab.SortDirection);

        // Sort _root by Size Descending
        tab.SetSort(FileSortColumn.Size, FileSortDirection.Descending);
        Assert.Equal(FileSortColumn.Size, tab.SortColumn);
        Assert.Equal(FileSortDirection.Descending, tab.SortDirection);
        Assert.Equal("alpha.txt", tab.Items[0].Name);

        // Navigate to _subDir -> should use default Name Ascending
        await tab.NavigateAsync(_subDir);
        Assert.Equal(FileSortColumn.Name, tab.SortColumn);
        Assert.Equal(FileSortDirection.Ascending, tab.SortDirection);

        // Sort _subDir by DateModified Ascending
        tab.SortBy(FileSortColumn.DateModified);
        Assert.Equal(FileSortColumn.DateModified, tab.SortColumn);
        Assert.Equal(FileSortDirection.Ascending, tab.SortDirection);

        // Go back to _root -> should restore Size Descending
        await tab.GoBackAsync();
        Assert.Equal(FileSortColumn.Size, tab.SortColumn);
        Assert.Equal(FileSortDirection.Descending, tab.SortDirection);
        Assert.Equal("alpha.txt", tab.Items[0].Name);

        // Go forward to _subDir -> should restore DateModified Ascending
        await tab.GoForwardAsync();
        Assert.Equal(FileSortColumn.DateModified, tab.SortColumn);
        Assert.Equal(FileSortDirection.Ascending, tab.SortDirection);
    }

    [Fact]
    public async Task NavigateToAnotherDirectory_ClearsFilterTextAndShowsAllItems()
    {
        File.WriteAllText(Path.Combine(_subDir, "inside_a.txt"), "a");
        File.WriteAllText(Path.Combine(_subDir, "inside_b.txt"), "b");

        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);

        tab.FilterText = "Sub";
        Assert.Single(tab.Items);
        Assert.Equal("SubFolder", tab.Items[0].Name);

        var eventCount = 0;
        tab.Items.CollectionChanged += (_, _) => eventCount++;

        await tab.NavigateAsync(_subDir);

        Assert.Equal(string.Empty, tab.FilterText);
        Assert.Equal(2, tab.Items.Count);
        Assert.Equal(1, eventCount);
    }

    [Fact]
    public async Task RefreshSameDirectory_PreservesFilterText()
    {
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);

        tab.FilterText = "zeta";
        Assert.Single(tab.Items);

        await tab.RefreshAsync();

        Assert.Equal("zeta", tab.FilterText);
        Assert.Single(tab.Items);
        Assert.Equal("zeta.log", tab.Items[0].Name);
    }

    [Fact]
    public async Task FailedNavigation_KeepsFolderItemsAndHistory()
    {
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);
        await tab.NavigateAsync(_subDir);
        await tab.GoBackAsync();

        await tab.NavigateAsync(Path.Combine(_root, "missing"));

        Assert.True(tab.HasError);
        Assert.Equal(_root, tab.CurrentPath);
        Assert.Equal(3, tab.Items.Count);
        Assert.False(tab.CanGoBack);
        Assert.True(tab.CanGoForward);

        await tab.GoForwardAsync();
        Assert.False(tab.HasError);
        Assert.Equal(_subDir, tab.CurrentPath);
    }

    [Fact]
    public async Task FailedGoBack_KeepsBackHistory()
    {
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_subDir);
        await tab.NavigateAsync(_root);
        Directory.Delete(_subDir);

        await tab.GoBackAsync();

        Assert.True(tab.HasError);
        Assert.Equal(_root, tab.CurrentPath);
        Assert.True(tab.CanGoBack);
        Assert.False(tab.CanGoForward);
    }

    [Fact]
    public async Task SortByName_ComparesNumbersByValue()
    {
        foreach (var name in new[] { "file10.txt", "file2.txt", "file1.txt" })
        {
            File.WriteAllText(Path.Combine(_subDir, name), "x");
        }

        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_subDir);

        Assert.Equal(["file1.txt", "file2.txt", "file10.txt"], tab.Items.Select(i => i.Name));

        tab.SortBy(FileSortColumn.Name);
        Assert.Equal(["file10.txt", "file2.txt", "file1.txt"], tab.Items.Select(i => i.Name));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
