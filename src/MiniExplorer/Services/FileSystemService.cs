using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.Services;

public sealed class FileSystemService : IFileSystemService, IDirectoryWatchGate
{
    private const uint FileAttributeNormal = 0x00000080;
    private const uint ShgfiTypeName = 0x000000400;
    private const uint ShgfiUseFileAttributes = 0x000000010;

    private readonly ILogger<FileSystemService> _logger;
    private readonly object _watcherGate = new();
    private readonly List<DebouncedDirectoryWatcher> _watchers = [];
    private readonly ConcurrentDictionary<string, string> _typeNameCache = new(StringComparer.OrdinalIgnoreCase);

    public FileSystemService(ILogger<FileSystemService> logger)
    {
        _logger = logger;
    }

    public string GetDefaultStartPath()
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrWhiteSpace(userProfile) && Directory.Exists(userProfile))
        {
            return userProfile;
        }

        var drive = DriveInfo.GetDrives().FirstOrDefault(d => d.IsReady);
        return drive?.RootDirectory.FullName ?? @"C:\";
    }

    public Task<IReadOnlyList<FolderTreeNode>> GetQuickAccessNodesAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<FolderTreeNode>>(() =>
        {
            var nodes = new List<FolderTreeNode>();
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            TryAddQuickNode(nodes, "桌面", Environment.GetFolderPath(Environment.SpecialFolder.Desktop), "\uE8FC");
            TryAddQuickNode(nodes, "下載", Path.Combine(userProfile, "Downloads"), "\uE896");
            TryAddQuickNode(nodes, "文件", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "\uE8A5");
            TryAddQuickNode(nodes, "圖片", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "\uEB9F");
            TryAddQuickNode(nodes, "使用者資料夾", userProfile, "\uE77B");

            return nodes;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<FolderTreeNode>> GetDriveNodesAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<FolderTreeNode>>(() =>
        {
            var nodes = new List<FolderTreeNode>();
            foreach (var drive in DriveInfo.GetDrives())
            {
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    if (!drive.IsReady)
                    {
                        continue;
                    }

                    var label = string.IsNullOrWhiteSpace(drive.VolumeLabel)
                        ? drive.Name.TrimEnd('\\')
                        : $"{drive.VolumeLabel} ({drive.Name.TrimEnd('\\')})";

                    nodes.Add(new FolderTreeNode
                    {
                        Name = label,
                        FullPath = drive.RootDirectory.FullName,
                        Glyph = "\uEDA2",
                        HasUnrealizedChildren = true
                    });
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "略過無法存取的磁碟機：{Drive}", drive.Name);
                }
            }

            return nodes;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<FolderTreeNode>> GetSubdirectoriesAsync(
        string directoryPath,
        bool includeHidden,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<FolderTreeNode>>(() =>
        {
            var result = new List<FolderTreeNode>();
            if (!Directory.Exists(directoryPath))
            {
                return result;
            }

            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = includeHidden
                    ? FileAttributes.System
                    : FileAttributes.Hidden | FileAttributes.System
            };

            try
            {
                var dirInfo = new DirectoryInfo(directoryPath);
                foreach (var subDir in dirInfo.EnumerateDirectories("*", options).OrderBy(d => d.Name, NaturalStringComparer.Instance))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    result.Add(new FolderTreeNode
                    {
                        Name = subDir.Name,
                        FullPath = subDir.FullName,
                        Glyph = "\uE8B7",
                        HasUnrealizedChildren = true
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "讀取子資料夾失敗：{Path}", directoryPath);
            }

            return result;
        }, cancellationToken);
    }

    public Task<IReadOnlyList<FileSystemItem>> GetItemsAsync(
        string directoryPath,
        bool includeHidden,
        CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<FileSystemItem>>(() =>
        {
            if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
            {
                throw new DirectoryNotFoundException($"找不到目錄：{directoryPath}");
            }

            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = includeHidden
                    ? FileAttributes.None
                    : FileAttributes.Hidden | FileAttributes.System
            };

            var dirInfo = new DirectoryInfo(directoryPath);
            var items = new List<FileSystemItem>();

            foreach (var entry in dirInfo.EnumerateFileSystemInfos("*", options))
            {
                cancellationToken.ThrowIfCancellationRequested();

                items.Add(CreateItem(entry, location: string.Empty));
            }

            return items;
        }, cancellationToken);
    }

    public Task<bool> SearchAsync(
        string rootDirectory,
        string keyword,
        bool includeHidden,
        int limit,
        Action<IReadOnlyList<FileSystemItem>> onBatch,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            var options = new EnumerationOptions
            {
                IgnoreInaccessible = true,
                AttributesToSkip = includeHidden
                    ? FileAttributes.None
                    : FileAttributes.Hidden | FileAttributes.System
            };

            var pending = new Queue<DirectoryInfo>();
            pending.Enqueue(new DirectoryInfo(rootDirectory));
            var batch = new List<FileSystemItem>();
            var lastFlush = Environment.TickCount64;
            var found = 0;

            void Flush()
            {
                if (batch.Count > 0)
                {
                    onBatch(batch.ToArray());
                    batch.Clear();
                }

                lastFlush = Environment.TickCount64;
            }

            while (pending.TryDequeue(out var directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var location = Path.GetRelativePath(rootDirectory, directory.FullName);
                if (location == ".")
                {
                    location = string.Empty;
                }

                try
                {
                    foreach (var entry in directory.EnumerateFileSystemInfos("*", options))
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        // Following junctions and symbolic links could loop forever. Cloud folders are
                        // reparse points too, but have no link target and are searched.
                        if (entry is DirectoryInfo child
                            && ((child.Attributes & FileAttributes.ReparsePoint) == 0 || child.LinkTarget is null))
                        {
                            pending.Enqueue(child);
                        }

                        if (!entry.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        if (found == limit)
                        {
                            Flush();
                            return true;
                        }

                        batch.Add(CreateItem(entry, location));
                        found++;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogDebug(ex, "搜尋時略過無法讀取的資料夾：{Path}", directory.FullName);
                }

                if (batch.Count >= 200 || Environment.TickCount64 - lastFlush >= 250)
                {
                    Flush();
                }
            }

            Flush();
            return false;
        }, cancellationToken);
    }

    private FileSystemItem CreateItem(FileSystemInfo entry, string location)
    {
        var isHidden = (entry.Attributes & FileAttributes.Hidden) != 0;
        var modified = entry.LastWriteTime;
        if (entry is not FileInfo file)
        {
            return new FileSystemItem
            {
                Name = entry.Name,
                FullPath = entry.FullName,
                Location = location,
                IsDirectory = true,
                IsHidden = isHidden,
                Extension = string.Empty,
                TypeDisplayName = "檔案資料夾",
                SizeBytes = -1,
                SizeDisplay = string.Empty,
                DateModified = modified,
                DateModifiedDisplay = modified.ToString("yyyy/MM/dd HH:mm")
            };
        }

        return new FileSystemItem
        {
            Name = file.Name,
            FullPath = file.FullName,
            Location = location,
            IsDirectory = false,
            IsHidden = isHidden,
            Extension = file.Extension,
            TypeDisplayName = GetFileTypeDisplayName(file.Extension),
            SizeBytes = file.Length,
            SizeDisplay = ByteSizeFormatter.Format(file.Length),
            DateModified = modified,
            DateModifiedDisplay = modified.ToString("yyyy/MM/dd HH:mm")
        };
    }

    public string? GetDriveFreeSpaceDisplay(string path)
    {
        try
        {
            var root = Path.GetPathRoot(path);
            if (string.IsNullOrEmpty(root))
            {
                return null;
            }

            var drive = new DriveInfo(root);
            if (!drive.IsReady)
            {
                return null;
            }

            return $"{ByteSizeFormatter.Format(drive.AvailableFreeSpace)} 可用 / 共 {ByteSizeFormatter.Format(drive.TotalSize)}";
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "讀取磁碟剩餘空間失敗：{Path}", path);
            return null;
        }
    }

    public IDisposable? WatchDirectory(string directoryPath, Action onChanged)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            return null;
        }

        try
        {
            var watcher = new DebouncedDirectoryWatcher(directoryPath, onChanged, _logger, Forget);
            lock (_watcherGate)
            {
                _watchers.Add(watcher);
            }

            return watcher;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "建立目錄監控失敗：{Path}", directoryPath);
            return null;
        }
    }

    public IDisposable Suspend(IReadOnlyList<string> folders)
    {
        List<DebouncedDirectoryWatcher> affected;
        lock (_watcherGate)
        {
            affected = _watchers
                .Where(w => folders.Any(f => PathHelper.IsSameOrInside(w.Path, f)))
                .ToList();
        }

        affected.ForEach(w => w.Suspend());
        return new Resumption(affected);
    }

    private void Forget(DebouncedDirectoryWatcher watcher)
    {
        lock (_watcherGate)
        {
            _watchers.Remove(watcher);
        }
    }

    private string GetFileTypeDisplayName(string extension)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return "檔案";
        }

        return _typeNameCache.GetOrAdd(extension, ext =>
        {
            try
            {
                var info = new ShFileInfo();
                var result = SHGetFileInfo(
                    $"dummy{ext}",
                    FileAttributeNormal,
                    ref info,
                    (uint)Marshal.SizeOf<ShFileInfo>(),
                    ShgfiTypeName | ShgfiUseFileAttributes);

                if (result != IntPtr.Zero && !string.IsNullOrWhiteSpace(info.szTypeName))
                {
                    return info.szTypeName;
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "讀取系統檔案類型名稱失敗：{Extension}", ext);
            }

            return $"{ext.TrimStart('.').ToUpperInvariant()} 檔案";
        });
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShFileInfo
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szDisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        public string szTypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(
        string pszPath,
        uint dwFileAttributes,
        ref ShFileInfo psfi,
        uint cbFileInfo,
        uint uFlags);

    private static void TryAddQuickNode(List<FolderTreeNode> nodes, string name, string path, string glyph)
    {
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            nodes.Add(new FolderTreeNode
            {
                Name = name,
                FullPath = path,
                Glyph = glyph,
                HasUnrealizedChildren = true
            });
        }
    }

    private sealed class Resumption(List<DebouncedDirectoryWatcher> watchers) : IDisposable
    {
        public void Dispose() => watchers.ForEach(w => w.Resume());
    }

    private sealed class DebouncedDirectoryWatcher : IDisposable
    {
        private const int QuietMilliseconds = 400;

        // Continuous changes, such as a download being written, must still show up.
        private const int MaxWaitMilliseconds = 2000;

        private readonly Action _onChanged;
        private readonly Action<DebouncedDirectoryWatcher> _onDisposed;
        private readonly ILogger _logger;
        private readonly Timer _debounceTimer;
        private readonly object _gate = new();
        private FileSystemWatcher? _watcher;
        private long? _pendingSince;
        private bool _disposed;

        public DebouncedDirectoryWatcher(
            string path,
            Action onChanged,
            ILogger logger,
            Action<DebouncedDirectoryWatcher> onDisposed)
        {
            Path = path;
            _onChanged = onChanged;
            _onDisposed = onDisposed;
            _logger = logger;
            _watcher = CreateWatcher();
            _debounceTimer = new Timer(_ => TriggerCallback(), null, Timeout.Infinite, Timeout.Infinite);
        }

        public string Path { get; }

        /// <summary>Closes the folder handle, which would otherwise block moving a folder above it.</summary>
        public void Suspend()
        {
            lock (_gate)
            {
                _watcher?.Dispose();
                _watcher = null;
            }
        }

        public void Resume()
        {
            lock (_gate)
            {
                if (_disposed || _watcher is not null)
                {
                    return;
                }

                try
                {
                    if (Directory.Exists(Path))
                    {
                        _watcher = CreateWatcher();
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "恢復目錄監控失敗：{Path}", Path);
                }
            }

            // Report what happened meanwhile, including the folder being gone.
            Schedule();
        }

        private FileSystemWatcher CreateWatcher()
        {
            var watcher = new FileSystemWatcher(Path)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
                IncludeSubdirectories = false
            };

            watcher.Created += OnFsEvent;
            watcher.Deleted += OnFsEvent;
            watcher.Renamed += OnFsEvent;
            watcher.Changed += OnFsEvent;
            watcher.Error += OnError;
            watcher.EnableRaisingEvents = true;
            return watcher;
        }

        private void OnFsEvent(object sender, FileSystemEventArgs e) => Schedule();

        private void OnError(object sender, ErrorEventArgs e)
        {
            _logger.LogDebug(e.GetException(), "FileSystemWatcher 發生錯誤，將觸發重新整理。");
            Schedule();
        }

        private void Schedule()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                var now = Environment.TickCount64;
                _pendingSince ??= now;
                var remaining = Math.Max(0, MaxWaitMilliseconds - (now - _pendingSince.Value));
                _debounceTimer.Change(Math.Min(QuietMilliseconds, remaining), Timeout.Infinite);
            }
        }

        private void TriggerCallback()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _pendingSince = null;
            }

            _onChanged();
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                _watcher?.Dispose();
                _watcher = null;
                _debounceTimer.Dispose();
            }

            _onDisposed(this);
        }
    }
}
