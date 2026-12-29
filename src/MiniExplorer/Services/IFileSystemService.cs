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

    /// <summary>
    /// Finds items whose name contains the keyword in a folder and everything below it, nearest first.
    /// </summary>
    /// <returns>True when the search stopped because it reached the limit.</returns>
    Task<bool> SearchAsync(
        string rootDirectory,
        string keyword,
        bool includeHidden,
        int limit,
        Action<IReadOnlyList<FileSystemItem>> onBatch,
        CancellationToken cancellationToken = default);

    string? GetDriveFreeSpaceDisplay(string path);

    IDisposable? WatchDirectory(string directoryPath, Action onChanged);
}
