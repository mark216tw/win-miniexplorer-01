using System.Collections.ObjectModel;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class FolderTreeViewModel : ObservableObject
{
    // Following the current folder must not fill the tree with thousands of nodes (e.g. %TEMP%):
    // the tree control takes minutes to add them.
    public const int RevealChildLimit = 500;

    private readonly IFileSystemService _fileSystemService;
    private readonly ILogger<FolderTreeViewModel> _logger;
    private readonly Dictionary<FolderTreeNode, Task> _loading = [];
    private bool _isRefreshingDrives;

    public FolderTreeViewModel(
        IFileSystemService fileSystemService,
        ILogger<FolderTreeViewModel> logger)
    {
        _fileSystemService = fileSystemService;
        _logger = logger;
    }

    public ObservableCollection<FolderTreeNode> QuickAccessNodes { get; } = [];

    public ObservableCollection<FolderTreeNode> DriveNodes { get; } = [];

    [ObservableProperty]
    public partial bool ShowHiddenFiles { get; set; }

    public async Task InitializeAsync()
    {
        try
        {
            var quick = await _fileSystemService.GetQuickAccessNodesAsync();
            var drives = await _fileSystemService.GetDriveNodesAsync();

            QuickAccessNodes.Clear();
            foreach (var node in quick)
            {
                QuickAccessNodes.Add(node);
            }

            DriveNodes.Clear();
            foreach (var node in drives)
            {
                DriveNodes.Add(node);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "初始化資料夾樹失敗。");
        }
    }

    public async Task LoadChildrenAsync(FolderTreeNode node)
    {
        await LoadChildrenAsync(node, int.MaxValue);
        if (node.HasUnrealizedChildren && !_loading.ContainsKey(node))
        {
            // A folder sync read this node at the same time and left it unfilled.
            await LoadChildrenAsync(node, int.MaxValue);
        }
    }

    private Task LoadChildrenAsync(FolderTreeNode node, int limit)
    {
        if (!node.HasUnrealizedChildren)
        {
            return Task.CompletedTask;
        }

        // The tree and the folder sync can ask for the same node at once.
        if (!_loading.TryGetValue(node, out var load))
        {
            load = LoadAsync(node, limit);
            if (!load.IsCompleted)
            {
                _loading[node] = load;
            }
        }

        return load;
    }

    /// <summary>Expands the drive tree down to a folder.</summary>
    /// <returns>The folder's node, or the deepest one the tree can show; null for paths outside the drives.</returns>
    public async Task<FolderTreeNode?> RevealAsync(string path, CancellationToken cancellationToken = default)
    {
        var node = DriveNodes.FirstOrDefault(d => Contains(d.FullPath, path));
        if (node is null)
        {
            return null;
        }

        while (!Contains(path, node.FullPath))
        {
            var wasLoaded = !node.HasUnrealizedChildren;
            await LoadChildrenAsync(node, RevealChildLimit);
            var child = node.Children.FirstOrDefault(c => Contains(c.FullPath, path));
            if (child is null && wasLoaded)
            {
                // The folder was created after this node was read.
                node.HasUnrealizedChildren = true;
                await LoadChildrenAsync(node, RevealChildLimit);
                child = node.Children.FirstOrDefault(c => Contains(c.FullPath, path));
            }

            cancellationToken.ThrowIfCancellationRequested();
            if (child is null)
            {
                break;
            }

            node.IsExpanded = true;
            node = child;
        }

        return node;
    }

    /// <summary>Takes a deleted folder's node out of both trees.</summary>
    public void Remove(FolderTreeNode node)
    {
        static void RemoveFrom(ObservableCollection<FolderTreeNode> nodes, FolderTreeNode target)
        {
            if (!nodes.Remove(target))
            {
                foreach (var child in nodes)
                {
                    RemoveFrom(child.Children, target);
                }
            }
        }

        RemoveFrom(QuickAccessNodes, node);
        RemoveFrom(DriveNodes, node);
    }

    /// <summary>Replaces a renamed folder's nodes in both trees.</summary>
    public void Rename(string oldPath, string newPath)
    {
        void RenameIn(ObservableCollection<FolderTreeNode> nodes)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                if (string.Equals(nodes[i].FullPath, oldPath, StringComparison.OrdinalIgnoreCase))
                {
                    nodes[i] = new FolderTreeNode
                    {
                        Name = Path.GetFileName(newPath),
                        FullPath = newPath,
                        Glyph = nodes[i].Glyph
                    };
                }
                else
                {
                    RenameIn(nodes[i].Children);
                }
            }
        }

        RenameIn(QuickAccessNodes);
        RenameIn(DriveNodes);
    }

    /// <summary>Adds and removes drive nodes, keeping the ones that stay (and what is expanded under them).</summary>
    public async Task RefreshDrivesAsync()
    {
        if (_isRefreshingDrives)
        {
            return;
        }

        _isRefreshingDrives = true;
        try
        {
            var drives = await _fileSystemService.GetDriveNodesAsync();
            for (var i = DriveNodes.Count - 1; i >= 0; i--)
            {
                if (!drives.Any(d => IsSameDrive(d, DriveNodes[i])))
                {
                    DriveNodes.RemoveAt(i);
                }
            }

            for (var i = 0; i < drives.Count; i++)
            {
                if (i >= DriveNodes.Count || !IsSameDrive(drives[i], DriveNodes[i]))
                {
                    DriveNodes.Insert(i, drives[i]);
                }
            }
        }
        finally
        {
            _isRefreshingDrives = false;
        }
    }

    private static bool IsSameDrive(FolderTreeNode left, FolderTreeNode right) =>
        string.Equals(left.FullPath, right.FullPath, StringComparison.OrdinalIgnoreCase)
        && string.Equals(left.Name, right.Name, StringComparison.Ordinal);

    // True when the path is the folder itself or lies under it.
    private static bool Contains(string folder, string path) =>
        WithSeparator(path).StartsWith(WithSeparator(folder), StringComparison.OrdinalIgnoreCase);

    private static string WithSeparator(string path) => path.TrimEnd('\\', '/') + '\\';

    private async Task LoadAsync(FolderTreeNode node, int limit)
    {
        try
        {
            var children = await _fileSystemService.GetSubdirectoriesAsync(node.FullPath, ShowHiddenFiles);
            if (children.Count > limit)
            {
                return;
            }

            node.Children.Clear();
            foreach (var child in children)
            {
                node.Children.Add(child);
            }

            node.HasUnrealizedChildren = false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "展開資料夾樹節點失敗：{Path}", node.FullPath);
        }
        finally
        {
            _loading.Remove(node);
        }
    }
}
