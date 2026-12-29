using Com.MiniExplorer.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

// The filter box extended to subfolders.
public sealed partial class ExplorerTabViewModel
{
    public const int SearchResultLimit = 5000;

    /// <summary>Folders with at least this many items are filtered only once typing pauses.</summary>
    public const int DeferredFilterThreshold = 2000;

    private CancellationTokenSource? _filterCts;
    private List<FileSystemItem> _searchResults = [];
    private CancellationTokenSource? _searchCts;

    /// <summary>Waits for typing to pause before reading the disk.</summary>
    public TimeSpan SearchDebounce { get; set; } = TimeSpan.FromMilliseconds(300);

    /// <summary>The search most recently started; completed when none is running.</summary>
    public Task LatestSearch { get; private set; } = Task.CompletedTask;

    public TimeSpan FilterDebounce { get; set; } = TimeSpan.FromMilliseconds(200);

    /// <summary>The deferred filter most recently started.</summary>
    public Task LatestFilter { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    public partial bool IncludeSubfolders { get; set; }

    [ObservableProperty]
    public partial bool IsSearching { get; set; }

    [ObservableProperty]
    public partial string SearchStatus { get; set; } = string.Empty;

    public bool IsSearchActive => IncludeSubfolders && HasActiveFilter;

    public string FilterPlaceholder => IncludeSubfolders ? "搜尋子資料夾" : "篩選檔名 (Ctrl+F)";

    partial void OnIncludeSubfoldersChanged(bool value)
    {
        OnPropertyChanged(nameof(FilterPlaceholder));
        if (HasActiveFilter)
        {
            ApplyFilterOrSearch();
        }
    }

    partial void OnIsSearchingChanged(bool value) => OnPropertyChanged(nameof(EmptyStateText));

    /// <summary>Stops reading further and keeps what has been found.</summary>
    public void StopSearch()
    {
        if (!IsSearching)
        {
            return;
        }

        CancelSearch();
        ApplyFilterAndSort();
        SearchStatus = $"已停止搜尋，找到 {_searchResults.Count} 個項目";
    }

    private void ApplyFilterOrSearch()
    {
        if (IsSearchActive && !string.IsNullOrWhiteSpace(CurrentPath))
        {
            _ = StartSearch(debounce: true);
            return;
        }

        ExitSearch();
        if (_allItems.Count >= DeferredFilterThreshold)
        {
            var cts = new CancellationTokenSource();
            _filterCts = cts;
            LatestFilter = ApplyFilterLaterAsync(cts);
            return;
        }

        ApplyFilterNow();
    }

    private void ApplyFilterNow()
    {
        ApplyFilterAndSort();

        // The count in the status bar changes even when no search status had to be cleared.
        OnPropertyChanged(nameof(SearchStatus));
    }

    private async Task ApplyFilterLaterAsync(CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(FilterDebounce, cts.Token);
            ApplyFilterNow();
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_filterCts, cts))
            {
                _filterCts = null;
            }

            cts.Dispose();
        }
    }

    private void CancelPendingFilter()
    {
        _filterCts?.Cancel();
        _filterCts = null;
    }

    private void ExitSearch()
    {
        CancelPendingFilter();
        CancelSearch();
        _searchResults = [];
        SearchStatus = string.Empty;
    }

    private void CancelSearch()
    {
        _searchCts?.Cancel();
        _searchCts = null;
        IsSearching = false;
    }

    private Task StartSearch(bool debounce)
    {
        CancelPendingFilter();
        CancelSearch();
        var cts = new CancellationTokenSource();
        _searchCts = cts;
        LatestSearch = SearchAsync(cts, debounce);
        return LatestSearch;
    }

    private async Task SearchAsync(CancellationTokenSource cts, bool debounce)
    {
        var token = cts.Token;
        var root = CurrentPath;
        var keyword = FilterText.Trim();
        IsSearching = true;
        SearchStatus = "搜尋中…";
        try
        {
            if (debounce)
            {
                await Task.Delay(SearchDebounce, token);
            }

            _searchResults = [];
            ApplyResult([], preserveExistingItems: false);
            var truncated = await _fileSystemService.SearchAsync(
                root,
                keyword,
                ShowHiddenFiles,
                SearchResultLimit,
                batch => _uiDispatch(() => AppendSearchResults(batch, cts)),
                token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            // Results arrive nearest first; put them in the chosen order without losing the selection.
            var selection = ViewStateProvider?.Invoke().SelectedPaths;
            ApplyFilterAndSort();
            if (selection is { Count: > 0 })
            {
                RequestReveal(selection);
            }

            SearchStatus = truncated
                ? $"結果過多，僅顯示前 {SearchResultLimit} 個項目"
                : $"找到 {_searchResults.Count} 個項目（含子資料夾）";
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "搜尋子資料夾失敗：{Path}", root);
            SearchStatus = $"搜尋失敗：{ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_searchCts, cts))
            {
                _searchCts = null;
                IsSearching = false;
            }

            cts.Dispose();
        }
    }

    private void AppendSearchResults(IReadOnlyList<FileSystemItem> batch, CancellationTokenSource cts)
    {
        // A batch queued by a search that has since been replaced or stopped.
        if (!ReferenceEquals(_searchCts, cts))
        {
            return;
        }

        foreach (var item in batch)
        {
            item.IsCut = _cutItems?.Contains(item.FullPath) == true;
            _searchResults.Add(item);
            Items.Add(item);
        }

        IsEmpty = false;
        SearchStatus = $"搜尋中… 已找到 {_searchResults.Count} 個項目";
    }
}
