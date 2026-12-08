using System.Collections.Concurrent;
using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace Com.MiniExplorer.Services;

public sealed class ShellIconService : IShellIconService
{
    private const int MaxCacheEntries = 512;

    private static readonly HashSet<string> UniqueIconExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".lnk", ".ico", ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"
    };

    private readonly ILogger<ShellIconService> _logger;
    private readonly ConcurrentDictionary<string, ImageSource> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ShellIconService(ILogger<ShellIconService> logger)
    {
        _logger = logger;
    }

    public ImageSource? TryGetCachedIcon(FileSystemItem item, bool large)
    {
        var cacheKey = BuildCacheKey(item, large);
        return _cache.TryGetValue(cacheKey, out var cached) ? cached : null;
    }

    public async Task<ImageSource?> GetIconAsync(
        FileSystemItem item,
        bool large,
        CancellationToken cancellationToken = default)
    {
        var cacheKey = BuildCacheKey(item, large);
        if (_cache.TryGetValue(cacheKey, out var cached))
        {
            return cached;
        }

        try
        {
            var size = large ? 64u : 24u;
            var fullPath = item.FullPath;
            var isDirectory = item.IsDirectory;

            // Offload filesystem checks and Shell thumbnail extraction to a background thread.
            var thumbnail = await Task.Run(async () =>
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (isDirectory)
                {
                    if (!Directory.Exists(fullPath))
                    {
                        return null;
                    }

                    var folder = await StorageFolder.GetFolderFromPathAsync(fullPath).AsTask(cancellationToken).ConfigureAwait(false);
                    return await folder.GetThumbnailAsync(ThumbnailMode.SingleItem, size).AsTask(cancellationToken).ConfigureAwait(false);
                }

                if (!File.Exists(fullPath))
                {
                    return null;
                }

                var file = await StorageFile.GetFileFromPathAsync(fullPath).AsTask(cancellationToken).ConfigureAwait(false);
                var mode = large ? ThumbnailMode.PicturesView : ThumbnailMode.ListView;
                return await file.GetThumbnailAsync(mode, size).AsTask(cancellationToken).ConfigureAwait(false);
            }, cancellationToken);

            if (thumbnail is null || cancellationToken.IsCancellationRequested)
            {
                thumbnail?.Dispose();
                return null;
            }

            using (thumbnail)
            {
                var bitmap = new BitmapImage();
                await bitmap.SetSourceAsync(thumbnail);

                if (_cache.Count >= MaxCacheEntries)
                {
                    _cache.Clear();
                }

                _cache.TryAdd(cacheKey, bitmap);
                return bitmap;
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "取得系統圖示失敗：{Path}", item.FullPath);
            return null;
        }
    }

    private static string BuildCacheKey(FileSystemItem item, bool large)
    {
        var sizeTag = large ? "L" : "S";
        if (item.IsDirectory)
        {
            return $"DIR:{sizeTag}";
        }

        if (UniqueIconExtensions.Contains(item.Extension))
        {
            return $"FILE:{sizeTag}:{item.FullPath}";
        }

        return $"EXT:{sizeTag}:{item.Extension}";
    }
}
