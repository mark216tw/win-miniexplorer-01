using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Input;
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
        if (e.GetCurrentPoint(activeListView).Properties.IsMiddleButtonPressed)
        {
            var (folder, _) = HitTestFileListSource(
                e.OriginalSource as DependencyObject,
                activeListView,
                relativeTo => e.GetCurrentPoint(relativeTo).Position);
            if (folder is { IsDirectory: true })
            {
                e.Handled = true;
                OpenInNewTabRequested?.Invoke(this, folder.FullPath);
            }

            return;
        }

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

}
