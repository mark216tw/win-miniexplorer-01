namespace Com.MiniExplorer.Services;

/// <summary>Paths currently cut to the clipboard, so every tab can dim them.</summary>
public sealed class CutItemsTracker
{
    private HashSet<string> _paths = new(StringComparer.OrdinalIgnoreCase);

    public event EventHandler? Changed;

    public bool Contains(string path) => _paths.Contains(path);

    public void Set(IEnumerable<string> paths)
    {
        var next = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        if (next.SetEquals(_paths))
        {
            return;
        }

        _paths = next;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
