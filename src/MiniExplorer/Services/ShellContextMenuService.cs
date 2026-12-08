using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.Services;

public sealed class ShellContextMenuService : IShellContextMenuService
{
    private const uint CmfNormal = 0x00000000;
    private const uint CmfExplore = 0x00000004;
    private const uint CmfExtendedVerbs = 0x00000100;
    private const uint IdCmdFirst = 1;
    private const uint IdCmdLast = 0x7FFF;
    private const uint TpmReturnCmd = 0x0100;
    private const uint TpmRightButton = 0x0002;
    private const uint CmicMaskUnicode = 0x00004000;
    private const uint CmicMaskPtInvoke = 0x20000000;
    private const int SwShowNormal = 1;

    private const uint WmInitMenuPopup = 0x0117;
    private const uint WmDrawItem = 0x002B;
    private const uint WmMeasureItem = 0x002C;
    private const uint WmMenuChar = 0x0120;
    private const nuint SubclassId = 0x4D45_5343;

    private static readonly Guid IidIShellFolder = new("000214E6-0000-0000-C000-000000000046");
    private static readonly Guid IidIContextMenu = new("000214E4-0000-0000-C000-000000000046");
    private static readonly Guid IidIContextMenu2 = new("000214F4-0000-0000-C000-000000000046");
    private static readonly Guid IidIContextMenu3 = new("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719");

    private readonly ILogger<ShellContextMenuService> _logger;

    public ShellContextMenuService(ILogger<ShellContextMenuService> logger)
    {
        _logger = logger;
    }

    public bool ShowContextMenu(IntPtr ownerHwnd, IReadOnlyList<string> itemPaths, bool extendedVerbs = false)
    {
        if (ownerHwnd == IntPtr.Zero || itemPaths.Count == 0)
        {
            return false;
        }

        var fullPidls = new List<IntPtr>(itemPaths.Count);
        IntPtr parentFolderPtr = IntPtr.Zero;
        IntPtr contextMenuPtr = IntPtr.Zero;

        try
        {
            var childPidls = new List<IntPtr>(itemPaths.Count);
            foreach (var path in itemPaths)
            {
                if (string.IsNullOrWhiteSpace(path))
                {
                    continue;
                }

                var hr = SHParseDisplayName(path, IntPtr.Zero, out var pidl, 0, out _);
                if (hr != 0 || pidl == IntPtr.Zero)
                {
                    continue;
                }

                fullPidls.Add(pidl);
                if (parentFolderPtr == IntPtr.Zero)
                {
                    hr = SHBindToParent(pidl, in IidIShellFolder, out parentFolderPtr, out var childPidl);
                    if (hr != 0 || parentFolderPtr == IntPtr.Zero || childPidl == IntPtr.Zero)
                    {
                        return false;
                    }

                    childPidls.Add(childPidl);
                }
                else
                {
                    var childPidl = ILFindLastID(pidl);
                    if (childPidl != IntPtr.Zero)
                    {
                        childPidls.Add(childPidl);
                    }
                }
            }

            if (parentFolderPtr == IntPtr.Zero || childPidls.Count == 0)
            {
                return false;
            }

            var parentFolder = (IShellFolder)Marshal.GetObjectForIUnknown(parentFolderPtr);
            var childArray = childPidls.ToArray();
            var uiHr = parentFolder.GetUIObjectOf(
                ownerHwnd,
                (uint)childArray.Length,
                childArray,
                in IidIContextMenu,
                IntPtr.Zero,
                out contextMenuPtr);

            if (uiHr != 0 || contextMenuPtr == IntPtr.Zero)
            {
                return false;
            }

            return TrackAndInvokeContextMenu(ownerHwnd, contextMenuPtr, extendedVerbs);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "顯示 Windows 系統右鍵選單失敗。");
            return false;
        }
        finally
        {
            if (contextMenuPtr != IntPtr.Zero)
            {
                Marshal.Release(contextMenuPtr);
            }

            if (parentFolderPtr != IntPtr.Zero)
            {
                Marshal.Release(parentFolderPtr);
            }

            foreach (var pidl in fullPidls)
            {
                CoTaskMemFree(pidl);
            }
        }
    }

    public bool ShowBackgroundContextMenu(IntPtr ownerHwnd, string directoryPath, bool extendedVerbs = false)
    {
        if (ownerHwnd == IntPtr.Zero || string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return false;
        }

        IntPtr dirPidl = IntPtr.Zero;
        IntPtr desktopPtr = IntPtr.Zero;
        IntPtr folderPtr = IntPtr.Zero;
        IntPtr contextMenuPtr = IntPtr.Zero;

        try
        {
            if (SHParseDisplayName(directoryPath, IntPtr.Zero, out dirPidl, 0, out _) != 0 || dirPidl == IntPtr.Zero)
            {
                return false;
            }

            if (SHGetDesktopFolder(out desktopPtr) != 0 || desktopPtr == IntPtr.Zero)
            {
                return false;
            }

            var desktop = (IShellFolder)Marshal.GetObjectForIUnknown(desktopPtr);
            if (desktop.BindToObject(dirPidl, IntPtr.Zero, in IidIShellFolder, out folderPtr) != 0 || folderPtr == IntPtr.Zero)
            {
                return false;
            }

            var folder = (IShellFolder)Marshal.GetObjectForIUnknown(folderPtr);
            if (folder.CreateViewObject(ownerHwnd, in IidIContextMenu, out contextMenuPtr) != 0 || contextMenuPtr == IntPtr.Zero)
            {
                return false;
            }

            return TrackAndInvokeContextMenu(ownerHwnd, contextMenuPtr, extendedVerbs);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "顯示資料夾背景 Windows 系統右鍵選單失敗：{Path}", directoryPath);
            return false;
        }
        finally
        {
            if (contextMenuPtr != IntPtr.Zero)
            {
                Marshal.Release(contextMenuPtr);
            }

            if (folderPtr != IntPtr.Zero)
            {
                Marshal.Release(folderPtr);
            }

            if (desktopPtr != IntPtr.Zero)
            {
                Marshal.Release(desktopPtr);
            }

            if (dirPidl != IntPtr.Zero)
            {
                CoTaskMemFree(dirPidl);
            }
        }
    }

    private bool TrackAndInvokeContextMenu(IntPtr ownerHwnd, IntPtr contextMenuPtr, bool extendedVerbs)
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
            var flags = CmfNormal | CmfExplore | (extendedVerbs ? CmfExtendedVerbs : 0);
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
        }
    }

    private static T? TryQueryInterface<T>(IntPtr unk, Guid iid, out IntPtr resultPtr)
        where T : class
    {
        if (Marshal.QueryInterface(unk, in iid, out resultPtr) == 0 && resultPtr != IntPtr.Zero)
        {
            return (T)Marshal.GetObjectForIUnknown(resultPtr);
        }

        resultPtr = IntPtr.Zero;
        return null;
    }

    private static void ReleaseIfNotZero(IntPtr ptr)
    {
        if (ptr != IntPtr.Zero)
        {
            Marshal.Release(ptr);
        }
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate IntPtr SubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam,
        nuint uIdSubclass,
        IntPtr dwRefData);

    [StructLayout(LayoutKind.Sequential)]
    private struct PointStruct
    {
        public int X;
        public int Y;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct CmInvokeCommandInfoEx
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        public IntPtr lpVerb;
        public IntPtr lpParameters;
        public IntPtr lpDirectory;
        public int nShow;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr lpTitle;
        public IntPtr lpVerbW;
        public IntPtr lpParametersW;
        public IntPtr lpDirectoryW;
        public IntPtr lpTitleW;
        public PointStruct ptInvoke;
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214E6-0000-0000-C000-000000000046")]
    private interface IShellFolder
    {
        [PreserveSig]
        int ParseDisplayName(IntPtr hwnd, IntPtr pbc, [MarshalAs(UnmanagedType.LPWStr)] string pszDisplayName, ref uint pchEaten, out IntPtr ppidl, ref uint pdwAttributes);

        [PreserveSig]
        int EnumObjects(IntPtr hwnd, uint grfFlags, out IntPtr ppenumIDList);

        [PreserveSig]
        int BindToObject(IntPtr pidl, IntPtr pbc, in Guid riid, out IntPtr ppv);

        [PreserveSig]
        int BindToStorage(IntPtr pidl, IntPtr pbc, in Guid riid, out IntPtr ppv);

        [PreserveSig]
        int CompareIDs(IntPtr lParam, IntPtr pidl1, IntPtr pidl2);

        [PreserveSig]
        int CreateViewObject(IntPtr hwndOwner, in Guid riid, out IntPtr ppv);

        [PreserveSig]
        int GetAttributesOf(uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, ref uint rgfInOut);

        [PreserveSig]
        int GetUIObjectOf(IntPtr hwndOwner, uint cidl, [MarshalAs(UnmanagedType.LPArray)] IntPtr[] apidl, in Guid riid, IntPtr rgfReserved, out IntPtr ppv);

        [PreserveSig]
        int GetDisplayNameOf(IntPtr pidl, uint uFlags, out IntPtr pName);

        [PreserveSig]
        int SetNameOf(IntPtr hwnd, IntPtr pidl, [MarshalAs(UnmanagedType.LPWStr)] string pszName, uint uFlags, out IntPtr ppidlOut);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214E4-0000-0000-C000-000000000046")]
    private interface IContextMenu
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);

        [PreserveSig]
        int InvokeCommand(ref CmInvokeCommandInfoEx pici);

        [PreserveSig]
        int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("000214F4-0000-0000-C000-000000000046")]
    private interface IContextMenu2
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);

        [PreserveSig]
        int InvokeCommand(ref CmInvokeCommandInfoEx pici);

        [PreserveSig]
        int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);

        [PreserveSig]
        int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);
    }

    [ComImport]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    [Guid("BCFCE0A0-EC17-11D0-8D10-00A0C90F2719")]
    private interface IContextMenu3
    {
        [PreserveSig]
        int QueryContextMenu(IntPtr hmenu, uint indexMenu, uint idCmdFirst, uint idCmdLast, uint uFlags);

        [PreserveSig]
        int InvokeCommand(ref CmInvokeCommandInfoEx pici);

        [PreserveSig]
        int GetCommandString(UIntPtr idCmd, uint uType, IntPtr pReserved, IntPtr pszName, uint cchMax);

        [PreserveSig]
        int HandleMenuMsg(uint uMsg, IntPtr wParam, IntPtr lParam);

        [PreserveSig]
        int HandleMenuMsg2(uint uMsg, IntPtr wParam, IntPtr lParam, out IntPtr plResult);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHParseDisplayName(
        [MarshalAs(UnmanagedType.LPWStr)] string pszName,
        IntPtr pbc,
        out IntPtr ppidl,
        uint sfgaoIn,
        out uint psfgaoOut);

    [DllImport("shell32.dll")]
    private static extern int SHBindToParent(
        IntPtr pidl,
        in Guid riid,
        out IntPtr ppv,
        out IntPtr ppidlLast);

    [DllImport("shell32.dll")]
    private static extern int SHGetDesktopFolder(out IntPtr ppshf);

    [DllImport("shell32.dll")]
    private static extern IntPtr ILFindLastID(IntPtr pidl);

    [DllImport("ole32.dll")]
    private static extern void CoTaskMemFree(IntPtr pv);

    [DllImport("user32.dll")]
    private static extern IntPtr CreatePopupMenu();

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(IntPtr hMenu);

    [DllImport("user32.dll")]
    private static extern uint TrackPopupMenuEx(
        IntPtr hMenu,
        uint uFlags,
        int x,
        int y,
        IntPtr hwnd,
        IntPtr lptpm);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out PointStruct lpPoint);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        nuint uIdSubclass,
        IntPtr dwRefData);

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RemoveWindowSubclass(
        IntPtr hWnd,
        SubclassProc pfnSubclass,
        nuint uIdSubclass);

    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(
        IntPtr hWnd,
        uint uMsg,
        IntPtr wParam,
        IntPtr lParam);
}
