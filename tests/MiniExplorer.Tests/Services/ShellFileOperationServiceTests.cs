using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.Services;

public sealed class ShellFileOperationServiceTests : IDisposable
{
    private readonly string _root;
    private readonly ShellFileOperationService _service;

    public ShellFileOperationServiceTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "MiniExplorerFileOpTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _service = new ShellFileOperationService(NullLogger<ShellFileOperationService>.Instance, interactive: false);
    }

    [Fact]
    public async Task DuplicateItemsAsync_CreatesUniqueCopiesForFileAndFolder()
    {
        var file = Path.Combine(_root, "sample.txt");
        await File.WriteAllTextAsync(file, "hello");

        var folder = Path.Combine(_root, "Docs");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "nested.txt"), "world");

        var duplicated = await _service.DuplicateItemsAsync([file, folder]);

        Assert.Equal(2, duplicated.CompletedCount);
        Assert.True(File.Exists(Path.Combine(_root, "sample (1).txt")));
        Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(_root, "sample (1).txt")));
        Assert.True(Directory.Exists(Path.Combine(_root, "Docs (1)")));
        Assert.True(File.Exists(Path.Combine(_root, "Docs (1)", "nested.txt")));
    }

    [Fact]
    public async Task CompressAndExtractZipAsync_RoundTripsFilesAndDirectories()
    {
        var file = Path.Combine(_root, "readme.txt");
        await File.WriteAllTextAsync(file, "zip-content");

        var folder = Path.Combine(_root, "Sub");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "inner.md"), "# Title");

        var zipPath = Path.Combine(_root, "archive.zip");
        var createdZip = await _service.CompressToZipAsync([file, folder], zipPath);

        Assert.True(File.Exists(createdZip));

        var extractDir = Path.Combine(_root, "Extracted");
        await _service.ExtractZipAsync(createdZip, extractDir);

        Assert.Equal("zip-content", await File.ReadAllTextAsync(Path.Combine(extractDir, "readme.txt")));
        Assert.Equal("# Title", await File.ReadAllTextAsync(Path.Combine(extractDir, "Sub", "inner.md")));
    }

    [Fact]
    public async Task CopyItemsAsync_CopiesFileAndFolderAndCountsOnlySelectedItems()
    {
        var (file, folder) = CreateSampleItems();
        var target = CreateDirectory("Target");

        var result = await _service.CopyItemsAsync([file, folder], target);

        Assert.Equal(new FileOperationResult(2, 2, 0, false), result);
        Assert.Equal("hello", await File.ReadAllTextAsync(Path.Combine(target, "sample.txt")));
        Assert.True(File.Exists(Path.Combine(target, "Docs", "nested.txt")));
        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task MoveItemsAsync_MovesItemsAndRemovesSources()
    {
        var (file, folder) = CreateSampleItems();
        var target = CreateDirectory("Target");

        var result = await _service.MoveItemsAsync([file, folder], target);

        Assert.Equal(new FileOperationResult(2, 2, 0, false), result);
        Assert.False(File.Exists(file));
        Assert.False(Directory.Exists(folder));
        Assert.True(File.Exists(Path.Combine(target, "Docs", "nested.txt")));
    }

    [Fact]
    public async Task MoveItemsAsync_IntoSameFolder_DoesNothing()
    {
        var (file, _) = CreateSampleItems();

        var result = await _service.MoveItemsAsync([file], _root + Path.DirectorySeparatorChar);

        Assert.Equal(FileOperationResult.Nothing, result);
        Assert.True(File.Exists(file));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TransferringFolderIntoItself_IsRejectedWithoutChanges(bool isMove)
    {
        var (_, folder) = CreateSampleItems();
        var inner = Directory.CreateDirectory(Path.Combine(folder, "Inner")).FullName;

        await Assert.ThrowsAsync<IOException>(() => isMove
            ? _service.MoveItemsAsync([folder], inner)
            : _service.CopyItemsAsync([folder], inner));

        Assert.True(File.Exists(Path.Combine(folder, "nested.txt")));
        Assert.Empty(Directory.GetFileSystemEntries(inner));
    }

    [Fact]
    public async Task CopyItemsAsync_ReportsMissingSource()
    {
        await Assert.ThrowsAsync<FileNotFoundException>(
            () => _service.CopyItemsAsync([Path.Combine(_root, "missing.txt")], CreateDirectory("Target")));
    }

    [Fact]
    public async Task DeleteItemsAsync_Permanent_RemovesItems()
    {
        var (file, folder) = CreateSampleItems();

        var result = await _service.DeleteItemsAsync([file, folder], permanent: true);

        Assert.Equal(new FileOperationResult(2, 2, 2, false), result);
        Assert.False(File.Exists(file));
        Assert.False(Directory.Exists(folder));
    }

    [Fact]
    public async Task DeleteItemsAsync_LockedFile_ThrowsAndKeepsFile()
    {
        var (file, _) = CreateSampleItems();
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);

        await Assert.ThrowsAsync<IOException>(() => _service.DeleteItemsAsync([file], permanent: true));

        Assert.True(File.Exists(file));
    }

    [Fact]
    public async Task CopyItemsAsync_SupportsPathsLongerThanMaxPath()
    {
        var deep = _root;
        while (deep.Length < 300)
        {
            deep = Path.Combine(deep, new string('d', 40));
        }

        Directory.CreateDirectory(deep);
        var file = Path.Combine(deep, "long.txt");
        await File.WriteAllTextAsync(file, "long");
        var target = CreateDirectory("Target");

        var result = await _service.CopyItemsAsync([file], target);

        Assert.Equal(1, result.CompletedCount);
        Assert.True(File.Exists(Path.Combine(target, "long.txt")));

        result = await _service.CopyItemsAsync([Path.Combine(target, "long.txt")], Directory.CreateDirectory(Path.Combine(deep, "in")).FullName);
        Assert.Equal(1, result.CompletedCount);
        Assert.True(File.Exists(Path.Combine(deep, "in", "long.txt")));
    }

    private (string File, string Folder) CreateSampleItems()
    {
        var file = Path.Combine(_root, "sample.txt");
        File.WriteAllText(file, "hello");
        var folder = CreateDirectory("Docs");
        File.WriteAllText(Path.Combine(folder, "nested.txt"), "world");
        return (file, folder);
    }

    private string CreateDirectory(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
