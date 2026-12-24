using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class BookmarksBarViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;

    public BookmarksBarViewModel(ISettingsService settingsService)
    {
        _settingsService = settingsService;
        Bookmarks.CollectionChanged += OnBookmarksCollectionChanged;
    }

    public ObservableCollection<BookmarkItem> Bookmarks { get; } = [];

    public bool HasBookmarks => Bookmarks.Count > 0;

    public event EventHandler? BookmarksChanged;

    private void OnBookmarksCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasBookmarks));
    }

    public void Load(IReadOnlyList<BookmarkItem> bookmarks)
    {
        Bookmarks.Clear();
        foreach (var item in bookmarks)
        {
            Bookmarks.Add(item);
        }
    }

    public bool AddBookmark(string path, string? customName = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        var normalized = path.Trim();
        if (Bookmarks.Any(b => string.Equals(b.Path, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        var name = string.IsNullOrWhiteSpace(customName)
            ? PathHelper.GetDisplayName(normalized)
            : customName.Trim();

        Bookmarks.Add(new BookmarkItem
        {
            Name = name,
            Path = normalized
        });

        BookmarksChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public void RemoveBookmark(BookmarkItem bookmark)
    {
        if (Bookmarks.Remove(bookmark))
        {
            BookmarksChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void RenameBookmark(BookmarkItem bookmark, string newName)
    {
        if (string.IsNullOrWhiteSpace(newName))
        {
            return;
        }

        var index = Bookmarks.IndexOf(bookmark);
        if (index < 0)
        {
            return;
        }

        Bookmarks[index] = new BookmarkItem
        {
            Id = bookmark.Id,
            Name = newName.Trim(),
            Path = bookmark.Path
        };
        BookmarksChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task ExportAsync(string filePath, CancellationToken cancellationToken = default)
    {
        return _settingsService.ExportBookmarksAsync(filePath, Bookmarks.ToList(), cancellationToken);
    }

    public async Task<BookmarkImportResult> ImportAsync(
        string filePath,
        BookmarkImportMode mode,
        CancellationToken cancellationToken = default)
    {
        var result = await _settingsService.ImportBookmarksAsync(
            filePath,
            Bookmarks.ToList(),
            mode,
            cancellationToken);

        Load(result.ResultingBookmarks);
        BookmarksChanged?.Invoke(this, EventArgs.Empty);
        return result;
    }
}
