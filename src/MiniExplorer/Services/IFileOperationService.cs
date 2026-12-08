namespace Com.MiniExplorer.Services;

public interface IFileOperationService
{
    Task CopyToClipboardAsync(IReadOnlyList<string> paths, bool isCut, CancellationToken cancellationToken = default);

    Task<bool> CanPasteFromClipboardAsync();

    Task<int> PasteFromClipboardAsync(string destinationDirectory, CancellationToken cancellationToken = default);

    Task CopyItemsAsync(IReadOnlyList<string> sourcePaths, string destinationDirectory, CancellationToken cancellationToken = default);

    Task MoveItemsAsync(IReadOnlyList<string> sourcePaths, string destinationDirectory, CancellationToken cancellationToken = default);

    Task<string> RenameItemAsync(string sourcePath, string newName, CancellationToken cancellationToken = default);

    Task DeleteItemsAsync(IReadOnlyList<string> paths, bool permanent, CancellationToken cancellationToken = default);

    Task<string> CreateFolderAsync(string parentDirectory, string folderName, CancellationToken cancellationToken = default);

    Task<string> CreateFileAsync(string parentDirectory, string fileName, CancellationToken cancellationToken = default);

    Task<int> DuplicateItemsAsync(IReadOnlyList<string> paths, CancellationToken cancellationToken = default);

    Task<string> CompressToZipAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationZipPath,
        CancellationToken cancellationToken = default);

    Task ExtractZipAsync(
        string zipFilePath,
        string destinationDirectory,
        CancellationToken cancellationToken = default);

    void OpenItem(string path);

    void RunAsAdministrator(string path);

    void OpenWith(string path);

    void OpenInExplorer(string path);

    void OpenInTerminal(string directoryPath);

    void CopyTextToClipboard(string text);

    void ShowProperties(string path);
}
