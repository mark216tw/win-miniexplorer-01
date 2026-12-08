namespace Com.MiniExplorer.Models;

public sealed class BookmarkImportResult
{
    public int ImportedCount { get; init; }

    public int SkippedDuplicateCount { get; init; }

    public List<BookmarkItem> ResultingBookmarks { get; init; } = [];
}
