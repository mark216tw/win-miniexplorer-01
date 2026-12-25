using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public interface IFileOperationService
{
    /// <summary>Window that owns the system progress and conflict dialogs.</summary>
    IntPtr OwnerWindow { get; set; }

    Task CopyToClipboardAsync(IReadOnlyList<string> paths, bool isCut, CancellationToken cancellationToken = default);

    Task<bool> CanPasteFromClipboardAsync();

    Task<FileOperationResult> PasteFromClipboardAsync(string destinationDirectory, CancellationToken cancellationToken = default);

    Task<FileOperationResult> CopyItemsAsync(IReadOnlyList<string> sourcePaths, string destinationDirectory, CancellationToken cancellationToken = default);

    Task<FileOperationResult> MoveItemsAsync(IReadOnlyList<string> sourcePaths, string destinationDirectory, CancellationToken cancellationToken = default);

    Task<string> RenameItemAsync(string sourcePath, string newName, CancellationToken cancellationToken = default);

    Task<FileOperationResult> DeleteItemsAsync(IReadOnlyList<string> paths, bool permanent, CancellationToken cancellationToken = default);

    Task<string> CreateFolderAsync(string parentDirectory, string folderName, CancellationToken cancellationToken = default);

    Task<string> CreateFileAsync(string parentDirectory, string fileName, CancellationToken cancellationToken = default);

    Task<FileOperationResult> DuplicateItemsAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken = default);

    /// <summary>Moves, renames and recycles made through this service.</summary>
    UndoHistory History { get; }

    /// <returns>Null when there is nothing to undo.</returns>
    Task<UndoResult?> UndoAsync(CancellationToken cancellationToken = default);

    Task<string> CompressToZipAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationZipPath,
        CancellationToken cancellationToken = default,
        IProgress<ArchiveProgress>? progress = null);

    Task ExtractZipAsync(
        string zipFilePath,
        string destinationDirectory,
        CancellationToken cancellationToken = default,
        IProgress<ArchiveProgress>? progress = null);

    void OpenItem(string path);

    void RunAsAdministrator(string path);

    void OpenWith(string path);

    void OpenInExplorer(string path);

    void OpenInTerminal(string directoryPath);

    void CopyTextToClipboard(string text);

    void ShowProperties(string path);
}
