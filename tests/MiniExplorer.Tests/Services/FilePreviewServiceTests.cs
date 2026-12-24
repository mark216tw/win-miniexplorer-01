using System.Text;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.Services;

public sealed class FilePreviewServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly FilePreviewService _service;

    public FilePreviewServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"MiniExplorerPreviewTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _service = new FilePreviewService(NullLogger<FilePreviewService>.Instance);
    }

    [Fact]
    public async Task LoadPreviewAsync_ReadsUtf8WithoutBom()
    {
        var path = Path.Combine(_tempDir, "sample.txt");
        await File.WriteAllTextAsync(path, "繁體中文預覽測試 Hello", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var preview = await _service.LoadPreviewAsync(CreateFileItem(path));

        Assert.Equal(FilePreviewKind.Text, preview.Kind);
        Assert.Equal("繁體中文預覽測試 Hello", preview.TextContent);
        Assert.False(preview.IsTextTruncated);
    }

    [Fact]
    public async Task LoadPreviewAsync_ReadsUtf16LeWithBom()
    {
        var path = Path.Combine(_tempDir, "utf16.txt");
        await File.WriteAllTextAsync(path, "UTF-16 測試", Encoding.Unicode);

        var preview = await _service.LoadPreviewAsync(CreateFileItem(path));

        Assert.Equal(FilePreviewKind.Text, preview.Kind);
        Assert.Equal("UTF-16 測試", preview.TextContent);
        Assert.False(preview.IsTextTruncated);
    }

    [Fact]
    public async Task LoadPreviewAsync_TruncatesTextLargerThan64Kb()
    {
        var path = Path.Combine(_tempDir, "large.log");
        var largeContent = new string('A', 70 * 1024);
        await File.WriteAllTextAsync(path, largeContent, new UTF8Encoding(false));

        var preview = await _service.LoadPreviewAsync(CreateFileItem(path));

        Assert.Equal(FilePreviewKind.Text, preview.Kind);
        Assert.True(preview.IsTextTruncated);
        Assert.Equal(64 * 1024, preview.TextContent?.Length);
    }

    [Fact]
    public async Task LoadPreviewAsync_HandlesInvalidUtf8Gracefully()
    {
        var path = Path.Combine(_tempDir, "ansi.txt");
        // Byte sequence invalid as UTF-8 (e.g. Big5 "中文" = 0xA4 0xA4 0xA4 0xE5).
        byte[] bytes = [0xA4, 0xA4, 0xA4, 0xE5];
        await File.WriteAllBytesAsync(path, bytes);

        var preview = await _service.LoadPreviewAsync(CreateFileItem(path));

        Assert.Equal(FilePreviewKind.Text, preview.Kind);
        Assert.False(string.IsNullOrEmpty(preview.TextContent));
    }

    [Fact]
    public async Task LoadPreviewAsync_ReturnsUnsupportedForUnknownBinaryExtension()
    {
        var path = Path.Combine(_tempDir, "data.bin");
        await File.WriteAllBytesAsync(path, [1, 2, 3, 4]);

        var preview = await _service.LoadPreviewAsync(CreateFileItem(path));

        Assert.Equal(FilePreviewKind.Unsupported, preview.Kind);
    }

    [Fact]
    public async Task LoadPreviewAsync_ReturnsDirectoryKindForFolder()
    {
        var item = new FileSystemItem
        {
            Name = Path.GetFileName(_tempDir),
            FullPath = _tempDir,
            IsDirectory = true,
            TypeDisplayName = "檔案資料夾"
        };

        var preview = await _service.LoadPreviewAsync(item);

        Assert.Equal(FilePreviewKind.Directory, preview.Kind);
        Assert.Equal("-", preview.SizeDisplay);
    }

    private static FileSystemItem CreateFileItem(string path) => new()
    {
        Name = Path.GetFileName(path),
        FullPath = path,
        Extension = Path.GetExtension(path),
        IsDirectory = false,
        TypeDisplayName = "測試檔案"
    };

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
        }
    }
}
