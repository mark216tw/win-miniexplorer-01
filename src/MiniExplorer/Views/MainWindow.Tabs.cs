using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace Com.MiniExplorer.Views;

// The tab strip shared by all panes: it selects what the active pane shows.
public sealed partial class MainWindow
{
    private static readonly TimeSpan TabHoverDelay = TimeSpan.FromMilliseconds(600);

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _tabHoverTimer;
    private ExplorerTabViewModel? _hoveredTab;
    private bool _isDraggingTab;

    private void InitializeTabStrip()
    {
        SharedTabView.TabItemsSource = ViewModel.Tabs.Items;
        foreach (var pane in new[] { ViewModel.LeftPane, ViewModel.RightPane, ViewModel.ThirdPane })
        {
            pane.SelectedTabChanged += (_, _) => SyncTabStripSelection();
        }

        ViewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.ActivePane))
            {
                SyncTabStripSelection();
            }
        };
        SyncTabStripSelection();
    }

    private void SyncTabStripSelection()
    {
        // A pane has no tab for a moment while two panes trade places.
        if (!_isDraggingTab && ViewModel.ActiveTab is { } tab && !ReferenceEquals(SharedTabView.SelectedItem, tab))
        {
            SharedTabView.SelectedItem = tab;
        }
    }

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        // Reordering removes and re-inserts the dragged tab, which moves the selection around by itself.
        if (!_isDraggingTab && SharedTabView.SelectedItem is ExplorerTabViewModel tab)
        {
            ViewModel.ActivePane.ShowTab(tab);
        }
    }

    private void OnTabDragStarting(TabView sender, TabViewTabDragStartingEventArgs args)
    {
        _isDraggingTab = true;
        args.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void OnTabDragCompleted(TabView sender, TabViewTabDragCompletedEventArgs args)
    {
        _isDraggingTab = false;
        DispatcherQueue.TryEnqueue(async () =>
        {
            SyncTabStripSelection();
            await ViewModel.SaveSettingsAsync();
        });
    }

    private void OnTabStripMenuOpening(object sender, object e)
    {
        if (sender is MenuFlyout { Items: [MenuFlyoutItem reopen] })
        {
            reopen.IsEnabled = ViewModel.Tabs.CanReopenClosedTab;
        }
    }

    private async void OnAddTabButtonClick(TabView sender, object args)
    {
        await RunSafeAsync(() => ViewModel.ActivePane.OpenNewTabAsync(), "新增頁籤");
    }

    private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (args.Item is ExplorerTabViewModel tab)
        {
            ViewModel.ActivePane.CloseTab(tab);
        }
    }

    private async void OnTabItemDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        var current = e.OriginalSource as DependencyObject;
        while (current is not null && !ReferenceEquals(current, sender))
        {
            if (current is ButtonBase)
            {
                return;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        if (sender is TabViewItem { Tag: ExplorerTabViewModel { CanGoUp: true } tab })
        {
            e.Handled = true;
            await RunSafeAsync(() => tab.GoUpAsync(), "前往上一層");
        }
    }

    private async void OnDuplicateTabMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            await RunSafeAsync(() => ViewModel.ActivePane.DuplicateTabAsync(tab), "複製頁籤");
        }
    }

    private void OnToggleLockTabMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            tab.ToggleLock();
        }
    }

    private void OnCloseOtherTabsMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            ViewModel.ActivePane.CloseOtherTabs(tab);
        }
    }

    private void OnCloseTabMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            ViewModel.ActivePane.CloseTab(tab);
        }
    }

    // Holding files over a tab opens it in the active pane, so they can be dropped further in.
    private async void OnTabItemDragEnter(object sender, DragEventArgs e)
    {
        if (!FileDragDrop.HasFiles(e) || sender is not FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            return;
        }

        _hoveredTab = tab;
        if (_tabHoverTimer is null)
        {
            _tabHoverTimer = DispatcherQueue.CreateTimer();
            _tabHoverTimer.IsRepeating = false;
            _tabHoverTimer.Interval = TabHoverDelay;
            _tabHoverTimer.Tick += (_, _) => ViewModel.ActivePane.ShowTab(_hoveredTab);
        }

        _tabHoverTimer.Stop();
        _tabHoverTimer.Start();
        await RunSafeAsync(() => FileDragDrop.ReadExternalPathsAsync(e), "讀取拖曳項目");
    }

    private void OnTabItemDragLeave(object sender, DragEventArgs e) => _tabHoverTimer?.Stop();

    private void OnTabItemDragOver(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            FileDragDrop.Over(e, tab.CurrentPath);
        }
    }

    private async void OnTabItemDrop(object sender, DragEventArgs e)
    {
        _tabHoverTimer?.Stop();
        if (sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            await DropOnFolderAsync(e, tab.CurrentPath);
        }
    }
}
