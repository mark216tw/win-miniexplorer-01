using System.Text;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.Services;

public sealed class FilePreviewService : IFilePreviewService
{
    private const int MaxTextPreviewBytes = 64 * 1024;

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

            if (!File.Exists(item.FullPath))
            {
                return new FilePreviewData { Kind = FilePreviewKind.None };
            }

            var fileInfo = new FileInfo(item.FullPath);
            var created = fileInfo.CreationTime.ToString("yyyy/MM/dd HH:mm");
            var modified = fileInfo.LastWriteTime.ToString("yyyy/MM/dd HH:mm");
            var sizeDisplay = ByteSizeFormatter.Format(fileInfo.Length);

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
        var buffer = new byte[bufferSize];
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
        using var memory = new MemoryStream(buffer, 0, totalRead);
        using var reader = new StreamReader(memory, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return (reader.ReadToEnd(), truncated);
    }
}
