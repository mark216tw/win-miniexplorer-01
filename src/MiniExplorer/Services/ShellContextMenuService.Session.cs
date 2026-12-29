using System.Runtime.InteropServices;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.Services;

public sealed partial class ShellContextMenuService
{
    private sealed class ShellContextMenuSession : IShellContextMenuSession
    {
        private readonly IShellFolder _parentFolder;
        private readonly IContextMenu _contextMenu;
        private readonly IntPtr _hMenu;
        private readonly IntPtr _cm2Ptr;
        private readonly IntPtr _cm3Ptr;
        private readonly IntPtr _contextMenuPtr;
        private readonly IntPtr _parentFolderPtr;
        private readonly List<IntPtr> _fullPidls;
        private readonly ILogger _logger;
        private bool _isInvoking;
        private bool _disposePending;
        private bool _disposed;

        public ShellContextMenuSession(
            IReadOnlyList<ShellMenuItemInfo> items,
            IShellFolder parentFolder,
            IContextMenu contextMenu,
            IntPtr hMenu,
            IntPtr cm2Ptr,
            IntPtr cm3Ptr,
            IntPtr contextMenuPtr,
            IntPtr parentFolderPtr,
            List<IntPtr> fullPidls,
            ILogger logger)
        {
            Items = items;
            _parentFolder = parentFolder;
            _contextMenu = contextMenu;
            _hMenu = hMenu;
            _cm2Ptr = cm2Ptr;
            _cm3Ptr = cm3Ptr;
            _contextMenuPtr = contextMenuPtr;
            _parentFolderPtr = parentFolderPtr;
            _fullPidls = fullPidls;
            _logger = logger;
        }

        public IReadOnlyList<ShellMenuItemInfo> Items { get; }

        public bool InvokeCommand(uint commandId, IntPtr ownerHwnd)
        {
            if (_disposed || commandId < IdCmdFirst || commandId > IdCmdLast)
            {
                return false;
            }

            _isInvoking = true;
            try
            {
                GetCursorPos(out var pt);
                var verb = (IntPtr)(commandId - IdCmdFirst);
                var invoke = new CmInvokeCommandInfoEx
                {
                    cbSize = Marshal.SizeOf<CmInvokeCommandInfoEx>(),
                    fMask = CmicMaskUnicode | CmicMaskPtInvoke,
                    hwnd = ownerHwnd,
                    lpVerb = verb,
                    lpVerbW = verb,
                    nShow = SwShowNormal,
                    ptInvoke = pt
                };

                var hr = _contextMenu.InvokeCommand(ref invoke);
                return hr >= 0;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "執行 Windows 系統右鍵選單命令失敗：{CommandId}", commandId);
                return false;
            }
            finally
            {
                _isInvoking = false;
                if (_disposePending)
                {
                    ReleaseResources();
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            if (_isInvoking)
            {
                _disposePending = true;
                return;
            }

            ReleaseResources();
        }

        private void ReleaseResources()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _disposePending = false;
            if (_hMenu != IntPtr.Zero)
            {
                DestroyMenu(_hMenu);
            }

            ReleaseIfNotZero(_cm2Ptr);
            ReleaseIfNotZero(_cm3Ptr);
            ReleaseIfNotZero(_contextMenuPtr);
            ReleaseIfNotZero(_parentFolderPtr);
            ReleaseComObjectSafe(_contextMenu);
            ReleaseComObjectSafe(_parentFolder);

            foreach (var pidl in _fullPidls)
            {
                CoTaskMemFree(pidl);
            }
        }
    }

    private bool TrackAndInvokeContextMenu(
        IntPtr ownerHwnd,
        IntPtr contextMenuPtr,
        bool extendedVerbs,
        Func<string, bool>? handleVerb = null)
    {
        var contextMenu = (IContextMenu)Marshal.GetObjectForIUnknown(contextMenuPtr);
        var cm2 = TryQueryInterface<IContextMenu2>(contextMenuPtr, IidIContextMenu2, out var cm2Ptr);
        var cm3 = TryQueryInterface<IContextMenu3>(contextMenuPtr, IidIContextMenu3, out var cm3Ptr);

        var hMenu = CreatePopupMenu();
        if (hMenu == IntPtr.Zero)
        {
            ReleaseIfNotZero(cm2Ptr);
            ReleaseIfNotZero(cm3Ptr);
            return false;
        }

        SubclassProc? subclassProc = null;
        var subclassInstalled = false;

        try
        {
            var flags = CmfNormal | CmfExplore | (extendedVerbs ? CmfExtendedVerbs : 0)
                | (handleVerb is null ? 0 : CmfCanRename);
            var queryHr = contextMenu.QueryContextMenu(hMenu, 0, IdCmdFirst, IdCmdLast, flags);
            if (queryHr < 0)
            {
                return false;
            }

            subclassProc = (hwnd, msg, wParam, lParam, _, _) =>
            {
                if (msg is WmInitMenuPopup or WmDrawItem or WmMeasureItem or WmMenuChar)
                {
                    if (cm3 is not null)
                    {
                        if (cm3.HandleMenuMsg2(msg, wParam, lParam, out var lResult) == 0)
                        {
                            return lResult;
                        }
                    }
                    else if (cm2 is not null && msg != WmMenuChar)
                    {
                        if (cm2.HandleMenuMsg(msg, wParam, lParam) == 0)
                        {
                            return IntPtr.Zero;
                        }
                    }
                }

                return DefSubclassProc(hwnd, msg, wParam, lParam);
            };

            subclassInstalled = SetWindowSubclass(ownerHwnd, subclassProc, SubclassId, IntPtr.Zero);

            GetCursorPos(out var pt);
            SetForegroundWindow(ownerHwnd);
            var selectedCmd = TrackPopupMenuEx(
                hMenu,
                TpmReturnCmd | TpmRightButton,
                pt.X,
                pt.Y,
                ownerHwnd,
                IntPtr.Zero);

            if (selectedCmd >= IdCmdFirst && selectedCmd <= IdCmdLast)
            {
                if (handleVerb is not null
                    && handleVerb(TryGetCommandVerb(contextMenu, selectedCmd - IdCmdFirst).ToLowerInvariant()))
                {
                    return true;
                }

                var verb = (IntPtr)(selectedCmd - IdCmdFirst);
                var invoke = new CmInvokeCommandInfoEx
                {
                    cbSize = Marshal.SizeOf<CmInvokeCommandInfoEx>(),
                    fMask = CmicMaskUnicode | CmicMaskPtInvoke,
                    hwnd = ownerHwnd,
                    lpVerb = verb,
                    lpVerbW = verb,
                    nShow = SwShowNormal,
                    ptInvoke = pt
                };

                var invokeHr = contextMenu.InvokeCommand(ref invoke);
                return invokeHr >= 0;
            }

            return true;
        }
        finally
        {
            if (subclassInstalled && subclassProc is not null)
            {
                RemoveWindowSubclass(ownerHwnd, subclassProc, SubclassId);
                GC.KeepAlive(subclassProc);
            }

            DestroyMenu(hMenu);
            ReleaseIfNotZero(cm2Ptr);
            ReleaseIfNotZero(cm3Ptr);
            ReleaseComObjectSafe(contextMenu);
        }
    }

}
