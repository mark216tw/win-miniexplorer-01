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
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace Com.MiniExplorer.Views;

public sealed partial class MainWindow
{
    private async Task HandleOpenItemAsync(ExplorerPaneControl paneControl, FileSystemItem item)
    {
        if (item.IsDirectory)
        {
            if (paneControl.Pane?.SelectedTab is not null)
            {
                try
                {
                    await paneControl.Pane.SelectedTab.NavigateAsync(item.FullPath);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "開啟資料夾失敗：{Path}", item.FullPath);
                    ViewModel.ShowBanner($"無法開啟資料夾：{ex.Message}");
                }
            }
        }
        else
        {
            try
            {
                _fileOperationService.OpenItem(item.FullPath);
            }
            catch (Exception ex)
            {
                ViewModel.ShowBanner($"無法開啟檔案：{ex.Message}");
            }
        }
    }

    /// <summary>Selects whatever appeared in the pane's folder while the operation ran.</summary>
    private static async Task RevealingNewItemsAsync(ExplorerPaneControl paneControl, Func<Task> operation)
    {
        var tab = paneControl.Pane?.SelectedTab;
        var directory = tab?.CurrentPath;
        var before = tab?.Items.Select(i => i.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);

        await operation();

        if (tab is null || before is null || !string.Equals(tab.CurrentPath, directory, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var added = tab.Items.Select(i => i.FullPath).Where(p => !before.Contains(p)).ToList();
        if (added.Count > 0)
        {
            tab.RequestReveal(added);
        }
    }

    private async Task HandleCopyOrCutAsync(IReadOnlyList<FileSystemItem> items, bool isCut)
    {
        if (items.Count == 0)
        {
            return;
        }

        try
        {
            var paths = items.Select(i => i.FullPath).ToList();
            await _fileOperationService.CopyToClipboardAsync(paths, isCut);
            ViewModel.CutItems.Set(isCut ? paths : []);
            ViewModel.ShowBanner(isCut
                ? $"已剪下 {items.Count} 個項目至剪貼簿。"
                : $"已複製 {items.Count} 個項目至剪貼簿。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "剪貼簿操作失敗。");
            ViewModel.ShowBanner($"剪貼簿操作失敗：{ex.Message}");
        }
    }

    private void HandleOpenWith(string path)
    {
        try
        {
            _fileOperationService.OpenWith(path);
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"無法開啟「開啟方式」：{ex.Message}");
        }
    }

    private void HandleRunAsAdmin(string path)
    {
        try
        {
            _fileOperationService.RunAsAdministrator(path);
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"無法以系統管理員身分執行：{ex.Message}");
        }
    }

    private async Task HandleDuplicateAsync(ExplorerPaneControl paneControl, IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        try
        {
            var result = await _fileOperationService.DuplicateItemsAsync(items.Select(i => i.FullPath).ToList());
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            ViewModel.ShowOperationResult(result, $"已建立 {result.CompletedCount} 個項目複本。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "建立複本失敗。");
            ViewModel.ShowBanner($"建立複本失敗：{ex.Message}");
        }
    }

    private async Task HandleCopyOrMoveToFolderAsync(
        ExplorerPaneControl paneControl,
        IReadOnlyList<FileSystemItem> items,
        bool isMove)
    {
        if (items.Count == 0)
        {
            return;
        }

        try
        {
            var picker = new FolderPicker
            {
                SuggestedStartLocation = PickerLocationId.ComputerFolder
            };
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

            var folder = await picker.PickSingleFolderAsync();
            if (folder is null || string.IsNullOrWhiteSpace(folder.Path))
            {
                return;
            }

            var paths = items.Select(i => i.FullPath).ToList();
            var result = isMove
                ? await _fileOperationService.MoveItemsAsync(paths, folder.Path)
                : await _fileOperationService.CopyItemsAsync(paths, folder.Path);
            ViewModel.ShowOperationResult(result, isMove
                ? $"已移動 {result.CompletedCount} 個項目至「{folder.Name}」。"
                : $"已複製 {result.CompletedCount} 個項目至「{folder.Name}」。");

            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "複製／移動至指定資料夾失敗。");
            ViewModel.ShowBanner($"操作失敗：{ex.Message}");
        }
    }

    private void HandleCopyNames(IReadOnlyList<string> names)
    {
        if (names.Count == 0)
        {
            return;
        }

        try
        {
            _fileOperationService.CopyTextToClipboard(string.Join(Environment.NewLine, names));
            ViewModel.ShowBanner(names.Count == 1
                ? "已複製名稱至剪貼簿。"
                : $"已複製 {names.Count} 筆名稱至剪貼簿。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "複製名稱失敗。");
            ViewModel.ShowBanner($"複製名稱失敗：{ex.Message}");
        }
    }

    private async Task HandleUndoAsync()
    {
        if (_isUndoing)
        {
            return;
        }

        _isUndoing = true;
        try
        {
            UndoResult? result = null;
            if (_fileOperationService.History.Peek() is { Kind: UndoKind.Rename, Transfers: [var rename] }
                && Directory.Exists(rename.Destination))
            {
                // Undoing a folder rename is a rename too: the tabs inside have to let go and follow.
                await MoveFolderFollowingTabsAsync(rename.Destination, async () =>
                {
                    result = await _fileOperationService.UndoAsync();
                    return result is { FailedCount: 0 } ? rename.Source : rename.Destination;
                });
            }
            else
            {
                result = await _fileOperationService.UndoAsync();
            }

            if (result is null)
            {
                ViewModel.ShowBanner(_localizationService.GetString("Undo_Nothing", "沒有可復原的操作。"));
                return;
            }

            var restored = result.RestoredPaths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var pane in new[] { ViewModel.LeftPane, ViewModel.RightPane, ViewModel.ThirdPane })
            {
                if (pane.SelectedTab is { } tab)
                {
                    await tab.RefreshAsync();
                }
            }

            var active = ViewModel.ActiveTab;
            var visible = active?.Items.Where(i => restored.Contains(i.FullPath)).Select(i => i.FullPath).ToList();
            if (visible is { Count: > 0 })
            {
                active!.RequestReveal(visible);
            }

            ViewModel.ShowBanner(result.FailedCount == 0
                ? _localizationService.GetFormatted("Undo_Done", "已復原：{0}。", result.Action.Description)
                : _localizationService.GetFormatted(
                    "Undo_Partial",
                    "復原{0}時，有 {1} 個項目無法還原（已不存在或原名稱已被使用）。",
                    result.Action.Description,
                    result.FailedCount));
        }
        finally
        {
            _isUndoing = false;
        }
    }

    private async Task HandleCreateQuickFileAsync(ExplorerPaneControl paneControl, string defaultFileName)
    {
        var tab = paneControl.Pane?.SelectedTab;
        if (tab is null || string.IsNullOrWhiteSpace(tab.CurrentPath))
        {
            return;
        }

        try
        {
            var createdPath = await _fileOperationService.CreateFileAsync(tab.CurrentPath, defaultFileName);
            await RevealCreatedItemAsync(tab, createdPath);
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"建立失敗：{ex.Message}");
        }
    }

    // Verbs the app carries out itself: the shell has no view of ours to rename in or open folders into,
    // and a delete it performs would be missing from Ctrl+Z.
    private void HandleDirectSystemContextMenu(ExplorerPaneControl paneControl, IReadOnlyList<FileSystemItem> items)
    {
        if (items.Count == 0)
        {
            return;
        }

        var single = items.Count == 1 ? items[0] : null;
        var paths = items.Select(i => i.FullPath).ToList();
        ShowSystemContextMenu(paths, verb =>
        {
            if (TryHandleDeleteVerb(verb, paneControl, paths))
            {
                return true;
            }

            if (single is null)
            {
                return false;
            }

            if (verb == "rename")
            {
                paneControl.Pane?.SelectedTab?.RequestReveal([single.FullPath], beginRename: true);
                return true;
            }

            if (verb is "open" or "explore" && single.IsDirectory)
            {
                _ = RunSafeAsync(() => HandleOpenItemAsync(paneControl, single), "開啟項目");
                return true;
            }

            return false;
        });
    }

    private bool TryHandleDeleteVerb(
        string verb,
        ExplorerPaneControl paneControl,
        IReadOnlyList<string> paths,
        Action? completed = null)
    {
        if (verb != "delete")
        {
            return false;
        }

        // Read now: the key may be released before the delete gets to run.
        var permanent = IsModifierDown(VirtualKey.Shift);
        DispatcherQueue.TryEnqueue(async () =>
        {
            await RunSafeAsync(() => HandleDeleteAsync(paneControl, paths, permanent), "刪除項目");
            completed?.Invoke();
        });
        return true;
    }

    private void ShowSystemContextMenu(IReadOnlyList<string> paths, Func<string, bool>? handleVerb, bool extendedVerbs = false)
    {
        var hwnd = WindowNative.GetWindowHandle(this);
        if (!_shellContextMenuService.ShowContextMenu(hwnd, paths, extendedVerbs, handleVerb))
        {
            ViewModel.ShowBanner("無法顯示 Windows 系統右鍵選單。");
        }
    }

    private void HandleShowSystemContextMenu(
        ExplorerPaneControl paneControl,
        IReadOnlyList<string> paths,
        Action? deleted = null,
        Action? rename = null)
    {
        if (paths.Count == 0)
        {
            return;
        }

        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        ShowSystemContextMenu(
            paths,
            verb => TryHandleRenameVerb(verb, rename) || TryHandleDeleteVerb(verb, paneControl, paths, deleted),
            shift);
    }

    // The shell can only rename inside its own file view, so the app does it.
    private bool TryHandleRenameVerb(string verb, Action? rename)
    {
        if (verb != "rename" || rename is null)
        {
            return false;
        }

        DispatcherQueue.TryEnqueue(() => rename());
        return true;
    }

    private void HandleShowSystemBackgroundContextMenu(ExplorerPaneControl paneControl, string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            return;
        }

        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        var hwnd = WindowNative.GetWindowHandle(this);
        // Paste goes through the app so that it can be undone and the new items get selected.
        bool HandleVerb(string verb)
        {
            if (verb != "paste")
            {
                return false;
            }

            DispatcherQueue.TryEnqueue(async () =>
                await RevealingNewItemsAsync(paneControl, () => HandlePasteAsync(paneControl)));
            return true;
        }

        if (!_shellContextMenuService.ShowBackgroundContextMenu(hwnd, directoryPath, shift, HandleVerb))
        {
            ViewModel.ShowBanner("無法顯示 Windows 系統右鍵選單。");
        }
    }

    private async Task HandleOpenInOtherPaneAsync(ExplorerPaneControl sourcePaneControl, string path)
    {
        var targetPane = ViewModel.GetOtherPane(sourcePaneControl.Pane);
        if (targetPane is null)
        {
            return;
        }

        if (targetPane.SelectedTab is not null)
        {
            await targetPane.SelectedTab.NavigateAsync(path);
        }
        else
        {
            await targetPane.OpenNewTabAsync(path);
        }
    }

    private async Task HandlePinBookmarkAsync(string path)
    {
        if (ViewModel.BookmarksBar.AddBookmark(path))
        {
            ViewModel.ShowBanner($"已將「{PathHelper.GetDisplayName(path)}」加入書籤列。");
            await ViewModel.SaveSettingsAsync();
        }
        else
        {
            ViewModel.ShowBanner("此資料夾已在書籤列中。");
        }
    }

    private void HandleCopyPaths(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        try
        {
            var text = string.Join(Environment.NewLine, paths);
            _fileOperationService.CopyTextToClipboard(text);
            ViewModel.ShowBanner(paths.Count == 1
                ? "已複製完整路徑至剪貼簿。"
                : $"已複製 {paths.Count} 筆路徑至剪貼簿。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "複製路徑失敗。");
            ViewModel.ShowBanner($"複製路徑失敗：{ex.Message}");
        }
    }

    private void HandleShowProperties(string path)
    {
        try
        {
            _fileOperationService.ShowProperties(path);
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"無法開啟內容視窗：{ex.Message}");
        }
    }

    private async Task HandlePasteIntoFolderAsync(ExplorerPaneControl paneControl, string targetDirectory)
    {
        if (string.IsNullOrWhiteSpace(targetDirectory))
        {
            return;
        }

        try
        {
            var result = await _fileOperationService.PasteFromClipboardAsync(targetDirectory);
            if (result.RequestedCount > 0)
            {
                if (paneControl.Pane?.SelectedTab is not null)
                {
                    await paneControl.Pane.SelectedTab.RefreshAsync();
                }

                ViewModel.ShowOperationResult(
                    result,
                    $"已貼上 {result.CompletedCount} 個項目至「{PathHelper.GetDisplayName(targetDirectory)}」。");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "貼上至資料夾失敗。");
            ViewModel.ShowBanner($"貼上失敗：{ex.Message}");
        }
    }

    private async Task HandlePasteAsync(ExplorerPaneControl paneControl)
    {
        var tab = paneControl.Pane?.SelectedTab;
        if (tab is null || string.IsNullOrWhiteSpace(tab.CurrentPath))
        {
            return;
        }

        try
        {
            var result = await _fileOperationService.PasteFromClipboardAsync(tab.CurrentPath);
            if (result.RequestedCount > 0)
            {
                await tab.RefreshAsync();
                ViewModel.ShowOperationResult(result, $"已貼上 {result.CompletedCount} 個項目。");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "貼上項目失敗。");
            ViewModel.ShowBanner($"貼上失敗：{ex.Message}");
        }
    }

    private async Task HandleFilesDroppedAsync(
        ExplorerPaneControl paneControl,
        IReadOnlyList<string> paths,
        string destination,
        bool isMove)
    {
        try
        {
            var result = isMove
                ? await _fileOperationService.MoveItemsAsync(paths, destination)
                : await _fileOperationService.CopyItemsAsync(paths, destination);

            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            ViewModel.ShowOperationResult(result, isMove
                ? $"已移動 {result.CompletedCount} 個項目。"
                : $"已複製 {result.CompletedCount} 個項目。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "拖放檔案操作失敗。");
            ViewModel.ShowBanner($"拖放失敗：{ex.Message}");
        }
    }

    private async Task HandleRenameAsync(ExplorerPaneControl paneControl, FileSystemItem item)
    {
        var inputBox = new TextBox
        {
            Text = item.Name,
            MinWidth = 320
        };

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = _localizationService.GetString("Rename_Title", "重新命名"),
            PrimaryButtonText = _localizationService.GetString("Dialog_Ok", "確定"),
            CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
            DefaultButton = ContentDialogButton.Primary,
            Content = inputBox
        };

        inputBox.SelectAll();
        var result = await dialog.ShowAsync();
        if (result != ContentDialogResult.Primary)
        {
            return;
        }

        var newName = inputBox.Text.Trim();
        await CommitRenameAsync(paneControl, item, newName);
    }

    private async Task<bool> CommitRenameAsync(ExplorerPaneControl paneControl, FileSystemItem item, string newName, bool keepSelection = true)
    {
        var trimmed = newName.Trim();
        if (string.Equals(trimmed, item.Name, StringComparison.Ordinal))
        {
            return true;
        }

        if (!PathHelper.IsValidFileName(trimmed))
        {
            ViewModel.ShowBanner("檔名無效或包含不允許字元。");
            return false;
        }

        try
        {
            // Committing by clicking elsewhere must not pull the selection back.
            var wasSelected = keepSelection && paneControl.GetSelectedItems().Contains(item);
            var newPath = await RenameFollowingTabsAsync(item, trimmed);
            if (paneControl.Pane?.SelectedTab is { } tab)
            {
                await tab.RefreshAsync();
                if (wasSelected)
                {
                    tab.RequestReveal([newPath]);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"重新命名失敗：{ex.Message}");
            return false;
        }
    }

    private Task<string> RenameFollowingTabsAsync(FileSystemItem item, string newName)
    {
        Task<string> Rename() => _fileOperationService.RenameItemAsync(item.FullPath, newName);
        return item.IsDirectory ? MoveFolderFollowingTabsAsync(item.FullPath, Rename) : Rename();
    }

    /// <summary>Runs an operation that changes a folder's path and takes the open tabs along.</summary>
    /// <param name="folder">The folder's current path.</param>
    /// <param name="move">Returns the folder's path afterwards.</param>
    private async Task<string> MoveFolderFollowingTabsAsync(string folder, Func<Task<string>> move)
    {
        var inside = ViewModel.Tabs.Items.Where(t => t.ReleaseWatcherInside(folder)).ToList();
        string newPath;
        try
        {
            newPath = await move();
        }
        catch
        {
            inside.ForEach(t => t.RestoreWatcher());
            throw;
        }

        ViewModel.FolderTree.Rename(folder, newPath);
        foreach (var tab in inside)
        {
            await tab.RelocateAsync(newPath + tab.CurrentPath[folder.Length..]);
            tab.RestoreWatcher();
        }

        return newPath;
    }

    private async Task HandleDeleteAsync(
        ExplorerPaneControl paneControl,
        IReadOnlyList<string> paths,
        bool permanent)
    {
        if (paths.Count == 0)
        {
            return;
        }

        if (permanent)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = _localizationService.GetString("ConfirmDeleteTitle", "確認永久刪除"),
                Content = $"確定要永久刪除選取的 {paths.Count} 個項目嗎？此操作無法復原。",
                PrimaryButtonText = _localizationService.GetString("ConfirmDeletePrimary", "永久刪除"),
                CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
                DefaultButton = ContentDialogButton.Close
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }
        }

        try
        {
            var result = await _fileOperationService.DeleteItemsAsync(paths, permanent);
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            ViewModel.ShowOperationResult(
                result,
                permanent
                    ? $"已永久刪除 {result.CompletedCount} 個項目。"
                    : $"已將 {result.CompletedCount} 個項目移至資源回收筒。",
                isRecycle: !permanent);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "刪除項目失敗。");
            ViewModel.ShowBanner($"刪除失敗：{ex.Message}");
        }
    }

    private async Task HandleCreateNewItemAsync(ExplorerPaneControl paneControl, bool isFolder)
    {
        var tab = paneControl.Pane?.SelectedTab;
        if (tab is null || string.IsNullOrWhiteSpace(tab.CurrentPath))
        {
            return;
        }

        try
        {
            var createdPath = isFolder
                ? await _fileOperationService.CreateFolderAsync(tab.CurrentPath, "新資料夾")
                : await _fileOperationService.CreateFileAsync(tab.CurrentPath, "新增文字文件.txt");
            await RevealCreatedItemAsync(tab, createdPath);
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"建立失敗：{ex.Message}");
        }
    }

    private static async Task RevealCreatedItemAsync(ExplorerTabViewModel tab, string createdPath)
    {
        tab.FilterText = string.Empty;
        await tab.RefreshAsync();
        tab.RequestReveal([createdPath], beginRename: true);
    }

}
