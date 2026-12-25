using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.System;
using Windows.UI.Core;

namespace Com.MiniExplorer.Views.Controls;

public sealed partial class ExplorerPaneControl
{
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

    private void OnThumbnailsContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        UpdateIconRequest(args);
    }

    private void UpdateIconRequest(ContainerContentChangingEventArgs args)
    {
        if (args.Item is not FileSystemItem item)
        {
            return;
        }

        if (args.InRecycleQueue)
        {
            _observedTab?.OnItemRecycled(item);
        }
        else
        {
            _observedTab?.OnItemRealized(item);
        }
    }

    private void OnDetailsListViewContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs args)
    {
        UpdateIconRequest(args);
        args.ItemContainer.DragStarting -= OnRowDragStarting;
        args.ItemContainer.DragStarting += OnRowDragStarting;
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

}
