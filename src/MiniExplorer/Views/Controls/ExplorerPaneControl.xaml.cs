using System.ComponentModel;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.System;
using Microsoft.UI.Text;

namespace Com.MiniExplorer.Views.Controls;

public sealed partial class ExplorerPaneControl : UserControl
{
    public static readonly DependencyProperty PaneProperty = DependencyProperty.Register(
        nameof(Pane),
        typeof(ExplorerPaneViewModel),
        typeof(ExplorerPaneControl),
        new PropertyMetadata(null, OnPaneChanged));

    public static readonly DependencyProperty IsDualPaneActiveProperty = DependencyProperty.Register(
        nameof(IsDualPaneActive),
        typeof(bool),
        typeof(ExplorerPaneControl),
        new PropertyMetadata(false, OnDualPaneActiveChanged));

    public static readonly DependencyProperty ColumnLayoutProperty = DependencyProperty.Register(
        nameof(ColumnLayout),
        typeof(ColumnLayoutViewModel),
        typeof(ExplorerPaneControl),
        new PropertyMetadata(null));

    private ExplorerTabViewModel? _observedTab;
    private double _dragStartColumnWidth;

    public ExplorerPaneControl()
    {
        InitializeComponent();
        AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler(OnPanePointerPressed), handledEventsToo: true);
        GotFocus += OnPaneGotFocus;
        Loaded += (_, _) =>
        {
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

    public bool IsDualPaneActive
    {
        get => (bool)GetValue(IsDualPaneActiveProperty);
        set => SetValue(IsDualPaneActiveProperty, value);
    }

    public ColumnLayoutViewModel? ColumnLayout
    {
        get => (ColumnLayoutViewModel?)GetValue(ColumnLayoutProperty);
        set => SetValue(ColumnLayoutProperty, value);
    }

    public event EventHandler<ExplorerPaneViewModel>? PaneActivated;
    public event EventHandler? SelectionOrNavigationChanged;
    public event EventHandler<FileSystemItem>? OpenItemRequested;
    public event EventHandler<string>? OpenWithRequested;
    public event EventHandler<string>? OpenInNewTabRequested;
    public event EventHandler<string>? OpenInOtherPaneRequested;
    public event EventHandler<string>? PinBookmarkRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? CopyRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? CutRequested;
    public event EventHandler? PasteRequested;
    public event EventHandler<string>? PasteIntoFolderRequested;
    public event EventHandler<IReadOnlyList<string>>? CopyPathRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? CopyToOtherPaneRequested;
    public event EventHandler<IReadOnlyList<FileSystemItem>>? MoveToOtherPaneRequested;
    public event EventHandler<FileSystemItem>? RenameRequested;
    public event EventHandler<(IReadOnlyList<FileSystemItem> Items, bool Permanent)>? DeleteRequested;
    public event EventHandler? NewFolderRequested;
    public event EventHandler? NewFileRequested;
    public event EventHandler<string>? OpenInExplorerRequested;
    public event EventHandler<string>? OpenInTerminalRequested;
    public event EventHandler<string>? ShowPropertiesRequested;
    public event EventHandler<(IReadOnlyList<string> Paths, string Destination, bool IsMove)>? FilesDropped;
    public event EventHandler? ColumnWidthsChanged;

    public IReadOnlyList<FileSystemItem> GetSelectedItems()
    {
        var activeView = GetActiveListViewBase();
        return activeView.SelectedItems.OfType<FileSystemItem>().ToList();
    }

    public void SelectAll()
    {
        GetActiveListViewBase().SelectAll();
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

    private static void OnDualPaneActiveChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((ExplorerPaneControl)d).UpdateActiveBorder();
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
            _observedTab.NavigationCompleted -= OnObservedTabNavigationCompleted;
        }

        _observedTab = tab;
        if (_observedTab is not null)
        {
            _observedTab.PropertyChanged += OnObservedTabPropertyChanged;
            _observedTab.NavigationCompleted += OnObservedTabNavigationCompleted;
        }

        UpdateViewModeVisibility();
        UpdateSortIndicators();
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
        SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateViewModeVisibility()
    {
        var isThumbnails = Pane?.SelectedTab?.ViewMode == FileViewMode.Thumbnails;
        DetailsHeaderGrid.Visibility = isThumbnails ? Visibility.Collapsed : Visibility.Visible;
        DetailsListView.Visibility = isThumbnails ? Visibility.Collapsed : Visibility.Visible;
        ThumbnailsGridView.Visibility = isThumbnails ? Visibility.Visible : Visibility.Collapsed;
    }

    private void UpdateActiveBorder()
    {
        var highlight = IsDualPaneActive && Pane?.IsActive == true;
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

    private void OnSortNameClick(object sender, RoutedEventArgs e) => Pane?.SelectedTab?.SortBy(FileSortColumn.Name);
    private void OnSortDateClick(object sender, RoutedEventArgs e) => Pane?.SelectedTab?.SortBy(FileSortColumn.DateModified);
    private void OnSortTypeClick(object sender, RoutedEventArgs e) => Pane?.SelectedTab?.SortBy(FileSortColumn.Type);
    private void OnSortSizeClick(object sender, RoutedEventArgs e) => Pane?.SelectedTab?.SortBy(FileSortColumn.Size);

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
            NameSortIcon,
            NameSortIndicatorBar);
        ApplySortIndicator(
            FileSortColumn.DateModified,
            "修改日期",
            activeColumn,
            direction,
            DateSortButton,
            DateColumnText,
            DateSortIcon,
            DateSortIndicatorBar);
        ApplySortIndicator(
            FileSortColumn.Type,
            "類型",
            activeColumn,
            direction,
            TypeSortButton,
            TypeColumnText,
            TypeSortIcon,
            TypeSortIndicatorBar);
        ApplySortIndicator(
            FileSortColumn.Size,
            "大小",
            activeColumn,
            direction,
            SizeSortButton,
            SizeColumnText,
            SizeSortIcon,
            SizeSortIndicatorBar);
    }

    private void ApplySortIndicator(
        FileSortColumn column,
        string label,
        FileSortColumn activeColumn,
        FileSortDirection direction,
        Button button,
        TextBlock titleText,
        FontIcon sortIcon,
        Border indicatorBar)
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
            indicatorBar.Visibility = Visibility.Visible;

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
            indicatorBar.Visibility = Visibility.Collapsed;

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

    private void OnColumnResizeCompleted(object? sender, EventArgs e)
    {
        ColumnWidthsChanged?.Invoke(this, EventArgs.Empty);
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

    private async void OnFileDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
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
            OpenItemRequested?.Invoke(this, item);
            e.Handled = true;
            return;
        }

        if (Pane?.SelectedTab is { CanGoUp: true } tab)
        {
            await tab.GoUpAsync();
            e.Handled = true;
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
        var columnsRightEdge = leftContentOffset
            + ColumnLayout.NameWidth
            + ColumnLayout.DateModifiedWidth
            + ColumnLayout.TypeWidth
            + ColumnLayout.SizeWidth;

        var position = getPosition(listViewItem);
        return position.X > columnsRightEdge;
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
        var flyout = BuildContextFlyout(selected);
        flyout.ShowAt(listView, e.GetPosition(listView));
    }

    private MenuFlyout BuildContextFlyout(IReadOnlyList<FileSystemItem> selected)
    {
        var flyout = new MenuFlyout();
        var currentDir = Pane?.SelectedTab?.CurrentPath ?? string.Empty;

        if (selected.Count > 0)
        {
            var primary = selected[0];
            var openItem = new MenuFlyoutItem { Text = "開啟", Icon = new FontIcon { Glyph = "\uE8E5" } };
            openItem.Click += (_, _) => OpenItemRequested?.Invoke(this, primary);
            flyout.Items.Add(openItem);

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

                if (IsDualPaneActive)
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
                var pasteIntoItem = new MenuFlyoutItem { Text = "貼上到此資料夾", Icon = new FontIcon { Glyph = "\uE77F" } };
                pasteIntoItem.Click += (_, _) => PasteIntoFolderRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(pasteIntoItem);
            }

            var copyPathItem = new MenuFlyoutItem { Text = "複製路徑 (Ctrl+Shift+C)", Icon = new FontIcon { Glyph = "\uE71B" } };
            copyPathItem.Click += (_, _) => CopyPathRequested?.Invoke(this, selected.Select(i => i.FullPath).ToList());
            flyout.Items.Add(copyPathItem);

            if (IsDualPaneActive)
            {
                var copyOther = new MenuFlyoutItem { Text = "複製到另一窗格", Icon = new FontIcon { Glyph = "\uE8C8" } };
                copyOther.Click += (_, _) => CopyToOtherPaneRequested?.Invoke(this, selected);
                flyout.Items.Add(copyOther);

                var moveOther = new MenuFlyoutItem { Text = "移動到另一窗格", Icon = new FontIcon { Glyph = "\uE8DE" } };
                moveOther.Click += (_, _) => MoveToOtherPaneRequested?.Invoke(this, selected);
                flyout.Items.Add(moveOther);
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

            if (selected.Count == 1 && primary.IsDirectory)
            {
                var openTerminal = new MenuFlyoutItem { Text = "在此開啟終端機", Icon = new FontIcon { Glyph = "\uE756" } };
                openTerminal.Click += (_, _) => OpenInTerminalRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(openTerminal);
            }

            var showExplorer = new MenuFlyoutItem { Text = "在檔案總管中顯示", Icon = new FontIcon { Glyph = "\uEC50" } };
            showExplorer.Click += (_, _) => OpenInExplorerRequested?.Invoke(this, primary.FullPath);
            flyout.Items.Add(showExplorer);

            if (selected.Count == 1)
            {
                var propertiesItem = new MenuFlyoutItem { Text = "內容 (Alt+Enter)", Icon = new FontIcon { Glyph = "\uE946" } };
                propertiesItem.Click += (_, _) => ShowPropertiesRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(propertiesItem);
            }
        }
        else
        {
            var refreshItem = new MenuFlyoutItem { Text = "重新整理 (F5)", Icon = new FontIcon { Glyph = "\uE72C" } };
            refreshItem.Click += async (_, _) =>
            {
                if (Pane?.SelectedTab is not null)
                {
                    await Pane.SelectedTab.RefreshAsync();
                }
            };
            flyout.Items.Add(refreshItem);

            var pasteItem = new MenuFlyoutItem { Text = "貼上 (Ctrl+V)", Icon = new FontIcon { Glyph = "\uE77F" } };
            pasteItem.Click += (_, _) => PasteRequested?.Invoke(this, EventArgs.Empty);
            flyout.Items.Add(pasteItem);

            var selectAllItem = new MenuFlyoutItem { Text = "全選 (Ctrl+A)", Icon = new FontIcon { Glyph = "\uE8B3" } };
            selectAllItem.Click += (_, _) => SelectAll();
            flyout.Items.Add(selectAllItem);

            flyout.Items.Add(new MenuFlyoutSeparator());

            var newFolder = new MenuFlyoutItem { Text = "新增資料夾", Icon = new FontIcon { Glyph = "\uE8F4" } };
            newFolder.Click += (_, _) => NewFolderRequested?.Invoke(this, EventArgs.Empty);
            flyout.Items.Add(newFolder);

            var newFile = new MenuFlyoutItem { Text = "新增空白檔案", Icon = new FontIcon { Glyph = "\uE8A5" } };
            newFile.Click += (_, _) => NewFileRequested?.Invoke(this, EventArgs.Empty);
            flyout.Items.Add(newFile);

            flyout.Items.Add(new MenuFlyoutSeparator());

            if (!string.IsNullOrWhiteSpace(currentDir))
            {
                var copyCurrentPath = new MenuFlyoutItem { Text = "複製目前路徑 (Ctrl+Shift+C)", Icon = new FontIcon { Glyph = "\uE71B" } };
                copyCurrentPath.Click += (_, _) => CopyPathRequested?.Invoke(this, [currentDir]);
                flyout.Items.Add(copyCurrentPath);
            }

            var openTerminal = new MenuFlyoutItem { Text = "在此開啟終端機", Icon = new FontIcon { Glyph = "\uE756" } };
            openTerminal.Click += (_, _) => OpenInTerminalRequested?.Invoke(this, currentDir);
            flyout.Items.Add(openTerminal);

            var openExplorer = new MenuFlyoutItem { Text = "在檔案總管中開啟", Icon = new FontIcon { Glyph = "\uEC50" } };
            openExplorer.Click += (_, _) => OpenInExplorerRequested?.Invoke(this, currentDir);
            flyout.Items.Add(openExplorer);

            if (!string.IsNullOrWhiteSpace(currentDir))
            {
                var propertiesItem = new MenuFlyoutItem { Text = "內容 (Alt+Enter)", Icon = new FontIcon { Glyph = "\uE946" } };
                propertiesItem.Click += (_, _) => ShowPropertiesRequested?.Invoke(this, currentDir);
                flyout.Items.Add(propertiesItem);
            }
        }

        return flyout;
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
