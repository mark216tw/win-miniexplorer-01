using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public interface IShellContextMenuService
{
    bool ShowContextMenu(IntPtr ownerHwnd, IReadOnlyList<string> itemPaths, bool extendedVerbs = false);

    bool ShowBackgroundContextMenu(IntPtr ownerHwnd, string directoryPath, bool extendedVerbs = false);

    IShellContextMenuSession? OpenContextMenuSession(
        IntPtr ownerHwnd,
        IReadOnlyList<string> itemPaths,
        bool extendedVerbs = false);

    IReadOnlyList<ShellMenuItemInfo> QueryAvailableMenuItems(
        IntPtr ownerHwnd,
        IReadOnlyList<string> itemPaths,
        bool includeBuiltInDuplicates = false);
}
