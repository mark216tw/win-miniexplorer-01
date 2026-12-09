using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

public interface IShellContextMenuSession : IDisposable
{
    IReadOnlyList<ShellMenuItemInfo> Items { get; }

    bool InvokeCommand(uint commandId, IntPtr ownerHwnd);
}
