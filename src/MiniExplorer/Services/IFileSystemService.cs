using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public interface IFileSystemService
{
    string GetDefaultStartPath();

    Task<IReadOnlyList<FolderTreeNode>> GetQuickAccessNodesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FolderTreeNode>> GetDriveNodesAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FolderTreeNode>> GetSubdirectoriesAsync(
        string directoryPath,
        bool includeHidden,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<FileSystemItem>> GetItemsAsync(
        string directoryPath,
        bool includeHidden,
        CancellationToken cancellationToken = default);

    string? GetDriveFreeSpaceDisplay(string path);

    IDisposable? WatchDirectory(string directoryPath, Action onChanged);
}
