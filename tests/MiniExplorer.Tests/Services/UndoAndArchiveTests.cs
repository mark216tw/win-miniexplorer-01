using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.Services;

public sealed class UndoAndArchiveTests : IDisposable
{
    private readonly string _root;
    private readonly ShellFileOperationService _service;

    public UndoAndArchiveTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "MiniExplorerUndoTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _service = new ShellFileOperationService(NullLogger<ShellFileOperationService>.Instance, interactive: false);
    }

    [Fact]
    public async Task UndoAsync_MovesFileAndFolderBack()
    {
        var file = WriteFile("sample.txt", "hello");
        var folder = CreateDirectory("Docs");
        WriteFile(Path.Combine("Docs", "nested.txt"), "world");
        var target = CreateDirectory("Target");

        await _service.MoveItemsAsync([file, folder], target);
        var result = await _service.UndoAsync();

        Assert.Equal(0, result!.FailedCount);
        Assert.Equal("hello", File.ReadAllText(file));
        Assert.True(File.Exists(Path.Combine(folder, "nested.txt")));
        Assert.Empty(Directory.EnumerateFileSystemEntries(target));
        Assert.Null(await _service.UndoAsync());
    }

    [Fact]
    public async Task UndoAsync_DoesNotTakeOlderFilesAlongAfterAFolderMerge()
    {
        var folder = CreateDirectory("Docs");
        WriteFile(Path.Combine("Docs", "new.txt"), "new");
        var target = CreateDirectory("Target");
        CreateDirectory(Path.Combine("Target", "Docs"));
        var existing = WriteFile(Path.Combine("Target", "Docs", "old.txt"), "old");

        await _service.MoveItemsAsync([folder], target);

        Assert.Null(_service.History.Peek());
        Assert.True(File.Exists(existing));
    }

    [Fact]
    public async Task UndoAsync_RestoresRecycledItems()
    {
        var file = WriteFile("recycle-me.txt", "keep");
        var folder = CreateDirectory("RecycleFolder");
        WriteFile(Path.Combine("RecycleFolder", "inner.txt"), "inner");

        await _service.DeleteItemsAsync([file, folder], permanent: false);
        Assert.False(File.Exists(file));
        var result = await _service.UndoAsync();

        Assert.Equal(0, result!.FailedCount);
        Assert.Equal("keep", File.ReadAllText(file));
        Assert.Equal("inner", File.ReadAllText(Path.Combine(folder, "inner.txt")));
    }

    [Fact]
    public async Task UndoAsync_RevertsRenameButNeverOverwrites()
    {
        var file = WriteFile("before.txt", "data");
        var renamed = await _service.RenameItemAsync(file, "after.txt");

        Assert.Equal(UndoKind.Rename, _service.History.Peek()!.Kind);
        WriteFile("before.txt", "newer");
        var result = await _service.UndoAsync();

        Assert.Equal(1, result!.FailedCount);
        Assert.Equal("newer", File.ReadAllText(file));
        Assert.Equal("data", File.ReadAllText(renamed));
    }

    [Fact]
    public async Task CompressToZipAsync_ReportsProgressAndRemovesPartialFileWhenCancelled()
    {
        var file = WriteFile("big.bin", new string('a', 2_000_000));
        var zipPath = Path.Combine(_root, "out.zip");
        using var cancellation = new CancellationTokenSource();
        var progress = new ImmediateProgress(_ => cancellation.Cancel());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _service.CompressToZipAsync([file], zipPath, cancellation.Token, progress));

        Assert.False(File.Exists(zipPath));
    }

    [Fact]
    public async Task ExtractZipAsync_CancelRemovesOnlyWhatItCreated()
    {
        var file = WriteFile("big.bin", new string('b', 2_000_000));
        var zip = await _service.CompressToZipAsync([file], Path.Combine(_root, "in.zip"));
        var target = CreateDirectory("Out");
        var keep = WriteFile(Path.Combine("Out", "keep.txt"), "keep");
        using var cancellation = new CancellationTokenSource();
        var reports = new List<ArchiveProgress>();
        var progress = new ImmediateProgress(p =>
        {
            reports.Add(p);
            cancellation.Cancel();
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _service.ExtractZipAsync(zip, target, cancellation.Token, progress));

        Assert.NotEmpty(reports);
        Assert.Equal([keep], Directory.EnumerateFileSystemEntries(target));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string WriteFile(string relativePath, string content)
    {
        var path = Path.Combine(_root, relativePath);
        File.WriteAllText(path, content);
        return path;
    }

    private string CreateDirectory(string relativePath)
    {
        var path = Path.Combine(_root, relativePath);
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class ImmediateProgress(Action<ArchiveProgress> report) : IProgress<ArchiveProgress>
    {
        public void Report(ArchiveProgress value) => report(value);
    }
}
