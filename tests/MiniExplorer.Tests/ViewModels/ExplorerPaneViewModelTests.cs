using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class ExplorerPaneViewModelTests : IDisposable
{
    private readonly string _dirA;
    private readonly string _dirB;
    private readonly FileSystemService _fs;

    public ExplorerPaneViewModelTests()
    {
        var root = Path.Combine(Path.GetTempPath(), "MiniExplorerPaneTests_" + Guid.NewGuid().ToString("N"));
        _dirA = Path.Combine(root, "A");
        _dirB = Path.Combine(root, "B");
        Directory.CreateDirectory(_dirA);
        Directory.CreateDirectory(_dirB);
        _fs = new FileSystemService(NullLogger<FileSystemService>.Instance);
    }

    [Fact]
    public async Task CloseAndReopenTab_RestoresClosedPathAndRespectsLock()
    {
        using var pane = new ExplorerPaneViewModel("Left", _fs, null, NullLogger.Instance);
        var tabA = await pane.OpenNewTabAsync(_dirA, isLocked: true);
        var tabB = await pane.OpenNewTabAsync(_dirB, isLocked: false);

        Assert.Equal(2, pane.Tabs.Count);
        Assert.False(tabA.IsSelected);
        Assert.True(tabB.IsSelected);
        Assert.False(pane.CloseTab(tabA));
        Assert.Equal(2, pane.Tabs.Count);

        Assert.True(pane.CloseTab(tabB));
        Assert.Single(pane.Tabs);
        Assert.True(tabA.IsSelected);
        Assert.True(pane.CanReopenClosedTab);

        await pane.ReopenClosedTabAsync();
        Assert.Equal(2, pane.Tabs.Count);
        Assert.Equal(_dirB, pane.SelectedTab?.CurrentPath);
    }

    [Fact]
    public async Task ExportAndRestoreSession_PreservesTabsAndLockState()
    {
        using var pane = new ExplorerPaneViewModel("Left", _fs, null, NullLogger.Instance);
        await pane.OpenNewTabAsync(_dirA, isLocked: true);
        await pane.OpenNewTabAsync(_dirB, isLocked: false);

        var exported = pane.ExportSession();
        Assert.Equal(2, exported.Count);
        Assert.True(exported[0].IsLocked);

        using var restoredPane = new ExplorerPaneViewModel("Left", _fs, null, NullLogger.Instance);
        await restoredPane.RestoreSessionAsync(exported, activeIndex: 1);

        Assert.Equal(2, restoredPane.Tabs.Count);
        Assert.Equal(_dirB, restoredPane.SelectedTab?.CurrentPath);
        Assert.True(restoredPane.Tabs[0].IsLocked);
    }

    [Fact]
    public async Task Dispose_CalledMultipleTimes_IsIdempotentAndSafe()
    {
        var pane = new ExplorerPaneViewModel("Left", _fs, null, NullLogger.Instance);
        await pane.OpenNewTabAsync(_dirA);
        pane.Dispose();
        pane.Dispose();

        var preview = new PreviewPaneViewModel(
            new FilePreviewService(NullLogger<FilePreviewService>.Instance),
            NullLogger<PreviewPaneViewModel>.Instance);
        await preview.UpdateSelectionAsync(null);
        preview.Dispose();
        preview.Dispose();
    }

    public void Dispose()
    {
        var root = Directory.GetParent(_dirA)?.FullName;
        if (!string.IsNullOrEmpty(root) && Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
