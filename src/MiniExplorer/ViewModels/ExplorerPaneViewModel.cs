using System.Collections.ObjectModel;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class ExplorerPaneViewModel : ObservableObject, IDisposable
{
    private readonly IFileSystemService _fileSystemService;
    private readonly IShellIconService? _shellIconService;
    private readonly IDirectorySortService? _directorySortService;
    private readonly ILogger _logger;
    private readonly Action<Action> _uiDispatch;
    private readonly Stack<string> _recentlyClosedPaths = new();
    private readonly CutItemsTracker? _cutItems;
    private bool _disposed;

    public ExplorerPaneViewModel(
        string paneId,
        IFileSystemService fileSystemService,
        IShellIconService? shellIconService,
        ILogger logger,
        Action<Action>? uiDispatch = null,
        IDirectorySortService? directorySortService = null,
        CutItemsTracker? cutItems = null)
    {
        _cutItems = cutItems;
        PaneId = paneId;
        _fileSystemService = fileSystemService;
        _shellIconService = shellIconService;
        _directorySortService = directorySortService;
        _logger = logger;
        _uiDispatch = uiDispatch ?? (action => action());
    }

    public string PaneId { get; }

    public ObservableCollection<ExplorerTabViewModel> Tabs { get; } = [];

    [ObservableProperty]
    public partial ExplorerTabViewModel? SelectedTab { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    [ObservableProperty]
    public partial bool CanReopenClosedTab { get; set; }

    [ObservableProperty]
    public partial bool ShowHiddenFiles { get; set; }

    [ObservableProperty]
    public partial FileViewMode DefaultViewMode { get; set; } = FileViewMode.Details;

    public event EventHandler<ExplorerTabViewModel?>? SelectedTabChanged;

    partial void OnSelectedTabChanged(ExplorerTabViewModel? oldValue, ExplorerTabViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }

        SelectedTabChanged?.Invoke(this, newValue);
    }

    partial void OnShowHiddenFilesChanged(bool value)
    {
        foreach (var tab in Tabs)
        {
            tab.ShowHiddenFiles = value;
        }
    }

    public async Task<ExplorerTabViewModel> OpenNewTabAsync(
        string? initialPath = null,
        bool isLocked = false,
        bool selectTab = true)
    {
        var targetPath = !string.IsNullOrWhiteSpace(initialPath) && Directory.Exists(initialPath)
            ? initialPath
            : SelectedTab?.CurrentPath is { Length: > 0 } current && Directory.Exists(current)
                ? current
                : _fileSystemService.GetDefaultStartPath();

        var tab = new ExplorerTabViewModel(
            _fileSystemService,
            _shellIconService,
            _logger,
            _uiDispatch,
            _directorySortService)
        {
            IsLocked = isLocked,
            ShowHiddenFiles = ShowHiddenFiles,
            ViewMode = DefaultViewMode,
            CutItems = _cutItems
        };

        Tabs.Add(tab);
        if (selectTab || SelectedTab is null)
        {
            SelectedTab = tab;
        }

        await tab.NavigateAsync(targetPath);
        return tab;
    }

    [RelayCommand]
    public async Task DuplicateTabAsync(ExplorerTabViewModel? tab)
    {
        var source = tab ?? SelectedTab;
        if (source is null)
        {
            return;
        }

        await OpenNewTabAsync(source.CurrentPath, isLocked: false, selectTab: true);
    }

    public bool CloseTab(ExplorerTabViewModel? tab)
    {
        var target = tab ?? SelectedTab;
        if (target is null || target.IsLocked || Tabs.Count <= 1)
        {
            return false;
        }

        var index = Tabs.IndexOf(target);
        if (index < 0)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(target.CurrentPath))
        {
            _recentlyClosedPaths.Push(target.CurrentPath);
            CanReopenClosedTab = _recentlyClosedPaths.Count > 0;
        }

        Tabs.RemoveAt(index);
        target.Dispose();

        if (ReferenceEquals(SelectedTab, target))
        {
            var nextIndex = Math.Clamp(index, 0, Tabs.Count - 1);
            SelectedTab = Tabs[nextIndex];
        }

        return true;
    }

    [RelayCommand]
    public void CloseOtherTabs(ExplorerTabViewModel? keepTab)
    {
        var target = keepTab ?? SelectedTab;
        if (target is null)
        {
            return;
        }

        var toClose = Tabs.Where(t => !ReferenceEquals(t, target) && !t.IsLocked).ToList();
        foreach (var tab in toClose)
        {
            CloseTab(tab);
        }

        SelectedTab = target;
    }

    [RelayCommand]
    public async Task ReopenClosedTabAsync()
    {
        if (_recentlyClosedPaths.Count == 0)
        {
            return;
        }

        var path = _recentlyClosedPaths.Pop();
        CanReopenClosedTab = _recentlyClosedPaths.Count > 0;
        await OpenNewTabAsync(path, isLocked: false, selectTab: true);
    }

    public void SelectAdjacentTab(int delta)
    {
        if (Tabs.Count <= 1)
        {
            return;
        }

        var currentIndex = SelectedTab is null ? 0 : Tabs.IndexOf(SelectedTab);
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        var nextIndex = ((currentIndex + delta) % Tabs.Count + Tabs.Count) % Tabs.Count;
        SelectedTab = Tabs[nextIndex];
    }

    public List<TabSessionState> ExportSession()
    {
        return Tabs
            .Where(t => !string.IsNullOrWhiteSpace(t.CurrentPath))
            .Select(t => new TabSessionState
            {
                Path = t.CurrentPath,
                IsLocked = t.IsLocked
            })
            .ToList();
    }

    public async Task RestoreSessionAsync(IReadOnlyList<TabSessionState> sessions, int activeIndex)
    {
        foreach (var existing in Tabs)
        {
            existing.Dispose();
        }

        Tabs.Clear();

        var validSessions = sessions
            .Where(s => !string.IsNullOrWhiteSpace(s.Path) && Directory.Exists(s.Path))
            .ToList();

        if (validSessions.Count == 0)
        {
            await OpenNewTabAsync(_fileSystemService.GetDefaultStartPath(), isLocked: false, selectTab: true);
            return;
        }

        var tabEntries = new List<(ExplorerTabViewModel Tab, string Path)>(validSessions.Count);
        foreach (var session in validSessions)
        {
            var tab = new ExplorerTabViewModel(
                _fileSystemService,
                _shellIconService,
                _logger,
                _uiDispatch,
                _directorySortService)
            {
                Title = PathHelper.GetDisplayName(session.Path),
                IsLocked = session.IsLocked,
                ShowHiddenFiles = ShowHiddenFiles,
                ViewMode = DefaultViewMode,
                CutItems = _cutItems
            };

            Tabs.Add(tab);
            tabEntries.Add((tab, session.Path));
        }

        var safeIndex = Math.Clamp(activeIndex, 0, Tabs.Count - 1);
        SelectedTab = Tabs[safeIndex];

        // Start navigating the active tab first, then load the rest concurrently.
        var navigationTasks = new List<Task>(tabEntries.Count)
        {
            tabEntries[safeIndex].Tab.NavigateAsync(tabEntries[safeIndex].Path)
        };
        for (var i = 0; i < tabEntries.Count; i++)
        {
            if (i != safeIndex)
            {
                navigationTasks.Add(tabEntries[i].Tab.NavigateAsync(tabEntries[i].Path));
            }
        }

        await Task.WhenAll(navigationTasks);
    }

    /// <summary>Moves a tab from another pane into this one, keeping its history.</summary>
    public async Task AdoptTabAsync(ExplorerPaneViewModel source, ExplorerTabViewModel tab, int index)
    {
        if (ReferenceEquals(source, this) || !source.Tabs.Contains(tab))
        {
            return;
        }

        // A pane never stays empty.
        if (source.Tabs.Count == 1)
        {
            await source.OpenNewTabAsync(tab.CurrentPath, selectTab: false);
        }

        var sourceIndex = source.Tabs.IndexOf(tab);
        var wasSelected = ReferenceEquals(source.SelectedTab, tab);
        source.Tabs.RemoveAt(sourceIndex);
        if (wasSelected)
        {
            source.SelectedTab = source.Tabs[Math.Clamp(sourceIndex, 0, source.Tabs.Count - 1)];
        }

        Tabs.Insert(Math.Clamp(index, 0, Tabs.Count), tab);
        tab.ShowHiddenFiles = ShowHiddenFiles;
        SelectedTab = tab;
    }

    public void SwapStateWith(ExplorerPaneViewModel other)
    {
        if (ReferenceEquals(this, other))
        {
            return;
        }

        var thisTabs = Tabs.ToList();
        var otherTabs = other.Tabs.ToList();
        var thisSelected = SelectedTab;
        var otherSelected = other.SelectedTab;
        var thisClosed = _recentlyClosedPaths.Reverse().ToList();
        var otherClosed = other._recentlyClosedPaths.Reverse().ToList();

        Tabs.Clear();
        other.Tabs.Clear();

        foreach (var tab in otherTabs)
        {
            Tabs.Add(tab);
        }

        foreach (var tab in thisTabs)
        {
            other.Tabs.Add(tab);
        }

        _recentlyClosedPaths.Clear();
        foreach (var path in otherClosed)
        {
            _recentlyClosedPaths.Push(path);
        }

        other._recentlyClosedPaths.Clear();
        foreach (var path in thisClosed)
        {
            other._recentlyClosedPaths.Push(path);
        }

        CanReopenClosedTab = _recentlyClosedPaths.Count > 0;
        other.CanReopenClosedTab = other._recentlyClosedPaths.Count > 0;

        SelectedTab = otherSelected;
        other.SelectedTab = thisSelected;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var tab in Tabs)
        {
            tab.Dispose();
        }
    }
}
