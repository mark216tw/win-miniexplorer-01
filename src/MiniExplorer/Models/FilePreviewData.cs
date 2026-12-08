namespace Com.MiniExplorer.Models;

public sealed class FilePreviewData
{
    public FilePreviewKind Kind { get; init; } = FilePreviewKind.None;

    public string Name { get; init; } = string.Empty;

    public string FullPath { get; init; } = string.Empty;

    public string TypeDescription { get; init; } = string.Empty;

    public string SizeDisplay { get; init; } = string.Empty;

    public string DateModifiedDisplay { get; init; } = string.Empty;

    public string DateCreatedDisplay { get; init; } = string.Empty;

    public string TextContent { get; init; } = string.Empty;

    public bool IsTextTruncated { get; init; }

    public string? ImagePath { get; init; }
}
