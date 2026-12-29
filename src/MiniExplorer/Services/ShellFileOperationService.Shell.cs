using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;

namespace Com.MiniExplorer.Services;

public sealed partial class ShellFileOperationService
{
    public void OpenItem(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = path,
                WorkingDirectory = GetWorkingDirectory(path),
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
                WorkingDirectory = GetWorkingDirectory(path),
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

    private static string GetWorkingDirectory(string path) =>
        Directory.Exists(path) ? path : Path.GetDirectoryName(Path.GetFullPath(path)) ?? string.Empty;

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

    private async Task<FileOperationResult> RunShellOperationAsync(
        ShellFileOperation.Kind kind,
        IReadOnlyList<ShellFileOperation.Item> items,
        string? destinationDirectory,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return FileOperationResult.Nothing;
        }

        using var released = kind == ShellFileOperation.Kind.Copy
            ? null
            : _watchGate?.Suspend(items.Select(i => i.Path).ToList());
        return await ShellFileOperation
            .RunAsync(kind, items, destinationDirectory, OwnerWindow, _interactive, cancellationToken)
            .ConfigureAwait(false);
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
