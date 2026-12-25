namespace Com.MiniExplorer.Helpers;

/// <summary>
/// "Type to jump" for the file list: characters typed in quick succession form a name prefix,
/// repeating one character cycles through the names that start with it.
/// </summary>
public sealed class TypeAheadSearch
{
    public static readonly TimeSpan ResetDelay = TimeSpan.FromSeconds(1);

    private string _buffer = string.Empty;
    private DateTime _lastInput = DateTime.MinValue;

    /// <returns>Index of the item to select, or -1 when nothing matches.</returns>
    public int Find(IReadOnlyList<string> names, int currentIndex, char character, DateTime now)
    {
        if (now - _lastInput > ResetDelay)
        {
            _buffer = string.Empty;
        }

        _lastInput = now;
        _buffer += character;

        var isCycling = _buffer.All(c => char.ToUpperInvariant(c) == char.ToUpperInvariant(_buffer[0]));
        var prefix = isCycling ? _buffer[..1] : _buffer;

        // A longer prefix may keep the current item; a single character always moves on.
        var start = currentIndex < 0 ? 0 : currentIndex + (prefix.Length == 1 ? 1 : 0);
        for (var offset = 0; offset < names.Count; offset++)
        {
            var index = (start + offset) % names.Count;
            if (names[index].StartsWith(prefix, StringComparison.CurrentCultureIgnoreCase))
            {
                return index;
            }
        }

        return -1;
    }

    public void Reset() => _buffer = string.Empty;
}
