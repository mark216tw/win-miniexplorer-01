namespace Com.MiniExplorer.Models;

public sealed class TabSessionState
{
    public string Path { get; set; } = string.Empty;

    public bool IsLocked { get; set; }
}
