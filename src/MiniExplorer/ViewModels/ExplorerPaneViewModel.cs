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
    private readonly TabCollectionViewModel _tabs;
    private readonly bool _ownsTabs;
    private readonly CutItemsTracker? _cutItems;
    private bool _disposed;

    public ExplorerPaneViewModel(
        string paneId,
        IFileSystemService fileSystemService,
        IShellIconService? shellIconService,
        ILogger logger,
        Action<Action>? uiDispatch = null,
        IDirectorySortService? directorySortService = null,
        CutItemsTracker? cutItems = null,
        TabCollectionViewModel? tabs = null)
    {
        _ownsTabs = tabs is null;
        _tabs = tabs ?? new TabCollectionViewModel();
        _tabs.Attach(this);
        _cutItems = cutItems;
        PaneId = paneId;
        _fileSystemService = fileSystemService;
        _shellIconService = shellIconService;
        _directorySortService = directorySortService;
        _logger = logger;
        _uiDispatch = uiDispatch ?? (action => action());
    }

    public string PaneId { get; }

    public TabCollectionViewModel TabCollection => _tabs;

    public ObservableCollection<ExplorerTabViewModel> Tabs => _tabs.Items;

    /// <summary>The tab this pane showed most recently; it is shown again when the pane comes back.</summary>
    public ExplorerTabViewModel? LastTab { get; set; }

    public bool CanReopenClosedTab => _tabs.CanReopenClosedTab;

    [ObservableProperty]
    public partial ExplorerTabViewModel? SelectedTab { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    [ObservableProperty]
    public partial bool ShowHiddenFiles { get; set; }

    [ObservableProperty]
    public partial FileViewMode DefaultViewMode { get; set; } = FileViewMode.Details;

    public event EventHandler<ExplorerTabViewModel?>? SelectedTabChanged;

    partial void OnSelectedTabChanged(ExplorerTabViewModel? oldValue, ExplorerTabViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = _tabs.FindPaneShowing(oldValue) is not null;
        }

        if (newValue is not null)
        {
            LastTab = newValue;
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
        var currentPath = SelectedTab?.CurrentPath;
        var tab = CreateTab();
        tab.IsLocked = isLocked;
        tab.PendingPath = initialPath ?? currentPath ?? string.Empty;

        Tabs.Add(tab);
        if (selectTab || SelectedTab is null)
        {
            SelectedTab = tab;
        }

        // Probing an offline network path can take many seconds: never on the UI thread.
        var targetPath = await Task.Run(() => ResolveStartPath(initialPath, currentPath));
        if (string.IsNullOrEmpty(tab.CurrentPath))
        {
            await tab.NavigateAsync(targetPath);
        }

        return tab;
    }

    private string ResolveStartPath(string? requestedPath, string? currentPath)
    {
        if (!string.IsNullOrWhiteSpace(requestedPath) && Directory.Exists(requestedPath))
        {
            return requestedPath;
        }

        return !string.IsNullOrEmpty(currentPath) && Directory.Exists(currentPath)
            ? currentPath
            : _fileSystemService.GetDefaultStartPath();
    }

    [RelayCommand]
    public async Task DuplicateTabAsync(ExplorerTabViewModel? tab)
    {
        var source = tab ?? SelectedTab;
        if (source is null)
        {
            return;
        }

        await OpenNewTabAsync(source.SessionPath, isLocked: false, selectTab: true);
    }

    public bool CloseTab(ExplorerTabViewModel? tab)
    {
        var target = tab ?? SelectedTab;

        // Every pane on screen needs a tab of its own.
        if (target is null || target.IsLocked || Tabs.Count <= Math.Max(1, _tabs.ShownCount))
        {
            return false;
        }

        var index = Tabs.IndexOf(target);
        if (index < 0)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(target.SessionPath))
        {
            _tabs.RememberClosedPath(target.SessionPath);
        }

        if (_tabs.FindPaneShowing(target) is { } owner)
        {
            // The nearest tab no pane is showing, to the right first.
            owner.SelectedTab = Tabs.Skip(index + 1)
                .Concat(Tabs.Take(index).Reverse())
                .First(t => _tabs.FindPaneShowing(t) is null);
        }

        Tabs.Remove(target);
        target.Dispose();
        return true;
    }

    /// <summary>Shows a tab here; one that another pane is showing trades places with this pane's.</summary>
    public void ShowTab(ExplorerTabViewModel? tab)
    {
        if (tab is null || ReferenceEquals(SelectedTab, tab) || !Tabs.Contains(tab))
        {
            return;
        }

        if (_tabs.FindPaneShowing(tab) is { } other)
        {
            SwapStateWith(other);
            return;
        }

        SelectedTab = tab;
    }

    [RelayCommand]
    public void CloseOtherTabs(ExplorerTabViewModel? keepTab)
    {
        var target = keepTab ?? SelectedTab;
        if (target is null)
        {
            return;
        }

        ShowTab(target);
        var toClose = Tabs.Where(t => !t.IsLocked && _tabs.FindPaneShowing(t) is null).ToList();
        foreach (var tab in toClose)
        {
            CloseTab(tab);
        }
    }

    [RelayCommand]
    public async Task ReopenClosedTabAsync()
    {
        if (_tabs.TakeClosedPath() is { } path)
        {
            await OpenNewTabAsync(path, isLocked: false, selectTab: true);
        }
    }

    public void SelectAdjacentTab(int delta)
    {
        var candidates = Tabs
            .Where(t => ReferenceEquals(t, SelectedTab) || _tabs.FindPaneShowing(t) is null)
            .ToList();
        if (candidates.Count <= 1)
        {
            return;
        }

        var currentIndex = SelectedTab is null ? 0 : Math.Max(0, candidates.IndexOf(SelectedTab));
        var nextIndex = ((currentIndex + delta) % candidates.Count + candidates.Count) % candidates.Count;
        SelectedTab = candidates[nextIndex];
    }

    public List<TabSessionState> ExportSession()
    {
        return Tabs
            .Where(t => !string.IsNullOrWhiteSpace(t.SessionPath))
            .Select(t => new TabSessionState
            {
                Path = t.SessionPath,
                IsLocked = t.IsLocked
            })
            .ToList();
    }

    /// <summary>Position of a tab within <see cref="ExportSession"/>, or -1.</summary>
    public int ExportedIndexOf(ExplorerTabViewModel? tab) =>
        tab is null
            ? -1
            : Tabs.Where(t => !string.IsNullOrWhiteSpace(t.SessionPath)).ToList().IndexOf(tab);

    /// <summary>
    /// Replaces the shared tabs without loading them. The result lines up with <paramref name="sessions"/>,
    /// holding null for an entry without a path. A folder that cannot be read keeps its tab and shows the error.
    /// </summary>
    public IReadOnlyList<(ExplorerTabViewModel Tab, string Path)?> RecreateTabs(IReadOnlyList<TabSessionState> sessions)
    {
        _tabs.ReleaseAllPanes();
        foreach (var existing in Tabs)
        {
            existing.Dispose();
        }

        Tabs.Clear();

        var result = new (ExplorerTabViewModel Tab, string Path)?[sessions.Count];
        for (var i = 0; i < sessions.Count; i++)
        {
            var session = sessions[i];
            if (string.IsNullOrWhiteSpace(session.Path))
            {
                continue;
            }

            var tab = CreateTab();
            tab.Title = PathHelper.GetDisplayName(session.Path);
            tab.IsLocked = session.IsLocked;
            tab.PendingPath = session.Path;
            Tabs.Add(tab);
            result[i] = (tab, session.Path);
        }

        return result;
    }

    public async Task RestoreSessionAsync(IReadOnlyList<TabSessionState> sessions, int activeIndex)
    {
        var entries = RecreateTabs(sessions).OfType<(ExplorerTabViewModel Tab, string Path)>().ToList();
        if (entries.Count == 0)
        {
            await OpenNewTabAsync(_fileSystemService.GetDefaultStartPath(), isLocked: false, selectTab: true);
            return;
        }

        SelectedTab = Tabs[Math.Clamp(activeIndex, 0, Tabs.Count - 1)];

        // Start navigating the active tab first, then load the rest concurrently.
        await Task.WhenAll(entries
            .OrderByDescending(e => ReferenceEquals(e.Tab, SelectedTab))
            .Select(e => e.Tab.NavigateAsync(e.Path))
            .ToList());
    }

    public void SwapStateWith(ExplorerPaneViewModel other)
    {
        if (ReferenceEquals(this, other))
        {
            return;
        }

        var mine = SelectedTab;
        var theirs = other.SelectedTab;

        // Both let go first, so neither view detaches from a tab the other has just taken.
        SelectedTab = null;
        other.SelectedTab = null;
        SelectedTab = theirs;
        other.SelectedTab = mine;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsTabs)
        {
            _tabs.Dispose();
        }
    }

    private ExplorerTabViewModel CreateTab() =>
        new(_fileSystemService, _shellIconService, _logger, _uiDispatch, _directorySortService)
        {
            ShowHiddenFiles = ShowHiddenFiles,
            ViewMode = DefaultViewMode,
            CutItems = _cutItems
        };
}
