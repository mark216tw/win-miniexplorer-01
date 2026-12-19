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
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Storage;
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

    public ExplorerPaneControl()
    {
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
        Unloaded += (_, _) => EndSelectionDrag(pointer: null);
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

    public void FocusAddressBar()
    {
        if (Pane?.SelectedTab is null)
        {
            return;
        }

        BreadcrumbContainer.Visibility = Visibility.Collapsed;
        PathEditBox.Visibility = Visibility.Visible;
        PathEditBox.Text = Pane.SelectedTab.CurrentPath;
        PathEditBox.Focus(FocusState.Programmatic);
        PathEditBox.SelectAll();
    }

    public void FocusFilterBox()
    {
        FilterBox.Focus(FocusState.Programmatic);
        FilterBox.SelectAll();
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
            oldLayout.ColumnOrderChanged -= control.OnColumnOrderChanged;
        }

        if (e.NewValue is ColumnLayoutViewModel newLayout)
        {
            newLayout.ColumnOrderChanged += control.OnColumnOrderChanged;
            control.ApplyColumnOrder();
        }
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
            _observedTab.ItemsResetCompleted -= OnObservedTabItemsResetCompleted;
            _observedTab.NavigationCompleted -= OnObservedTabNavigationCompleted;
        }

        _observedTab = tab;
        if (_observedTab is not null)
        {
            _observedTab.PropertyChanged += OnObservedTabPropertyChanged;
            _observedTab.ItemsResetting += OnObservedTabItemsResetting;
            _observedTab.ItemsResetCompleted += OnObservedTabItemsResetCompleted;
            _observedTab.NavigationCompleted += OnObservedTabNavigationCompleted;
        }

        UpdateViewModeVisibility();
        UpdateSortIndicators();
    }

    private void OnObservedTabItemsResetting(object? sender, EventArgs e)
    {
        EndSelectionDrag(pointer: null);
        DiagnosticTrace.Record("Pane detach ItemsSource before reset");
        DetailsListView.ItemsSource = null;
        ThumbnailsGridView.ItemsSource = null;
    }

    private void OnObservedTabItemsResetCompleted(object? sender, EventArgs e)
    {
        DiagnosticTrace.Record("Pane reattach ItemsSource after reset");
        UpdateViewModeVisibility();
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
    }

    private void OnObservedTabNavigationCompleted(object? sender, EventArgs e)
    {
        UpdateViewModeVisibility();
        SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateViewModeVisibility()
    {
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
            PaneActivated?.Invoke(this, Pane);
            await Pane.OpenNewTabAsync();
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
            await tab.GoUpAsync();
        }
    }

    private async void OnDuplicateTabMenuClick(object sender, RoutedEventArgs e)
    {
        if (Pane is not null && sender is FrameworkElement { Tag: ExplorerTabViewModel tab })
        {
            await Pane.DuplicateTabAsync(tab);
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
        if (Pane?.SelectedTab is not null)
        {
            await Pane.SelectedTab.GoBackAsync();
        }
    }

    private async void OnForwardClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.SelectedTab is not null)
        {
            await Pane.SelectedTab.GoForwardAsync();
        }
    }

    private async void OnUpClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.SelectedTab is not null)
        {
            await Pane.SelectedTab.GoUpAsync();
        }
    }

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.SelectedTab is not null)
        {
            await Pane.SelectedTab.RefreshAsync();
        }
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
        if (Pane?.SelectedTab is not null && args.Item is BreadcrumbSegment segment)
        {
            await Pane.SelectedTab.NavigateAsync(segment.FullPath);
        }
    }

    private async void OnPathEditBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && Pane?.SelectedTab is not null)
        {
            var path = PathEditBox.Text;
            HidePathEditBox();
            await Pane.SelectedTab.NavigateAsync(path);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            HidePathEditBox();
            e.Handled = true;
        }
    }

    private void OnPathEditBoxLostFocus(object sender, RoutedEventArgs e)
    {
        HidePathEditBox();
    }

    private void HidePathEditBox()
    {
        PathEditBox.Visibility = Visibility.Collapsed;
        BreadcrumbContainer.Visibility = Visibility.Visible;
    }

    private void OnSortNameClick(object sender, RoutedEventArgs e) => HandleSortClick(FileSortColumn.Name);
    private void OnSortDateClick(object sender, RoutedEventArgs e) => HandleSortClick(FileSortColumn.DateModified);
    private void OnSortTypeClick(object sender, RoutedEventArgs e) => HandleSortClick(FileSortColumn.Type);
    private void OnSortSizeClick(object sender, RoutedEventArgs e) => HandleSortClick(FileSortColumn.Size);

    private void HandleSortClick(FileSortColumn column)
    {
        if (_suppressNextSortClick)
        {
            _suppressNextSortClick = false;
            return;
        }

        Pane?.SelectedTab?.SortBy(column);
    }

    private void UpdateSortIndicators()
    {
        var tab = Pane?.SelectedTab;
        var activeColumn = tab?.SortColumn ?? FileSortColumn.Name;
        var direction = tab?.SortDirection ?? FileSortDirection.None;

        ApplySortIndicator(
            FileSortColumn.Name,
            "名稱",
            activeColumn,
            direction,
            NameSortButton,
            NameColumnText,
            NameSortIcon);
        ApplySortIndicator(
            FileSortColumn.DateModified,
            "修改日期",
            activeColumn,
            direction,
            DateSortButton,
            DateColumnText,
            DateSortIcon);
        ApplySortIndicator(
            FileSortColumn.Type,
            "類型",
            activeColumn,
            direction,
            TypeSortButton,
            TypeColumnText,
            TypeSortIcon);
        ApplySortIndicator(
            FileSortColumn.Size,
            "大小",
            activeColumn,
            direction,
            SizeSortButton,
            SizeColumnText,
            SizeSortIcon);
    }

    private void ApplySortIndicator(
        FileSortColumn column,
        string label,
        FileSortColumn activeColumn,
        FileSortDirection direction,
        Button button,
        TextBlock titleText,
        FontIcon sortIcon)
    {
        var isActive = direction != FileSortDirection.None && activeColumn == column;
        var accentBrush = GetThemeBrush("AppAccentBrush");
        var secondaryBrush = GetThemeBrush("AppTextSecondaryBrush");

        if (isActive)
        {
            var isAscending = direction == FileSortDirection.Ascending;
            titleText.FontWeight = FontWeights.Bold;
            if (accentBrush is not null)
            {
                titleText.Foreground = accentBrush;
                sortIcon.Foreground = accentBrush;
            }

            sortIcon.Glyph = isAscending ? "\uE70E" : "\uE70D";
            sortIcon.Opacity = 1.0;

            var tooltip = isAscending
                ? $"{label} — 目前排序：升冪（目錄優先；點擊切換為降冪）"
                : $"{label} — 目前排序：降冪（檔案優先；點擊取消排序）";
            ToolTipService.SetToolTip(button, tooltip);
        }
        else
        {
            titleText.FontWeight = FontWeights.SemiBold;
            if (secondaryBrush is not null)
            {
                titleText.Foreground = secondaryBrush;
                sortIcon.Foreground = secondaryBrush;
            }

            sortIcon.Glyph = "\uE8CB";
            sortIcon.Opacity = 0.35;

            ToolTipService.SetToolTip(button, $"{label} — 未排序（點擊以升冪排序）");
        }
    }

    private Brush? GetThemeBrush(string key)
    {
        var themeKey = ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        var merged = Application.Current.Resources.MergedDictionaries;
        for (var i = merged.Count - 1; i >= 0; i--)
        {
            if (merged[i].ThemeDictionaries.TryGetValue(themeKey, out var tdObj)
                && tdObj is ResourceDictionary themeDict
                && themeDict.TryGetValue(key, out var res)
                && res is Brush themedBrush)
            {
                return themedBrush;
            }
        }

        return Application.Current.Resources.TryGetValue(key, out var obj) && obj is Brush brush
            ? brush
            : null;
    }

    private void OnNameColumnResizeStarted(object? sender, EventArgs e)
    {
        _dragStartColumnWidth = ColumnLayout?.NameWidth ?? 280;
    }

    private void OnNameColumnResizeDelta(object? sender, double totalDelta)
    {
        if (ColumnLayout is not null)
        {
            ColumnLayout.NameWidth = Math.Round(Math.Clamp(
                _dragStartColumnWidth + totalDelta,
                ColumnLayoutViewModel.MinNameWidth,
                ColumnLayoutViewModel.MaxNameWidth));
        }
    }

    private void OnDateColumnResizeStarted(object? sender, EventArgs e)
    {
        _dragStartColumnWidth = ColumnLayout?.DateModifiedWidth ?? 132;
    }

    private void OnDateColumnResizeDelta(object? sender, double totalDelta)
    {
        if (ColumnLayout is not null)
        {
            ColumnLayout.DateModifiedWidth = Math.Round(Math.Clamp(
                _dragStartColumnWidth + totalDelta,
                ColumnLayoutViewModel.MinDateModifiedWidth,
                ColumnLayoutViewModel.MaxDateModifiedWidth));
        }
    }

    private void OnTypeColumnResizeStarted(object? sender, EventArgs e)
    {
        _dragStartColumnWidth = ColumnLayout?.TypeWidth ?? 108;
    }

    private void OnTypeColumnResizeDelta(object? sender, double totalDelta)
    {
        if (ColumnLayout is not null)
        {
            ColumnLayout.TypeWidth = Math.Round(Math.Clamp(
                _dragStartColumnWidth + totalDelta,
                ColumnLayoutViewModel.MinTypeWidth,
                ColumnLayoutViewModel.MaxTypeWidth));
        }
    }

    private void OnSizeColumnResizeStarted(object? sender, EventArgs e)
    {
        _dragStartColumnWidth = ColumnLayout?.SizeWidth ?? 88;
    }

    private void OnSizeColumnResizeDelta(object? sender, double totalDelta)
    {
        if (ColumnLayout is not null)
        {
            ColumnLayout.SizeWidth = Math.Round(Math.Clamp(
                _dragStartColumnWidth + totalDelta,
                ColumnLayoutViewModel.MinSizeWidth,
                ColumnLayoutViewModel.MaxSizeWidth));
        }
    }

    private void OnDetailsHeaderRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (ColumnLayout is null)
        {
            return;
        }

        e.Handled = true;
        var flyout = new MenuFlyout();

        var columns = new (FileSortColumn Column, string Label)[]
        {
            (FileSortColumn.Name, "名稱"),
            (FileSortColumn.DateModified, "修改日期"),
            (FileSortColumn.Type, "類型"),
            (FileSortColumn.Size, "大小")
        };

        foreach (var (column, label) in columns)
        {
            var isLocked = column == FileSortColumn.Name;
            var item = new ToggleMenuFlyoutItem
            {
                Text = isLocked ? $"{label}（固定顯示）" : label,
                IsChecked = ColumnLayout.IsColumnVisible(column),
                IsEnabled = !isLocked
            };
            if (!isLocked)
            {
                item.Click += (_, _) =>
                {
                    if (ColumnLayout.SetColumnVisible(column, item.IsChecked))
                    {
                        ColumnWidthsChanged?.Invoke(this, EventArgs.Empty);
                    }
                };
            }

            flyout.Items.Add(item);
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        var showAllItem = new MenuFlyoutItem
        {
            Text = "顯示所有欄位",
            IsEnabled = ColumnLayout.HiddenColumns.Count > 0
        };
        showAllItem.Click += (_, _) =>
        {
            if (ColumnLayout.ShowAllColumns())
            {
                ColumnWidthsChanged?.Invoke(this, EventArgs.Empty);
            }
        };
        flyout.Items.Add(showAllItem);

        flyout.ShowAt(DetailsHeaderGrid, e.GetPosition(DetailsHeaderGrid));
    }

    private void OnColumnResizeCompleted(object? sender, EventArgs e)
    {
        ColumnWidthsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void ApplyColumnOrder()
    {
        if (ColumnLayout is null)
        {
            return;
        }

        var order = ColumnLayout.ColumnOrder;
        ReorderChildrenByColumnTag(HeaderColumnsPanel, order);

        var itemCount = DetailsListView.Items.Count;
        for (var i = 0; i < itemCount; i++)
        {
            if (DetailsListView.ContainerFromIndex(i) is ListViewItem { ContentTemplateRoot: StackPanel rowPanel })
            {
                ReorderChildrenByColumnTag(rowPanel, order);
            }
        }
    }

    private void OnDetailsListViewContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        if (args.InRecycleQueue || ColumnLayout is null)
        {
            return;
        }

        if (args.ItemContainer?.ContentTemplateRoot is StackPanel rowPanel)
        {
            ReorderChildrenByColumnTag(rowPanel, ColumnLayout.ColumnOrder);
        }
    }

    private static void ReorderChildrenByColumnTag(StackPanel panel, IReadOnlyList<FileSortColumn> order)
    {
        if (panel.Children.Count != order.Count)
        {
            return;
        }

        var alreadyOrdered = true;
        for (var i = 0; i < order.Count; i++)
        {
            if (!TryGetColumnTag(panel.Children[i], out var tagColumn) || tagColumn != order[i])
            {
                alreadyOrdered = false;
                break;
            }
        }

        if (alreadyOrdered)
        {
            return;
        }

        var map = new Dictionary<FileSortColumn, UIElement>(order.Count);
        foreach (var child in panel.Children)
        {
            if (TryGetColumnTag(child, out var column))
            {
                map[column] = child;
            }
        }

        if (map.Count != order.Count)
        {
            return;
        }

        panel.Children.Clear();
        foreach (var column in order)
        {
            panel.Children.Add(map[column]);
        }
    }

    private static bool TryGetColumnTag(UIElement element, out FileSortColumn column)
    {
        if (element is FrameworkElement fe && fe.Tag is string tag && Enum.TryParse(tag, out column))
        {
            return true;
        }

        column = default;
        return false;
    }

    private void OnHeaderPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var point = e.GetCurrentPoint(HeaderColumnsPanel);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (IsInsideResizeGrip(e.OriginalSource as DependencyObject))
        {
            return;
        }

        if (TryFindHeaderColumn(e.OriginalSource as DependencyObject, out var column))
        {
            _suppressNextSortClick = false;
            _pendingDragColumn = column;
            _pendingDragSourceButton = FindAncestorButtonBase(e.OriginalSource as DependencyObject);
            _activeDragColumn = null;
            _hasHeaderPointerCapture = false;
            _columnDragStartX = point.Position.X;
            _columnDragPointerId = e.Pointer.PointerId;
            _columnDropTargetIndex = -1;
        }
    }

    private void OnHeaderPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerId != _columnDragPointerId || ColumnLayout is null)
        {
            return;
        }

        if (_pendingDragColumn is null && _activeDragColumn is null)
        {
            return;
        }

        var currentX = e.GetCurrentPoint(HeaderColumnsPanel).Position.X;

        if (_activeDragColumn is null && _pendingDragColumn is { } pending)
        {
            if (Math.Abs(currentX - _columnDragStartX) < ColumnDragThreshold)
            {
                return;
            }

            _activeDragColumn = pending;
            _pendingDragColumn = null;

            // Release the child Button's pointer capture before capturing on HeaderColumnsPanel
            // so the child's PointerCaptureLost does not interfere with our drag session.
            _pendingDragSourceButton?.ReleasePointerCapture(e.Pointer);
            _pendingDragSourceButton = null;
            _hasHeaderPointerCapture = HeaderColumnsPanel.CapturePointer(e.Pointer);

            SetHeaderOpacity(pending, 0.55);
        }

        if (_activeDragColumn is { } dragged)
        {
            UpdateColumnDropIndicator(dragged, currentX);
            e.Handled = true;
        }
    }

    private void OnHeaderPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (e.Pointer.PointerId != _columnDragPointerId)
        {
            return;
        }

        if (_activeDragColumn is { } dragged)
        {
            var targetIndex = _columnDropTargetIndex;
            EndColumnDrag(e.Pointer);
            _suppressNextSortClick = true;
            e.Handled = true;

            if (ColumnLayout is not null && targetIndex >= 0 && ColumnLayout.MoveColumn(dragged, targetIndex))
            {
                ColumnWidthsChanged?.Invoke(this, EventArgs.Empty);
            }

            // Reset suppression on next dispatcher turn in case the Button does not fire Click.
            _ = DispatcherQueue.TryEnqueue(() => _suppressNextSortClick = false);
            return;
        }

        _pendingDragColumn = null;
        _pendingDragSourceButton = null;
    }

    private void OnHeaderPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        // Ignore PointerCaptureLost bubbling from a child header Button when we steal capture.
        if (!ReferenceEquals(e.OriginalSource, HeaderColumnsPanel))
        {
            return;
        }

        if (_activeDragColumn is not null)
        {
            EndColumnDrag(pointer: null);
        }

        _pendingDragColumn = null;
        _pendingDragSourceButton = null;
    }

    private void EndColumnDrag(Pointer? pointer)
    {
        if (_activeDragColumn is { } dragged)
        {
            SetHeaderOpacity(dragged, 1.0);
        }

        var hadCapture = _hasHeaderPointerCapture;
        _hasHeaderPointerCapture = false;
        _activeDragColumn = null;
        _pendingDragColumn = null;
        _pendingDragSourceButton = null;
        _columnDropTargetIndex = -1;
        ColumnDropIndicator.Visibility = Visibility.Collapsed;

        if (hadCapture && pointer is not null)
        {
            HeaderColumnsPanel.ReleasePointerCapture(pointer);
        }
    }

    private void UpdateColumnDropIndicator(FileSortColumn draggedColumn, double pointerX)
    {
        var order = ColumnLayout?.ColumnOrder;
        if (order is null)
        {
            return;
        }

        var sourceIndex = -1;
        for (var i = 0; i < order.Count; i++)
        {
            if (order[i] == draggedColumn)
            {
                sourceIndex = i;
                break;
            }
        }

        if (sourceIndex < 0)
        {
            return;
        }

        var insertSlot = order.Count;
        var indicatorX = 0.0;
        var cumulativeX = 0.0;

        for (var i = 0; i < order.Count; i++)
        {
            if (!ColumnLayout!.IsColumnVisible(order[i]))
            {
                continue;
            }

            var width = ColumnLayout.GetColumnWidth(order[i]);
            if (pointerX < cumulativeX + (width / 2.0))
            {
                insertSlot = i;
                indicatorX = cumulativeX;
                break;
            }

            cumulativeX += width;
            indicatorX = cumulativeX;
        }

        var targetIndex = insertSlot > sourceIndex ? insertSlot - 1 : insertSlot;
        _columnDropTargetIndex = targetIndex;

        if (targetIndex == sourceIndex)
        {
            ColumnDropIndicator.Visibility = Visibility.Collapsed;
            return;
        }

        ColumnDropIndicator.Margin = new Thickness(Math.Max(0, indicatorX - 1), 0, 0, 0);
        ColumnDropIndicator.Visibility = Visibility.Visible;
    }

    private void SetHeaderOpacity(FileSortColumn column, double opacity)
    {
        foreach (var child in HeaderColumnsPanel.Children)
        {
            if (TryGetColumnTag(child, out var tagColumn) && tagColumn == column)
            {
                child.Opacity = opacity;
                break;
            }
        }
    }

    private ButtonBase? FindAncestorButtonBase(DependencyObject? source)
    {
        var current = source;
        while (current is not null && !ReferenceEquals(current, HeaderColumnsPanel))
        {
            if (current is ButtonBase button)
            {
                return button;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return null;
    }

    private bool IsInsideResizeGrip(DependencyObject? source)
    {
        var current = source;
        while (current is not null && !ReferenceEquals(current, HeaderColumnsPanel))
        {
            if (current is ResizeGrip)
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return false;
    }

    private bool TryFindHeaderColumn(DependencyObject? source, out FileSortColumn column)
    {
        var current = source;
        while (current is not null && !ReferenceEquals(current, HeaderColumnsPanel))
        {
            if (current is FrameworkElement fe && TryGetColumnTag(fe, out column))
            {
                return true;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        column = default;
        return false;
    }

    private void OnFileSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Pane?.SelectedTab is null)
        {
            return;
        }

        Pane.SelectedTab.UpdateSelection(GetSelectedItems());
        SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void OnFileListTapped(object sender, TappedRoutedEventArgs e)
    {
        if (_suppressNextEmptyTap)
        {
            _suppressNextEmptyTap = false;
            return;
        }

        if (sender is not ListViewBase listView)
        {
            return;
        }

        var (item, isChrome) = HitTestFileListSource(e.OriginalSource as DependencyObject, listView, e.GetPosition);
        if (item is null && !isChrome && listView.SelectedItems.Count > 0)
        {
            listView.SelectedItems.Clear();
        }
    }

    private void OnFileDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (sender is not ListViewBase listView)
        {
            return;
        }

        var (item, isChrome) = HitTestFileListSource(e.OriginalSource as DependencyObject, listView, e.GetPosition);
        if (isChrome)
        {
            return;
        }

        if (item is not null)
        {
            DiagnosticTrace.Record($"DoubleTap item={item.Name} isDir={item.IsDirectory}");
            e.Handled = true;
            // Defer navigation until after ListView/GridView finishes processing the DoubleTapped gesture.
            var targetItem = item;
            if (!DispatcherQueue.TryEnqueue(() =>
            {
                if (targetItem.IsDirectory && listView.SelectedItems.Count > 0)
                {
                    listView.SelectedItems.Clear();
                }

                OpenItemRequested?.Invoke(this, targetItem);
            }))
            {
                OpenItemRequested?.Invoke(this, targetItem);
            }

            return;
        }

        if (Pane?.SelectedTab is { CanGoUp: true } tab)
        {
            e.Handled = true;
            _ = DispatcherQueue.TryEnqueue(async () =>
            {
                if (listView.SelectedItems.Count > 0)
                {
                    listView.SelectedItems.Clear();
                }

                try
                {
                    await tab.GoUpAsync();
                }
                catch
                {
                }
            });
        }
    }

    private (FileSystemItem? Item, bool IsChrome) HitTestFileListSource(
        DependencyObject? source,
        ListViewBase listView,
        Func<UIElement?, Windows.Foundation.Point> getPosition)
    {
        var current = source;
        while (current is not null)
        {
            if (current is ListViewItem listViewItem)
            {
                if (ReferenceEquals(listView, DetailsListView) && IsRightOfLastColumn(listViewItem, getPosition))
                {
                    return (null, false);
                }

                var content = listViewItem.Content as FileSystemItem
                    ?? listViewItem.DataContext as FileSystemItem;
                return (content, false);
            }

            if (current is GridViewItem gridViewItem)
            {
                var content = gridViewItem.Content as FileSystemItem
                    ?? gridViewItem.DataContext as FileSystemItem;
                return (content, false);
            }

            if (current is ScrollBar or ButtonBase)
            {
                return (null, true);
            }

            if (current is ListViewBase)
            {
                break;
            }

            current = VisualTreeHelper.GetParent(current);
        }

        return (null, false);
    }

    private bool IsRightOfLastColumn(ListViewItem listViewItem, Func<UIElement?, Windows.Foundation.Point> getPosition)
    {
        if (ColumnLayout is null)
        {
            return false;
        }

        // ListViewItem Padding (4) + DataTemplate StackPanel Padding (4) = 8 DIP left offset.
        const double leftContentOffset = 8.0;
        var columnsRightEdge = leftContentOffset + ColumnLayout.NameWidth;
        if (ColumnLayout.IsDateModifiedVisible)
        {
            columnsRightEdge += ColumnLayout.DateModifiedWidth;
        }

        if (ColumnLayout.IsTypeVisible)
        {
            columnsRightEdge += ColumnLayout.TypeWidth;
        }

        if (ColumnLayout.IsSizeVisible)
        {
            columnsRightEdge += ColumnLayout.SizeWidth;
        }

        var position = getPosition(listViewItem);
        return position.X > columnsRightEdge;
    }

    private void OnFileListAreaPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var activeListView = GetActiveListViewBase();
        if (activeListView.Items.Count == 0)
        {
            return;
        }

        var point = e.GetCurrentPoint(activeListView);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        var (item, isChrome) = HitTestFileListSource(
            e.OriginalSource as DependencyObject,
            activeListView,
            relativeTo => e.GetCurrentPoint(relativeTo).Position);
        if (item is not null || isChrome)
        {
            return;
        }

        // Clean up any stale session before starting a new one.
        EndSelectionDrag(pointer: null);

        var scrollViewer = FindDescendant<ScrollViewer>(activeListView);
        var hOffset = scrollViewer?.HorizontalOffset ?? 0.0;
        var vOffset = scrollViewer?.VerticalOffset ?? 0.0;

        _isSelectionDragPending = true;
        _isSelectionDragging = false;
        _suppressNextEmptyTap = false;
        _selectionDragPointerId = e.Pointer.PointerId;
        _selectionDragListView = activeListView;
        _selectionDragScrollViewer = scrollViewer;
        _selectionDragLatestViewportPoint = point.Position;
        _selectionDragStartContentPoint = new Point(point.Position.X + hOffset, point.Position.Y + vOffset);
        _selectionDragCtrlHeld = IsKeyDown(VirtualKey.Control);
        _selectionDragShiftHeld = IsKeyDown(VirtualKey.Shift);
        _selectionDragInitialItems.Clear();
        foreach (var selected in activeListView.SelectedItems.OfType<FileSystemItem>())
        {
            _selectionDragInitialItems.Add(selected);
        }

        _selectionDragItemBounds.Clear();
    }

    private void OnFileListAreaPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if ((!_isSelectionDragPending && !_isSelectionDragging)
            || e.Pointer.PointerId != _selectionDragPointerId
            || _selectionDragListView is null)
        {
            return;
        }

        var listView = _selectionDragListView;
        var currentPoint = e.GetCurrentPoint(listView).Position;
        _selectionDragLatestViewportPoint = currentPoint;

        var hOffset = _selectionDragScrollViewer?.HorizontalOffset ?? 0.0;
        var vOffset = _selectionDragScrollViewer?.VerticalOffset ?? 0.0;
        var currentContentPoint = new Point(currentPoint.X + hOffset, currentPoint.Y + vOffset);

        if (!_isSelectionDragging)
        {
            var dx = currentContentPoint.X - _selectionDragStartContentPoint.X;
            var dy = currentContentPoint.Y - _selectionDragStartContentPoint.Y;
            if (Math.Sqrt((dx * dx) + (dy * dy)) < SelectionDragThreshold)
            {
                return;
            }

            _isSelectionDragPending = false;
            _isSelectionDragging = true;
            _hasSelectionPointerCapture = FileListArea.CapturePointer(e.Pointer);
            SelectionMarqueeBox.Visibility = Visibility.Visible;
            StartSelectionAutoScrollTimer();
        }

        UpdateSelectionMarquee(listView, currentPoint);
        e.Handled = true;
    }

    private void OnFileListAreaPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if ((!_isSelectionDragPending && !_isSelectionDragging)
            || e.Pointer.PointerId != _selectionDragPointerId)
        {
            return;
        }

        if (_isSelectionDragging)
        {
            _suppressNextEmptyTap = true;
            EndSelectionDrag(e.Pointer);
            e.Handled = true;

            // Reset suppression on next dispatcher turn in case Tapped does not fire.
            _ = DispatcherQueue.TryEnqueue(() => _suppressNextEmptyTap = false);
            return;
        }

        _isSelectionDragPending = false;
        _selectionDragListView = null;
        _selectionDragScrollViewer = null;
        _selectionDragInitialItems.Clear();
        _selectionDragItemBounds.Clear();
    }

    private void OnFileListAreaPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        if (!ReferenceEquals(e.OriginalSource, FileListArea))
        {
            return;
        }

        EndSelectionDrag(pointer: null);
    }

    private void EndSelectionDrag(Pointer? pointer)
    {
        StopSelectionAutoScrollTimer();

        var hadCapture = _hasSelectionPointerCapture;
        _hasSelectionPointerCapture = false;
        _isSelectionDragPending = false;
        _isSelectionDragging = false;
        _selectionDragListView = null;
        _selectionDragScrollViewer = null;
        _selectionDragInitialItems.Clear();
        _selectionDragItemBounds.Clear();

        SelectionMarqueeBox.Visibility = Visibility.Collapsed;
        SelectionMarqueeBox.Width = 0;
        SelectionMarqueeBox.Height = 0;

        if (hadCapture && pointer is not null)
        {
            FileListArea.ReleasePointerCapture(pointer);
        }
    }

    private void UpdateSelectionMarquee(ListViewBase listView, Point currentViewportPoint)
    {
        var scrollViewer = _selectionDragScrollViewer;
        var hOffset = scrollViewer?.HorizontalOffset ?? 0.0;
        var vOffset = scrollViewer?.VerticalOffset ?? 0.0;

        var startViewportX = _selectionDragStartContentPoint.X - hOffset;
        var startViewportY = _selectionDragStartContentPoint.Y - vOffset;

        var maxW = Math.Max(0, FileListArea.ActualWidth);
        var maxH = Math.Max(0, FileListArea.ActualHeight);

        var visualLeft = Math.Clamp(Math.Min(startViewportX, currentViewportPoint.X), 0, maxW);
        var visualTop = Math.Clamp(Math.Min(startViewportY, currentViewportPoint.Y), 0, maxH);
        var visualRight = Math.Clamp(Math.Max(startViewportX, currentViewportPoint.X), 0, maxW);
        var visualBottom = Math.Clamp(Math.Max(startViewportY, currentViewportPoint.Y), 0, maxH);

        Canvas.SetLeft(SelectionMarqueeBox, visualLeft);
        Canvas.SetTop(SelectionMarqueeBox, visualTop);
        SelectionMarqueeBox.Width = Math.Max(0, visualRight - visualLeft);
        SelectionMarqueeBox.Height = Math.Max(0, visualBottom - visualTop);

        var currentContentX = currentViewportPoint.X + hOffset;
        var currentContentY = currentViewportPoint.Y + vOffset;
        var contentLeft = Math.Min(_selectionDragStartContentPoint.X, currentContentX);
        var contentTop = Math.Min(_selectionDragStartContentPoint.Y, currentContentY);
        var contentRight = Math.Max(_selectionDragStartContentPoint.X, currentContentX);
        var contentBottom = Math.Max(_selectionDragStartContentPoint.Y, currentContentY);
        var contentRect = new Rect(
            contentLeft,
            contentTop,
            Math.Max(0, contentRight - contentLeft),
            Math.Max(0, contentBottom - contentTop));

        // Refresh content-space bounds for all currently realized containers.
        var itemCount = listView.Items.Count;
        for (var i = 0; i < itemCount; i++)
        {
            if (listView.ContainerFromIndex(i) is SelectorItem container
                && container.Content is FileSystemItem item
                && container.ActualWidth > 0
                && container.ActualHeight > 0)
            {
                try
                {
                    var topLeft = container.TransformToVisual(listView).TransformPoint(new Point(0, 0));
                    _selectionDragItemBounds[item] = new Rect(
                        topLeft.X + hOffset,
                        topLeft.Y + vOffset,
                        container.ActualWidth,
                        container.ActualHeight);
                }
                catch
                {
                }
            }
        }

        var targetSelection = new HashSet<FileSystemItem>();
        foreach (var (item, bounds) in _selectionDragItemBounds)
        {
            if (!RectsIntersect(contentRect, bounds))
            {
                continue;
            }

            if (_selectionDragCtrlHeld)
            {
                if (!_selectionDragInitialItems.Contains(item))
                {
                    targetSelection.Add(item);
                }
            }
            else
            {
                targetSelection.Add(item);
            }
        }

        if (_selectionDragCtrlHeld)
        {
            foreach (var initial in _selectionDragInitialItems)
            {
                if (!_selectionDragItemBounds.TryGetValue(initial, out var bounds) || !RectsIntersect(contentRect, bounds))
                {
                    targetSelection.Add(initial);
                }
            }
        }
        else if (_selectionDragShiftHeld)
        {
            foreach (var initial in _selectionDragInitialItems)
            {
                targetSelection.Add(initial);
            }
        }

        ApplySelectionDiff(listView, targetSelection);
    }

    private static void ApplySelectionDiff(ListViewBase listView, HashSet<FileSystemItem> targetSelection)
    {
        var currentSelected = listView.SelectedItems.OfType<FileSystemItem>().ToList();
        foreach (var existing in currentSelected)
        {
            if (!targetSelection.Contains(existing))
            {
                listView.SelectedItems.Remove(existing);
            }
        }

        var currentlyInList = new HashSet<FileSystemItem>(listView.SelectedItems.OfType<FileSystemItem>());
        foreach (var item in targetSelection)
        {
            if (!currentlyInList.Contains(item))
            {
                listView.SelectedItems.Add(item);
            }
        }
    }

    private static bool RectsIntersect(Rect a, Rect b)
    {
        return a.Left < b.Right && a.Right > b.Left && a.Top < b.Bottom && a.Bottom > b.Top;
    }

    private void StartSelectionAutoScrollTimer()
    {
        if (_selectionAutoScrollTimer is null)
        {
            _selectionAutoScrollTimer = DispatcherQueue.CreateTimer();
            _selectionAutoScrollTimer.Interval = TimeSpan.FromMilliseconds(33);
            _selectionAutoScrollTimer.Tick += OnSelectionAutoScrollTick;
        }

        if (!_selectionAutoScrollTimer.IsRunning)
        {
            _selectionAutoScrollTimer.Start();
        }
    }

    private void StopSelectionAutoScrollTimer()
    {
        if (_selectionAutoScrollTimer is { IsRunning: true })
        {
            _selectionAutoScrollTimer.Stop();
        }
    }

    private void OnSelectionAutoScrollTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        if (!_isSelectionDragging || _selectionDragListView is null || _selectionDragScrollViewer is null)
        {
            StopSelectionAutoScrollTimer();
            return;
        }

        var scrollViewer = _selectionDragScrollViewer;
        var listView = _selectionDragListView;
        var pos = _selectionDragLatestViewportPoint;
        var width = listView.ActualWidth;
        var height = listView.ActualHeight;

        var deltaY = ComputeAutoScrollStep(pos.Y, height);
        var deltaX = ComputeAutoScrollStep(pos.X, width);

        if (deltaX == 0 && deltaY == 0)
        {
            return;
        }

        var targetX = Math.Clamp(scrollViewer.HorizontalOffset + deltaX, 0, scrollViewer.ScrollableWidth);
        var targetY = Math.Clamp(scrollViewer.VerticalOffset + deltaY, 0, scrollViewer.ScrollableHeight);
        if (Math.Abs(targetX - scrollViewer.HorizontalOffset) < 0.5
            && Math.Abs(targetY - scrollViewer.VerticalOffset) < 0.5)
        {
            return;
        }

        scrollViewer.ChangeView(targetX, targetY, null, disableAnimation: true);
        UpdateSelectionMarquee(listView, pos);
    }

    private static double ComputeAutoScrollStep(double coord, double extent)
    {
        if (extent <= 0)
        {
            return 0;
        }

        if (coord < AutoScrollEdgeMargin)
        {
            var ratio = Math.Clamp((AutoScrollEdgeMargin - coord) / AutoScrollEdgeMargin, 0.25, 2.0);
            return -Math.Min(AutoScrollMaxStep, AutoScrollMaxStep * ratio * 0.5);
        }

        if (coord > extent - AutoScrollEdgeMargin)
        {
            var ratio = Math.Clamp((coord - (extent - AutoScrollEdgeMargin)) / AutoScrollEdgeMargin, 0.25, 2.0);
            return Math.Min(AutoScrollMaxStep, AutoScrollMaxStep * ratio * 0.5);
        }

        return 0;
    }

    private static bool IsKeyDown(VirtualKey key)
    {
        return InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(CoreVirtualKeyStates.Down);
    }

    private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T match)
            {
                return match;
            }

            var nested = FindDescendant<T>(child);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
    }

    private void OnFileListRightTapped(object sender, RightTappedRoutedEventArgs e)
    {
        if (Pane is not null)
        {
            PaneActivated?.Invoke(this, Pane);
        }

        var listView = (ListViewBase)sender;
        var (tappedItem, isChrome) = HitTestFileListSource(e.OriginalSource as DependencyObject, listView, e.GetPosition);
        if (isChrome)
        {
            return;
        }

        if (tappedItem is not null)
        {
            if (!listView.SelectedItems.Contains(tappedItem))
            {
                listView.SelectedItems.Clear();
                listView.SelectedItems.Add(tappedItem);
            }
        }
        else if (listView.SelectedItems.Count > 0)
        {
            listView.SelectedItems.Clear();
        }

        var selected = GetSelectedItems();
        var canPaste = HasClipboardStorageItems();
        var flyout = BuildContextFlyout(selected, canPaste);
        flyout.ShowAt(listView, e.GetPosition(listView));
    }

    private static bool HasClipboardStorageItems()
    {
        try
        {
            return Clipboard.GetContent().Contains(StandardDataFormats.StorageItems);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsExecutableFile(FileSystemItem item)
    {
        if (item.IsDirectory)
        {
            return false;
        }

        return item.Extension.ToLowerInvariant() is ".exe" or ".bat" or ".cmd" or ".msi" or ".ps1" or ".msc";
    }

    private static bool IsZipFile(FileSystemItem item)
    {
        return !item.IsDirectory && string.Equals(item.Extension, ".zip", StringComparison.OrdinalIgnoreCase);
    }

    private MenuFlyout BuildContextFlyout(IReadOnlyList<FileSystemItem> selected, bool canPaste)
    {
        var flyout = new MenuFlyout();
        var tab = Pane?.SelectedTab;
        var currentDir = tab?.CurrentPath ?? string.Empty;

        if (selected.Count > 0)
        {
            var primary = selected[0];
            var openItem = new MenuFlyoutItem { Text = "開啟", Icon = new FontIcon { Glyph = "\uE8E5" } };
            openItem.Click += (_, _) =>
            {
                if (selected.Count == 1 || primary.IsDirectory)
                {
                    OpenItemRequested?.Invoke(this, primary);
                }
                else
                {
                    foreach (var item in selected.Where(i => !i.IsDirectory))
                    {
                        OpenItemRequested?.Invoke(this, item);
                    }
                }
            };
            flyout.Items.Add(openItem);

            if (selected.Count == 1 && IsExecutableFile(primary))
            {
                var runAsAdmin = new MenuFlyoutItem { Text = "以系統管理員身分執行", Icon = new FontIcon { Glyph = "\uE7EF" } };
                runAsAdmin.Click += (_, _) => RunAsAdminRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(runAsAdmin);
            }

            if (selected.Count == 1 && !primary.IsDirectory)
            {
                var openWithItem = new MenuFlyoutItem { Text = "開啟方式...", Icon = new FontIcon { Glyph = "\uE7AC" } };
                openWithItem.Click += (_, _) => OpenWithRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(openWithItem);
            }

            if (selected.Count == 1 && primary.IsDirectory)
            {
                var openNewTab = new MenuFlyoutItem { Text = "在新頁籤開啟", Icon = new FontIcon { Glyph = "\uE710" } };
                openNewTab.Click += (_, _) => OpenInNewTabRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(openNewTab);

                if (IsMultiPaneActive)
                {
                    var openOtherPane = new MenuFlyoutItem { Text = "在另一窗格開啟", Icon = new FontIcon { Glyph = "\uF57C" } };
                    openOtherPane.Click += (_, _) => OpenInOtherPaneRequested?.Invoke(this, primary.FullPath);
                    flyout.Items.Add(openOtherPane);
                }

                var pinBookmark = new MenuFlyoutItem { Text = "加入書籤列", Icon = new FontIcon { Glyph = "\uE734" } };
                pinBookmark.Click += (_, _) => PinBookmarkRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(pinBookmark);
            }

            flyout.Items.Add(new MenuFlyoutSeparator());

            var cutItem = new MenuFlyoutItem { Text = "剪下 (Ctrl+X)", Icon = new FontIcon { Glyph = "\uE8C6" } };
            cutItem.Click += (_, _) => CutRequested?.Invoke(this, selected);
            flyout.Items.Add(cutItem);

            var copyItem = new MenuFlyoutItem { Text = "複製 (Ctrl+C)", Icon = new FontIcon { Glyph = "\uE8C8" } };
            copyItem.Click += (_, _) => CopyRequested?.Invoke(this, selected);
            flyout.Items.Add(copyItem);

            if (selected.Count == 1 && primary.IsDirectory)
            {
                var pasteIntoItem = new MenuFlyoutItem
                {
                    Text = "貼上到此資料夾",
                    Icon = new FontIcon { Glyph = "\uE77F" },
                    IsEnabled = canPaste
                };
                pasteIntoItem.Click += (_, _) => PasteIntoFolderRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(pasteIntoItem);
            }

            var duplicateItem = new MenuFlyoutItem { Text = "建立複本", Icon = new FontIcon { Glyph = "\uF413" } };
            duplicateItem.Click += (_, _) => DuplicateRequested?.Invoke(this, selected);
            flyout.Items.Add(duplicateItem);

            var copyToFolder = new MenuFlyoutItem { Text = "複製到...", Icon = new FontIcon { Glyph = "\uE8F4" } };
            copyToFolder.Click += (_, _) => CopyToFolderRequested?.Invoke(this, selected);
            flyout.Items.Add(copyToFolder);

            var moveToFolder = new MenuFlyoutItem { Text = "移動到...", Icon = new FontIcon { Glyph = "\uE8DE" } };
            moveToFolder.Click += (_, _) => MoveToFolderRequested?.Invoke(this, selected);
            flyout.Items.Add(moveToFolder);

            if (IsMultiPaneActive)
            {
                var copyOther = new MenuFlyoutItem { Text = "複製到另一窗格", Icon = new FontIcon { Glyph = "\uE8C8" } };
                copyOther.Click += (_, _) => CopyToOtherPaneRequested?.Invoke(this, selected);
                flyout.Items.Add(copyOther);

                var moveOther = new MenuFlyoutItem { Text = "移動到另一窗格", Icon = new FontIcon { Glyph = "\uE8DE" } };
                moveOther.Click += (_, _) => MoveToOtherPaneRequested?.Invoke(this, selected);
                flyout.Items.Add(moveOther);
            }

            var copyInfoSub = new MenuFlyoutSubItem { Text = "複製路徑與名稱", Icon = new FontIcon { Glyph = "\uE71B" } };

            var copyFullPathItem = new MenuFlyoutItem { Text = "複製完整路徑 (Ctrl+Shift+C)" };
            copyFullPathItem.Click += (_, _) => CopyPathRequested?.Invoke(this, selected.Select(i => i.FullPath).ToList());
            copyInfoSub.Items.Add(copyFullPathItem);

            var copyNameItem = new MenuFlyoutItem { Text = "複製名稱" };
            copyNameItem.Click += (_, _) => CopyNameRequested?.Invoke(this, selected.Select(i => i.Name).ToList());
            copyInfoSub.Items.Add(copyNameItem);

            if (!string.IsNullOrWhiteSpace(currentDir))
            {
                var copyParentPathItem = new MenuFlyoutItem { Text = "複製所在資料夾路徑" };
                copyParentPathItem.Click += (_, _) => CopyPathRequested?.Invoke(this, [currentDir]);
                copyInfoSub.Items.Add(copyParentPathItem);
            }

            flyout.Items.Add(copyInfoSub);

            flyout.Items.Add(new MenuFlyoutSeparator());

            var compressZipItem = new MenuFlyoutItem { Text = "壓縮成 ZIP 檔案", Icon = new FontIcon { Glyph = "\uF012" } };
            compressZipItem.Click += (_, _) => CompressToZipRequested?.Invoke(this, selected);
            flyout.Items.Add(compressZipItem);

            if (selected.Count == 1 && IsZipFile(primary))
            {
                var extractHereItem = new MenuFlyoutItem { Text = "解壓縮至此", Icon = new FontIcon { Glyph = "\uE8B7" } };
                extractHereItem.Click += (_, _) => ExtractZipHereRequested?.Invoke(this, primary);
                flyout.Items.Add(extractHereItem);

                var extractToFolderItem = new MenuFlyoutItem { Text = "解壓縮至資料夾...", Icon = new FontIcon { Glyph = "\uE8F4" } };
                extractToFolderItem.Click += (_, _) => ExtractZipToFolderRequested?.Invoke(this, primary);
                flyout.Items.Add(extractToFolderItem);
            }

            flyout.Items.Add(new MenuFlyoutSeparator());

            if (selected.Count == 1)
            {
                var renameItem = new MenuFlyoutItem { Text = "重新命名 (F2)", Icon = new FontIcon { Glyph = "\uE8AC" } };
                renameItem.Click += (_, _) => RenameRequested?.Invoke(this, primary);
                flyout.Items.Add(renameItem);
            }

            var deleteItem = new MenuFlyoutItem { Text = "移至資源回收筒 (Del)", Icon = new FontIcon { Glyph = "\uE74D" } };
            deleteItem.Click += (_, _) => DeleteRequested?.Invoke(this, (selected, false));
            flyout.Items.Add(deleteItem);

            var permDeleteItem = new MenuFlyoutItem { Text = "永久刪除 (Shift+Del)", Icon = new FontIcon { Glyph = "\uE74D" } };
            permDeleteItem.Click += (_, _) => DeleteRequested?.Invoke(this, (selected, true));
            flyout.Items.Add(permDeleteItem);

            flyout.Items.Add(new MenuFlyoutSeparator());

            var terminalDir = selected.Count == 1 && primary.IsDirectory ? primary.FullPath : currentDir;
            if (!string.IsNullOrWhiteSpace(terminalDir))
            {
                var openTerminal = new MenuFlyoutItem { Text = "在此開啟終端機", Icon = new FontIcon { Glyph = "\uE756" } };
                openTerminal.Click += (_, _) => OpenInTerminalRequested?.Invoke(this, terminalDir);
                flyout.Items.Add(openTerminal);
            }

            var showExplorer = new MenuFlyoutItem { Text = "在檔案總管中顯示", Icon = new FontIcon { Glyph = "\uEC50" } };
            showExplorer.Click += (_, _) => OpenInExplorerRequested?.Invoke(this, primary.FullPath);
            flyout.Items.Add(showExplorer);

            AppendConfiguredFirstLevelSystemItems(flyout, selected);

            var systemMenu = new MenuFlyoutItem { Text = "顯示更多系統選項 (Windows 選單)", Icon = new FontIcon { Glyph = "\uE712" } };
            systemMenu.Click += (_, _) => SystemContextMenuRequested?.Invoke(this, selected.Select(i => i.FullPath).ToList());
            flyout.Items.Add(systemMenu);

            if (selected.Count == 1)
            {
                var propertiesItem = new MenuFlyoutItem { Text = "內容 (Alt+Enter)", Icon = new FontIcon { Glyph = "\uE946" } };
                propertiesItem.Click += (_, _) => ShowPropertiesRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(propertiesItem);
            }
        }
        else
        {
            // View mode submenu
            if (tab is not null)
            {
                var viewSub = new MenuFlyoutSubItem { Text = "檢視方式", Icon = new FontIcon { Glyph = "\uE8FD" } };

                var detailsMode = new ToggleMenuFlyoutItem
                {
                    Text = "詳細資料",
                    IsChecked = tab.ViewMode == FileViewMode.Details
                };
                detailsMode.Click += (_, _) =>
                {
                    tab.ViewMode = FileViewMode.Details;
                    SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
                };
                viewSub.Items.Add(detailsMode);

                var thumbMode = new ToggleMenuFlyoutItem
                {
                    Text = "縮圖檢視",
                    IsChecked = tab.ViewMode == FileViewMode.Thumbnails
                };
                thumbMode.Click += (_, _) =>
                {
                    tab.ViewMode = FileViewMode.Thumbnails;
                    SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
                };
                viewSub.Items.Add(thumbMode);

                viewSub.Items.Add(new MenuFlyoutSeparator());

                var hiddenToggle = new ToggleMenuFlyoutItem
                {
                    Text = "顯示隱藏檔",
                    IsChecked = tab.ShowHiddenFiles
                };
                hiddenToggle.Click += (_, _) => ToggleHiddenFilesRequested?.Invoke(this, EventArgs.Empty);
                viewSub.Items.Add(hiddenToggle);

                flyout.Items.Add(viewSub);

                // Sort submenu
                var sortSub = new MenuFlyoutSubItem { Text = "排序方式", Icon = new FontIcon { Glyph = "\uE8CB" } };
                var effectiveDir = tab.SortDirection == FileSortDirection.None
                    ? FileSortDirection.Ascending
                    : tab.SortDirection;

                AddSortColumnMenuItem(sortSub, "名稱", FileSortColumn.Name, tab, effectiveDir);
                AddSortColumnMenuItem(sortSub, "修改日期", FileSortColumn.DateModified, tab, effectiveDir);
                AddSortColumnMenuItem(sortSub, "類型", FileSortColumn.Type, tab, effectiveDir);
                AddSortColumnMenuItem(sortSub, "大小", FileSortColumn.Size, tab, effectiveDir);

                sortSub.Items.Add(new MenuFlyoutSeparator());

                var ascItem = new ToggleMenuFlyoutItem
                {
                    Text = "升冪（目錄優先）",
                    IsChecked = tab.SortDirection == FileSortDirection.Ascending
                };
                ascItem.Click += (_, _) => tab.SetSort(tab.SortColumn, FileSortDirection.Ascending);
                sortSub.Items.Add(ascItem);

                var descItem = new ToggleMenuFlyoutItem
                {
                    Text = "降冪（檔案優先）",
                    IsChecked = tab.SortDirection == FileSortDirection.Descending
                };
                descItem.Click += (_, _) => tab.SetSort(tab.SortColumn, FileSortDirection.Descending);
                sortSub.Items.Add(descItem);

                var noneItem = new ToggleMenuFlyoutItem
                {
                    Text = "取消排序",
                    IsChecked = tab.SortDirection == FileSortDirection.None
                };
                noneItem.Click += (_, _) => tab.SetSort(tab.SortColumn, FileSortDirection.None);
                sortSub.Items.Add(noneItem);

                flyout.Items.Add(sortSub);
            }

            var refreshItem = new MenuFlyoutItem { Text = "重新整理 (F5)", Icon = new FontIcon { Glyph = "\uE72C" } };
            refreshItem.Click += async (_, _) =>
            {
                if (Pane?.SelectedTab is not null)
                {
                    await Pane.SelectedTab.RefreshAsync();
                }
            };
            flyout.Items.Add(refreshItem);

            flyout.Items.Add(new MenuFlyoutSeparator());

            var pasteItem = new MenuFlyoutItem
            {
                Text = "貼上 (Ctrl+V)",
                Icon = new FontIcon { Glyph = "\uE77F" },
                IsEnabled = canPaste
            };
            pasteItem.Click += (_, _) => PasteRequested?.Invoke(this, EventArgs.Empty);
            flyout.Items.Add(pasteItem);

            var selectAllItem = new MenuFlyoutItem { Text = "全選 (Ctrl+A)", Icon = new FontIcon { Glyph = "\uE8B3" } };
            selectAllItem.Click += (_, _) => SelectAll();
            flyout.Items.Add(selectAllItem);

            var invertSelectItem = new MenuFlyoutItem { Text = "反選", Icon = new FontIcon { Glyph = "\uE762" } };
            invertSelectItem.Click += (_, _) => InvertSelection();
            flyout.Items.Add(invertSelectItem);

            flyout.Items.Add(new MenuFlyoutSeparator());

            var newSub = new MenuFlyoutSubItem { Text = "新增", Icon = new FontIcon { Glyph = "\uE710" } };

            var newFolder = new MenuFlyoutItem { Text = "資料夾", Icon = new FontIcon { Glyph = "\uE8F4" } };
            newFolder.Click += (_, _) => NewFolderRequested?.Invoke(this, EventArgs.Empty);
            newSub.Items.Add(newFolder);

            newSub.Items.Add(new MenuFlyoutSeparator());

            var newTxt = new MenuFlyoutItem { Text = "文字文件 (.txt)", Icon = new FontIcon { Glyph = "\uE8A5" } };
            newTxt.Click += (_, _) => NewQuickFileRequested?.Invoke(this, "新增文字文件.txt");
            newSub.Items.Add(newTxt);

            var newMd = new MenuFlyoutItem { Text = "Markdown 文件 (.md)", Icon = new FontIcon { Glyph = "\uE8A5" } };
            newMd.Click += (_, _) => NewQuickFileRequested?.Invoke(this, "新文件.md");
            newSub.Items.Add(newMd);

            var newFile = new MenuFlyoutItem { Text = "自訂檔名...", Icon = new FontIcon { Glyph = "\uE70F" } };
            newFile.Click += (_, _) => NewFileRequested?.Invoke(this, EventArgs.Empty);
            newSub.Items.Add(newFile);

            flyout.Items.Add(newSub);

            flyout.Items.Add(new MenuFlyoutSeparator());

            if (!string.IsNullOrWhiteSpace(currentDir))
            {
                var copyCurrentPath = new MenuFlyoutItem { Text = "複製目前路徑 (Ctrl+Shift+C)", Icon = new FontIcon { Glyph = "\uE71B" } };
                copyCurrentPath.Click += (_, _) => CopyPathRequested?.Invoke(this, [currentDir]);
                flyout.Items.Add(copyCurrentPath);

                var pinCurrentFolder = new MenuFlyoutItem { Text = "將目前資料夾加入書籤列", Icon = new FontIcon { Glyph = "\uE734" } };
                pinCurrentFolder.Click += (_, _) => PinBookmarkRequested?.Invoke(this, currentDir);
                flyout.Items.Add(pinCurrentFolder);
            }

            var openTerminal = new MenuFlyoutItem { Text = "在此開啟終端機", Icon = new FontIcon { Glyph = "\uE756" } };
            openTerminal.Click += (_, _) => OpenInTerminalRequested?.Invoke(this, currentDir);
            flyout.Items.Add(openTerminal);

            var openExplorer = new MenuFlyoutItem { Text = "在檔案總管中開啟", Icon = new FontIcon { Glyph = "\uEC50" } };
            openExplorer.Click += (_, _) => OpenInExplorerRequested?.Invoke(this, currentDir);
            flyout.Items.Add(openExplorer);

            if (!string.IsNullOrWhiteSpace(currentDir))
            {
                var systemBgMenu = new MenuFlyoutItem { Text = "顯示更多系統選項 (Windows 選單)", Icon = new FontIcon { Glyph = "\uE712" } };
                systemBgMenu.Click += (_, _) => SystemBackgroundContextMenuRequested?.Invoke(this, currentDir);
                flyout.Items.Add(systemBgMenu);

                var propertiesItem = new MenuFlyoutItem { Text = "內容 (Alt+Enter)", Icon = new FontIcon { Glyph = "\uE946" } };
                propertiesItem.Click += (_, _) => ShowPropertiesRequested?.Invoke(this, currentDir);
                flyout.Items.Add(propertiesItem);
            }
        }

        return flyout;
    }

    private void AppendConfiguredFirstLevelSystemItems(MenuFlyout flyout, IReadOnlyList<FileSystemItem> selected)
    {
        if (FirstLevelSystemMenuProvider is null || selected.Count == 0)
        {
            return;
        }

        var (session, matchedItems, ownerHwnd) = FirstLevelSystemMenuProvider(selected);
        if (session is null)
        {
            return;
        }

        if (matchedItems.Count == 0)
        {
            session.Dispose();
            return;
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        foreach (var item in matchedItems)
        {
            var menuElement = CreateShellMenuElement(item, session, ownerHwnd);
            if (menuElement is not null)
            {
                flyout.Items.Add(menuElement);
            }
        }

        flyout.Closed += (_, _) =>
        {
            // Defer disposal so MenuFlyoutItem.Click executes before the COM session is released.
            if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => session.Dispose()))
            {
                session.Dispose();
            }
        };
    }

    private MenuFlyoutItemBase? CreateShellMenuElement(
        ShellMenuItemInfo item,
        IShellContextMenuSession session,
        IntPtr ownerHwnd)
    {
        if (item.IsSeparator)
        {
            return new MenuFlyoutSeparator();
        }

        if (string.IsNullOrWhiteSpace(item.DisplayName))
        {
            return null;
        }

        if (item.HasSubMenu && item.SubItems.Count > 0)
        {
            var subMenu = new MenuFlyoutSubItem
            {
                Text = item.DisplayName,
                IsEnabled = item.IsEnabled,
                Icon = new FontIcon { Glyph = ResolveShellMenuIconGlyph(item, isSubMenu: true) }
            };

            foreach (var child in item.SubItems)
            {
                var childElement = CreateShellMenuElement(child, session, ownerHwnd);
                if (childElement is not null)
                {
                    subMenu.Items.Add(childElement);
                }
            }

            return subMenu.Items.Count > 0 ? subMenu : null;
        }

        var menuItem = new MenuFlyoutItem
        {
            Text = item.DisplayName,
            IsEnabled = item.IsEnabled,
            Icon = new FontIcon { Glyph = ResolveShellMenuIconGlyph(item, isSubMenu: false) }
        };
        var commandId = item.CommandId;
        var label = item.DisplayName;
        menuItem.Click += (_, _) =>
        {
            DiagnosticTrace.Record($"ShellMenuClick cmd={commandId} text={label}");
            session.InvokeCommand(commandId, ownerHwnd);
            DiagnosticTrace.Record($"ShellMenuClickDone cmd={commandId}");
        };
        return menuItem;
    }

    private static string ResolveShellMenuIconGlyph(ShellMenuItemInfo item, bool isSubMenu)
    {
        var text = $"{item.DisplayName} {item.Verb}".ToLowerInvariant();

        if (text.Contains("7-zip") || text.Contains("7zip") || text.Contains("winrar")
            || text.Contains("bandizip") || text.Contains("zip") || text.Contains("rar")
            || text.Contains("壓縮") || text.Contains("解壓縮") || text.Contains("extract")
            || text.Contains("archive"))
        {
            return "\uF012";
        }

        if (text.Contains("code") || text.Contains("notepad") || text.Contains("sublime")
            || text.Contains("cursor") || text.Contains("編輯") || text.Contains("edit"))
        {
            return "\uE943";
        }

        if (text.Contains("terminal") || text.Contains("powershell") || text.Contains("cmd")
            || text.Contains("bash") || text.Contains("終端機"))
        {
            return "\uE756";
        }

        if (text.Contains("傳送到") || text.Contains("send to") || text.Contains("sendto")
            || text.Contains("共用") || text.Contains("share"))
        {
            return "\uE72D";
        }

        if (text.Contains("defender") || text.Contains("掃描") || text.Contains("scan")
            || text.Contains("安全") || text.Contains("security") || text.Contains("病毒"))
        {
            return "\uE7EF";
        }

        return isSubMenu ? "\uEA86" : "\uE8A7";
    }

    private static void AddSortColumnMenuItem(
        MenuFlyoutSubItem sortSub,
        string label,
        FileSortColumn column,
        ExplorerTabViewModel tab,
        FileSortDirection directionToApply)
    {
        var item = new ToggleMenuFlyoutItem
        {
            Text = label,
            IsChecked = tab.SortDirection != FileSortDirection.None && tab.SortColumn == column
        };
        item.Click += (_, _) => tab.SetSort(column, directionToApply);
        sortSub.Items.Add(item);
    }

    private async void OnFileDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        var dragged = e.Items.OfType<FileSystemItem>().ToList();
        if (dragged.Count == 0)
        {
            return;
        }

        var storageItems = new List<IStorageItem>();
        foreach (var item in dragged)
        {
            try
            {
                if (item.IsDirectory && Directory.Exists(item.FullPath))
                {
                    storageItems.Add(await StorageFolder.GetFolderFromPathAsync(item.FullPath));
                }
                else if (File.Exists(item.FullPath))
                {
                    storageItems.Add(await StorageFile.GetFileFromPathAsync(item.FullPath));
                }
            }
            catch
            {
            }
        }

        if (storageItems.Count > 0)
        {
            e.Data.SetStorageItems(storageItems);
            e.Data.RequestedOperation = DataPackageOperation.Copy | DataPackageOperation.Move;
        }
    }

    private void OnAreaDragOver(object sender, DragEventArgs e)
    {
        if (e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            var isCtrl = e.Modifiers.HasFlag(Windows.ApplicationModel.DataTransfer.DragDrop.DragDropModifiers.Control);
            e.AcceptedOperation = isCtrl ? DataPackageOperation.Copy : DataPackageOperation.Move;
        }
    }

    private async void OnAreaDrop(object sender, DragEventArgs e)
    {
        if (Pane?.SelectedTab is null || !e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var items = await e.DataView.GetStorageItemsAsync();
        var paths = items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        if (paths.Count == 0)
        {
            return;
        }

        var isMove = e.AcceptedOperation == DataPackageOperation.Move;
        FilesDropped?.Invoke(this, (paths, Pane.SelectedTab.CurrentPath, isMove));
    }
}
