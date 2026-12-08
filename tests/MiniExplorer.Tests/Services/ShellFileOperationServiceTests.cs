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
        _service = new ShellFileOperationService(NullLogger<ShellFileOperationService>.Instance);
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

        Assert.Equal(2, duplicated);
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

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
