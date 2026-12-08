namespace Com.MiniExplorer.Models;

public sealed class BookmarkItem
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = string.Empty;

    public string Path { get; set; } = string.Empty;
}
