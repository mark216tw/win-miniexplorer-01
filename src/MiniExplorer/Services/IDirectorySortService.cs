using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public interface IDirectorySortService
{
    event EventHandler<string>? PreferenceChanged;

    DirectorySortPreference GetSortPreference(string directoryPath);

    void SetSortPreference(string directoryPath, FileSortColumn column, FileSortDirection direction);

    void Load(IDictionary<string, DirectorySortPreference>? preferences);

    Dictionary<string, DirectorySortPreference> Export();
}
