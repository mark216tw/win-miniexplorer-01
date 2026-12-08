using Com.MiniExplorer.Models;
using Microsoft.UI.Xaml.Media;

namespace Com.MiniExplorer.Services;

public interface IShellIconService
{
    ImageSource? TryGetCachedIcon(FileSystemItem item, bool large);

    Task<ImageSource?> GetIconAsync(FileSystemItem item, bool large, CancellationToken cancellationToken = default);
}
