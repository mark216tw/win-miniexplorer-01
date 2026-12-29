using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media;

namespace Com.MiniExplorer.Models;

public sealed partial class FileSystemItem : ObservableObject
{
    public string Name { get; init; } = string.Empty;

    public string FullPath { get; init; } = string.Empty;

    public bool IsDirectory { get; init; }

    /// <summary>Folder relative to the searched one; empty outside subfolder search results.</summary>
    public string Location { get; init; } = string.Empty;

    public string DisplayName => Location.Length == 0 ? Name : $"{Name}　—　{Location}";

    [ObservableProperty]
    public partial bool IsHidden { get; set; }

    public string Extension { get; init; } = string.Empty;

    public string TypeDisplayName { get; init; } = string.Empty;

    [ObservableProperty]
    public partial long SizeBytes { get; set; }

    [ObservableProperty]
    public partial string SizeDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial DateTime DateModified { get; set; }

    [ObservableProperty]
    public partial string DateModifiedDisplay { get; set; } = string.Empty;

    public string Glyph => IsDirectory ? "\uE8B7" : "\uE8A5";

    [ObservableProperty]
    public partial bool IsCut { get; set; }

    public double ItemOpacity => IsCut ? 0.4 : IsHidden ? 0.55 : 1.0;

    [ObservableProperty]
    public partial ImageSource? Icon { get; set; }

    partial void OnIsHiddenChanged(bool value)
    {
        OnPropertyChanged(nameof(ItemOpacity));
    }

    partial void OnIsCutChanged(bool value)
    {
        OnPropertyChanged(nameof(ItemOpacity));
    }

    public bool UpdateMetadataFrom(FileSystemItem other)
    {
        var changed = false;

        if (IsHidden != other.IsHidden)
        {
            IsHidden = other.IsHidden;
            changed = true;
        }

        if (SizeBytes != other.SizeBytes)
        {
            SizeBytes = other.SizeBytes;
            changed = true;
        }

        if (!string.Equals(SizeDisplay, other.SizeDisplay, StringComparison.Ordinal))
        {
            SizeDisplay = other.SizeDisplay;
            changed = true;
        }

        if (!string.Equals(DateModifiedDisplay, other.DateModifiedDisplay, StringComparison.Ordinal))
        {
            DateModified = other.DateModified;
            DateModifiedDisplay = other.DateModifiedDisplay;
            changed = true;
        }
        else if (DateModified != other.DateModified)
        {
            DateModified = other.DateModified;
        }

        return changed;
    }
}
