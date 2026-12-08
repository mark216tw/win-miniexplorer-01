namespace Com.MiniExplorer.Models;

public sealed class BookmarkExportDocument
{
    public int SchemaVersion { get; set; } = 1;

    public DateTimeOffset ExportedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<BookmarkItem> Bookmarks { get; set; } = [];
}
