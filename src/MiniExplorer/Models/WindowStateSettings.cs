namespace Com.MiniExplorer.Models;

public sealed class WindowStateSettings
{
    public int X { get; set; } = -1;

    public int Y { get; set; } = -1;

    public int Width { get; set; } = 1280;

    public int Height { get; set; } = 760;

    public bool IsMaximized { get; set; }
}
