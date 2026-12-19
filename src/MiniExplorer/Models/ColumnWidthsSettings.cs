namespace Com.MiniExplorer.Models;

public sealed class ColumnWidthsSettings
{
    public double NameWidth { get; set; } = 280;

    public double DateModifiedWidth { get; set; } = 132;

    public double TypeWidth { get; set; } = 108;

    public double SizeWidth { get; set; } = 88;

    public List<FileSortColumn> ColumnOrder { get; set; } =
    [
        FileSortColumn.Name,
        FileSortColumn.DateModified,
        FileSortColumn.Type,
        FileSortColumn.Size
    ];

    public List<FileSortColumn> HiddenColumns { get; set; } = [];
}
