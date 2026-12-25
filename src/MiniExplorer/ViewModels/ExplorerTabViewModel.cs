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

    public string EmptyStateText => HasActiveFilter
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
            ApplyFilterAndSort();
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
        var totalText = $"共 {Items.Count} 個項目";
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
        var previousCts = _loadCts;
        var cts = new CancellationTokenSource();
        _loadCts = cts;
        previousCts?.Cancel();
        var token = cts.Token;

        var isSameDirectory = string.Equals(CurrentPath, path, StringComparison.OrdinalIgnoreCase);
        _isDirty = false;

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

            commitHistory?.Invoke(previousPath);
            UpdateNavigationFlags();

            _allItems = [.. loaded];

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

            // A failed navigation leaves the current folder usable; only a folder that itself became unreadable is cleared.
            if (isSameDirectory || string.IsNullOrEmpty(CurrentPath))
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

            if (ReferenceEquals(_loadCts, cts))
            {
                _loadCts = null;
            }

            cts.Dispose();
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

    private bool ApplyFilterAndSort(bool preserveExistingItems = false)
    {
        var result = FilterAndSortItems(_allItems, FilterText, SortColumn, SortDirection);
        return ApplyResult(result, preserveExistingItems);
    }

    private bool ApplyResult(List<FileSystemItem> result, bool preserveExistingItems)
    {
        bool changed;
        if (preserveExistingItems)
        {
            changed = SyncItemsInPlace(result);
            DiagnosticTrace.Record($"SyncItemsInPlace count={Items.Count} changed={changed}");
        }
        else
        {
            DiagnosticTrace.Record($"ItemsResetting oldCount={Items.Count} newCount={result.Count}");
            _iconLoader?.Reset();
            ItemsResetting?.Invoke(this, EventArgs.Empty);
            Items.ReplaceAll(result);
            changed = true;
            DiagnosticTrace.Record($"ItemsReplaced count={Items.Count}");
            ItemsResetCompleted?.Invoke(this, EventArgs.Empty);
        }

        ApplyCutState();
        IsEmpty = !HasError && Items.Count == 0;
        return changed;
    }

    private static List<FileSystemItem> FilterAndSortItems(
        IReadOnlyList<FileSystemItem> source,
        string filterText,
        FileSortColumn sortColumn,
        FileSortDirection sortDirection)
    {
        IEnumerable<FileSystemItem> query = source;
        if (!string.IsNullOrWhiteSpace(filterText))
        {
            var keyword = filterText.Trim();
            query = query.Where(i => i.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase));
        }

        if (sortDirection == FileSortDirection.None)
        {
            return query.ToList();
        }

        if (sortDirection == FileSortDirection.Ascending)
        {
            // Ascending: directories first, then files.
            var ordered = query.OrderByDescending(i => i.IsDirectory);
            ordered = sortColumn switch
            {
                FileSortColumn.DateModified => ordered.ThenBy(i => i.DateModified).ThenBy(i => i.Name, NaturalStringComparer.Instance),
                FileSortColumn.Type => ordered.ThenBy(i => i.TypeDisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Name, NaturalStringComparer.Instance),
                FileSortColumn.Size => ordered.ThenBy(i => i.SizeBytes).ThenBy(i => i.Name, NaturalStringComparer.Instance),
                _ => ordered.ThenBy(i => i.Name, NaturalStringComparer.Instance)
            };
            return ordered.ToList();
        }

        // Descending: files first, then directories.
        var descOrdered = query.OrderBy(i => i.IsDirectory);
        descOrdered = sortColumn switch
        {
            FileSortColumn.DateModified => descOrdered.ThenByDescending(i => i.DateModified).ThenByDescending(i => i.Name, NaturalStringComparer.Instance),
            FileSortColumn.Type => descOrdered.ThenByDescending(i => i.TypeDisplayName, StringComparer.OrdinalIgnoreCase).ThenByDescending(i => i.Name, NaturalStringComparer.Instance),
            FileSortColumn.Size => descOrdered.ThenByDescending(i => i.SizeBytes).ThenByDescending(i => i.Name, NaturalStringComparer.Instance),
            _ => descOrdered.ThenByDescending(i => i.Name, NaturalStringComparer.Instance)
        };
        return descOrdered.ToList();
    }

    private bool SyncItemsInPlace(List<FileSystemItem> result)
    {
        // Fast path: identical paths in identical order — update metadata in-place without touching ObservableCollection.
        if (Items.Count == result.Count)
        {
            var sameOrder = true;
            for (var i = 0; i < result.Count; i++)
            {
                if (!string.Equals(Items[i].FullPath, result[i].FullPath, StringComparison.OrdinalIgnoreCase)
                    || !string.Equals(Items[i].Name, result[i].Name, StringComparison.Ordinal)
                    || Items[i].IsDirectory != result[i].IsDirectory)
                {
                    sameOrder = false;
                    break;
                }
            }

            if (sameOrder)
            {
                for (var i = 0; i < result.Count; i++)
                {
                    Items[i].UpdateMetadataFrom(result[i]);
                }

                return false;
            }
        }

        var incomingKeys = new HashSet<ItemKey>(result.Count, ItemKeyComparer.Instance);
        foreach (var item in result)
        {
            incomingKeys.Add(CreateItemKey(item));
        }

        var leaving = Items.Where(item => !incomingKeys.Contains(CreateItemKey(item))).ToList();
        if (leaving.Count > 0)
        {
            ItemsRemoving?.Invoke(this, leaving);
        }

        for (var i = Items.Count - 1; i >= 0; i--)
        {
            if (!incomingKeys.Contains(CreateItemKey(Items[i])))
            {
                Items.RemoveAt(i);
            }
        }

        var existingKeys = new Dictionary<ItemKey, FileSystemItem>(Items.Count, ItemKeyComparer.Instance);
        foreach (var existing in Items)
        {
            existingKeys.TryAdd(CreateItemKey(existing), existing);
        }

        for (var targetIndex = 0; targetIndex < result.Count; targetIndex++)
        {
            var desired = result[targetIndex];
            var desiredKey = CreateItemKey(desired);
            if (targetIndex < Items.Count && ItemKeyComparer.Instance.Equals(CreateItemKey(Items[targetIndex]), desiredKey))
            {
                Items[targetIndex].UpdateMetadataFrom(desired);
                continue;
            }

            if (existingKeys.TryGetValue(desiredKey, out var existingItem))
            {
                var existingIndex = -1;
                for (var j = targetIndex + 1; j < Items.Count; j++)
                {
                    if (ReferenceEquals(Items[j], existingItem))
                    {
                        existingIndex = j;
                        break;
                    }
                }

                if (existingIndex >= 0)
                {
                    // Avoid ObservableCollection.Move because WinUI 3 ListView/GridView can throw E_INVALIDARG on Move notifications.
                    Items.RemoveAt(existingIndex);
                    Items.Insert(targetIndex, existingItem);
                    existingItem.UpdateMetadataFrom(desired);
                    continue;
                }
            }

            Items.Insert(targetIndex, desired);
        }

        return true;
    }

    private readonly record struct ItemKey(string FullPath, string Name, bool IsDirectory);

    private static ItemKey CreateItemKey(FileSystemItem item) => new(item.FullPath, item.Name, item.IsDirectory);

    private sealed class ItemKeyComparer : IEqualityComparer<ItemKey>
    {
        public static readonly ItemKeyComparer Instance = new();

        public bool Equals(ItemKey x, ItemKey y) =>
            x.IsDirectory == y.IsDirectory &&
            string.Equals(x.Name, y.Name, StringComparison.Ordinal) &&
            string.Equals(x.FullPath, y.FullPath, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode(ItemKey obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.FullPath),
                StringComparer.Ordinal.GetHashCode(obj.Name),
                obj.IsDirectory);
    }

    private void UpdateBreadcrumbs(string path)
    {
        var segments = PathHelper.BuildBreadcrumbs(path);

        var commonPrefix = 0;
        var minCount = Math.Min(Breadcrumbs.Count, segments.Count);
        while (commonPrefix < minCount
            && string.Equals(Breadcrumbs[commonPrefix].FullPath, segments[commonPrefix].FullPath, StringComparison.OrdinalIgnoreCase)
            && string.Equals(Breadcrumbs[commonPrefix].Name, segments[commonPrefix].Name, StringComparison.Ordinal))
        {
            commonPrefix++;
        }

        for (var i = Breadcrumbs.Count - 1; i >= commonPrefix; i--)
        {
            Breadcrumbs.RemoveAt(i);
        }

        for (var i = commonPrefix; i < segments.Count; i++)
        {
            Breadcrumbs.Add(segments[i]);
        }
    }

    private void UpdateNavigationFlags()
    {
        CanGoBack = _backHistory.Count > 0;
        CanGoForward = _forwardHistory.Count > 0;
        CanGoUp = PathHelper.GetParentPath(CurrentPath) is not null;
    }

    private void AttachWatcher(string path)
    {
        if (_directoryWatcher is not null &&
            string.Equals(_watchedPath, path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _directoryWatcher?.Dispose();
        _watchedPath = path;
        _directoryWatcher = _fileSystemService.WatchDirectory(path, () =>
        {
            if (_disposed)
            {
                return;
            }

            _uiDispatch(() =>
            {
                if (_disposed || !string.Equals(CurrentPath, path, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                // Defer background refreshes until the user switches back to this tab.
                if (!IsSelected)
                {
                    _isDirty = true;
                    return;
                }

                _ = StartLoad(CurrentPath, isSilentRefresh: true);
            });
        });
    }

    /// <summary>Called when an item gets a container on screen.</summary>
    public void OnItemRealized(FileSystemItem item)
    {
        if (!_disposed)
        {
            _iconLoader?.Request(item, ViewMode == FileViewMode.Thumbnails);
        }
    }

    /// <summary>Called when an item's container is recycled.</summary>
    public void OnItemRecycled(FileSystemItem item)
    {
        _iconLoader?.Cancel(item);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        CutItems = null;
        ViewStateProvider = null;
        _loadCts?.Cancel();
        _loadCts = null;
        _iconLoader?.Reset();
        _directoryWatcher?.Dispose();
        _directoryWatcher = null;
    }
}
