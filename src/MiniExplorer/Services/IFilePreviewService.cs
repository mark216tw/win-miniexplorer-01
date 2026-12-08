using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public interface IFilePreviewService
{
    Task<FilePreviewData> LoadPreviewAsync(FileSystemItem? item, CancellationToken cancellationToken = default);
}
