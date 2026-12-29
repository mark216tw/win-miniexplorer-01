using System.Buffers;
using System.Runtime.InteropServices;
using System.Text;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.Services;

public sealed class FilePreviewService : IFilePreviewService
{
    public const long MaxImagePreviewBytes = 50L * 1024 * 1024;

    private const int MaxTextPreviewBytes = 64 * 1024;
    private const uint CpAcp = 0;

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico"
    };

    private static readonly HashSet<string> TextExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".txt", ".md", ".json", ".xml", ".xaml", ".cs", ".csproj", ".props", ".sln",
        ".js", ".ts", ".jsx", ".tsx", ".html", ".htm", ".css", ".scss", ".yaml", ".yml",
        ".ini", ".cfg", ".conf", ".log", ".csv", ".sql", ".ps1", ".bat", ".cmd", ".sh",
        ".py", ".java", ".kt", ".go", ".rs", ".c", ".cpp", ".h", ".hpp", ".gitignore", ".editorconfig"
    };

    private readonly ILogger<FilePreviewService> _logger;

    public FilePreviewService(ILogger<FilePreviewService> logger)
    {
        _logger = logger;
    }

    public Task<FilePreviewData> LoadPreviewAsync(FileSystemItem? item, CancellationToken cancellationToken = default)
    {
        if (item is null)
        {
            return Task.FromResult(new FilePreviewData { Kind = FilePreviewKind.None });
        }

        return Task.Run(() => BuildPreview(item, cancellationToken), cancellationToken);
    }

    private FilePreviewData BuildPreview(FileSystemItem item, CancellationToken cancellationToken)
    {
        try
        {
            if (item.IsDirectory)
            {
                var dirInfo = new DirectoryInfo(item.FullPath);
                return new FilePreviewData
                {
                    Kind = FilePreviewKind.Directory,
                    Name = item.Name,
                    FullPath = item.FullPath,
                    TypeDescription = item.TypeDisplayName,
                    SizeDisplay = "-",
                    DateModifiedDisplay = item.DateModifiedDisplay,
                    DateCreatedDisplay = dirInfo.Exists ? dirInfo.CreationTime.ToString("yyyy/MM/dd HH:mm") : "-"
                };
            }

            var fileInfo = new FileInfo(item.FullPath);
            if (!fileInfo.Exists)
            {
                return new FilePreviewData { Kind = FilePreviewKind.None };
            }
            var created = fileInfo.CreationTime.ToString("yyyy/MM/dd HH:mm");
            var modified = fileInfo.LastWriteTime.ToString("yyyy/MM/dd HH:mm");
            var sizeDisplay = ByteSizeFormatter.Format(fileInfo.Length);

            if (ImageExtensions.Contains(item.Extension) && fileInfo.Length > MaxImagePreviewBytes)
            {
                return new FilePreviewData
                {
                    Kind = FilePreviewKind.TooLarge,
                    Name = item.Name,
                    FullPath = item.FullPath,
                    TypeDescription = item.TypeDisplayName,
                    SizeDisplay = sizeDisplay,
                    DateModifiedDisplay = modified,
                    DateCreatedDisplay = created
                };
            }

            if (ImageExtensions.Contains(item.Extension))
            {
                return new FilePreviewData
                {
                    Kind = FilePreviewKind.Image,
                    Name = item.Name,
                    FullPath = item.FullPath,
                    TypeDescription = item.TypeDisplayName,
                    SizeDisplay = sizeDisplay,
                    DateModifiedDisplay = modified,
                    DateCreatedDisplay = created,
                    ImagePath = item.FullPath
                };
            }

            if (TextExtensions.Contains(item.Extension) || fileInfo.Length == 0)
            {
                var (text, truncated) = ReadTextSnippet(item.FullPath, cancellationToken);
                return new FilePreviewData
                {
                    Kind = FilePreviewKind.Text,
                    Name = item.Name,
                    FullPath = item.FullPath,
                    TypeDescription = item.TypeDisplayName,
                    SizeDisplay = sizeDisplay,
                    DateModifiedDisplay = modified,
                    DateCreatedDisplay = created,
                    TextContent = text,
                    IsTextTruncated = truncated
                };
            }

            return new FilePreviewData
            {
                Kind = FilePreviewKind.Unsupported,
                Name = item.Name,
                FullPath = item.FullPath,
                TypeDescription = item.TypeDisplayName,
                SizeDisplay = sizeDisplay,
                DateModifiedDisplay = modified,
                DateCreatedDisplay = created
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "載入檔案預覽失敗：{Path}", item.FullPath);
            return new FilePreviewData
            {
                Kind = FilePreviewKind.Unsupported,
                Name = item.Name,
                FullPath = item.FullPath,
                TypeDescription = item.TypeDisplayName,
                SizeDisplay = item.SizeDisplay,
                DateModifiedDisplay = item.DateModifiedDisplay,
                DateCreatedDisplay = "-"
            };
        }
    }

    private static (string Text, bool Truncated) ReadTextSnippet(string path, CancellationToken cancellationToken)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var bufferSize = (int)Math.Min(stream.Length, MaxTextPreviewBytes);
        var buffer = ArrayPool<byte>.Shared.Rent(bufferSize);
        try
        {
            var totalRead = 0;
            while (totalRead < bufferSize)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var read = stream.Read(buffer, totalRead, bufferSize - totalRead);
                if (read == 0)
                {
                    break;
                }

                totalRead += read;
            }

            var truncated = stream.Length > MaxTextPreviewBytes;
            return (DecodeTextBytes(buffer.AsSpan(0, totalRead), truncated), truncated);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    internal static string DecodeTextBytes(ReadOnlySpan<byte> bytes, bool isTruncated)
    {
        if (bytes.IsEmpty)
        {
            return string.Empty;
        }

        // Check standard Unicode BOMs first.
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
        {
            return Encoding.UTF8.GetString(bytes[3..]);
        }

        if (bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
        {
            return Encoding.UTF32.GetString(bytes[4..]);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
        {
            return Encoding.Unicode.GetString(bytes[2..]);
        }

        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
        {
            return Encoding.BigEndianUnicode.GetString(bytes[2..]);
        }

        var utf8Candidate = isTruncated ? TrimIncompleteTrailingUtf8(bytes) : bytes;
        try
        {
            return StrictUtf8.GetString(utf8Candidate);
        }
        catch (DecoderFallbackException)
        {
            // Fall back to the active Windows ANSI code page (e.g. Big5/950 on zh-Hant systems).
            return DecodeWithSystemAnsiCodePage(bytes);
        }
    }

    private static ReadOnlySpan<byte> TrimIncompleteTrailingUtf8(ReadOnlySpan<byte> bytes)
    {
        var end = bytes.Length;
        var inspected = 0;
        while (end > 0 && inspected < 4 && (bytes[end - 1] & 0xC0) == 0x80)
        {
            end--;
            inspected++;
        }

        if (end > 0)
        {
            var lead = bytes[end - 1];
            var expectedLen = lead switch
            {
                >= 0xF0 => 4,
                >= 0xE0 => 3,
                >= 0xC0 => 2,
                _ => 1
            };

            if (expectedLen > 1 && bytes.Length - (end - 1) < expectedLen)
            {
                return bytes[..(end - 1)];
            }
        }

        return bytes;
    }

    private static string DecodeWithSystemAnsiCodePage(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
        {
            return string.Empty;
        }

        byte[]? rentedSource = null;
        try
        {
            rentedSource = ArrayPool<byte>.Shared.Rent(bytes.Length);
            bytes.CopyTo(rentedSource);
            var charCount = MultiByteToWideChar(CpAcp, 0, rentedSource, bytes.Length, null, 0);
            if (charCount <= 0)
            {
                return Encoding.UTF8.GetString(bytes);
            }

            var chars = new char[charCount];
            var written = MultiByteToWideChar(CpAcp, 0, rentedSource, bytes.Length, chars, charCount);
            return written > 0 ? new string(chars, 0, written) : Encoding.UTF8.GetString(bytes);
        }
        catch
        {
            return Encoding.UTF8.GetString(bytes);
        }
        finally
        {
            if (rentedSource is not null)
            {
                ArrayPool<byte>.Shared.Return(rentedSource);
            }
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern int MultiByteToWideChar(
        uint codePage,
        uint dwFlags,
        [In] byte[] lpMultiByteStr,
        int cbMultiByte,
        [Out, Optional] char[]? lpWideCharStr,
        int cchWideChar);
}
