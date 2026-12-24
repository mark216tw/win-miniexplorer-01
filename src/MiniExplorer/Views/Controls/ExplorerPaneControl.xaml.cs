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
    private const int DefaultDoubleClickTimeMs = 500;

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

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
        CancelPendingInlineRename();
        CancelInlineRename();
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

    private async void OnRefreshClick(object sender, RoutedEventArgs e)
    {
        if (Pane?.SelectedTab is { } tab)
        {
            await RunSafeAsync(() => tab.RefreshAsync(), "重新整理");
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
        if (Pane?.SelectedTab is { } tab && args.Item is BreadcrumbSegment segment)
        {
            await RunSafeAsync(() => tab.NavigateAsync(segment.FullPath), "切換路徑");
        }
    }

    private async void OnPathEditBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter && Pane?.SelectedTab is { } tab)
        {
            var path = PathEditBox.Text;
            HidePathEditBox();
            e.Handled = true;
            await RunSafeAsync(() => tab.NavigateAsync(path), "導覽至路徑");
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

        var selected = GetSelectedItems();
        if (_pendingRenameItem is not null
            && (selected.Count != 1 || !ReferenceEquals(selected[0], _pendingRenameItem)))
        {
            CancelPendingInlineRename();
        }

        if (_inlineRenamingItem is not null
            && (selected.Count != 1 || !ReferenceEquals(selected[0], _inlineRenamingItem)))
        {
            CancelInlineRename();
        }

        Pane.SelectedTab.UpdateSelection(selected);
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
        CancelPendingInlineRename();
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
        if (_inlineRenamingItem is not null)
        {
            return;
        }

        CancelPendingInlineRename();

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
            if (item is not null
                && !isChrome
                && !IsKeyDown(VirtualKey.Control)
                && !IsKeyDown(VirtualKey.Shift)
                && activeListView.SelectedItems.Count == 1
                && ReferenceEquals(activeListView.SelectedItems[0], item))
            {
                _armedRenameCandidate = item;
                _armedRenamePointerPos = point.Position;
                _armedRenamePointerId = e.Pointer.PointerId;
            }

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
        if (_armedRenameCandidate is not null && e.Pointer.PointerId == _armedRenamePointerId)
        {
            var pos = e.GetCurrentPoint(GetActiveListViewBase()).Position;
            var dx = pos.X - _armedRenamePointerPos.X;
            var dy = pos.Y - _armedRenamePointerPos.Y;
            if (Math.Sqrt((dx * dx) + (dy * dy)) >= SelectionDragThreshold)
            {
                _armedRenameCandidate = null;
            }
        }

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
        if (_armedRenameCandidate is not null && e.Pointer.PointerId == _armedRenamePointerId)
        {
            var candidate = _armedRenameCandidate;
            _armedRenameCandidate = null;
            ScheduleInlineRename(candidate);
        }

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

    private async void OnFileDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        CancelPendingInlineRename();
        CancelInlineRename();

        var dragged = e.Items.OfType<FileSystemItem>().ToList();
        if (dragged.Count == 0)
        {
            return;
        }

        await RunSafeAsync(async () =>
        {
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
                catch (Exception ex)
                {
                    DiagnosticTrace.Record($"Drag item skipped: {item.FullPath} ({ex.Message})");
                }
            }

            if (storageItems.Count > 0)
            {
                e.Data.SetStorageItems(storageItems);
                e.Data.RequestedOperation = DataPackageOperation.Copy | DataPackageOperation.Move;
            }
        }, "開始拖曳項目");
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
        if (Pane?.SelectedTab is not { } tab || !e.DataView.Contains(StandardDataFormats.StorageItems))
        {
            return;
        }

        var isMove = e.AcceptedOperation == DataPackageOperation.Move;
        var targetPath = tab.CurrentPath;
        await RunSafeAsync(async () =>
        {
            var items = await e.DataView.GetStorageItemsAsync();
            var paths = items.Select(i => i.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
            if (paths.Count == 0)
            {
                return;
            }

            FilesDropped?.Invoke(this, (paths, targetPath, isMove));
        }, "放下拖曳項目");
    }

    private static int GetSafeDoubleClickTimeMs()
    {
        try
        {
            var ms = (int)GetDoubleClickTime();
            return Math.Clamp(ms > 0 ? ms : DefaultDoubleClickTimeMs, 250, 800);
        }
        catch
        {
            return DefaultDoubleClickTimeMs;
        }
    }

    private void ScheduleInlineRename(FileSystemItem item)
    {
        CancelPendingInlineRename();
        _pendingRenameItem = item;

        if (_inlineRenameTimer is null)
        {
            _inlineRenameTimer = DispatcherQueue.CreateTimer();
            _inlineRenameTimer.IsRepeating = false;
            _inlineRenameTimer.Tick += OnInlineRenameTimerTick;
        }

        _inlineRenameTimer.Interval = TimeSpan.FromMilliseconds(GetSafeDoubleClickTimeMs());
        _inlineRenameTimer.Start();
    }

    private void CancelPendingInlineRename()
    {
        _armedRenameCandidate = null;
        _pendingRenameItem = null;
        if (_inlineRenameTimer is { IsRunning: true })
        {
            _inlineRenameTimer.Stop();
        }
    }

    private void OnInlineRenameTimerTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        var item = _pendingRenameItem;
        _pendingRenameItem = null;
        if (item is null || _isSelectionDragging || _inlineRenamingItem is not null || InlineRenameHandler is null)
        {
            return;
        }

        var listView = GetActiveListViewBase();
        if (listView.SelectedItems.Count != 1 || !ReferenceEquals(listView.SelectedItems[0], item))
        {
            return;
        }

        BeginInlineRename(item);
    }

    public void BeginInlineRename(FileSystemItem item)
    {
        CancelPendingInlineRename();
        if (InlineRenameHandler is null)
        {
            return;
        }

        var listView = GetActiveListViewBase();
        if (listView.ContainerFromItem(item) is not SelectorItem container)
        {
            return;
        }

        var nameTextBlock = FindNamedTextBlock(container, "ItemNameText");
        if (nameTextBlock is null)
        {
            return;
        }

        Point textTopLeft;
        try
        {
            textTopLeft = nameTextBlock.TransformToVisual(FileListArea).TransformPoint(new Point(0, 0));
        }
        catch
        {
            return;
        }

        var isThumbnails = Pane?.SelectedTab?.ViewMode == FileViewMode.Thumbnails;
        var areaWidth = Math.Max(120, FileListArea.ActualWidth);

        if (isThumbnails)
        {
            var containerTopLeft = container.TransformToVisual(FileListArea).TransformPoint(new Point(0, 0));
            var tileWidth = Math.Max(container.ActualWidth - 4, 80);
            var maxWidth = Math.Max(60, areaWidth - Math.Max(0, containerTopLeft.X));
            var boxWidth = Math.Min(tileWidth, maxWidth);

            InlineRenameTextBox.TextWrapping = TextWrapping.Wrap;
            InlineRenameTextBox.TextAlignment = TextAlignment.Center;
            InlineRenameTextBox.Width = boxWidth;
            InlineRenameTextBox.Height = double.NaN;
            InlineRenameTextBox.MinHeight = Math.Max(22, nameTextBlock.ActualHeight + 4);
            Canvas.SetLeft(InlineRenameTextBox, Math.Max(0, containerTopLeft.X + (container.ActualWidth - boxWidth) / 2.0));
            Canvas.SetTop(InlineRenameTextBox, Math.Max(0, textTopLeft.Y - 2));
        }
        else
        {
            var containerTopLeft = container.TransformToVisual(FileListArea).TransformPoint(new Point(0, 0));
            var rowHeight = Math.Max(22, container.ActualHeight);
            var availableWidth = Math.Max(60, areaWidth - textTopLeft.X - 4);
            var preferredWidth = Math.Max(nameTextBlock.ActualWidth + 24, 140);
            var boxWidth = Math.Min(Math.Max(preferredWidth, ColumnLayout?.NameWidth is > 0 ? Math.Max(80, ColumnLayout.NameWidth - 26) : 180), availableWidth);

            InlineRenameTextBox.TextWrapping = TextWrapping.NoWrap;
            InlineRenameTextBox.TextAlignment = TextAlignment.Left;
            InlineRenameTextBox.Width = boxWidth;
            InlineRenameTextBox.Height = rowHeight;
            InlineRenameTextBox.MinHeight = rowHeight;
            Canvas.SetLeft(InlineRenameTextBox, Math.Max(0, textTopLeft.X - 4));
            Canvas.SetTop(InlineRenameTextBox, Math.Max(0, containerTopLeft.Y));
        }

        _inlineRenamingItem = item;
        _isCommittingInlineRename = false;
        _suppressInlineRenameLostFocus = false;
        InlineRenameTextBox.Text = item.Name;
        InlineRenameCanvas.Visibility = Visibility.Visible;

        HookInlineRenameScrollViewer(listView);

        InlineRenameTextBox.Focus(FocusState.Programmatic);
        SelectFileNameStem(InlineRenameTextBox, item);
    }

    private static void SelectFileNameStem(TextBox textBox, FileSystemItem item)
    {
        var name = textBox.Text;
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        if (!item.IsDirectory)
        {
            var lastDot = name.LastIndexOf('.');
            if (lastDot > 0)
            {
                textBox.Select(0, lastDot);
                return;
            }
        }

        textBox.SelectAll();
    }

    private void HookInlineRenameScrollViewer(ListViewBase listView)
    {
        UnhookInlineRenameScrollViewer();
        _inlineRenameScrollViewer = FindDescendant<ScrollViewer>(listView);
        if (_inlineRenameScrollViewer is not null)
        {
            _inlineRenameScrollViewer.ViewChanged += OnInlineRenameScrollViewChanged;
        }
    }

    private void UnhookInlineRenameScrollViewer()
    {
        if (_inlineRenameScrollViewer is not null)
        {
            _inlineRenameScrollViewer.ViewChanged -= OnInlineRenameScrollViewChanged;
            _inlineRenameScrollViewer = null;
        }
    }

    private void OnInlineRenameScrollViewChanged(object? sender, ScrollViewerViewChangedEventArgs e)
    {
        if (_inlineRenamingItem is not null)
        {
            CancelInlineRename();
        }
    }

    private async void OnInlineRenameTextBoxKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            e.Handled = true;
            await CommitInlineRenameAsync();
        }
        else if (e.Key == VirtualKey.Escape)
        {
            e.Handled = true;
            CancelInlineRename();
            FocusFileList();
        }
    }

    private async void OnInlineRenameTextBoxLostFocus(object sender, RoutedEventArgs e)
    {
        if (_suppressInlineRenameLostFocus || _inlineRenamingItem is null || _isCommittingInlineRename)
        {
            return;
        }

        await CommitInlineRenameAsync();
    }

    private async Task CommitInlineRenameAsync()
    {
        if (_isCommittingInlineRename || _inlineRenamingItem is not { } item)
        {
            return;
        }

        _isCommittingInlineRename = true;
        var newName = InlineRenameTextBox.Text.Trim();
        var handler = InlineRenameHandler;

        HideInlineRenameOverlay();

        if (handler is null || string.Equals(newName, item.Name, StringComparison.Ordinal))
        {
            _isCommittingInlineRename = false;
            return;
        }

        try
        {
            await handler(item, newName);
        }
        catch (Exception ex)
        {
            DiagnosticTrace.Record($"原地重新命名失敗：{ex.Message}");
        }
        finally
        {
            _isCommittingInlineRename = false;
        }
    }

    private void CancelInlineRename()
    {
        _suppressInlineRenameLostFocus = true;
        HideInlineRenameOverlay();
        _suppressInlineRenameLostFocus = false;
    }

    private void HideInlineRenameOverlay()
    {
        _inlineRenamingItem = null;
        UnhookInlineRenameScrollViewer();
        InlineRenameCanvas.Visibility = Visibility.Collapsed;
    }

    private static TextBlock? FindNamedTextBlock(DependencyObject root, string tag)
    {
        var count = VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is TextBlock tb && tb.Tag is string tbTag && string.Equals(tbTag, tag, StringComparison.Ordinal))
            {
                return tb;
            }

            var nested = FindNamedTextBlock(child, tag);
            if (nested is not null)
            {
                return nested;
            }
        }

        return null;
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
