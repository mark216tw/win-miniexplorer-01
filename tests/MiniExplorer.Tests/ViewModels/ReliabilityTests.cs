using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class ReliabilityTests : IDisposable
{
    private readonly string _root;
    private readonly FileSystemService _fs = new(NullLogger<FileSystemService>.Instance);

    public ReliabilityTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "MiniExplorerReliability_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [Fact]
    public async Task RestoreSession_KeepsATabWhoseFolderCannotBeRead()
    {
        var missing = Path.Combine(_root, "Offline");
        using var pane = new ExplorerPaneViewModel("Left", _fs, null, NullLogger.Instance);

        await pane.RestoreSessionAsync([new TabSessionState { Path = missing, IsLocked = true }], activeIndex: 0);

        var tab = Assert.Single(pane.Tabs);
        Assert.True(tab.HasError);
        Assert.Equal(missing, tab.CurrentPath);
        Assert.Equal(missing, Assert.Single(pane.ExportSession()).Path);

        // Once the folder is reachable again, a refresh is enough.
        Directory.CreateDirectory(missing);
        await tab.RefreshAsync();
        Assert.False(tab.HasError);
    }

    [Fact]
    public async Task Watcher_ReportsChangesThatNeverPause()
    {
        var reported = new TaskCompletionSource();
        using var watcher = _fs.WatchDirectory(_root, () => reported.TrySetResult());
        var file = Path.Combine(_root, "growing.log");
        var started = Environment.TickCount64;

        while (!reported.Task.IsCompleted && Environment.TickCount64 - started < 6000)
        {
            File.AppendAllText(file, "x");
            await Task.Delay(100);
        }

        Assert.True(reported.Task.IsCompleted);
    }

    [Fact]
    public async Task SuspendedWatcher_LetsAParentFolderMove_AndReportsAfterwards()
    {
        var parent = Path.Combine(_root, "Parent");
        var child = Path.Combine(parent, "Child");
        Directory.CreateDirectory(child);
        var reported = new TaskCompletionSource();
        using var watcher = _fs.WatchDirectory(child, () => reported.TrySetResult());

        using (_fs.Suspend([parent]))
        {
            Directory.Move(parent, parent + "2");
        }

        await reported.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task MoveItems_MovesAFolderWhoseSubfolderIsWatched()
    {
        var parent = Path.Combine(_root, "Parent");
        var child = Path.Combine(parent, "Child");
        var destination = Path.Combine(_root, "Destination");
        Directory.CreateDirectory(child);
        Directory.CreateDirectory(destination);
        var service = new ShellFileOperationService(
            NullLogger<ShellFileOperationService>.Instance, interactive: false, watchGate: _fs);
        using var watcher = _fs.WatchDirectory(child, () => { });

        await service.MoveItemsAsync([parent], destination);

        Assert.False(Directory.Exists(parent));
        Assert.True(Directory.Exists(Path.Combine(destination, "Parent", "Child")));
    }

    [Fact]
    public async Task Filter_InALargeFolder_WaitsForTypingToPause()
    {
        for (var i = 0; i < ExplorerTabViewModel.DeferredFilterThreshold; i++)
        {
            File.WriteAllBytes(Path.Combine(_root, $"f{i}.txt"), []);
        }

        using var tab = new ExplorerTabViewModel(_fs, null, NullLogger.Instance);
        await tab.NavigateAsync(_root);

        tab.FilterText = "f19";
        tab.FilterText = "f1999";
        Assert.Equal(ExplorerTabViewModel.DeferredFilterThreshold, tab.Items.Count);

        await tab.LatestFilter;
        Assert.Equal("f1999.txt", Assert.Single(tab.Items).Name);
    }

    [Fact]
    public async Task Preview_DoesNotLoadAnOversizedImage()
    {
        var path = Path.Combine(_root, "huge.png");
        using (var stream = File.Create(path))
        {
            stream.SetLength(FilePreviewService.MaxImagePreviewBytes + 1);
        }

        var service = new FilePreviewService(NullLogger<FilePreviewService>.Instance);
        var preview = await service.LoadPreviewAsync(new FileSystemItem
        {
            Name = "huge.png",
            FullPath = path,
            Extension = ".png"
        });

        Assert.Equal(FilePreviewKind.TooLarge, preview.Kind);
        Assert.Null(preview.ImagePath);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
