using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public interface IShellContextMenuService
{
    /// <param name="handleVerb">Returns true for a command the caller carries out itself.</param>
    bool ShowContextMenu(
        IntPtr ownerHwnd,
        IReadOnlyList<string> itemPaths,
        bool extendedVerbs = false,
        Func<string, bool>? handleVerb = null);

    bool ShowBackgroundContextMenu(
        IntPtr ownerHwnd,
        string directoryPath,
        bool extendedVerbs = false,
        Func<string, bool>? handleVerb = null);

    IShellContextMenuSession? OpenContextMenuSession(
        IntPtr ownerHwnd,
        IReadOnlyList<string> itemPaths,
        bool extendedVerbs = false);

    IReadOnlyList<ShellMenuItemInfo> QueryAvailableMenuItems(
        IntPtr ownerHwnd,
        IReadOnlyList<string> itemPaths,
        bool includeBuiltInDuplicates = false);
}
