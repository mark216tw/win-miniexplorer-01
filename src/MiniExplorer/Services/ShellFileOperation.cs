using System.Runtime.InteropServices;
using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

/// <summary>
/// Runs one Windows Shell <c>IFileOperation</c> on a dedicated STA thread, so the system supplies the
/// progress window, cancel button, conflict dialog and elevation prompt.
/// </summary>
internal static class ShellFileOperation
{
    private const uint FofSilent = 0x0004;
    private const uint FofNoConfirmation = 0x0010;
    private const uint FofAllowUndo = 0x0040;
    private const uint FofNoConfirmMkDir = 0x0200;
    private const uint FofNoErrorUi = 0x0400;
    private const uint FofWantNukeWarning = 0x4000;
    private const uint FofxRecycleOnDelete = 0x00080000;
    private const uint FofxAddUndoRecord = 0x20000000;

    private const int ErrorCancelled = unchecked((int)0x800704C7);
    private const int CopyEngineUserCancelled = unchecked((int)0x80270000);
    private const int CopyEngineUserIgnored = 0x00270005;
    private const int CopyEnginePending = 0x0027000B;
    private const uint SigdnFileSysPath = 0x80058000;

    public enum Kind
    {
        Copy,
        Move,
        Recycle,
        DeletePermanently
    }

    /// <param name="NewName">Name to use at the destination, or null to keep the source name.</param>
    public readonly record struct Item(string Path, string? NewName = null);

    public static Task<FileOperationResult> RunAsync(
        Kind kind,
        IReadOnlyList<Item> items,
        string? destinationDirectory,
        IntPtr ownerWindow,
        bool interactive,
        CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromCanceled<FileOperationResult>(cancellationToken);
        }

        var completion = new TaskCompletionSource<FileOperationResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                completion.SetResult(Run(kind, items, destinationDirectory, ownerWindow, interactive, cancellationToken));
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        })
        {
            IsBackground = true,
            Name = "ShellFileOperation"
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return completion.Task;
    }

    private static FileOperationResult Run(
        Kind kind,
        IReadOnlyList<Item> items,
        string? destinationDirectory,
        IntPtr ownerWindow,
        bool interactive,
        CancellationToken cancellationToken)
    {
        var operation = (IFileOperation)new FileOperationClass();
        IShellItem? destination = null;
        var sources = new List<IShellItem>(items.Count);
        try
        {
            var flags = GetFlags(kind);
            if (!interactive)
            {
                flags |= FofSilent | FofNoErrorUi | FofNoConfirmation;
                flags &= ~FofWantNukeWarning;
            }

            // Moving a folder onto an existing one merges them; moving the result back would take the older files too.
            var mergeTargets = kind == Kind.Move
                ? items
                    .Where(i => Directory.Exists(i.Path) && Directory.Exists(TargetPath(destinationDirectory!, i)))
                    .Select(i => i.Path)
                    .ToHashSet(StringComparer.OrdinalIgnoreCase)
                : [];
            var existingTargets = kind == Kind.Move
                ? items
                    .Select(i => TargetPath(destinationDirectory!, i))
                    .Where(p => File.Exists(p) || Directory.Exists(p))
                    .ToHashSet(StringComparer.OrdinalIgnoreCase)
                : [];

            operation.SetOperationFlags(flags);
            if (interactive && ownerWindow != IntPtr.Zero)
            {
                operation.SetOwnerWindow(ownerWindow);
            }

            if (destinationDirectory is not null)
            {
                destination = CreateShellItem(destinationDirectory);
            }

            var topLevelPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in items)
            {
                var source = CreateShellItem(item.Path);
                sources.Add(source);
                topLevelPaths.Add(GetPath(source) ?? item.Path);
                switch (kind)
                {
                    case Kind.Copy:
                        operation.CopyItem(source, destination!, item.NewName, null);
                        break;
                    case Kind.Move:
                        operation.MoveItem(source, destination!, item.NewName, null);
                        break;
                    default:
                        operation.DeleteItem(source, null);
                        break;
                }
            }

            var sink = new ProgressSink(topLevelPaths, cancellationToken);
            operation.Advise(sink, out var cookie);
            int hr;
            bool aborted;
            try
            {
                hr = operation.PerformOperations();
                operation.GetAnyOperationsAborted(out aborted);
            }
            finally
            {
                operation.Unadvise(cookie);
            }

            // Without UI nobody has seen the per-item failure (the Shell only says "aborted"), so it must surface here.
            if (!interactive && !cancellationToken.IsCancellationRequested && sink.FirstFailure is { } failure)
            {
                throw ToException(failure);
            }

            var cancelled = aborted || hr is ErrorCancelled or CopyEngineUserCancelled;
            if (hr < 0 && !cancelled)
            {
                throw ToException(hr);
            }

            if (kind == Kind.Copy)
            {
                return new FileOperationResult(items.Count, sink.SucceededCount, 0, cancelled);
            }

            // Folders may be processed child by child, so only a source that is really gone counts as done.
            var removed = items.Count(i => !File.Exists(i.Path) && !Directory.Exists(i.Path));
            var permanentlyDeleted = kind == Kind.Move ? 0 : Math.Max(0, removed - sink.RecycledCount);
            var transfers = new List<FileTransfer>();
            foreach (var item in items)
            {
                if (File.Exists(item.Path) || Directory.Exists(item.Path) || mergeTargets.Contains(item.Path))
                {
                    continue;
                }

                if (sink.CreatedPaths.TryGetValue(item.Path, out var created))
                {
                    transfers.Add(new FileTransfer(item.Path, created));
                }
                else if (kind == Kind.Move)
                {
                    // Folders handled child by child report no top-level result.
                    var target = TargetPath(destinationDirectory!, item);
                    if (!existingTargets.Contains(target) && (File.Exists(target) || Directory.Exists(target)))
                    {
                        transfers.Add(new FileTransfer(item.Path, target));
                    }
                }
            }

            return new FileOperationResult(items.Count, removed, permanentlyDeleted, cancelled) { Transfers = transfers };
        }
        finally
        {
            foreach (var source in sources)
            {
                Marshal.ReleaseComObject(source);
            }

            if (destination is not null)
            {
                Marshal.ReleaseComObject(destination);
            }

            Marshal.ReleaseComObject(operation);
        }
    }

    private static string TargetPath(string destinationDirectory, Item item) =>
        Path.Combine(destinationDirectory, item.NewName ?? Path.GetFileName(Path.TrimEndingDirectorySeparator(item.Path)));

    private static uint GetFlags(Kind kind) => kind switch
    {
        // Do not add FOF_NOCONFIRMATION: it also silences the warning shown before an item without a
        // Recycle Bin (network path, some removable drives) is destroyed, despite FOF_WANTNUKEWARNING.
        Kind.Recycle => FofAllowUndo | FofxAddUndoRecord | FofxRecycleOnDelete | FofWantNukeWarning,
        // The app has already asked for confirmation.
        Kind.DeletePermanently => FofNoConfirmation,
        _ => FofAllowUndo | FofxAddUndoRecord | FofNoConfirmMkDir
    };

    private static IOException ToException(int hr) =>
        new(Marshal.GetExceptionForHR(hr)?.Message ?? $"0x{hr:X8}", hr);

    private static IShellItem CreateShellItem(string path)
    {
        var iid = typeof(IShellItem).GUID;
        var hr = SHCreateItemFromParsingName(path, IntPtr.Zero, ref iid, out var item);
        if (hr < 0)
        {
            throw new IOException($"{Marshal.GetExceptionForHR(hr)?.Message} ({path})", hr);
        }

        return item;
    }

    private static string? GetPath(IShellItem item)
    {
        if (item.GetDisplayName(SigdnFileSysPath, out var pointer) < 0)
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(pointer);
        }
        finally
        {
            Marshal.FreeCoTaskMem(pointer);
        }
    }

    private sealed class ProgressSink(HashSet<string> topLevelPaths, CancellationToken cancellationToken)
        : IFileOperationProgressSink
    {
        public int SucceededCount { get; private set; }

        public int RecycledCount { get; private set; }

        public int? FirstFailure { get; private set; }

        /// <summary>Top-level source path to the item the Shell created for it (moved file or Recycle Bin entry).</summary>
        public Dictionary<string, string> CreatedPaths { get; } = new(StringComparer.OrdinalIgnoreCase);

        public int StartOperations() => 0;

        public int FinishOperations(int hrResult) => 0;

        public int PreRenameItem(uint flags, IShellItem item, string? newName) => Continue();

        public int PostRenameItem(uint flags, IShellItem item, string? newName, int hrRename, IShellItem? created) => 0;

        public int PreMoveItem(uint flags, IShellItem item, IShellItem destination, string? newName) => Continue();

        public int PostMoveItem(uint flags, IShellItem item, IShellItem destination, string? newName, int hrMove, IShellItem? created)
        {
            var path = GetPath(item);
            if (Record(item, hrMove))
            {
                Remember(path, created);
            }

            return 0;
        }

        public int PreCopyItem(uint flags, IShellItem item, IShellItem destination, string? newName) => Continue();

        public int PostCopyItem(uint flags, IShellItem item, IShellItem destination, string? newName, int hrCopy, IShellItem? created)
        {
            Record(item, hrCopy);
            return 0;
        }

        public int PreDeleteItem(uint flags, IShellItem item) => Continue();

        public int PostDeleteItem(uint flags, IShellItem item, int hrDelete, IShellItem? created)
        {
            // The Shell passes the new Recycle Bin entry here; null means the item is gone for good.
            var path = GetPath(item);
            if (Record(item, hrDelete) && created is not null)
            {
                RecycledCount++;
                Remember(path, created);
            }

            return 0;
        }

        public int PreNewItem(uint flags, IShellItem destination, string? newName) => Continue();

        public int PostNewItem(uint flags, IShellItem destination, string? newName, string? templateName, uint attributes, int hrNew, IShellItem? created) => 0;

        public int UpdateProgress(uint workTotal, uint workSoFar) => Continue();

        public int ResetTimer() => 0;

        public int PauseTimer() => 0;

        public int ResumeTimer() => 0;

        private int Continue() => cancellationToken.IsCancellationRequested ? ErrorCancelled : 0;

        private void Remember(string? source, IShellItem? created)
        {
            if (source is not null && created is not null && GetPath(created) is { } destination)
            {
                CreatedPaths[source] = destination;
            }
        }

        private bool Record(IShellItem item, int hr)
        {
            if (hr < 0)
            {
                FirstFailure ??= hr;
                return false;
            }

            // Children of a folder are reported too; only count what the user selected.
            // "Pending" means a conflict is waiting for the user and a final result will follow.
            if (hr is CopyEngineUserIgnored or CopyEnginePending
                || GetPath(item) is not { } path
                || !topLevelPaths.Contains(path))
            {
                return false;
            }

            SucceededCount++;
            return true;
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHCreateItemFromParsingName(
        string path,
        IntPtr bindContext,
        ref Guid riid,
        [MarshalAs(UnmanagedType.Interface)] out IShellItem item);

    [ComImport]
    [Guid("3AD05575-8857-4850-9277-11B85BDB8E09")]
    private class FileOperationClass
    {
    }

    [ComImport]
    [Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IShellItem
    {
        void BindToHandler(IntPtr bindContext, ref Guid handlerId, ref Guid riid, out IntPtr result);

        void GetParent(out IShellItem parent);

        [PreserveSig]
        int GetDisplayName(uint nameType, out IntPtr name);

        void GetAttributes(uint mask, out uint attributes);

        void Compare(IShellItem other, uint hint, out int order);
    }

    [ComImport]
    [Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        void Advise(IFileOperationProgressSink sink, out uint cookie);

        void Unadvise(uint cookie);

        void SetOperationFlags(uint flags);

        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);

        void SetProgressDialog(IntPtr dialog);

        void SetProperties(IntPtr properties);

        void SetOwnerWindow(IntPtr owner);

        void ApplyPropertiesToItem(IShellItem item);

        void ApplyPropertiesToItems(IntPtr items);

        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string newName, IFileOperationProgressSink? sink);

        void RenameItems(IntPtr items, [MarshalAs(UnmanagedType.LPWStr)] string newName);

        void MoveItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, IFileOperationProgressSink? sink);

        void MoveItems(IntPtr items, IShellItem destination);

        void CopyItem(IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, IFileOperationProgressSink? sink);

        void CopyItems(IntPtr items, IShellItem destination);

        void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);

        void DeleteItems(IntPtr items);

        void NewItem(IShellItem destination, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? templateName, IFileOperationProgressSink? sink);

        [PreserveSig]
        int PerformOperations();

        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
    }

    [ComImport]
    [Guid("04B0F1A7-9490-44BC-96E1-4296A31252E2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperationProgressSink
    {
        [PreserveSig]
        int StartOperations();

        [PreserveSig]
        int FinishOperations(int hrResult);

        [PreserveSig]
        int PreRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostRenameItem(uint flags, IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int hrRename, IShellItem? created);

        [PreserveSig]
        int PreMoveItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostMoveItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int hrMove, IShellItem? created);

        [PreserveSig]
        int PreCopyItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostCopyItem(uint flags, IShellItem item, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, int hrCopy, IShellItem? created);

        [PreserveSig]
        int PreDeleteItem(uint flags, IShellItem item);

        [PreserveSig]
        int PostDeleteItem(uint flags, IShellItem item, int hrDelete, IShellItem? created);

        [PreserveSig]
        int PreNewItem(uint flags, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName);

        [PreserveSig]
        int PostNewItem(uint flags, IShellItem destination, [MarshalAs(UnmanagedType.LPWStr)] string? newName, [MarshalAs(UnmanagedType.LPWStr)] string? templateName, uint attributes, int hrNew, IShellItem? created);

        [PreserveSig]
        int UpdateProgress(uint workTotal, uint workSoFar);

        [PreserveSig]
        int ResetTimer();

        [PreserveSig]
        int PauseTimer();

        [PreserveSig]
        int ResumeTimer();
    }
}
