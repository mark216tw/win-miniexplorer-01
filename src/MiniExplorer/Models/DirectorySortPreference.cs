namespace Com.MiniExplorer.Models;

public sealed class DirectorySortPreference
{
    public FileSortColumn Column { get; set; } = FileSortColumn.Name;

    public FileSortDirection Direction { get; set; } = FileSortDirection.Ascending;
}
