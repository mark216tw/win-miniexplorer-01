using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class BookmarksBarViewModelTests : IDisposable
{
    private readonly string _tempDir;
    private readonly BookmarksBarViewModel _viewModel;

    public BookmarksBarViewModelTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"MiniExplorerBookmarkTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        var settingsService = new JsonSettingsService(
            NullLogger<JsonSettingsService>.Instance,
            Path.Combine(_tempDir, "settings.json"));
        _viewModel = new BookmarksBarViewModel(settingsService);
    }

    [Fact]
    public void AddBookmark_IgnoresDuplicatePathsCaseInsensitively()
    {
        var addedFirst = _viewModel.AddBookmark(@"C:\Projects\Demo", "Demo");
        var addedDuplicate = _viewModel.AddBookmark(@"c:\projects\demo", "Demo2");

        Assert.True(addedFirst);
        Assert.False(addedDuplicate);
        Assert.Single(_viewModel.Bookmarks);
    }

    [Fact]
    public void RenameAndRemoveBookmark_RaiseChangedEvent()
    {
        var changedCount = 0;
        _viewModel.BookmarksChanged += (_, _) => changedCount++;

        Assert.True(_viewModel.AddBookmark(@"C:\Temp", "Temp"));
        var item = _viewModel.Bookmarks[0];

        _viewModel.RenameBookmark(item, "暫存資料夾");
        Assert.Equal("暫存資料夾", _viewModel.Bookmarks[0].Name);

        _viewModel.RemoveBookmark(_viewModel.Bookmarks[0]);
        Assert.Empty(_viewModel.Bookmarks);
        Assert.Equal(3, changedCount);
    }

    [Fact]
    public async Task ExportAndImportAsync_SupportsMergeAndReplaceModes()
    {
        var exportFile = Path.Combine(_tempDir, "bookmarks.json");
        _viewModel.AddBookmark(@"C:\Alpha", "Alpha");
        _viewModel.AddBookmark(@"C:\Beta", "Beta");
        await _viewModel.ExportAsync(exportFile);

        _viewModel.Load([new BookmarkItem { Name = "Alpha", Path = @"C:\Alpha" }]);

        var mergeResult = await _viewModel.ImportAsync(exportFile, BookmarkImportMode.Merge);
        Assert.Equal(1, mergeResult.ImportedCount);
        Assert.Equal(1, mergeResult.SkippedDuplicateCount);
        Assert.Equal(2, _viewModel.Bookmarks.Count);

        var replaceResult = await _viewModel.ImportAsync(exportFile, BookmarkImportMode.Replace);
        Assert.Equal(2, replaceResult.ImportedCount);
        Assert.Equal(2, _viewModel.Bookmarks.Count);
    }

    [Fact]
    public void HasBookmarks_UpdatesDynamically()
    {
        Assert.False(_viewModel.HasBookmarks);

        _viewModel.AddBookmark(@"C:\Projects\App\", "App");
        _viewModel.AddBookmark(@"D:\Data", "Data");
        Assert.True(_viewModel.HasBookmarks);

        _viewModel.Bookmarks.Clear();
        Assert.False(_viewModel.HasBookmarks);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
        }
    }
}
