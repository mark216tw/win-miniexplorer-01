using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.MiniExplorer.ViewModels;

/// <summary>The one tab list all panes share. Each pane shows a different tab from it.</summary>
public sealed partial class TabCollectionViewModel : ObservableObject, IDisposable
{
    private readonly List<ExplorerPaneViewModel> _panes = [];
    private readonly Stack<string> _recentlyClosedPaths = new();
    private bool _disposed;

    public ObservableCollection<ExplorerTabViewModel> Items { get; } = [];

    [ObservableProperty]
    public partial bool CanReopenClosedTab { get; set; }

    public int ShownCount => _panes.Count(p => p.SelectedTab is not null);

    public void Attach(ExplorerPaneViewModel pane) => _panes.Add(pane);

    public ExplorerPaneViewModel? FindPaneShowing(ExplorerTabViewModel tab) =>
        _panes.FirstOrDefault(p => ReferenceEquals(p.SelectedTab, tab));

    public void ReleaseAllPanes()
    {
        foreach (var pane in _panes)
        {
            pane.SelectedTab = null;
        }
    }

    public void RememberClosedPath(string path)
    {
        _recentlyClosedPaths.Push(path);
        CanReopenClosedTab = true;
    }

    public string? TakeClosedPath()
    {
        if (!_recentlyClosedPaths.TryPop(out var path))
        {
            return null;
        }

        CanReopenClosedTab = _recentlyClosedPaths.Count > 0;
        return path;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var tab in Items)
        {
            tab.Dispose();
        }
    }
}
