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
    private void OnRootPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        if (!ctrl)
        {
            return;
        }

        var delta = e.GetCurrentPoint(RootGrid).Properties.MouseWheelDelta;
        if (delta == 0)
        {
            return;
        }

        ViewModel.StepDisplayFontSize(delta > 0 ? 1 : -1);
        e.Handled = true;
    }

    // A file row marks Enter as handled, so this has to hear handled events too.
    private async void OnRootEnterKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var onFileRow = e.OriginalSource is Microsoft.UI.Xaml.Controls.Primitives.SelectorItem { Content: FileSystemItem };
        if (e.Key != VirtualKey.Enter
            || (e.Handled && !onFileRow)
            || e.OriginalSource is TextBox or Button
            || IsModifierDown(VirtualKey.Control)
            || IsModifierDown(VirtualKey.Menu)
            || IsModifierDown(VirtualKey.Shift))
        {
            return;
        }

        var paneControl = GetActivePaneControl();
        var selected = paneControl.GetSelectedItems();
        if (selected.Count == 1)
        {
            e.Handled = true;
            await RunSafeAsync(() => HandleOpenItemAsync(paneControl, selected[0]), "開啟項目");
        }
    }

    private static bool IsModifierDown(VirtualKey key) =>
        InputKeyboardSource.GetKeyStateForCurrentThread(key).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

    private async void OnRootPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        // Blank areas take no focus, so LostFocus alone would leave the typed name to be discarded.
        foreach (var paneControl in new[] { LeftPaneControl, RightPaneControl, ThirdPaneControl })
        {
            paneControl.CommitInlineRenameOnOutsidePress(e.OriginalSource as DependencyObject);
        }

        var properties = e.GetCurrentPoint(RootGrid).Properties;
        if ((!properties.IsXButton1Pressed && !properties.IsXButton2Pressed) || ViewModel.ActiveTab is not { } tab)
        {
            return;
        }

        e.Handled = true;
        if (properties.IsXButton1Pressed)
        {
            await RunSafeAsync(() => tab.GoBackAsync(), "上一頁");
        }
        else
        {
            await RunSafeAsync(() => tab.GoForwardAsync(), "下一頁");
        }
    }

    private async void OnClipboardContentChanged(object? sender, object e) => await SyncCutItemsAsync();

    private async void OnWindowActivated(object sender, Microsoft.UI.Xaml.WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != Microsoft.UI.Xaml.WindowActivationState.Deactivated)
        {
            await SyncCutItemsAsync();
        }
    }

    // Dims whatever the clipboard currently holds as "cut", including cuts made in other programs.
    private async Task SyncCutItemsAsync()
    {
        try
        {
            var content = Clipboard.GetContent();
            if (content.Contains(StandardDataFormats.StorageItems)
                && content.RequestedOperation.HasFlag(DataPackageOperation.Move)
                && !content.RequestedOperation.HasFlag(DataPackageOperation.Copy))
            {
                var items = await content.GetStorageItemsAsync();
                ViewModel.CutItems.Set(items.Select(i => i.Path));
            }
            else
            {
                ViewModel.CutItems.Set([]);
            }
        }
        catch (Exception ex)
        {
            // The clipboard can be busy or unavailable while the window is in the background.
            _logger.LogDebug(ex, "讀取剪貼簿狀態失敗。");
        }
    }

    // Global keyboard shortcuts
    private async void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        var alt = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(CoreVirtualKeyStates.Down);

        var activePaneControl = GetActivePaneControl();
        var activeTab = ViewModel.ActiveTab;
        var isTextBox = e.OriginalSource is TextBox;

        if (ctrl && !shift && e.Key == VirtualKey.T)
        {
            e.Handled = true;
            await RunSafeAsync(() => ViewModel.ActivePane.OpenNewTabAsync(), "新增頁籤");
        }
        else if (ctrl && shift && e.Key == VirtualKey.T)
        {
            e.Handled = true;
            await RunSafeAsync(() => ViewModel.ActivePane.ReopenClosedTabAsync(), "復原頁籤");
        }
        else if (ctrl && !alt && e.Key == VirtualKey.Tab)
        {
            e.Handled = true;
            ViewModel.ActivePane.SelectAdjacentTab(shift ? -1 : 1);
        }
        else if (ctrl && e.Key == VirtualKey.W)
        {
            e.Handled = true;
            ViewModel.ActivePane.CloseTab(activeTab);
        }
        else if ((ctrl && e.Key == VirtualKey.L) || (alt && !ctrl && e.Key == VirtualKey.D))
        {
            e.Handled = true;
            activePaneControl.FocusAddressBar();
        }
        else if (ctrl && shift && !alt && e.Key == VirtualKey.F)
        {
            e.Handled = true;
            activePaneControl.ToggleSubfolderSearch();
        }
        else if (e.Key == VirtualKey.F6 && !ctrl && !alt && !isTextBox)
        {
            var selected = activePaneControl.GetSelectedItems();
            if (selected.Count > 0 && ViewModel.GetOtherPane(activePaneControl.Pane) is not null)
            {
                e.Handled = true;
                await RunSafeAsync(
                    () => ViewModel.CopyOrMoveToOtherPaneAsync(selected.Select(i => i.FullPath).ToList(), isMove: shift),
                    shift ? "移動到另一窗格" : "複製到另一窗格");
            }
        }
        else if (ctrl && e.Key == VirtualKey.F)
        {
            e.Handled = true;
            activePaneControl.FocusFilterBox();
        }
        else if (ctrl && !shift && !alt && e.Key == VirtualKey.B)
        {
            e.Handled = true;
            await RunSafeAsync(() => ViewModel.ToggleSidebarAsync(), "切換側邊欄");
        }
        else if (ctrl && !shift && !alt && e.Key == VirtualKey.H && !isTextBox)
        {
            e.Handled = true;
            await RunSafeAsync(() => ViewModel.ToggleHiddenFilesAsync(), "切換隱藏檔顯示");
        }
        else if (ctrl && shift && !alt && e.Key == VirtualKey.N && !isTextBox)
        {
            e.Handled = true;
            await RunSafeAsync(() => HandleCreateNewItemAsync(activePaneControl, isFolder: true), "新增資料夾");
        }
        else if (e.Key == VirtualKey.F3)
        {
            e.Handled = true;
            await RunSafeAsync(() => ViewModel.CyclePaneCountAsync(), "切換窗格數");
        }
        else if (alt && e.Key == VirtualKey.P)
        {
            e.Handled = true;
            await RunSafeAsync(() => ViewModel.TogglePreviewPaneAsync(), "切換預覽窗格");
        }
        else if (e.Key == VirtualKey.F5 && activeTab is not null)
        {
            e.Handled = true;
            await activePaneControl.RefreshAsync();
        }
        else if (alt && e.Key == VirtualKey.Left && activeTab is not null)
        {
            e.Handled = true;
            await RunSafeAsync(() => activeTab.GoBackAsync(), "上一頁");
        }
        else if (alt && e.Key == VirtualKey.Right && activeTab is not null)
        {
            e.Handled = true;
            await RunSafeAsync(() => activeTab.GoForwardAsync(), "下一頁");
        }
        else if (((alt && e.Key == VirtualKey.Up) || (!ctrl && !alt && !shift && e.Key == VirtualKey.Back && !isTextBox)) && activeTab is not null)
        {
            e.Handled = true;
            await RunSafeAsync(() => activeTab.GoUpAsync(), "上一層");
        }
        else if (e.Key == VirtualKey.F2 && !isTextBox)
        {
            var selected = activePaneControl.GetSelectedItems();
            if (selected.Count == 1)
            {
                e.Handled = true;
                await RunSafeAsync(() => HandleRenameAsync(activePaneControl, selected[0]), "重新命名");
            }
        }
        else if (alt && e.Key == VirtualKey.Enter && !isTextBox)
        {
            var selected = activePaneControl.GetSelectedItems();
            var targetPath = selected.Count == 1
                ? selected[0].FullPath
                : activeTab?.CurrentPath;
            if (!string.IsNullOrWhiteSpace(targetPath))
            {
                HandleShowProperties(targetPath);
                e.Handled = true;
            }
        }
        else if (ctrl && shift && e.Key == VirtualKey.C && !isTextBox)
        {
            var selected = activePaneControl.GetSelectedItems();
            var paths = selected.Count > 0
                ? selected.Select(i => i.FullPath).ToList()
                : (!string.IsNullOrWhiteSpace(activeTab?.CurrentPath) ? [activeTab.CurrentPath] : new List<string>());
            if (paths.Count > 0)
            {
                HandleCopyPaths(paths);
                e.Handled = true;
            }
        }
        else if (ctrl && !shift && e.Key == VirtualKey.C && !isTextBox)
        {
            e.Handled = true;
            await RunSafeAsync(() => HandleCopyOrCutAsync(activePaneControl.GetSelectedItems(), isCut: false), "複製項目");
        }
        else if (ctrl && !shift && !alt && e.Key == VirtualKey.Z && !isTextBox)
        {
            e.Handled = true;
            await RunSafeAsync(HandleUndoAsync, "復原");
        }
        else if (ctrl && !shift && e.Key == VirtualKey.A && !isTextBox)
        {
            activePaneControl.SelectAll();
            e.Handled = true;
        }
        else if (ctrl && e.Key == VirtualKey.X && !isTextBox)
        {
            e.Handled = true;
            await RunSafeAsync(() => HandleCopyOrCutAsync(activePaneControl.GetSelectedItems(), isCut: true), "剪下項目");
        }
        else if (ctrl && e.Key == VirtualKey.V && !isTextBox)
        {
            e.Handled = true;
            await RunSafeAsync(() => RevealingNewItemsAsync(activePaneControl, () => HandlePasteAsync(activePaneControl)), "貼上項目");
        }
        else if (e.Key == VirtualKey.Delete && !isTextBox)
        {
            var selected = activePaneControl.GetSelectedItems();
            if (selected.Count > 0)
            {
                e.Handled = true;
                await RunSafeAsync(() => HandleDeleteAsync(activePaneControl, selected.Select(i => i.FullPath).ToList(), permanent: shift), "刪除項目");
            }
        }
        else if (ctrl && !alt && e.Key is VirtualKey.Add or (VirtualKey)187 && !isTextBox)
        {
            ViewModel.StepDisplayFontSize(1);
            e.Handled = true;
        }
        else if (ctrl && !alt && e.Key is VirtualKey.Subtract or (VirtualKey)189 && !isTextBox)
        {
            ViewModel.StepDisplayFontSize(-1);
            e.Handled = true;
        }
        else if (ctrl && !alt && e.Key is VirtualKey.Number0 or VirtualKey.NumberPad0 && !isTextBox)
        {
            ViewModel.ResetDisplayFontSize();
            e.Handled = true;
        }
    }
}
