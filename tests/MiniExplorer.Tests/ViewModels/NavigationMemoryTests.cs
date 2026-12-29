using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class NavigationMemoryTests : IDisposable
{
    private readonly string _root;
    private readonly string _child;
    private readonly string _grandChild;
    private readonly FileSystemService _fs = new(NullLogger<FileSystemService>.Instance);

    public NavigationMemoryTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "MiniExplorerNavTests_" + Guid.NewGuid().ToString("N"));
        _child = Path.Combine(_root, "Child");
        _grandChild = Path.Combine(_child, "GrandChild");
        Directory.CreateDirectory(_grandChild);
        File.WriteAllText(Path.Combine(_root, "a.txt"), "a");
    }

    [Fact]
    public async Task GoingUp_SelectsTheFolderJustLeft()
    {
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_grandChild);

        // Jumping two levels selects the folder on the way back down.
        await tab.NavigateAsync(_root);

        Assert.Equal([_child], tab.TakeRevealRequest()!.Paths);
        Assert.Null(tab.TakeRevealRequest());
    }

    [Fact]
    public async Task GoingBack_RestoresScrollAndSelection()
    {
        var file = Path.Combine(_root, "a.txt");
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);
        tab.ViewStateProvider = () => new DirectoryViewState(42, [file]);
        await tab.NavigateAsync(Path.GetTempPath());
        tab.ViewStateProvider = null;
        tab.TakeRevealRequest();

        await tab.GoBackAsync();

        var request = tab.TakeRevealRequest()!;
        Assert.Equal(42, request.VerticalOffset);
        Assert.Equal([file], request.Paths);
    }

    [Fact]
    public async Task CutItems_AreDimmedAcrossReloads()
    {
        var file = Path.Combine(_root, "a.txt");
        var tracker = new CutItemsTracker();
        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance) { CutItems = tracker };
        await tab.NavigateAsync(_root);

        tracker.Set([file]);
        await tab.RefreshAsync();
        Assert.True(tab.Items.Single(i => i.FullPath == file).IsCut);

        tracker.Set([]);
        Assert.DoesNotContain(tab.Items, i => i.IsCut);
    }

    [Fact]
    public async Task SharedTabs_ShowingAnotherPanesTabTradesPlaces()
    {
        using var tabs = new TabCollectionViewModel();
        using var left = new ExplorerPaneViewModel("Left", _fs, null, NullLogger.Instance, tabs: tabs);
        using var right = new ExplorerPaneViewModel("Right", _fs, null, NullLogger.Instance, tabs: tabs);
        var first = await left.OpenNewTabAsync(_child);
        var second = await right.OpenNewTabAsync(_root);

        left.ShowTab(second);

        Assert.Same(second, left.SelectedTab);
        Assert.Same(first, right.SelectedTab);
        Assert.True(first.IsSelected);
        Assert.True(second.IsSelected);
        Assert.Equal(2, left.Tabs.Count);
    }

    [Fact]
    public async Task SharedTabs_ClosingKeepsOneTabForEveryPane()
    {
        using var tabs = new TabCollectionViewModel();
        using var left = new ExplorerPaneViewModel("Left", _fs, null, NullLogger.Instance, tabs: tabs);
        using var right = new ExplorerPaneViewModel("Right", _fs, null, NullLogger.Instance, tabs: tabs);
        var first = await left.OpenNewTabAsync(_child);
        var second = await right.OpenNewTabAsync(_root);

        Assert.False(left.CloseTab(second));

        var third = await left.OpenNewTabAsync(_grandChild);
        Assert.True(left.CloseTab(second));

        // The right pane takes the only tab the left one is not showing.
        Assert.Same(third, left.SelectedTab);
        Assert.Same(first, right.SelectedTab);
    }

    [Fact]
    public async Task FolderTree_RevealExpandsDownToTheFolder()
    {
        var tree = new FolderTreeViewModel(_fs, NullLogger<FolderTreeViewModel>.Instance) { ShowHiddenFiles = true };
        // The test folder stands in for a drive: the real %TEMP% above it may be past the limit.
        tree.DriveNodes.Add(new FolderTreeNode { Name = "root", FullPath = _root });

        var node = await tree.RevealAsync(_grandChild);

        Assert.Equal(_grandChild, node!.FullPath, ignoreCase: true);
        Assert.True(tree.DriveNodes[0].IsExpanded);
    }

    [Fact]
    public async Task FolderTree_RevealStopsAtAFolderWithTooManyChildren()
    {
        for (var i = 0; i <= FolderTreeViewModel.RevealChildLimit; i++)
        {
            Directory.CreateDirectory(Path.Combine(_child, "n" + i));
        }

        var tree = new FolderTreeViewModel(_fs, NullLogger<FolderTreeViewModel>.Instance) { ShowHiddenFiles = true };
        // The test folder stands in for a drive: the real %TEMP% above it may be past the limit.
        tree.DriveNodes.Add(new FolderTreeNode { Name = "root", FullPath = _root });

        var node = await tree.RevealAsync(_grandChild);

        Assert.Equal(_child, node!.FullPath, ignoreCase: true);
        Assert.Empty(node.Children);

        // Expanding it by hand still lists everything.
        await tree.LoadChildrenAsync(node);
        Assert.Equal(FolderTreeViewModel.RevealChildLimit + 2, node.Children.Count);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
