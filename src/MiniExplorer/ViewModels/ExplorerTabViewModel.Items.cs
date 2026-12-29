using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class ExplorerTabViewModel
{
    private bool ApplyFilterAndSort(bool preserveExistingItems = false)
    {
        var source = IsSearchActive ? _searchResults : _allItems;
        var result = FilterAndSortItems(source, FilterText, SortColumn, SortDirection);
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

                // Cancelling a running load for every change could keep a large busy folder from ever finishing.
                if (_loadCts is not null)
                {
                    _refreshPending = true;
                    return;
                }

                _ = StartLoad(CurrentPath, isSilentRefresh: true);
            });
        });
    }

    // A watched folder keeps every folder above it from being renamed.
    public bool ReleaseWatcherInside(string folder)
    {
        if (!PathHelper.IsSameOrInside(CurrentPath, folder))
        {
            return false;
        }

        _directoryWatcher?.Dispose();
        _directoryWatcher = null;
        return true;
    }

    public void RestoreWatcher()
    {
        if (!_disposed && !string.IsNullOrWhiteSpace(CurrentPath))
        {
            AttachWatcher(CurrentPath);
        }
    }

    /// <summary>Follows a renamed folder without adding a history step.</summary>
    public Task RelocateAsync(string path) => StartLoad(path);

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
        CancelPendingFilter();
        _iconLoader?.Reset();
        _directoryWatcher?.Dispose();
        _directoryWatcher = null;
        CancelSearch();
    }
}
