using System.Collections.ObjectModel;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class FolderTreeViewModel : ObservableObject
{
    private readonly IFileSystemService _fileSystemService;
    private readonly ILogger<FolderTreeViewModel> _logger;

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
        if (!node.HasUnrealizedChildren)
        {
            return;
        }

        try
        {
            var children = await _fileSystemService.GetSubdirectoriesAsync(node.FullPath, ShowHiddenFiles);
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
    }
}
