using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public interface ISettingsService
{
    string SettingsFilePath { get; }

    Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default);

    AppSettings Load();

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default);

    void Save(AppSettings settings);

    Task ExportBookmarksAsync(
        string filePath,
        IReadOnlyList<BookmarkItem> bookmarks,
        CancellationToken cancellationToken = default);

    Task<BookmarkImportResult> ImportBookmarksAsync(
        string filePath,
        IReadOnlyList<BookmarkItem> currentBookmarks,
        BookmarkImportMode mode,
        CancellationToken cancellationToken = default);
}
