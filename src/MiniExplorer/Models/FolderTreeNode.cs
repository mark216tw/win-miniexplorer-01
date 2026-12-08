using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.MiniExplorer.Models;

public sealed partial class FolderTreeNode : ObservableObject
{
    public string Name { get; init; } = string.Empty;

    public string FullPath { get; init; } = string.Empty;

    public string Glyph { get; init; } = "\uE8B7";

    public bool HasUnrealizedChildren { get; set; } = true;

    [ObservableProperty]
    public partial bool IsExpanded { get; set; }

    public ObservableCollection<FolderTreeNode> Children { get; } = [];
}
