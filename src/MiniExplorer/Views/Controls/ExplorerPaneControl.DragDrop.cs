using System.Runtime.InteropServices.WindowsRuntime;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.ApplicationModel.DataTransfer;
using Windows.Foundation;
using Windows.Graphics.Imaging;
using Windows.Storage;

namespace Com.MiniExplorer.Views.Controls;

// Dragging files out of and into the pane, and dragging tabs between panes.
public sealed partial class ExplorerPaneControl
{
    private static readonly TimeSpan TabHoverDelay = TimeSpan.FromMilliseconds(600);

    // Shared by all panes: the tab being dragged and where it came from.
    private static (ExplorerPaneViewModel Source, ExplorerTabViewModel Tab)? _draggedTab;

    private Microsoft.UI.Dispatching.DispatcherQueueTimer? _tabHoverTimer;
    private ExplorerTabViewModel? _hoveredTab;

    private async void OnFileDragItemsStarting(object sender, DragItemsStartingEventArgs e)
    {
        CancelPendingInlineRename();
        CancelInlineRename();

        var dragged = e.Items.OfType<FileSystemItem>().ToList();
        if (dragged.Count == 0)
        {
            return;
        }

        FileDragDrop.InternalPaths = dragged.Select(i => i.FullPath).ToList();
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
                    Helpers.DiagnosticTrace.Record($"Drag item skipped: {item.FullPath} ({ex.Message})");
                }
            }

            if (storageItems.Count > 0)
            {
                e.Data.SetStorageItems(storageItems);
                e.Data.RequestedOperation = DataPackageOperation.Copy | DataPackageOperation.Move;
            }
        }, "開始拖曳項目");
    }

    private void OnFileDragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        FileDragDrop.InternalPaths = null;
    }

    // Raised on the row itself; replaces the default row snapshot with one that omits date and size.
    private async void OnRowDragStarting(UIElement sender, DragStartingEventArgs args)
    {
        if (sender is not SelectorItem { ContentTemplateRoot: Panel row })
        {
            return;
        }

        var deferral = args.GetDeferral();
        var position = args.GetPosition(row);
        try
        {
            await RunSafeAsync(async () =>
            {
                var image = await RenderDragImageAsync(row);
                var scale = XamlRoot.RasterizationScale;
                var anchor = new Point(Math.Min(position.X * scale, image.PixelWidth), position.Y * scale);
                args.DragUI.SetContentFromSoftwareBitmap(image, anchor);
            }, "產生拖曳預覽");
        }
        finally
        {
            deferral.Complete();
        }
    }

    // Renders the wanted cells one by one and joins them, so the row on screen is never touched (no flicker).
    private static async Task<SoftwareBitmap> RenderDragImageAsync(Panel row)
    {
        var parts = new List<(byte[] Pixels, int Width, int Height)>();
        foreach (var cell in row.Children.OfType<FrameworkElement>())
        {
            if (cell.Tag is "DateModified" or "Size" || cell.Visibility != Visibility.Visible || cell.ActualWidth <= 0)
            {
                continue;
            }

            var render = new RenderTargetBitmap();
            await render.RenderAsync(cell);
            parts.Add(((await render.GetPixelsAsync()).ToArray(), render.PixelWidth, render.PixelHeight));
        }

        var width = parts.Sum(part => part.Width);
        var height = parts.Max(part => part.Height);
        var pixels = new byte[width * height * 4];
        var left = 0;
        foreach (var part in parts)
        {
            var top = (height - part.Height) / 2;
            for (var y = 0; y < part.Height; y++)
            {
                Array.Copy(part.Pixels, y * part.Width * 4, pixels, (((top + y) * width) + left) * 4, part.Width * 4);
            }

            left += part.Width;
        }

        return SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(), BitmapPixelFormat.Bgra8, width, height, BitmapAlphaMode.Premultiplied);
    }

    private async void OnAreaDragEnter(object sender, DragEventArgs e)
    {
        await RunSafeAsync(() => FileDragDrop.ReadExternalPathsAsync(e), "讀取拖曳項目");
    }

    private void OnAreaDragOver(object sender, DragEventArgs e)
    {
        if (ResolveListDestination(e) is { } destination)
        {
            FileDragDrop.Over(e, destination);
        }
    }

    private async void OnAreaDrop(object sender, DragEventArgs e)
    {
        if (ResolveListDestination(e) is { } destination)
        {
            await DropOnAsync(e, destination);
        }
    }

    // A folder row or tile receives the drop itself; anywhere else means the current folder.
    private string? ResolveListDestination(DragEventArgs e)
    {
        // Rows do not accept drops themselves, so the event never names them; find the one under the pointer.
        var listView = GetActiveListViewBase();
        foreach (var element in VisualTreeHelper.FindElementsInHostCoordinates(e.GetPosition(null), listView))
        {
            if (element is SelectorItem container
                && listView.ItemFromContainer(container) is FileSystemItem { IsDirectory: true } folder)
            {
                return folder.FullPath;
            }
        }

        return Pane?.SelectedTab?.CurrentPath;
    }

    private void OnBreadcrumbDragOver(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BreadcrumbSegment segment })
        {
            FileDragDrop.Over(e, segment.FullPath);
        }
    }

    private async void OnBreadcrumbDrop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BreadcrumbSegment segment })
        {
            await DropOnAsync(e, segment.FullPath);
        }
    }

    private async Task DropOnAsync(DragEventArgs e, string destination)
    {
        await RunSafeAsync(async () =>
        {
            if (await FileDragDrop.DropAsync(e, destination) is { } drop)
            {
                FilesDropped?.Invoke(this, drop);
            }
        }, "放下拖曳項目");
    }

    // Holding files over a tab opens it, so they can be dropped further in.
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
            _tabHoverTimer.Tick += (_, _) =>
            {
                if (Pane is not null && _hoveredTab is not null && Pane.Tabs.Contains(_hoveredTab))
                {
                    Pane.SelectedTab = _hoveredTab;
                }
            };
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
            await DropOnAsync(e, tab.CurrentPath);
        }
    }

    private void OnTabDragStarting(TabView sender, TabViewTabDragStartingEventArgs args)
    {
        if (Pane is not null && args.Item is ExplorerTabViewModel tab)
        {
            _draggedTab = (Pane, tab);
            args.Data.RequestedOperation = DataPackageOperation.Move;
        }
    }

    private void OnTabDragCompleted(TabView sender, TabViewTabDragCompletedEventArgs args) => _draggedTab = null;

    private void OnTabStripDragOver(object sender, DragEventArgs e)
    {
        if (_draggedTab is { } dragged && Pane is not null && !ReferenceEquals(dragged.Source, Pane))
        {
            e.AcceptedOperation = DataPackageOperation.Move;
            e.Handled = true;
        }
    }

    private void OnTabStripDrop(object sender, DragEventArgs e)
    {
        if (_draggedTab is not { } dragged || Pane is not { } pane || ReferenceEquals(dragged.Source, pane))
        {
            return;
        }

        _draggedTab = null;
        e.Handled = true;

        // Insert before the first tab whose middle is right of the pointer.
        var index = pane.Tabs.Count;
        for (var i = 0; i < pane.Tabs.Count; i++)
        {
            if (PaneTabView.ContainerFromIndex(i) is TabViewItem item
                && e.GetPosition(item).X < item.ActualWidth / 2)
            {
                index = i;
                break;
            }
        }

        // The source TabView is still finishing the drag; change its items afterwards.
        DispatcherQueue.TryEnqueue(async () =>
        {
            await RunSafeAsync(() => pane.AdoptTabAsync(dragged.Source, dragged.Tab, index), "移動頁籤");
            PaneActivated?.Invoke(this, pane);
        });
    }
}
