using System.ComponentModel;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Com.MiniExplorer.Views.Controls;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace Com.MiniExplorer.Views;

public sealed partial class MainWindow
{
    // Toolbar handlers
    private async void OnReopenTabClick(object sender, RoutedEventArgs e)
    {
        await RunSafeAsync(() => ViewModel.ActivePane.ReopenClosedTabAsync(), "重新開啟頁籤");
    }

    private async void OnPinBookmarkClick(object sender, RoutedEventArgs e)
    {
        await RunSafeAsync(() => ViewModel.PinCurrentFolderAsync(), "加入書籤");
    }

    private async void OnExportBookmarksClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileSavePicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
                SuggestedFileName = "mini-explorer-bookmarks"
            };
            picker.FileTypeChoices.Add("JSON 書籤檔", [".json"]);
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

            var file = await picker.PickSaveFileAsync();
            if (file is null)
            {
                return;
            }

            await ViewModel.BookmarksBar.ExportAsync(file.Path);
            ViewModel.ShowBanner($"已匯出 {ViewModel.BookmarksBar.Bookmarks.Count} 筆書籤至 {file.Name}。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯出書籤失敗。");
            ViewModel.ShowBanner($"匯出書籤失敗：{ex.Message}");
        }
    }

    private async void OnImportBookmarksClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FileOpenPicker
            {
                SuggestedStartLocation = PickerLocationId.DocumentsLibrary
            };
            picker.FileTypeFilter.Add(".json");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

            var file = await picker.PickSingleFileAsync();
            if (file is null)
            {
                return;
            }

            var modeDialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = _localizationService.GetString("ImportBookmarks_Title", "匯入書籤"),
                Content = _localizationService.GetString("ImportBookmarks_Content", "請選擇書籤匯入方式："),
                PrimaryButtonText = _localizationService.GetString("ImportBookmarks_Merge", "合併至現有書籤"),
                SecondaryButtonText = _localizationService.GetString("ImportBookmarks_Replace", "取代全部書籤"),
                CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
                DefaultButton = ContentDialogButton.Primary
            };

            var choice = await modeDialog.ShowAsync();
            if (choice == ContentDialogResult.None)
            {
                return;
            }

            var mode = choice == ContentDialogResult.Secondary
                ? BookmarkImportMode.Replace
                : BookmarkImportMode.Merge;

            var result = await ViewModel.BookmarksBar.ImportAsync(file.Path, mode);
            ViewModel.ShowBanner($"已匯入 {result.ImportedCount} 筆書籤（略過重複 {result.SkippedDuplicateCount} 筆）。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "匯入書籤失敗。");
            ViewModel.ShowBanner($"匯入書籤失敗：{ex.Message}");
        }
    }

    private async void OnCyclePaneCountClick(object sender, RoutedEventArgs e) => await RunSafeAsync(() => ViewModel.CyclePaneCountAsync(), "切換窗格數");
    private async void OnToggleSidebarClick(object sender, RoutedEventArgs e) => await RunSafeAsync(() => ViewModel.ToggleSidebarAsync(), "切換側邊欄");
    private async void OnTogglePreviewPaneClick(object sender, RoutedEventArgs e) => await RunSafeAsync(() => ViewModel.TogglePreviewPaneAsync(), "切換預覽窗格");
    private void OnToggleViewModeClick(object sender, RoutedEventArgs e) => ViewModel.ToggleViewMode();
    private async void OnToggleHiddenFilesClick(object sender, RoutedEventArgs e) => await RunSafeAsync(() => ViewModel.ToggleHiddenFilesAsync(), "切換隱藏檔顯示");

    // Bookmarks bar handlers
    private async void OnBookmarkClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookmarkItem bookmark } && ViewModel.ActiveTab is not null)
        {
            await RunSafeAsync(() => ViewModel.ActiveTab.NavigateAsync(bookmark.Path), "開啟書籤");
        }
    }

    private async void OnBookmarkPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var props = e.GetCurrentPoint(null).Properties;
        if (props.IsMiddleButtonPressed && sender is FrameworkElement { Tag: BookmarkItem bookmark })
        {
            e.Handled = true;
            await RunSafeAsync(() => ViewModel.ActivePane.OpenNewTabAsync(bookmark.Path), "在新頁籤開啟書籤");
        }
    }

    private async void OnBookmarkOpenNewTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookmarkItem bookmark })
        {
            await RunSafeAsync(() => ViewModel.ActivePane.OpenNewTabAsync(bookmark.Path), "在新頁籤開啟書籤");
        }
    }

    private async void OnBookmarkRenameClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: BookmarkItem bookmark })
        {
            return;
        }

        await RunSafeAsync(async () =>
        {
            var box = new TextBox { Text = bookmark.Name, MinWidth = 280 };
            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = _localizationService.GetString("RenameBookmark_Title", "重新命名書籤"),
                PrimaryButtonText = _localizationService.GetString("Dialog_Ok", "確定"),
                CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
                DefaultButton = ContentDialogButton.Primary,
                Content = box
            };

            if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
            {
                ViewModel.BookmarksBar.RenameBookmark(bookmark, box.Text);
            }
        }, "重新命名書籤");
    }

    private void OnBookmarkRemoveClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookmarkItem bookmark })
        {
            ViewModel.BookmarksBar.RemoveBookmark(bookmark);
        }
    }

    // Drop targets outside the panes
    private async void OnDropTargetDragEnter(object sender, DragEventArgs e)
    {
        await RunSafeAsync(() => FileDragDrop.ReadExternalPathsAsync(e), "讀取拖曳項目");
    }

    // Reached only when no drop target underneath took the drag.
    private void OnRootDragOver(object sender, DragEventArgs e) => FileDragDrop.Reject(e);

    private void OnFolderTreeDragOver(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            FileDragDrop.Over(e, node.FullPath);
        }
    }

    private async void OnFolderTreeDrop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            await DropOnFolderAsync(e, node.FullPath);
        }
    }

    private async void OnFolderTreePointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (e.GetCurrentPoint(null).Properties.IsMiddleButtonPressed
            && sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            e.Handled = true;
            await RunSafeAsync(() => ViewModel.ActivePane.OpenNewTabAsync(node.FullPath), "在新頁籤開啟資料夾");
        }
    }

    private void OnBookmarkDragOver(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookmarkItem bookmark })
        {
            FileDragDrop.Over(e, bookmark.Path);
        }
    }

    private async void OnBookmarkDrop(object sender, DragEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookmarkItem bookmark })
        {
            await DropOnFolderAsync(e, bookmark.Path);
        }
    }

    private async Task DropOnFolderAsync(DragEventArgs e, string destination)
    {
        await RunSafeAsync(async () =>
        {
            if (await FileDragDrop.DropAsync(e, destination) is { } drop)
            {
                await HandleFilesDroppedAsync(GetActivePaneControl(), drop.Paths, drop.Destination, drop.IsMove);
            }
        }, "放下拖曳項目");
    }

    private async void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsViewModel.AutoSyncTreeToFolder))
        {
            if (ViewModel.Settings.AutoSyncTreeToFolder)
            {
                _treePath = null;
                await SyncTreeToActiveFolderAsync();
            }
            else
            {
                _treeSyncCts?.Cancel();
                _treePath = null;
            }
        }
        else if (e.PropertyName == nameof(SettingsViewModel.AutoRefreshDrives))
        {
            if (ViewModel.Settings.AutoRefreshDrives)
            {
                _driveTimer.Start();
                await RunSafeAsync(() => ViewModel.FolderTree.RefreshDrivesAsync(), "更新磁碟清單");
            }
            else
            {
                _driveTimer.Stop();
            }
        }
    }

    // The tree follows the folder shown in the active pane.
    private async Task SyncTreeToActiveFolderAsync()
    {
        if (!ViewModel.Settings.AutoSyncTreeToFolder)
        {
            return;
        }

        var path = ViewModel.ActiveTab?.CurrentPath;
        if (string.IsNullOrEmpty(path)
            || !ViewModel.IsSidebarVisible
            || string.Equals(path, _treePath, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        _treePath = path;
        _treeSyncCts?.Cancel();
        var cts = new CancellationTokenSource();
        _treeSyncCts = cts;

        // Someone who navigated from quick access keeps that selection.
        if (QuickAccessTreeView.SelectedItem is FolderTreeNode quick
            && string.Equals(quick.FullPath, path, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        await RunSafeAsync(async () =>
        {
            FolderTreeNode? node;
            try
            {
                node = await ViewModel.FolderTree.RevealAsync(path, cts.Token);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested)
            {
                return;
            }

            if (node is null || cts.IsCancellationRequested)
            {
                return;
            }

            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                if (cts.IsCancellationRequested)
                {
                    return;
                }

                QuickAccessTreeView.SelectedItem = null;
                DrivesTreeView.SelectedItem = node;
                DrivesTreeView.UpdateLayout();
                (DrivesTreeView.ContainerFromItem(node) as FrameworkElement)?.StartBringIntoView();
            });
        }, "同步資料夾樹");
    }

    // Plugged and unplugged drives show up without restarting.
    private async void OnDriveTimerTick(Microsoft.UI.Dispatching.DispatcherQueueTimer sender, object args)
    {
        if (!ViewModel.Settings.AutoRefreshDrives)
        {
            return;
        }

        await RunSafeAsync(() => ViewModel.FolderTree.RefreshDrivesAsync(), "更新磁碟清單");
    }

    // Folder tree handlers
    private async void OnFolderTreeExpanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (args.Item is FolderTreeNode node)
        {
            await RunSafeAsync(() => ViewModel.FolderTree.LoadChildrenAsync(node), "展開資料夾");
        }
    }

    private async void OnFolderTreeItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is FolderTreeNode node && ViewModel.ActiveTab is not null)
        {
            await RunSafeAsync(() => ViewModel.ActiveTab.NavigateAsync(node.FullPath), "開啟資料夾");
        }
    }

    private async void OnFolderTreeOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node } && ViewModel.ActiveTab is not null)
        {
            await RunSafeAsync(() => ViewModel.ActiveTab.NavigateAsync(node.FullPath), "開啟資料夾");
        }
    }

    private async void OnFolderTreeOpenNewTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            await RunSafeAsync(() => ViewModel.ActivePane.OpenNewTabAsync(node.FullPath), "在新頁籤開啟資料夾");
        }
    }

    private async void OnFolderTreePinBookmarkClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            await RunSafeAsync(() => HandlePinBookmarkAsync(node.FullPath), "加入書籤");
        }
    }

    private void OnFolderTreeCopyPathClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            HandleCopyPaths([node.FullPath]);
        }
    }

    private void OnFolderTreeOpenTerminalClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            _fileOperationService.OpenInTerminal(node.FullPath);
        }
    }

    private void OnFolderTreeOpenExplorerClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            _fileOperationService.OpenInExplorer(node.FullPath);
        }
    }

    private void OnFolderTreeSystemMenuClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            HandleShowSystemContextMenu(
                GetActivePaneControl(),
                [node.FullPath],
                () => ForgetDeletedTreeNode(node),
                () => RenameTreeNode(node));
        }
    }

    // Right-click goes straight to the Windows menu; Shift+right-click keeps the app's own.
    private void OnFolderTreeContextRequested(UIElement sender, ContextRequestedEventArgs args)
    {
        if (sender is not FrameworkElement { Tag: FolderTreeNode node } element)
        {
            return;
        }

        // The app menu is an attached flyout: a ContextFlyout would keep this event from arriving.
        args.Handled = true;
        if (IsModifierDown(VirtualKey.Shift) != ViewModel.Settings.PreferAppContextMenu)
        {
            FlyoutBase.ShowAttachedFlyout(element);
            return;
        }

        DispatcherQueue.TryEnqueue(() => ShowSystemContextMenu([node.FullPath], verb =>
        {
            if (TryHandleDeleteVerb(verb, GetActivePaneControl(), [node.FullPath], () => ForgetDeletedTreeNode(node)))
            {
                return true;
            }

            if (TryHandleRenameVerb(verb, () => RenameTreeNode(node)))
            {
                return true;
            }

            if (verb is not ("open" or "explore") || ViewModel.ActiveTab is not { } tab)
            {
                return false;
            }

            _ = RunSafeAsync(() => tab.NavigateAsync(node.FullPath), "開啟資料夾");
            return true;
        }));
    }

    private async void RenameTreeNode(FolderTreeNode node)
    {
        // A drive's label is not a path that can be renamed.
        if (Path.GetDirectoryName(node.FullPath) is null)
        {
            ViewModel.ShowBanner("磁碟名稱請在 Windows 檔案總管中變更。");
            return;
        }

        var item = new FileSystemItem
        {
            Name = Path.GetFileName(node.FullPath),
            FullPath = node.FullPath,
            IsDirectory = true
        };
        await RunSafeAsync(() => HandleRenameAsync(GetActivePaneControl(), item), "重新命名");
    }

    private void ForgetDeletedTreeNode(FolderTreeNode node)
    {
        if (!Directory.Exists(node.FullPath))
        {
            ViewModel.FolderTree.Remove(node);
        }
    }

    private void OnFolderTreePropertiesClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            HandleShowProperties(node.FullPath);
        }
    }

}
