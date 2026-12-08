using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public sealed class DirectorySortService : IDirectorySortService
{
    private readonly object _gate = new();
    private readonly Dictionary<string, DirectorySortPreference> _preferences = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler<string>? PreferenceChanged;

    public DirectorySortPreference GetSortPreference(string directoryPath)
    {
        var key = NormalizePath(directoryPath);
        if (string.IsNullOrEmpty(key))
        {
            return CreateDefault();
        }

        lock (_gate)
        {
            if (_preferences.TryGetValue(key, out var pref))
            {
                return new DirectorySortPreference
                {
                    Column = pref.Column,
                    Direction = pref.Direction
                };
            }
        }

        return CreateDefault();
    }

    public void SetSortPreference(string directoryPath, FileSortColumn column, FileSortDirection direction)
    {
        var key = NormalizePath(directoryPath);
        if (string.IsNullOrEmpty(key))
        {
            return;
        }

        var changed = false;
        lock (_gate)
        {
            if (_preferences.TryGetValue(key, out var existing))
            {
                if (existing.Column != column || existing.Direction != direction)
                {
                    existing.Column = column;
                    existing.Direction = direction;
                    changed = true;
                }
            }
            else
            {
                _preferences[key] = new DirectorySortPreference
                {
                    Column = column,
                    Direction = direction
                };
                changed = true;
            }
        }

        if (changed)
        {
            PreferenceChanged?.Invoke(this, key);
        }
    }

    public void Load(IDictionary<string, DirectorySortPreference>? preferences)
    {
        lock (_gate)
        {
            _preferences.Clear();
            if (preferences is null)
            {
                return;
            }

            foreach (var (rawPath, pref) in preferences)
            {
                if (pref is null)
                {
                    continue;
                }

                var key = NormalizePath(rawPath);
                if (string.IsNullOrEmpty(key))
                {
                    continue;
                }

                _preferences[key] = new DirectorySortPreference
                {
                    Column = pref.Column,
                    Direction = pref.Direction
                };
            }
        }
    }

    public Dictionary<string, DirectorySortPreference> Export()
    {
        lock (_gate)
        {
            var copy = new Dictionary<string, DirectorySortPreference>(_preferences.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var (key, pref) in _preferences)
            {
                copy[key] = new DirectorySortPreference
                {
                    Column = pref.Column,
                    Direction = pref.Direction
                };
            }

            return copy;
        }
    }

    public static string NormalizePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        var trimmed = path.Trim();
        try
        {
            var full = Path.GetFullPath(trimmed);
            var root = Path.GetPathRoot(full);
            if (!string.IsNullOrEmpty(root) &&
                string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
            {
                return full;
            }

            return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
        catch
        {
            return trimmed.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }

    private static DirectorySortPreference CreateDefault() => new()
    {
        Column = FileSortColumn.Name,
        Direction = FileSortDirection.Ascending
    };
}
