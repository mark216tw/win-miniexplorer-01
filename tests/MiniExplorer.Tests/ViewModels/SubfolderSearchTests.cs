using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class SubfolderSearchTests : IDisposable
{
    private readonly string _root;
    private readonly string _child;
    private readonly string _deep;
    private readonly FileSystemService _fs = new(NullLogger<FileSystemService>.Instance);

    public SubfolderSearchTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "MiniExplorerSearchTests_" + Guid.NewGuid().ToString("N"));
        _child = Path.Combine(_root, "Child");
        _deep = Path.Combine(_child, "Deep");
        Directory.CreateDirectory(_deep);
        File.WriteAllText(Path.Combine(_root, "report.txt"), "a");
        File.WriteAllText(Path.Combine(_deep, "Report-2.txt"), "b");
        File.WriteAllText(Path.Combine(_deep, "other.txt"), "c");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task Search_FindsNestedItemsWithTheirLocation()
    {
        using var tab = await SearchForAsync("report");

        Assert.Equal(["report.txt", "Report-2.txt"], tab.Items.Select(i => i.Name));
        Assert.Equal(["", Path.Combine("Child", "Deep")], tab.Items.Select(i => i.Location));
        Assert.False(tab.IsSearching);
        Assert.StartsWith("找到 2 個項目", tab.GetStatusSummary());
    }

    [Fact]
    public async Task ClearingTheFilter_ReturnsToTheFolder()
    {
        using var tab = await SearchForAsync("report");

        tab.FilterText = string.Empty;

        Assert.Equal(["Child", "report.txt"], tab.Items.Select(i => i.Name));
        Assert.Equal("共 2 個項目", tab.GetStatusSummary());
    }

    [Fact]
    public async Task TurningSubfoldersOff_FiltersTheCurrentFolderOnly()
    {
        using var tab = await SearchForAsync("report");

        tab.IncludeSubfolders = false;

        Assert.Equal(["report.txt"], tab.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Navigating_EndsTheSearch()
    {
        using var tab = await SearchForAsync("report");

        await tab.NavigateAsync(_child);

        Assert.Equal(["Deep"], tab.Items.Select(i => i.Name));
        Assert.Empty(tab.FilterText);
        Assert.Empty(tab.SearchStatus);
    }

    [Fact]
    public async Task Refresh_SearchesAgain()
    {
        using var tab = await SearchForAsync("report");
        File.Delete(Path.Combine(_deep, "Report-2.txt"));

        await tab.RefreshAsync();

        Assert.Equal(["report.txt"], tab.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task Service_StopsAtTheLimit()
    {
        var found = new List<FileSystemItem>();

        var truncated = await _fs.SearchAsync(_root, "txt", includeHidden: false, limit: 2, found.AddRange);

        Assert.True(truncated);
        Assert.Equal(2, found.Count);
    }

    [Fact]
    public async Task Service_SkipsHiddenFoldersUnlessAsked()
    {
        new DirectoryInfo(_child).Attributes |= FileAttributes.Hidden;
        var visible = new List<FileSystemItem>();
        var all = new List<FileSystemItem>();

        await _fs.SearchAsync(_root, "report", includeHidden: false, limit: 10, visible.AddRange);
        await _fs.SearchAsync(_root, "report", includeHidden: true, limit: 10, all.AddRange);

        Assert.Single(visible);
        Assert.Equal(2, all.Count);
    }

    private async Task<ExplorerTabViewModel> SearchForAsync(string keyword)
    {
        var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance) { SearchDebounce = TimeSpan.Zero };
        await tab.NavigateAsync(_root);
        tab.IncludeSubfolders = true;
        tab.FilterText = keyword;
        await tab.LatestSearch;
        return tab;
    }
}
