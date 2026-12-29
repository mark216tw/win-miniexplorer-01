using System.Collections.ObjectModel;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class ExplorerTabViewModel : ObservableObject, IDisposable
{
    private readonly IFileSystemService _fileSystemService;
    private readonly IShellIconService? _shellIconService;
    private readonly VisibleIconLoader? _iconLoader;
    private readonly IDirectorySortService? _directorySortService;
    private readonly ILogger _logger;
    private readonly Action<Action> _uiDispatch;

    private readonly Stack<string> _backHistory = new();
    private readonly Stack<string> _forwardHistory = new();
    private List<FileSystemItem> _allItems = [];
    private CancellationTokenSource? _loadCts;
    private IDisposable? _directoryWatcher;
    private string? _watchedPath;
    private bool _suppressFilterApply;
    private bool _isDirty;
    private bool _refreshPending;
    private bool _neverListed;
    private bool _disposed;
    private readonly Dictionary<string, DirectoryViewState> _viewStates = new(StringComparer.OrdinalIgnoreCase);
    private Task _latestLoad = Task.CompletedTask;
    private RevealRequest? _pendingReveal;
    private CutItemsTracker? _cutItems;

    public ExplorerTabViewModel(
        IFileSystemService fileSystemService,
        IShellIconService? shellIconService,
        ILogger logger,
        Action<Action>? uiDispatch = null,
        IDirectorySortService? directorySortService = null)
    {
        _fileSystemService = fileSystemService;
        _shellIconService = shellIconService;
        _iconLoader = shellIconService is null ? null : new VisibleIconLoader(shellIconService, logger);
        _directorySortService = directorySortService;
        _logger = logger;
        _uiDispatch = uiDispatch ?? (action => action());
    }

    public RangeObservableCollection<FileSystemItem> Items { get; } = [];

    public ObservableCollection<BreadcrumbSegment> Breadcrumbs { get; } = [];

    [ObservableProperty]
    public partial string CurrentPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditablePath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Title { get; set; } = "新頁籤";

    [ObservableProperty]
    public partial bool IsLocked { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial string FilterText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial FileSortColumn SortColumn { get; set; } = FileSortColumn.Name;

    [ObservableProperty]
    public partial FileSortDirection SortDirection { get; set; } = FileSortDirection.Ascending;

    /// <summary>The folder a new tab is about to show, until its first load finishes.</summary>
    public string PendingPath { get; set; } = string.Empty;

    /// <summary>The folder to remember for this tab, even while it is still loading.</summary>
    public string SessionPath => CurrentPath.Length > 0 ? CurrentPath : PendingPath;

    public bool SortAscending => SortDirection == FileSortDirection.Ascending;

    [ObservableProperty]
    public partial FileViewMode ViewMode { get; set; } = FileViewMode.Details;

    [ObservableProperty]
    public partial bool ShowHiddenFiles { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial bool IsEmpty { get; set; }

    public bool HasActiveFilter => !string.IsNullOrWhiteSpace(FilterText);

    public string EmptyStateText => IsSearching
        ? "搜尋中…"
        : HasActiveFilter
        ? "找不到符合篩選條件的項目"
        : "這個資料夾是空的";

    [ObservableProperty]
    public partial bool HasError { get; set; }

    [ObservableProperty]
    public partial string ErrorMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool CanGoBack { get; set; }

    [ObservableProperty]
    public partial bool CanGoForward { get; set; }

    [ObservableProperty]
    public partial bool CanGoUp { get; set; }

    [ObservableProperty]
    public partial FileSystemItem? SelectedItem { get; set; }

    [ObservableProperty]
    public partial int SelectedCount { get; set; }

    [ObservableProperty]
    public partial long SelectedBytes { get; set; }

    /// <summary>Raised before rows leave the list during a refresh that keeps the rest.</summary>
    public event EventHandler<IReadOnlyList<FileSystemItem>>? ItemsRemoving;

    public event EventHandler? ItemsResetting;
    public event EventHandler? ItemsResetCompleted;
    public event EventHandler? NavigationCompleted;
    public event EventHandler? RevealRequested;

    /// <summary>Set by the view showing this tab: reports the current scroll position and selection.</summary>
    public Func<DirectoryViewState>? ViewStateProvider { get; set; }

    public CutItemsTracker? CutItems
    {
        get => _cutItems;
        set
        {
            if (_cutItems is not null)
            {
                _cutItems.Changed -= OnCutItemsChanged;
            }

            _cutItems = value;
            if (_cutItems is not null)
            {
                _cutItems.Changed += OnCutItemsChanged;
            }

            ApplyCutState();
        }
    }

    /// <summary>Selects and scrolls to the given items as soon as the view can.</summary>
    public void RequestReveal(IReadOnlyList<string> paths, bool beginRename = false)
    {
        _pendingReveal = new RevealRequest(paths, BeginRename: beginRename);
        RevealRequested?.Invoke(this, EventArgs.Empty);
    }

    public RevealRequest? TakeRevealRequest()
    {
        var request = _pendingReveal;
        _pendingReveal = null;
        return request;
    }

    private void OnCutItemsChanged(object? sender, EventArgs e) => ApplyCutState();

    private void ApplyCutState()
    {
        foreach (var item in Items)
        {
            item.IsCut = _cutItems?.Contains(item.FullPath) == true;
        }
    }

    partial void OnSortDirectionChanged(FileSortDirection value)
    {
        OnPropertyChanged(nameof(SortAscending));
    }

    partial void OnIsSelectedChanged(bool value)
    {
        if (value && _isDirty && !_disposed && !string.IsNullOrWhiteSpace(CurrentPath))
        {
            _isDirty = false;
            _ = StartLoad(CurrentPath, isSilentRefresh: true);
        }
    }

    partial void OnFilterTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasActiveFilter));
        OnPropertyChanged(nameof(EmptyStateText));
        if (!_suppressFilterApply)
        {
            ApplyFilterOrSearch();
        }
    }

    partial void OnShowHiddenFilesChanged(bool value)
    {
        if (!string.IsNullOrWhiteSpace(CurrentPath))
        {
            _ = RefreshAsync();
        }
    }

    partial void OnViewModeChanged(FileViewMode value)
    {
        // Each view uses its own icon size: keep what is cached and let visible items request the rest.
        _iconLoader?.Reset();
        var large = value == FileViewMode.Thumbnails;
        foreach (var item in _allItems.Union(Items))
        {
            item.Icon = _shellIconService?.TryGetCachedIcon(item, large);
        }
    }

    [RelayCommand]
    public async Task NavigateAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await StartLoad(path.Trim(), commitHistory: previousPath =>
        {
            if (!string.IsNullOrEmpty(previousPath) &&
                !string.Equals(previousPath, CurrentPath, StringComparison.OrdinalIgnoreCase))
            {
                _backHistory.Push(previousPath);
                _forwardHistory.Clear();
            }
        });
    }

    [RelayCommand]
    public async Task GoBackAsync()
    {
        if (_backHistory.Count == 0)
        {
            return;
        }

        await StartLoad(
            _backHistory.Peek(),
            commitHistory: previousPath => StepHistory(_backHistory, _forwardHistory, previousPath),
            restoreView: true);
    }

    [RelayCommand]
    public async Task GoForwardAsync()
    {
        if (_forwardHistory.Count == 0)
        {
            return;
        }

        await StartLoad(
            _forwardHistory.Peek(),
            commitHistory: previousPath => StepHistory(_forwardHistory, _backHistory, previousPath),
            restoreView: true);
    }

    [RelayCommand]
    public async Task GoUpAsync()
    {
        var parent = PathHelper.GetParentPath(CurrentPath);
        if (!string.IsNullOrEmpty(parent))
        {
            await NavigateAsync(parent);
        }
    }

    [RelayCommand]
    public async Task RefreshAsync()
    {
        if (string.IsNullOrWhiteSpace(CurrentPath))
        {
            return;
        }

        var load = StartLoad(CurrentPath);
        await load;

        // A watcher refresh may replace this load midway; callers expect the list to be current on return.
        while (!ReferenceEquals(load, _latestLoad))
        {
            load = _latestLoad;
            await load;
        }
    }

    [RelayCommand]
    public void SortBy(FileSortColumn column)
    {
        if (SortColumn != column || SortDirection == FileSortDirection.None)
        {
            SortColumn = column;
            SortDirection = FileSortDirection.Ascending;
        }
        else if (SortDirection == FileSortDirection.Ascending)
        {
            SortDirection = FileSortDirection.Descending;
        }
        else
        {
            SortDirection = FileSortDirection.None;
        }

        SaveCurrentDirectorySortPreference();
        ApplyFilterAndSort();
    }

    public void SetSort(FileSortColumn column, FileSortDirection direction)
    {
        SortColumn = column;
        SortDirection = direction;
        SaveCurrentDirectorySortPreference();
        ApplyFilterAndSort();
    }

    private void SaveCurrentDirectorySortPreference()
    {
        if (!string.IsNullOrWhiteSpace(CurrentPath))
        {
            _directorySortService?.SetSortPreference(CurrentPath, SortColumn, SortDirection);
        }
    }

    [RelayCommand]
    public void ToggleLock()
    {
        IsLocked = !IsLocked;
    }

    public void UpdateSelection(IReadOnlyList<FileSystemItem> selectedItems)
    {
        SelectedCount = selectedItems.Count;
        SelectedBytes = selectedItems.Where(i => !i.IsDirectory && i.SizeBytes > 0).Sum(i => i.SizeBytes);
        SelectedItem = selectedItems.Count == 1 ? selectedItems[0] : selectedItems.FirstOrDefault();
    }

    public string GetStatusSummary()
    {
        var totalText = SearchStatus.Length > 0 ? SearchStatus : $"共 {Items.Count} 個項目";
        if (SelectedCount == 0)
        {
            return totalText;
        }

        return SelectedBytes > 0
            ? $"{totalText} | 已選取 {SelectedCount} 個項目 ({ByteSizeFormatter.Format(SelectedBytes)})"
            : $"{totalText} | 已選取 {SelectedCount} 個項目";
    }

    private static void StepHistory(Stack<string> from, Stack<string> to, string previousPath)
    {
        from.Pop();
        if (!string.IsNullOrEmpty(previousPath))
        {
            to.Push(previousPath);
        }
    }

    private Task StartLoad(
        string path,
        bool isSilentRefresh = false,
        Action<string>? commitHistory = null,
        bool restoreView = false)
    {
        var load = LoadDirectoryInternalAsync(path, isSilentRefresh, commitHistory, restoreView);
        _latestLoad = load;
        return load;
    }

    /// <param name="path">Directory to load.</param>
    /// <param name="isSilentRefresh">True to skip the loading indicator.</param>
    /// <param name="commitHistory">Receives the previous path, only once the directory has loaded successfully.</param>
    private async Task LoadDirectoryInternalAsync(
        string path,
        bool isSilentRefresh = false,
        Action<string>? commitHistory = null,
        bool restoreView = false)
    {
        if (_disposed)
        {
            return;
        }

        var previousCts = _loadCts;
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        previousCts?.Cancel();
        var token = cts.Token;

        // Retrying a folder that never listed counts as arriving there, so its remembered sort applies.
        var isSameDirectory = !_neverListed && string.Equals(CurrentPath, path, StringComparison.OrdinalIgnoreCase);
        _isDirty = false;
        _refreshPending = false;

        if (!isSilentRefresh)
        {
            IsLoading = true;
        }

        HasError = false;
        ErrorMessage = string.Empty;

        DiagnosticTrace.Record($"LoadDir start isSame={isSameDirectory} silent={isSilentRefresh} path={path}");
        try
        {
            var showHidden = ShowHiddenFiles;
            var filterText = isSameDirectory ? FilterText : string.Empty;
            var rememberedSort = !isSameDirectory && _directorySortService is not null
                ? _directorySortService.GetSortPreference(path)
                : null;
            var sortColumn = rememberedSort?.Column ?? SortColumn;
            var sortDirection = rememberedSort?.Direction ?? SortDirection;
            var largeIcons = ViewMode == FileViewMode.Thumbnails;

            var loaded = await _fileSystemService.GetItemsAsync(path, showHidden, token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            var prepared = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var sorted = FilterAndSortItems(loaded, filterText, sortColumn, sortDirection);
                if (_shellIconService is not null)
                {
                    foreach (var item in sorted)
                    {
                        token.ThrowIfCancellationRequested();
                        item.Icon ??= _shellIconService.TryGetCachedIcon(item, largeIcons);
                    }
                }

                return sorted;
            }, token);

            if (token.IsCancellationRequested)
            {
                return;
            }

            var previousPath = CurrentPath;
            if (!isSameDirectory)
            {
                ExitSearch();
                if (!string.IsNullOrEmpty(previousPath) && ViewStateProvider?.Invoke() is { } viewState)
                {
                    _viewStates[previousPath] = viewState;
                }

                _pendingReveal = null;
                CurrentPath = path;
                EditablePath = path;
                Title = PathHelper.GetDisplayName(path);
                SelectedItem = null;
                SelectedCount = 0;
                SelectedBytes = 0;

                if (!string.IsNullOrEmpty(FilterText))
                {
                    _suppressFilterApply = true;
                    try
                    {
                        FilterText = string.Empty;
                    }
                    finally
                    {
                        _suppressFilterApply = false;
                    }
                }

                if (rememberedSort is not null)
                {
                    SortColumn = rememberedSort.Column;
                    SortDirection = rememberedSort.Direction;
                }

                UpdateBreadcrumbs(path);
            }

            _neverListed = false;
            commitHistory?.Invoke(previousPath);
            UpdateNavigationFlags();

            _allItems = [.. loaded];

            // Search results stay on screen: background changes leave them, a requested refresh searches again.
            if (isSameDirectory && IsSearchActive)
            {
                AttachWatcher(path);
                if (!isSilentRefresh)
                {
                    IsLoading = false;
                    await StartSearch(debounce: false);
                }

                return;
            }

            var sortOrFilterChanged = !string.Equals(filterText, FilterText, StringComparison.Ordinal)
                || sortColumn != SortColumn
                || sortDirection != SortDirection;

            var finalResult = sortOrFilterChanged
                ? FilterAndSortItems(_allItems, FilterText, SortColumn, SortDirection)
                : prepared;

            var itemsChanged = ApplyResult(finalResult, preserveExistingItems: isSameDirectory);
            AttachWatcher(path);
            var reveal = isSameDirectory ? null : BuildReveal(path, previousPath, restoreView);

            if (!isSameDirectory || itemsChanged)
            {
                NavigationCompleted?.Invoke(this, EventArgs.Empty);
            }

            if (reveal is not null)
            {
                _pendingReveal = reveal;
                RevealRequested?.Invoke(this, EventArgs.Empty);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "載入目錄失敗：{Path}", path);
            HasError = true;
            ErrorMessage = ex.Message;

            // A tab that never loaded stays on the folder it was meant to show, so it can be retried.
            if (string.IsNullOrEmpty(CurrentPath))
            {
                _neverListed = true;
                CurrentPath = path;
                EditablePath = path;
                Title = PathHelper.GetDisplayName(path);
                UpdateBreadcrumbs(path);
                UpdateNavigationFlags();
            }

            // A failed navigation leaves the current folder usable; only a folder that itself became unreadable is cleared.
            if (isSameDirectory || string.Equals(CurrentPath, path, StringComparison.OrdinalIgnoreCase))
            {
                _allItems = [];
                Items.Clear();
                IsEmpty = false;
            }
        }
        finally
        {
            if (!token.IsCancellationRequested && !isSilentRefresh)
            {
                IsLoading = false;
            }

            var isCurrent = ReferenceEquals(_loadCts, cts);
            if (isCurrent)
            {
                _loadCts = null;
            }

            cts.Dispose();

            // Changes seen during this load. Not recorded as the latest load: RefreshAsync must not wait for it.
            if (isCurrent && _refreshPending && !_disposed && !HasError)
            {
                _refreshPending = false;
                _ = LoadDirectoryInternalAsync(CurrentPath, isSilentRefresh: true);
            }
        }
    }

    // Going back restores the folder as it was left; going up also selects the folder just left.
    private RevealRequest? BuildReveal(string path, string previousPath, bool restoreView)
    {
        var child = ChildOnTheWayTo(path, previousPath);
        DirectoryViewState? state = null;
        if (restoreView || child is not null)
        {
            _viewStates.TryGetValue(path, out state);
        }

        IReadOnlyList<string> paths = child is not null ? [child] : state?.SelectedPaths ?? [];
        return paths.Count == 0 && state is null ? null : new RevealRequest(paths, state?.VerticalOffset);
    }

    private static string? ChildOnTheWayTo(string ancestor, string descendant)
    {
        for (var current = descendant; !string.IsNullOrEmpty(current);)
        {
            var parent = PathHelper.GetParentPath(current);
            if (parent is null)
            {
                return null;
            }

            if (string.Equals(
                Path.TrimEndingDirectorySeparator(parent),
                Path.TrimEndingDirectorySeparator(ancestor),
                StringComparison.OrdinalIgnoreCase))
            {
                return current;
            }

            current = parent;
        }

        return null;
    }

}
