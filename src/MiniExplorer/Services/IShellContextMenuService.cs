namespace Com.MiniExplorer.Services;

public interface IShellContextMenuService
{
    bool ShowContextMenu(IntPtr ownerHwnd, IReadOnlyList<string> itemPaths, bool extendedVerbs = false);

    bool ShowBackgroundContextMenu(IntPtr ownerHwnd, string directoryPath, bool extendedVerbs = false);
}
