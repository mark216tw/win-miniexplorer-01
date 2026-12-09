namespace Com.MiniExplorer.Models;

public sealed class SystemContextMenuSettings
{
    public List<string> FolderMenuItems { get; set; } = [];

    public List<string> FileMenuItems { get; set; } = [];

    public SystemContextMenuSettings Clone() => new()
    {
        FolderMenuItems = [.. FolderMenuItems],
        FileMenuItems = [.. FileMenuItems]
    };
}
