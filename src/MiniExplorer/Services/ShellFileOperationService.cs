using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Com.MiniExplorer.Services;

public sealed class ShellFileOperationService : IFileOperationService
{
    private const uint SeeMaskInvokeIdList = 0x0000000C;
    private const int SwShow = 5;

    private readonly ILogger<ShellFileOperationService> _logger;
    private readonly bool _interactive;

    /// <param name="logger">Logger.</param>
    /// <param name="interactive">False suppresses every system dialog; conflicts are then overwritten and errors thrown.</param>
    public ShellFileOperationService(ILogger<ShellFileOperationService> logger, bool interactive = true)
    {
        _logger = logger;
        _interactive = interactive;
    }

    public IntPtr OwnerWindow { get; set; }

    public UndoHistory History { get; } = new();

    public async Task CopyToClipboardAsync(
        IReadOnlyList<string> paths,
        bool isCut,
        CancellationToken cancellationToken = default)
    {
        if (paths.Count == 0)
        {
            return;
        }

        var storageItems = new List<IStorageItem>();
        foreach (var path in paths)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Directory.Exists(path))
            {
                storageItems.Add(await StorageFolder.GetFolderFromPathAsync(path));
            }
            else if (File.Exists(path))
            {
                storageItems.Add(await StorageFile.GetFileFromPathAsync(path));
            }
        }

        if (storageItems.Count == 0)
        {
            return;
        }

        var dataPackage = new DataPackage
        {
            RequestedOperation = isCut ? DataPackageOperation.Move : DataPackageOperation.Copy
        };
        dataPackage.SetStorageItems(storageItems, readOnly: false);
        Clipboard.SetContent(dataPackage);
        Clipboard.Flush();
    }

    public Task<bool> CanPasteFromClipboardAsync()
    {
        try
        {
            var content = Clipboard.GetContent();
            return Task.FromResult(content.Contains(StandardDataFormats.StorageItems));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "檢查剪貼簿內容失敗。");
            return Task.FromResult(false);
        }
    }

    public async Task<FileOperationResult> PasteFromClipboardAsync(
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        var content = Clipboard.GetContent();
        if (!content.Contains(StandardDataFormats.StorageItems))
        {
            return FileOperationResult.Nothing;
        }

        var storageItems = await content.GetStorageItemsAsync();
        var paths = storageItems
            .Select(i => i.Path)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToList();

        if (paths.Count == 0)
        {
            return FileOperationResult.Nothing;
        }

        var isMove = content.RequestedOperation.HasFlag(DataPackageOperation.Move)
            && !content.RequestedOperation.HasFlag(DataPackageOperation.Copy);

        return isMove
            ? await MoveItemsAsync(paths, destinationDirectory, cancellationToken).ConfigureAwait(false)
            : await CopyItemsAsync(paths, destinationDirectory, cancellationToken).ConfigureAwait(false);
    }

    public Task<FileOperationResult> CopyItemsAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        return TransferItemsAsync(ShellFileOperation.Kind.Copy, sourcePaths, destinationDirectory, cancellationToken);
    }

    public Task<FileOperationResult> MoveItemsAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        return RecordedAsync(
            UndoKind.Move,
            TransferItemsAsync(ShellFileOperation.Kind.Move, sourcePaths, destinationDirectory, cancellationToken));
    }

    public async Task<string> RenameItemAsync(
        string sourcePath,
        string newName,
        CancellationToken cancellationToken = default)
    {
        var targetPath = await RenameCoreAsync(sourcePath, newName, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(sourcePath, targetPath, StringComparison.Ordinal))
        {
            History.Push(UndoKind.Rename, [new FileTransfer(sourcePath, targetPath)]);
        }

        return targetPath;
    }

    private static Task<string> RenameCoreAsync(
        string sourcePath,
        string newName,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            if (!PathHelper.IsValidFileName(newName))
            {
                throw new ArgumentException("檔名包含無效字元或為空。");
            }

            var trimmedName = newName.Trim();
            var parent = Path.GetDirectoryName(sourcePath.TrimEnd(Path.DirectorySeparatorChar))
                ?? throw new InvalidOperationException("無法取得父目錄。");
            var targetPath = Path.Combine(parent, trimmedName);

            if (string.Equals(sourcePath, targetPath, StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(sourcePath, targetPath, StringComparison.Ordinal))
                {
                    return sourcePath;
                }

                // Case-only rename on Windows needs a temporary hop.
                var tempPath = Path.Combine(parent, $"{trimmedName}.{Guid.NewGuid():N}.tmp");
                if (Directory.Exists(sourcePath))
                {
                    Directory.Move(sourcePath, tempPath);
                    Directory.Move(tempPath, targetPath);
                }
                else if (File.Exists(sourcePath))
                {
                    File.Move(sourcePath, tempPath);
                    File.Move(tempPath, targetPath);
                }

                return targetPath;
            }

            if (File.Exists(targetPath) || Directory.Exists(targetPath))
            {
                throw new IOException($"已存在相同名稱的項目：{trimmedName}");
            }

            if (Directory.Exists(sourcePath))
            {
                Directory.Move(sourcePath, targetPath);
            }
            else if (File.Exists(sourcePath))
            {
                File.Move(sourcePath, targetPath);
            }
            else
            {
                throw new FileNotFoundException($"找不到項目：{sourcePath}");
            }

            return targetPath;
        }, cancellationToken);
    }

    public async Task<FileOperationResult> DeleteItemsAsync(
        IReadOnlyList<string> paths,
        bool permanent,
        CancellationToken cancellationToken = default)
    {
        var items = await Task.Run(
            () => paths.Where(PathExists).Select(p => new ShellFileOperation.Item(p)).ToList(),
            cancellationToken).ConfigureAwait(false);

        var operation = RunShellOperationAsync(
            permanent ? ShellFileOperation.Kind.DeletePermanently : ShellFileOperation.Kind.Recycle,
            items,
            destinationDirectory: null,
            cancellationToken);
        return await (permanent ? operation : RecordedAsync(UndoKind.Recycle, operation)).ConfigureAwait(false);
    }

    public async Task<UndoResult?> UndoAsync(CancellationToken cancellationToken = default)
    {
        if (History.Pop() is not { } action)
        {
            return null;
        }

        var restored = new List<string>();

        // Never overwrite: skip items that are gone or whose original name is taken again.
        var pending = await Task.Run(
            () => action.Transfers
                .Where(t => PathExists(t.Destination)
                    && (!PathExists(t.Source) || string.Equals(t.Source, t.Destination, StringComparison.OrdinalIgnoreCase)))
                .ToList(),
            cancellationToken).ConfigureAwait(false);

        if (action.Kind == UndoKind.Rename)
        {
            foreach (var transfer in pending)
            {
                await RenameCoreAsync(transfer.Destination, Path.GetFileName(transfer.Source), cancellationToken).ConfigureAwait(false);
                restored.Add(transfer.Source);
            }
        }
        else
        {
            foreach (var group in pending.GroupBy(t => GetParentDirectory(t.Source), StringComparer.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(group.Key);
                var items = group
                    .Select(t => new ShellFileOperation.Item(t.Destination, Path.GetFileName(t.Source)))
                    .ToList();
                await RunShellOperationAsync(ShellFileOperation.Kind.Move, items, group.Key, cancellationToken).ConfigureAwait(false);

                foreach (var transfer in group.Where(t => PathExists(t.Source)))
                {
                    restored.Add(transfer.Source);
                    if (action.Kind == UndoKind.Recycle)
                    {
                        RemoveRecycleBinRecord(transfer.Destination);
                    }
                }
            }
        }

        return new UndoResult(action, restored, action.Transfers.Count - restored.Count);
    }

    private async Task<FileOperationResult> RecordedAsync(UndoKind kind, Task<FileOperationResult> operation)
    {
        var result = await operation.ConfigureAwait(false);
        History.Push(kind, result.Transfers);
        return result;
    }

    // Each recycled item "$Rxxx" has a "$Ixxx" record beside it, left behind when the item is moved out by path.
    private void RemoveRecycleBinRecord(string recycledPath)
    {
        var name = Path.GetFileName(recycledPath);
        if (!name.StartsWith("$R", StringComparison.OrdinalIgnoreCase)
            || Path.GetDirectoryName(recycledPath) is not { } directory)
        {
            return;
        }

        try
        {
            File.Delete(Path.Combine(directory, "$I" + name[2..]));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogDebug(ex, "清除資源回收筒紀錄失敗。");
        }
    }

    public Task<string> CreateFolderAsync(
        string parentDirectory,
        string folderName,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!PathHelper.IsValidFileName(folderName))
            {
                throw new ArgumentException("資料夾名稱無效。");
            }

            var target = PathHelper.EnsureUniquePath(Path.Combine(parentDirectory, folderName.Trim()));
            Directory.CreateDirectory(target);
            return target;
        }, cancellationToken);
    }

    public Task<string> CreateFileAsync(
        string parentDirectory,
        string fileName,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!PathHelper.IsValidFileName(fileName))
            {
                throw new ArgumentException("檔案名稱無效。");
            }

            var target = PathHelper.EnsureUniquePath(Path.Combine(parentDirectory, fileName.Trim()));
            using var stream = File.Create(target);
            return target;
        }, cancellationToken);
    }

    public async Task<FileOperationResult> DuplicateItemsAsync(
        IReadOnlyList<string> paths,
        CancellationToken cancellationToken = default)
    {
        var total = FileOperationResult.Nothing;
        foreach (var group in paths.GroupBy(GetParentDirectory, StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrEmpty(group.Key))
            {
                continue;
            }

            // Copying into the item's own folder picks a unique name.
            var result = await CopyItemsAsync(group.ToList(), group.Key, cancellationToken).ConfigureAwait(false);
            total = new FileOperationResult(
                total.RequestedCount + result.RequestedCount,
                total.CompletedCount + result.CompletedCount,
                0,
                result.WasCancelled);
            if (result.WasCancelled)
            {
                break;
            }
        }

        return total;
    }

    public Task<string> CompressToZipAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationZipPath,
        CancellationToken cancellationToken = default,
        IProgress<ArchiveProgress>? progress = null)
    {
        return Task.Run(() =>
        {
            if (sourcePaths.Count == 0)
            {
                throw new ArgumentException("未選取任何要壓縮的項目。");
            }

            var finalZipPath = PathHelper.EnsureUniquePath(destinationZipPath);
            var parentDir = Path.GetDirectoryName(finalZipPath);
            if (!string.IsNullOrEmpty(parentDir))
            {
                Directory.CreateDirectory(parentDir);
            }

            var files = new List<(string Path, string EntryName, long Length)>();
            var emptyDirectories = new List<string>();
            foreach (var source in sourcePaths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var trimmed = source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var rootName = Path.GetFileName(trimmed);
                if (string.IsNullOrWhiteSpace(rootName))
                {
                    continue;
                }

                if (File.Exists(source))
                {
                    files.Add((source, rootName, new FileInfo(source).Length));
                }
                else if (Directory.Exists(source))
                {
                    CollectDirectory(source, rootName, files, emptyDirectories, cancellationToken);
                }
            }

            var reporter = new ProgressReporter(progress, files.Sum(f => f.Length));
            var created = false;
            try
            {
                using var stream = new FileStream(finalZipPath, FileMode.CreateNew);
                created = true;
                using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
                foreach (var file in files)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    using var input = new FileStream(file.Path, FileMode.Open, FileAccess.Read, FileShare.Read);
                    var entry = archive.CreateEntry(file.EntryName, CompressionLevel.Optimal);
                    var written = File.GetLastWriteTime(file.Path);
                    if (written.Year is >= 1980 and <= 2107)
                    {
                        entry.LastWriteTime = written;
                    }

                    using var output = entry.Open();
                    reporter.Copy(input, output, Path.GetFileName(file.Path), cancellationToken);
                }

                foreach (var directory in emptyDirectories)
                {
                    archive.CreateEntry($"{directory}/");
                }
            }
            catch
            {
                if (created)
                {
                    TryDelete(finalZipPath);
                }

                throw;
            }

            return finalZipPath;
        }, cancellationToken);
    }

    public Task ExtractZipAsync(
        string zipFilePath,
        string destinationDirectory,
        CancellationToken cancellationToken = default,
        IProgress<ArchiveProgress>? progress = null)
    {
        return Task.Run(() =>
        {
            if (!File.Exists(zipFilePath))
            {
                throw new FileNotFoundException($"找不到壓縮檔：{zipFilePath}");
            }

            // Only what this run creates is removed again when it is cancelled or fails.
            var createdFiles = new List<string>();
            var createdDirectories = new List<string>();
            try
            {
                EnsureDirectory(destinationDirectory, createdDirectories);
                var normalizedDestRoot = Path.GetFullPath(destinationDirectory)
                    .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar;

                using var archive = ZipFile.OpenRead(zipFilePath);
                var reporter = new ProgressReporter(progress, archive.Entries.Sum(e => e.Length));
                foreach (var entry in archive.Entries)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (string.IsNullOrEmpty(entry.FullName))
                    {
                        continue;
                    }

                    var combined = Path.GetFullPath(Path.Combine(destinationDirectory, entry.FullName));
                    if (!combined.StartsWith(normalizedDestRoot, StringComparison.OrdinalIgnoreCase))
                    {
                        throw new IOException($"壓縮檔包含不安全的路徑：{entry.FullName}");
                    }

                    if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                    {
                        EnsureDirectory(combined, createdDirectories);
                        continue;
                    }

                    var dir = Path.GetDirectoryName(combined);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        EnsureDirectory(dir, createdDirectories);
                    }

                    var targetPath = File.Exists(combined) ? PathHelper.EnsureUniquePath(combined) : combined;
                    using (var input = entry.Open())
                    using (var output = new FileStream(targetPath, FileMode.CreateNew))
                    {
                        createdFiles.Add(targetPath);
                        reporter.Copy(input, output, entry.Name, cancellationToken);
                    }

                    File.SetLastWriteTime(targetPath, entry.LastWriteTime.DateTime);
                }
            }
            catch
            {
                createdFiles.ForEach(TryDelete);
                for (var i = createdDirectories.Count - 1; i >= 0; i--)
                {
                    TryDeleteEmptyDirectory(createdDirectories[i]);
                }

                throw;
            }
        }, cancellationToken);
    }

    public void OpenItem(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "開啟項目失敗：{Path}", path);
            throw;
        }
    }

    public void RunAsAdministrator(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                UseShellExecute = true,
                Verb = "runas"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "以系統管理員身分執行失敗：{Path}", path);
            throw;
        }
    }

    public void OpenWith(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "rundll32.exe",
                Arguments = $"shell32.dll,OpenAs_RunDLL {path}",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "開啟「開啟方式」對話框失敗：{Path}", path);
            throw;
        }
    }

    public void OpenInExplorer(string path)
    {
        try
        {
            var args = Directory.Exists(path)
                ? $"\"{path}\""
                : $"/select,\"{path}\"";
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = args,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "在 Windows 檔案總管顯示失敗：{Path}", path);
            throw;
        }
    }

    public void OpenInTerminal(string directoryPath)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "wt.exe",
                Arguments = $"-d \"{directoryPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "啟動 Windows Terminal 失敗，改用 PowerShell。");
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                WorkingDirectory = directoryPath,
                UseShellExecute = true
            });
        }
    }

    public void CopyTextToClipboard(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var dataPackage = new DataPackage
        {
            RequestedOperation = DataPackageOperation.Copy
        };
        dataPackage.SetText(text);
        Clipboard.SetContent(dataPackage);
        Clipboard.Flush();
    }

    public void ShowProperties(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var info = new ShellExecuteInfo
        {
            cbSize = Marshal.SizeOf<ShellExecuteInfo>(),
            lpVerb = "properties",
            lpFile = path,
            nShow = SwShow,
            fMask = SeeMaskInvokeIdList
        };

        if (!ShellExecuteExW(ref info))
        {
            var err = Marshal.GetLastWin32Error();
            _logger.LogWarning("開啟內容視窗失敗（錯誤碼 {Error}）：{Path}", err, path);
            throw new IOException($"無法開啟內容視窗（錯誤碼：{err}）。");
        }
    }

    private async Task<FileOperationResult> TransferItemsAsync(
        ShellFileOperation.Kind kind,
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        CancellationToken cancellationToken)
    {
        var items = await Task.Run(
            () => PrepareTransfer(kind, sourcePaths, destinationDirectory),
            cancellationToken).ConfigureAwait(false);
        return await RunShellOperationAsync(kind, items, Path.GetFullPath(destinationDirectory), cancellationToken)
            .ConfigureAwait(false);
    }

    private static List<ShellFileOperation.Item> PrepareTransfer(
        ShellFileOperation.Kind kind,
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory)
    {
        if (!Directory.Exists(destinationDirectory))
        {
            throw new DirectoryNotFoundException($"目標資料夾不存在：{destinationDirectory}");
        }

        var destination = Path.GetFullPath(destinationDirectory);
        var items = new List<ShellFileOperation.Item>(sourcePaths.Count);
        foreach (var sourcePath in sourcePaths)
        {
            var source = Path.GetFullPath(sourcePath);
            if (!PathExists(source))
            {
                throw new FileNotFoundException($"找不到項目：{source}");
            }

            if (Directory.Exists(source) && IsSameOrInside(destination, source))
            {
                throw new IOException("無法將資料夾複製或移動到其自身或子目錄內。");
            }

            if (!string.Equals(
                WithTrailingSeparator(GetParentDirectory(source)),
                WithTrailingSeparator(destination),
                StringComparison.OrdinalIgnoreCase))
            {
                items.Add(new ShellFileOperation.Item(source));
            }
            else if (kind == ShellFileOperation.Kind.Copy)
            {
                items.Add(new ShellFileOperation.Item(source, Path.GetFileName(PathHelper.EnsureUniquePath(Path.TrimEndingDirectorySeparator(source)))));
            }

            // Moving an item into the folder it is already in is a no-op.
        }

        return items;
    }

    private Task<FileOperationResult> RunShellOperationAsync(
        ShellFileOperation.Kind kind,
        IReadOnlyList<ShellFileOperation.Item> items,
        string? destinationDirectory,
        CancellationToken cancellationToken)
    {
        return items.Count == 0
            ? Task.FromResult(FileOperationResult.Nothing)
            : ShellFileOperation.RunAsync(kind, items, destinationDirectory, OwnerWindow, _interactive, cancellationToken);
    }

    private static bool PathExists(string path) => File.Exists(path) || Directory.Exists(path);

    private static string GetParentDirectory(string path) =>
        Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(path)) ?? string.Empty;

    private static string WithTrailingSeparator(string path) =>
        path.Length == 0 ? path : Path.TrimEndingDirectorySeparator(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

    private static bool IsSameOrInside(string path, string directory) =>
        WithTrailingSeparator(path).StartsWith(WithTrailingSeparator(directory), StringComparison.OrdinalIgnoreCase);

    private static void CollectDirectory(
        string sourceDir,
        string entryPrefix,
        List<(string Path, string EntryName, long Length)> files,
        List<string> emptyDirectories,
        CancellationToken cancellationToken)
    {
        var hasAnyChild = false;
        foreach (var file in new DirectoryInfo(sourceDir).EnumerateFiles())
        {
            cancellationToken.ThrowIfCancellationRequested();
            hasAnyChild = true;
            files.Add((file.FullName, $"{entryPrefix}/{file.Name}", file.Length));
        }

        foreach (var dir in Directory.EnumerateDirectories(sourceDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            hasAnyChild = true;
            CollectDirectory(dir, $"{entryPrefix}/{Path.GetFileName(dir)}", files, emptyDirectories, cancellationToken);
        }

        if (!hasAnyChild)
        {
            emptyDirectories.Add(entryPrefix);
        }
    }

    private static void EnsureDirectory(string path, List<string> created)
    {
        var missing = new Stack<string>();
        for (var current = Path.GetFullPath(path); current is not null && !Directory.Exists(current); current = Path.GetDirectoryName(current))
        {
            missing.Push(current);
        }

        while (missing.TryPop(out var directory))
        {
            Directory.CreateDirectory(directory);
            created.Add(directory);
        }
    }

    private void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "清除未完成的檔案失敗：{Path}", path);
        }
    }

    private void TryDeleteEmptyDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "清除未完成的資料夾失敗：{Path}", path);
        }
    }

    /// <summary>Copies in chunks so a large file can be cancelled midway, reporting at most ten times a second.</summary>
    private sealed class ProgressReporter(IProgress<ArchiveProgress>? progress, long totalBytes)
    {
        private readonly byte[] _buffer = new byte[128 * 1024];
        private long _processed;
        private long _lastReport;

        public void Copy(Stream input, Stream output, string name, CancellationToken cancellationToken)
        {
            int read;
            while ((read = input.Read(_buffer)) > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.Write(_buffer, 0, read);
                _processed += read;

                var now = Environment.TickCount64;
                if (now - _lastReport >= 100 || _processed >= totalBytes)
                {
                    _lastReport = now;
                    progress?.Report(new ArchiveProgress(_processed, totalBytes, name));
                }
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellExecuteInfo
    {
        public int cbSize;
        public uint fMask;
        public IntPtr hwnd;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpVerb;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpFile;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpParameters;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpDirectory;
        public int nShow;
        public IntPtr hInstApp;
        public IntPtr lpIDList;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpClass;
        public IntPtr hkeyClass;
        public uint dwHotKey;
        public IntPtr hIcon;
        public IntPtr hProcess;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "ShellExecuteExW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShellExecuteExW(ref ShellExecuteInfo lpExecInfo);
}
