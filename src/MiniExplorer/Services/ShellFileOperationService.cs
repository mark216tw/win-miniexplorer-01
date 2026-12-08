using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Com.MiniExplorer.Helpers;
using Microsoft.Extensions.Logging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Com.MiniExplorer.Services;

public sealed class ShellFileOperationService : IFileOperationService
{
    private const uint FoDelete = 0x0003;
    private const ushort FofSilent = 0x0004;
    private const ushort FofNoConfirmation = 0x0010;
    private const ushort FofAllowUndo = 0x0040;
    private const ushort FofNoErrorUi = 0x0400;
    private const uint SeeMaskInvokeIdList = 0x0000000C;
    private const int SwShow = 5;

    private readonly ILogger<ShellFileOperationService> _logger;

    public ShellFileOperationService(ILogger<ShellFileOperationService> logger)
    {
        _logger = logger;
    }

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

    public async Task<int> PasteFromClipboardAsync(
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        var content = Clipboard.GetContent();
        if (!content.Contains(StandardDataFormats.StorageItems))
        {
            return 0;
        }

        var storageItems = await content.GetStorageItemsAsync();
        var paths = storageItems
            .Select(i => i.Path)
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .ToList();

        if (paths.Count == 0)
        {
            return 0;
        }

        var isMove = content.RequestedOperation.HasFlag(DataPackageOperation.Move)
            && !content.RequestedOperation.HasFlag(DataPackageOperation.Copy);

        if (isMove)
        {
            await MoveItemsAsync(paths, destinationDirectory, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await CopyItemsAsync(paths, destinationDirectory, cancellationToken).ConfigureAwait(false);
        }

        return paths.Count;
    }

    public Task CopyItemsAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!Directory.Exists(destinationDirectory))
            {
                throw new DirectoryNotFoundException($"目標資料夾不存在：{destinationDirectory}");
            }

            foreach (var source in sourcePaths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var name = Path.GetFileName(source.TrimEnd(Path.DirectorySeparatorChar));
                var target = PathHelper.EnsureUniquePath(Path.Combine(destinationDirectory, name));

                if (Directory.Exists(source))
                {
                    CopyDirectoryRecursive(source, target, cancellationToken);
                }
                else if (File.Exists(source))
                {
                    File.Copy(source, target, overwrite: false);
                }
            }
        }, cancellationToken);
    }

    public Task MoveItemsAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!Directory.Exists(destinationDirectory))
            {
                throw new DirectoryNotFoundException($"目標資料夾不存在：{destinationDirectory}");
            }

            foreach (var source in sourcePaths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var normalizedSource = Path.GetFullPath(source).TrimEnd(Path.DirectorySeparatorChar);
                var name = Path.GetFileName(normalizedSource);
                var rawTarget = Path.Combine(destinationDirectory, name);
                var normalizedTarget = Path.GetFullPath(rawTarget).TrimEnd(Path.DirectorySeparatorChar);

                if (string.Equals(normalizedSource, normalizedTarget, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var target = PathHelper.EnsureUniquePath(rawTarget);
                if (Directory.Exists(source))
                {
                    if (string.Equals(Path.GetPathRoot(source), Path.GetPathRoot(target), StringComparison.OrdinalIgnoreCase))
                    {
                        Directory.Move(source, target);
                    }
                    else
                    {
                        CopyDirectoryRecursive(source, target, cancellationToken);
                        Directory.Delete(source, recursive: true);
                    }
                }
                else if (File.Exists(source))
                {
                    File.Move(source, target);
                }
            }
        }, cancellationToken);
    }

    public Task<string> RenameItemAsync(
        string sourcePath,
        string newName,
        CancellationToken cancellationToken = default)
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

    public Task DeleteItemsAsync(
        IReadOnlyList<string> paths,
        bool permanent,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            foreach (var path in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!File.Exists(path) && !Directory.Exists(path))
                {
                    continue;
                }

                if (permanent)
                {
                    if (Directory.Exists(path))
                    {
                        Directory.Delete(path, recursive: true);
                    }
                    else
                    {
                        File.Delete(path);
                    }
                }
                else
                {
                    SendToRecycleBin(path);
                }
            }
        }, cancellationToken);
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

    public Task<int> DuplicateItemsAsync(
        IReadOnlyList<string> paths,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var count = 0;
            foreach (var source in paths)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var trimmed = source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var parent = Path.GetDirectoryName(trimmed);
                var name = Path.GetFileName(trimmed);
                if (string.IsNullOrWhiteSpace(parent) || string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                var target = PathHelper.EnsureUniquePath(Path.Combine(parent, name));
                if (Directory.Exists(source))
                {
                    CopyDirectoryRecursive(source, target, cancellationToken);
                    count++;
                }
                else if (File.Exists(source))
                {
                    File.Copy(source, target, overwrite: false);
                    count++;
                }
            }

            return count;
        }, cancellationToken);
    }

    public Task<string> CompressToZipAsync(
        IReadOnlyList<string> sourcePaths,
        string destinationZipPath,
        CancellationToken cancellationToken = default)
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

            try
            {
                using var archive = ZipFile.Open(finalZipPath, ZipArchiveMode.Create);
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
                        archive.CreateEntryFromFile(source, rootName, CompressionLevel.Optimal);
                    }
                    else if (Directory.Exists(source))
                    {
                        AddDirectoryToZip(archive, source, rootName, cancellationToken);
                    }
                }
            }
            catch
            {
                if (File.Exists(finalZipPath))
                {
                    try
                    {
                        File.Delete(finalZipPath);
                    }
                    catch
                    {
                    }
                }

                throw;
            }

            return finalZipPath;
        }, cancellationToken);
    }

    public Task ExtractZipAsync(
        string zipFilePath,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            if (!File.Exists(zipFilePath))
            {
                throw new FileNotFoundException($"找不到壓縮檔：{zipFilePath}");
            }

            Directory.CreateDirectory(destinationDirectory);
            var normalizedDestRoot = Path.GetFullPath(destinationDirectory)
                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                + Path.DirectorySeparatorChar;

            using var archive = ZipFile.OpenRead(zipFilePath);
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
                    Directory.CreateDirectory(combined);
                }
                else
                {
                    var dir = Path.GetDirectoryName(combined);
                    if (!string.IsNullOrEmpty(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    var targetPath = File.Exists(combined) ? PathHelper.EnsureUniquePath(combined) : combined;
                    entry.ExtractToFile(targetPath, overwrite: false);
                }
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

    private static void CopyDirectoryRecursive(string sourceDir, string targetDir, CancellationToken cancellationToken)
    {
        var normalizedSource = Path.GetFullPath(sourceDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var normalizedTarget = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (normalizedTarget.StartsWith(normalizedSource, StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("無法將資料夾複製到其自身子目錄內。");
        }

        Directory.CreateDirectory(targetDir);
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destFile = Path.Combine(targetDir, Path.GetFileName(file));
            File.Copy(file, destFile, overwrite: false);
        }

        foreach (var dir in Directory.EnumerateDirectories(sourceDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destSubDir = Path.Combine(targetDir, Path.GetFileName(dir));
            CopyDirectoryRecursive(dir, destSubDir, cancellationToken);
        }
    }

    private static void AddDirectoryToZip(
        ZipArchive archive,
        string sourceDir,
        string entryPrefix,
        CancellationToken cancellationToken)
    {
        var hasAnyChild = false;
        foreach (var file in Directory.EnumerateFiles(sourceDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            hasAnyChild = true;
            var entryName = $"{entryPrefix}/{Path.GetFileName(file)}";
            archive.CreateEntryFromFile(file, entryName, CompressionLevel.Optimal);
        }

        foreach (var dir in Directory.EnumerateDirectories(sourceDir))
        {
            cancellationToken.ThrowIfCancellationRequested();
            hasAnyChild = true;
            var subPrefix = $"{entryPrefix}/{Path.GetFileName(dir)}";
            AddDirectoryToZip(archive, dir, subPrefix, cancellationToken);
        }

        if (!hasAnyChild)
        {
            archive.CreateEntry($"{entryPrefix}/");
        }
    }

    private static void SendToRecycleBin(string path)
    {
        var fileOp = new ShFileOpStruct
        {
            wFunc = FoDelete,
            pFrom = path + '\0' + '\0',
            fFlags = FofAllowUndo | FofNoConfirmation | FofSilent | FofNoErrorUi
        };

        var result = SHFileOperationW(ref fileOp);
        if (result != 0)
        {
            throw new IOException($"無法將項目移至資源回收筒（錯誤碼：{result}）。");
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileOpStruct
    {
        public IntPtr hwnd;
        public uint wFunc;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string pFrom;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? pTo;
        public ushort fFlags;
        [MarshalAs(UnmanagedType.Bool)]
        public bool fAnyOperationsAborted;
        public IntPtr hNameMappings;
        [MarshalAs(UnmanagedType.LPWStr)]
        public string? lpszProgressTitle;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "SHFileOperationW")]
    private static extern int SHFileOperationW(ref ShFileOpStruct lpFileOp);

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
