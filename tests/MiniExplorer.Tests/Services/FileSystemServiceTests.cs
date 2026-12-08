using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.Services;

public sealed class FileSystemServiceTests : IDisposable
{
    private readonly string _tempDir;

    public FileSystemServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "MiniExplorerFsTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    [Fact]
    public async Task GetItemsAsync_FiltersHiddenFilesUnlessEnabled()
    {
        var normalFile = Path.Combine(_tempDir, "visible.txt");
        var hiddenFile = Path.Combine(_tempDir, "secret.txt");
        await File.WriteAllTextAsync(normalFile, "hello");
        await File.WriteAllTextAsync(hiddenFile, "hidden");
        File.SetAttributes(hiddenFile, FileAttributes.Hidden);

        var service = new FileSystemService(NullLogger<FileSystemService>.Instance);

        var withoutHidden = await service.GetItemsAsync(_tempDir, includeHidden: false);
        Assert.Single(withoutHidden);
        Assert.Equal("visible.txt", withoutHidden[0].Name);

        var withHidden = await service.GetItemsAsync(_tempDir, includeHidden: true);
        Assert.Equal(2, withHidden.Count);
        Assert.Contains(withHidden, i => i.Name == "secret.txt" && i.IsHidden);
    }

    [Theory]
    [InlineData(0, "0 B")]
    [InlineData(512, "512 B")]
    [InlineData(1024, "1 KB")]
    [InlineData(1536, "1.5 KB")]
    [InlineData(1048576, "1 MB")]
    public void ByteSizeFormatter_FormatsExpectedUnits(long bytes, string expected)
    {
        Assert.Equal(expected, ByteSizeFormatter.Format(bytes));
    }

    [Fact]
    public void PathHelper_BuildBreadcrumbsAndValidateNames()
    {
        var crumbs = PathHelper.BuildBreadcrumbs(@"C:\Users\Demo\Docs");
        Assert.Equal(4, crumbs.Count);
        Assert.Equal("C:", crumbs[0].Name);
        Assert.Equal("Docs", crumbs[3].Name);

        Assert.True(PathHelper.IsValidFileName("report_2026.txt"));
        Assert.False(PathHelper.IsValidFileName("bad|name.txt"));
        Assert.False(PathHelper.IsValidFileName(".."));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            foreach (var file in Directory.GetFiles(_tempDir))
            {
                File.SetAttributes(file, FileAttributes.Normal);
            }

            Directory.Delete(_tempDir, recursive: true);
        }
    }
}
