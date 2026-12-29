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

    /// <summary>Commits the typed name when the pointer goes down anywhere but the rename box.</summary>
    public void CommitInlineRenameOnOutsidePress(DependencyObject? source)
    {
        if (_inlineRenamingItem is null)
        {
            return;
        }

        var inFileList = false;
        for (var current = source; current is not null; current = VisualTreeHelper.GetParent(current))
        {
            if (ReferenceEquals(current, InlineRenameTextBox))
            {
                return;
            }

            inFileList |= ReferenceEquals(current, FileListArea);
        }

        // This has to run before the tap changes the selection, which would cancel the rename.
        // A press in the file list picks a new selection, so the renamed item must not take it back.
        _ = CommitInlineRenameAsync(keepSelection: !inFileList);
    }

    private async Task CommitInlineRenameAsync(bool keepSelection = true)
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
            await handler(item, newName, keepSelection);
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

}
