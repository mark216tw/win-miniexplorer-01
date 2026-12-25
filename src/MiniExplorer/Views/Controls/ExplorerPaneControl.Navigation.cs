using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace Com.MiniExplorer.Views.Controls;

// Type-to-jump, keeping the place in a folder, and showing new items.
public sealed partial class ExplorerPaneControl
{
    private readonly TypeAheadSearch _typeAhead = new();

    private void OnFileListCharacterReceived(UIElement sender, CharacterReceivedRoutedEventArgs args)
    {
        if (_inlineRenamingItem is not null
            || args.OriginalSource is TextBox
            || char.IsControl(args.Character)
            || IsKeyDown(VirtualKey.Control)
            || IsKeyDown(VirtualKey.Menu)
            || Pane?.SelectedTab is not { } tab)
        {
            return;
        }

        var listView = GetActiveListViewBase();
        var names = tab.Items.Select(i => i.Name).ToList();
        var current = listView.SelectedItem is FileSystemItem selected ? tab.Items.IndexOf(selected) : -1;
        var index = _typeAhead.Find(names, current, args.Character, DateTime.UtcNow);
        if (index >= 0)
        {
            args.Handled = true;
            SelectAndShow(listView, [tab.Items[index]], scroll: true);
        }
    }

    private DirectoryViewState CaptureViewState()
    {
        var offset = FindDescendant<ScrollViewer>(GetActiveListViewBase())?.VerticalOffset ?? 0;
        return new DirectoryViewState(offset, GetSelectedItems().Select(i => i.FullPath).ToList());
    }

    private void OnObservedTabRevealRequested(object? sender, EventArgs e) => ApplyPendingReveal();

    private void ApplyPendingReveal()
    {
        var tab = _observedTab;
        if (tab is null)
        {
            return;
        }

        // Low priority: the list has to lay out the new items first.
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
        {
            if (!ReferenceEquals(tab, _observedTab))
            {
                return;
            }

            var listView = GetActiveListViewBase();
            if (!ReferenceEquals(listView.ItemsSource, tab.Items) || tab.TakeRevealRequest() is not { } request)
            {
                return;
            }

            if (request.VerticalOffset is { } offset)
            {
                listView.UpdateLayout();
                FindDescendant<ScrollViewer>(listView)?.ChangeView(null, offset, null, disableAnimation: true);
            }

            var wanted = request.Paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var items = tab.Items.Where(i => wanted.Contains(i.FullPath)).ToList();
            if (items.Count == 0)
            {
                return;
            }

            SelectAndShow(listView, items, scroll: request.VerticalOffset is null);
            if (request.BeginRename && items.Count == 1)
            {
                DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => BeginInlineRename(items[0]));
            }
        });
    }

    private void SelectAndShow(ListViewBase listView, IReadOnlyList<FileSystemItem> items, bool scroll)
    {
        listView.SelectedItems.Clear();
        foreach (var item in items)
        {
            listView.SelectedItems.Add(item);
        }

        if (scroll)
        {
            listView.ScrollIntoView(items[0]);
        }

        listView.UpdateLayout();

        // Never pull the keyboard away from the other pane or from a box being typed in.
        if (Pane?.IsActive == true
            && XamlRoot is not null
            && FocusManager.GetFocusedElement(XamlRoot) is not TextBox
            && listView.ContainerFromItem(items[0]) is SelectorItem container)
        {
            container.Focus(FocusState.Programmatic);
        }
    }
}
