using System.ComponentModel;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace Com.MiniExplorer.Views.Controls;

public sealed partial class ExplorerPaneControl : UserControl
{
    public static readonly DependencyProperty PaneProperty = DependencyProperty.Register(
        nameof(Pane),
        typeof(ExplorerPaneViewModel),
        typeof(ExplorerPaneControl),
        new PropertyMetadata(null, OnPaneChanged));

    public static readonly DependencyProperty IsMultiPaneActiveProperty = DependencyProperty.Register(
        nameof(IsMultiPaneActive),
        typeof(bool),
        typeof(ExplorerPaneControl),
        new PropertyMetadata(false, OnMultiPaneActiveChanged));

    public static readonly DependencyProperty ColumnLayoutProperty = DependencyProperty.Register(
        nameof(ColumnLayout),
        typeof(ColumnLayoutViewModel),
        typeof(ExplorerPaneControl),
        new PropertyMetadata(null, OnColumnLayoutChanged));

    private const double ColumnDragThreshold = 6.0;
    private const double SelectionDragThreshold = 6.0;
    private const double AutoScrollEdgeMargin = 24.0;
    private const double AutoScrollMaxStep = 28.0;
    private const int DefaultDoubleClickTimeMs = 500;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    private readonly ColumnLayoutViewModel _rowColumnLayout = new();
    private ExplorerTabViewModel? _observedTab;

    private double _dragStartColumnWidth;
    private FileSortColumn? _pendingDragColumn;
    private FileSortColumn? _activeDragColumn;
    private ButtonBase? _pendingDragSourceButton;
    private bool _hasHeaderPointerCapture;
    private double _columnDragStartX;
    private uint _columnDragPointerId;
    private int _columnDropTargetIndex = -1;
    private bool _suppressNextSortClick;

    private bool _isSelectionDragPending;
    private bool _isSelectionDragging;
    private bool _hasSelectionPointerCapture;
    private bool _suppressNextEmptyTap;
    private uint _selectionDragPointerId;
    private ListViewBase? _selectionDragListView;
    private ScrollViewer? _selectionDragScrollViewer;
    private Point _selectionDragStartContentPoint;
    private Point _selectionDragLatestViewportPoint;
    private bool _selectionDragCtrlHeld;
    private bool _selectionDragShiftHeld;
    private readonly HashSet<FileSystemItem> _selectionDragInitialItems = [];
    private readonly Dictionary<FileSystemItem, Rect> _selectionDragItemBounds = [];
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _selectionAutoScrollTimer;

    private FileSystemItem? _pendingRenameItem;
    private FileSystemItem? _armedRenameCandidate;
    private Point _armedRenamePointerPos;
    private uint _armedRenamePointerId;
    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _inlineRenameTimer;
    private FileSystemItem? _inlineRenamingItem;
    private ScrollViewer? _inlineRenameScrollViewer;
    private bool _isCommittingInlineRename;
    private bool _suppressInlineRenameLostFocus;

    public ExplorerPaneControl()
    {
        Resources["PaneColumnLayout"] = _rowColumnLayout;
        InitializeComponent();
        AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPanePointerPressed), handledEventsToo: true);
        HeaderColumnsPanel.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnHeaderPointerPressed), handledEventsToo: true);
        HeaderColumnsPanel.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnHeaderPointerMoved), handledEventsToo: true);
        HeaderColumnsPanel.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(OnHeaderPointerReleased), handledEventsToo: true);
        HeaderColumnsPanel.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(OnHeaderPointerCaptureLost), handledEventsToo: true);
        FileListArea.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnFileListAreaPointerPressed), handledEventsToo: true);
        FileListArea.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler(OnFileListAreaPointerMoved), handledEventsToo: true);
        FileListArea.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler(OnFileListAreaPointerReleased), handledEventsToo: true);
        FileListArea.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler(OnFileListAreaPointerCaptureLost), handledEventsToo: true);
        Unloaded += (_, _) =>
        {
            CancelPendingInlineRename();
            CancelInlineRename();
            EndSelectionDrag(pointer: null);
        };
        GotFocus += OnPaneGotFocus;
        Loaded += (_, _) =>
        {
            ApplyColumnOrder();
            UpdateSortIndicators();
            UpdateActiveBorder();
        };
        ActualThemeChanged += (_, _) =>
        {
            UpdateSortIndicators();
            UpdateActiveBorder();
        };
    }

    public ExplorerPaneViewModel? Pane
    {
        get => (ExplorerPaneViewModel?)GetValue(PaneProperty);
        set => SetValue(PaneProperty, value);
    }

    public bool IsMultiPaneActive
    {
        get => (bool)GetValue(IsMultiPaneActiveProperty);
        set => SetValue(IsMultiPaneActiveProperty, value);
    }

    public ColumnLayoutViewModel? ColumnLayout
    {
        get => (ColumnLayoutViewModel?)GetValue(ColumnLayoutProperty);
        set => SetValue(ColumnLayoutProperty, value);
    }

    public event EventHandler<ExplorerPaneViewModel>? PaneActivated;
    public event EventHandler<ExplorerPaneViewModel>? ClosePaneRequested;
    public event EventHandler? SelectionOrNavigationChanged;
    public event EventHandler<FileSystemItem>? OpenItemRequested;
    public event EventHandler<string>? RunAsAdminRequested;
    public event EventHandler<string>? OpenWithRequested;
    public event EventHandler<string>? OpenInNewTabRequested;
    public event EventHandler<string>? OpenInOtherPaneRequested;
    public event EventHandler<string>? PinBookmarkRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? CopyRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? CutRequested;
    public event EventHandler? PasteRequested;
    public event EventHandler<string>? PasteIntoFolderRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? DuplicateRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? CopyToFolderRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? MoveToFolderRequested;
    public event EventHandler<IReadOnlyList<string>>? CopyPathRequested;
    public event EventHandler<IReadOnlyList<string>>? CopyNameRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? CopyToOtherPaneRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? MoveToOtherPaneRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? CompressToZipRequested;
    public event EventHandler<FileSystemItem>? ExtractZipHereRequested;
    public event EventHandler<FileSystemItem>? ExtractZipToFolderRequested;
    public event EventHandler<FileSystemItem>? RenameRequested;
    public event EventHandler<(IReadOnlyList<FileSystemItem> Items, bool Permanent)>? DeleteRequested;
    public event EventHandler? NewFolderRequested;
    public event EventHandler? NewFileRequested;
    public event EventHandler<string>? NewQuickFileRequested;
    public event EventHandler? ToggleHiddenFilesRequested;
    public event EventHandler<string>? OpenInExplorerRequested;
    public event EventHandler<string>? OpenInTerminalRequested;
    public event EventHandler<IReadOnlyList<string>>? SystemContextMenuRequested;
    public event EventHandler<string>? SystemBackgroundContextMenuRequested;
    public event EventHandler<string>? ShowPropertiesRequested;
    public event EventHandler<(IReadOnlyList<string> Paths, string Destination, bool IsMove)>? FilesDropped;
    public event EventHandler? ColumnWidthsChanged;

    public Func<IReadOnlyList<FileSystemItem>, (IShellContextMenuSession? Session, IReadOnlyList<ShellMenuItemInfo> MatchedItems, IntPtr OwnerHwnd)>? FirstLevelSystemMenuProvider { get; set; }

    public Func<FileSystemItem, string, Task<bool>>? InlineRenameHandler { get; set; }

    /// <summary>What Ctrl+Z would undo, or null when there is nothing.</summary>
    public Func<string?>? UndoDescriptionProvider { get; set; }

    public event EventHandler? UndoRequested;

    public IReadOnlyList<FileSystemItem> GetSelectedItems()
    {
        var activeView = GetActiveListViewBase();
        return activeView.SelectedItems.OfType<FileSystemItem>().ToList();
    }

    public void SelectAll()
    {
        GetActiveListViewBase().SelectAll();
    }

    public void InvertSelection()
    {
        var listView = GetActiveListViewBase();
        if (Pane?.SelectedTab is null)
        {
            return;
        }

        var currentlySelected = new HashSet<FileSystemItem>(listView.SelectedItems.OfType<FileSystemItem>());
        listView.SelectedItems.Clear();
        foreach (var item in Pane.SelectedTab.Items)
        {
            if (!currentlySelected.Contains(item))
            {
                listView.SelectedItems.Add(item);
            }
        }
    }

    public void FocusFileList()
    {
        GetActiveListViewBase().Focus(FocusState.Programmatic);
    }

    private void OnFilterBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Escape)
        {
            if (Pane?.SelectedTab is not null && !string.IsNullOrEmpty(Pane.SelectedTab.FilterText))
            {
                Pane.SelectedTab.FilterText = string.Empty;
            }

            FocusFileList();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Enter)
        {
            FocusFileList();
            e.Handled = true;
        }
    }

    private void OnClearFilterClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.SelectedTab is not null)
        {
            Pane.SelectedTab.FilterText = string.Empty;
        }

        FocusFileList();
    }

    private ListViewBase GetActiveListViewBase()
    {
        return Pane?.SelectedTab?.ViewMode == FileViewMode.Thumbnails
            ? ThumbnailsGridView
            : DetailsListView;
    }

    private static void OnPaneChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (ExplorerPaneControl)d;
        if (e.OldValue is ExplorerPaneViewModel oldPane)
        {
            oldPane.PropertyChanged -= control.OnPanePropertyChanged;
            oldPane.SelectedTabChanged -= control.OnPaneSelectedTabChanged;
        }

        if (e.NewValue is ExplorerPaneViewModel newPane)
        {
            newPane.PropertyChanged += control.OnPanePropertyChanged;
            newPane.SelectedTabChanged += control.OnPaneSelectedTabChanged;
            control.ObserveTab(newPane.SelectedTab);
            control.UpdateActiveBorder();
        }
    }

    private static void OnMultiPaneActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((ExplorerPaneControl)d).UpdateActiveBorder();
    }

    private static void OnColumnLayoutChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (ExplorerPaneControl)d;
        if (e.OldValue is ColumnLayoutViewModel oldLayout)
        {
            oldLayout.PropertyChanged -= control.OnColumnLayoutPropertyChanged;
            oldLayout.ColumnOrderChanged -= control.OnColumnOrderChanged;
            oldLayout.ColumnVisibilityChanged -= control.OnColumnVisibilityChanged;
        }

        if (e.NewValue is ColumnLayoutViewModel newLayout)
        {
            newLayout.PropertyChanged += control.OnColumnLayoutPropertyChanged;
            newLayout.ColumnOrderChanged += control.OnColumnOrderChanged;
            newLayout.ColumnVisibilityChanged += control.OnColumnVisibilityChanged;
            control.SyncRowColumnLayout();
            control.ApplyColumnOrder();
        }
    }

    private void OnColumnLayoutPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ColumnLayout is null)
        {
            return;
        }

        switch (e.PropertyName)
        {
            case nameof(ColumnLayoutViewModel.NameWidth):
                _rowColumnLayout.NameWidth = ColumnLayout.NameWidth;
                break;
            case nameof(ColumnLayoutViewModel.DateModifiedWidth):
                _rowColumnLayout.DateModifiedWidth = ColumnLayout.DateModifiedWidth;
                break;
            case nameof(ColumnLayoutViewModel.TypeWidth):
                _rowColumnLayout.TypeWidth = ColumnLayout.TypeWidth;
                break;
            case nameof(ColumnLayoutViewModel.SizeWidth):
                _rowColumnLayout.SizeWidth = ColumnLayout.SizeWidth;
                break;
        }
    }

    private void OnColumnVisibilityChanged(object? sender, EventArgs e)
    {
        SyncRowColumnLayout();
    }

    private void SyncRowColumnLayout()
    {
        if (ColumnLayout is null)
        {
            return;
        }

        _rowColumnLayout.LoadFrom(ColumnLayout.Export());
    }

    private void OnClosePaneClick(object sender, RoutedEventArgs e)
    {
        if (Pane is not null)
        {
            ClosePaneRequested?.Invoke(this, Pane);
        }
    }

    private void OnColumnOrderChanged(object? sender, EventArgs e)
    {
        SyncRowColumnLayout();
        ApplyColumnOrder();
    }

    private void OnPanePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExplorerPaneViewModel.IsActive))
        {
            UpdateActiveBorder();
        }
    }

    private void OnPaneSelectedTabChanged(object? sender, ExplorerTabViewModel? tab)
    {
        ObserveTab(tab);
        UpdateViewModeVisibility();
        SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ObserveTab(ExplorerTabViewModel? tab)
    {
        if (_observedTab is not null)
        {
            _observedTab.PropertyChanged -= OnObservedTabPropertyChanged;
            _observedTab.ItemsResetting -= OnObservedTabItemsResetting;
            _observedTab.ItemsRemoving -= OnObservedTabItemsRemoving;
            _observedTab.ItemsResetCompleted -= OnObservedTabItemsResetCompleted;
            _observedTab.NavigationCompleted -= OnObservedTabNavigationCompleted;
            _observedTab.RevealRequested -= OnObservedTabRevealRequested;
            _observedTab.ViewStateProvider = null;
        }

        _observedTab = tab;
        if (_observedTab is not null)
        {
            _observedTab.PropertyChanged += OnObservedTabPropertyChanged;
            _observedTab.ItemsResetting += OnObservedTabItemsResetting;
            _observedTab.ItemsRemoving += OnObservedTabItemsRemoving;
            _observedTab.ItemsResetCompleted += OnObservedTabItemsResetCompleted;
            _observedTab.NavigationCompleted += OnObservedTabNavigationCompleted;
            _observedTab.RevealRequested += OnObservedTabRevealRequested;
            _observedTab.ViewStateProvider = CaptureViewState;
        }

        UpdateViewModeVisibility();
        UpdateSortIndicators();
        _typeAhead.Reset();
        _isFilterFocused = false;
        UpdateFilterLayout();
        ApplyPendingReveal();
    }

    private void OnObservedTabItemsResetting(object? sender, EventArgs e)
    {
        CancelPendingInlineRename();
        CancelInlineRename();
        EndSelectionDrag(pointer: null);
        HoldFocusInPane();
        DiagnosticTrace.Record("Pane detach ItemsSource before reset");
        DetailsListView.ItemsSource = null;
        ThumbnailsGridView.ItemsSource = null;
    }

    private void OnObservedTabItemsRemoving(object? sender, IReadOnlyList<FileSystemItem> leaving)
    {
        if (XamlRoot is not null
            && FocusManager.GetFocusedElement(XamlRoot) is Microsoft.UI.Xaml.Controls.Primitives.SelectorItem { Content: FileSystemItem focused }
            && leaving.Contains(focused))
        {
            HoldFocusInPane();
            ReturnFocusToFileList();
        }
    }

    private void OnObservedTabItemsResetCompleted(object? sender, EventArgs e)
    {
        DiagnosticTrace.Record("Pane reattach ItemsSource after reset");
        UpdateViewModeVisibility();
        ReturnFocusToFileList();
    }

    // Removing the focused row would hand focus, and with it the active pane, to the other pane.
    private void HoldFocusInPane()
    {
        if (XamlRoot is null || FocusManager.GetFocusedElement(XamlRoot) is TextBox)
        {
            return;
        }

        var current = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject;
        while (current is not null && !ReferenceEquals(current, this))
        {
            current = VisualTreeHelper.GetParent(current);
        }

        if (current is not null)
        {
            IsTabStop = true;
            Focus(FocusState.Programmatic);
        }
    }

    private void ReturnFocusToFileList()
    {
        if (!IsTabStop)
        {
            return;
        }

        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (ReferenceEquals(FocusManager.GetFocusedElement(XamlRoot), this))
            {
                // An empty folder has no row to take it; the pane keeps the focus then.
                if (!GetActiveListViewBase().Focus(FocusState.Programmatic))
                {
                    return;
                }
            }

            IsTabStop = false;
        });
    }

    private void OnObservedTabPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ExplorerTabViewModel.ViewMode))
        {
            UpdateViewModeVisibility();
        }
        else if (e.PropertyName is nameof(ExplorerTabViewModel.SortColumn) or nameof(ExplorerTabViewModel.SortDirection))
        {
            UpdateSortIndicators();
        }
        else if (e.PropertyName == nameof(ExplorerTabViewModel.FilterText))
        {
            UpdateFilterLayout();
        }
    }

    private void OnObservedTabNavigationCompleted(object? sender, EventArgs e)
    {
        UpdateViewModeVisibility();
        SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateViewModeVisibility()
    {
        CancelPendingInlineRename();
        CancelInlineRename();
        EndSelectionDrag(pointer: null);
        var tab = Pane?.SelectedTab;
        var isThumbnails = tab?.ViewMode == FileViewMode.Thumbnails;
        DetailsHeaderGrid.Visibility = isThumbnails ? Visibility.Collapsed : Visibility.Visible;
        DetailsListView.Visibility = isThumbnails ? Visibility.Collapsed : Visibility.Visible;
        ThumbnailsGridView.Visibility = isThumbnails ? Visibility.Visible : Visibility.Collapsed;

        // Bind ItemsSource only on the active view to avoid hidden GridView/ListView layout churn.
        if (isThumbnails)
        {
            DetailsListView.ItemsSource = null;
            if (!ReferenceEquals(ThumbnailsGridView.ItemsSource, tab?.Items))
            {
                ThumbnailsGridView.ItemsSource = tab?.Items;
            }
        }
        else
        {
            ThumbnailsGridView.ItemsSource = null;
            if (!ReferenceEquals(DetailsListView.ItemsSource, tab?.Items))
            {
                DetailsListView.ItemsSource = tab?.Items;
            }
        }
    }

    private void UpdateActiveBorder()
    {
        var highlight = IsMultiPaneActive && Pane?.IsActive == true;
        var brushKey = highlight ? "AppActivePaneBorderBrush" : "AppBorderBrush";
        var brush = GetThemeBrush(brushKey);
        if (brush is not null)
        {
            PaneBorder.BorderBrush = brush;
        }

        PaneBorder.BorderThickness = new Thickness(1);
    }

    private void OnPanePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (Pane is not null)
        {
            PaneActivated?.Invoke(this, Pane);
        }
    }

    private void OnPaneGotFocus(object sender, RoutedEventArgs e)
    {
        if (Pane is not null)
        {
            PaneActivated?.Invoke(this, Pane);
        }
    }

    private async void OnAddTabButtonClick(TabView sender, object args)
    {
        if (Pane is not null)
        {
            var pane = Pane;
            PaneActivated?.Invoke(this, pane);
            await RunSafeAsync(() => pane.OpenNewTabAsync(), "新增頁籤");
        }
    }

    private void OnTabCloseRequested(TabView sender, TabViewTabCloseRequestedEventArgs args)
    {
        if (Pane is not null && args.Item is ExplorerTabViewModel tab)
        {
            Pane.CloseTab(tab);
        }
    }

    private void OnTabSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Pane is not null)
        {
            PaneActivated?.Invoke(this, Pane);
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
        if (Pane is not null && sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            var pane = Pane;
            await RunSafeAsync(() => pane.DuplicateTabAsync(tab), "複製頁籤");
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
        if (Pane is not null && sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            Pane.CloseOtherTabs(tab);
        }
    }

    private void OnCloseTabMenuClick(object sender, RoutedEventArgs e)
    {
        if (Pane is not null && sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            Pane.CloseTab(tab);
        }
    }

    private async void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.SelectedTab is { } tab)
        {
            await RunSafeAsync(() => tab.GoBackAsync(), "返回上一頁");
        }
    }

    private async void OnForwardClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.SelectedTab is { } tab)
        {
            await RunSafeAsync(() => tab.GoForwardAsync(), "前進下一頁");
        }
    }

    private async void OnUpClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.SelectedTab is { } tab)
        {
            await RunSafeAsync(() => tab.GoUpAsync(), "前往上一層");
        }
    }

    private Storyboard? _refreshStoryboard;

    public async Task RefreshAsync()
    {
        if (Pane?.SelectedTab is not { } tab)
        {
            return;
        }

        PlayRefreshAnimation();
        await RunSafeAsync(() => tab.RefreshAsync(), "重新整理");
    }

    private void PlayRefreshAnimation()
    {
        _refreshStoryboard?.Stop();

        var spin = new DoubleAnimation
        {
            From = 0,
            To = 360,
            Duration = TimeSpan.FromMilliseconds(360),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(spin, RefreshIconRotate);
        Storyboard.SetTargetProperty(spin, nameof(RotateTransform.Angle));

        var pulse = new DoubleAnimation
        {
            From = 0.45,
            To = 1.0,
            Duration = TimeSpan.FromMilliseconds(220),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
        };
        Storyboard.SetTarget(pulse, FileListArea);
        Storyboard.SetTargetProperty(pulse, nameof(UIElement.Opacity));

        var storyboard = new Storyboard();
        storyboard.Children.Add(spin);
        storyboard.Children.Add(pulse);
        _refreshStoryboard = storyboard;
        storyboard.Begin();
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        await RefreshAsync();
    }

    private void OnBreadcrumbContainerPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.OriginalSource is Border || e.OriginalSource is Grid)
        {
            FocusAddressBar();
        }
    }

    private async void OnBreadcrumbItemClicked(BreadcrumbBar sender, BreadcrumbBarItemClickedEventArgs args)
    {
        if (Pane?.SelectedTab is { } tab && args.Item is BreadcrumbSegment segment)
        {
            await RunSafeAsync(() => tab.NavigateAsync(segment.FullPath), "切換路徑");
        }
    }

    private static async Task RunSafeAsync(Func<Task> action, string operationName)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DiagnosticTrace.Record($"{operationName} 失敗：{ex.Message}");
        }
    }
}
