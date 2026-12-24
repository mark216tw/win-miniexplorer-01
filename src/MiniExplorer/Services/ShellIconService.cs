using System.Collections.Concurrent;
using Com.MiniExplorer.Helpers;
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
    private readonly ConcurrentDictionary<string, ImageSource> _sharedIconCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly LruCache<string, ImageSource> _uniqueIconCache = new(MaxCacheEntries, StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, Task<ImageSource?>> _inFlight = new(StringComparer.OrdinalIgnoreCase);

    public ShellIconService(ILogger<ShellIconService> logger)
    {
        _logger = logger;
    }

    public ImageSource? TryGetCachedIcon(FileSystemItem item, bool large)
    {
        var (cacheKey, isShared) = BuildCacheKey(item, large);
        return TryGetFromCache(cacheKey, isShared);
    }

    public Task<ImageSource?> GetIconAsync(
        FileSystemItem item,
        bool large,
        CancellationToken cancellationToken = default)
    {
        var (cacheKey, isShared) = BuildCacheKey(item, large);
        var cached = TryGetFromCache(cacheKey, isShared);
        if (cached is not null)
        {
            return Task.FromResult<ImageSource?>(cached);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult<ImageSource?>(null);
        }

        var sharedTask = _inFlight.GetOrAdd(
            cacheKey,
            _ => LoadAndCacheIconAsync(cacheKey, isShared, item.FullPath, item.IsDirectory, large));

        return AwaitWithCancellationAsync(sharedTask, cancellationToken);
    }

    private ImageSource? TryGetFromCache(string cacheKey, bool isShared)
    {
        if (isShared)
        {
            return _sharedIconCache.TryGetValue(cacheKey, out var shared) ? shared : null;
        }

        return _uniqueIconCache.TryGet(cacheKey, out var unique) ? unique : null;
    }

    private static async Task<ImageSource?> AwaitWithCancellationAsync(
        Task<ImageSource?> sharedTask,
        CancellationToken cancellationToken)
    {
        if (!cancellationToken.CanBeCanceled)
        {
            return await sharedTask;
        }

        try
        {
            return await sharedTask.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private async Task<ImageSource?> LoadAndCacheIconAsync(
        string cacheKey,
        bool isShared,
        string fullPath,
        bool isDirectory,
        bool large)
    {
        try
        {
            var size = large ? 64u : 24u;

            // Offload Shell thumbnail extraction to a background thread without a redundant Exists() stat.
            var thumbnail = await Task.Run(async () =>
            {
                if (isDirectory)
                {
                    var folder = await StorageFolder.GetFolderFromPathAsync(fullPath).AsTask().ConfigureAwait(false);
                    return await folder.GetThumbnailAsync(ThumbnailMode.SingleItem, size).AsTask().ConfigureAwait(false);
                }

                var file = await StorageFile.GetFileFromPathAsync(fullPath).AsTask().ConfigureAwait(false);
                var mode = large ? ThumbnailMode.PicturesView : ThumbnailMode.ListView;
                return await file.GetThumbnailAsync(mode, size).AsTask().ConfigureAwait(false);
            });

            if (thumbnail is null)
            {
                return null;
            }

            using (thumbnail)
            {
                var bitmap = new BitmapImage();
                await bitmap.SetSourceAsync(thumbnail);

                if (isShared)
                {
                    _sharedIconCache[cacheKey] = bitmap;
                }
                else
                {
                    _uniqueIconCache.Set(cacheKey, bitmap);
                }

                return bitmap;
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "取得系統圖示失敗：{Path}", fullPath);
            return null;
        }
        finally
        {
            _inFlight.TryRemove(cacheKey, out _);
        }
    }

    private static (string Key, bool IsShared) BuildCacheKey(FileSystemItem item, bool large)
    {
        var sizeTag = large ? "L" : "S";
        if (item.IsDirectory)
        {
            return ($"DIR:{sizeTag}", true);
        }

        if (UniqueIconExtensions.Contains(item.Extension))
        {
            return ($"FILE:{sizeTag}:{item.FullPath}:{item.DateModified.Ticks}", false);
        }

        return ($"EXT:{sizeTag}:{item.Extension}", true);
    }
}
