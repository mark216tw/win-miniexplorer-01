using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Core;

namespace Com.MiniExplorer.Views.Controls;

public sealed partial class ExplorerPaneControl
{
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

        // The preference picks which menu a plain right-click opens; Shift gives the other one.
        var wantsSystemMenu = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down)
            == (PreferAppContextMenuProvider?.Invoke() == true);
        if (wantsSystemMenu && tappedItem is not null && HaveSameParent(selected))
        {
            e.Handled = true;
            DispatcherQueue.TryEnqueue(() => DirectSystemContextMenuRequested?.Invoke(this, selected));
            return;
        }

        if (wantsSystemMenu && tappedItem is null && Pane?.SelectedTab?.CurrentPath is { Length: > 0 } folder)
        {
            e.Handled = true;
            DispatcherQueue.TryEnqueue(() => SystemBackgroundContextMenuRequested?.Invoke(this, folder));
            return;
        }

        var canPaste = HasClipboardStorageItems();
        var flyout = BuildContextFlyout(selected, canPaste);
        flyout.ShowAt(listView, e.GetPosition(listView));
    }

    // A shell menu acts on the children of one folder; search results can come from several.
    private static bool HaveSameParent(IReadOnlyList<FileSystemItem> items) =>
        items.Select(i => Path.GetDirectoryName(i.FullPath)).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1;

    private static bool HasClipboardStorageItems()
    {
        try
        {
            return Clipboard.GetContent().Contains(StandardDataFormats.StorageItems);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsExecutableFile(FileSystemItem item)
    {
        if (item.IsDirectory)
        {
            return false;
        }

        return item.Extension.ToLowerInvariant() is ".exe" or ".bat" or ".cmd" or ".msi" or ".ps1" or ".msc";
    }

    private static bool IsZipFile(FileSystemItem item)
    {
        return !item.IsDirectory && string.Equals(item.Extension, ".zip", StringComparison.OrdinalIgnoreCase);
    }

    private MenuFlyout BuildContextFlyout(IReadOnlyList<FileSystemItem> selected, bool canPaste)
    {
        var flyout = new MenuFlyout();
        var tab = Pane?.SelectedTab;
        var currentDir = tab?.CurrentPath ?? string.Empty;

        if (selected.Count > 0)
        {
            var primary = selected[0];
            var openItem = new MenuFlyoutItem { Text = "開啟", Icon = new FontIcon { Glyph = "\uE8E5" } };
            openItem.Click += (_, _) =>
            {
                if (selected.Count == 1 || primary.IsDirectory)
                {
                    OpenItemRequested?.Invoke(this, primary);
                }
                else
                {
                    foreach (var item in selected.Where(i => !i.IsDirectory))
                    {
                        OpenItemRequested?.Invoke(this, item);
                    }
                }
            };
            flyout.Items.Add(openItem);

            if (selected.Count == 1 && primary.Location.Length > 0)
            {
                var openLocation = new MenuFlyoutItem { Text = "開啟所在資料夾", Icon = new FontIcon { Glyph = "\uE838" } };
                openLocation.Click += async (_, _) => await OpenContainingFolderAsync(primary);
                flyout.Items.Add(openLocation);
            }

            if (selected.Count == 1 && IsExecutableFile(primary))
            {
                var runAsAdmin = new MenuFlyoutItem { Text = "以系統管理員身分執行", Icon = new FontIcon { Glyph = "\uE7EF" } };
                runAsAdmin.Click += (_, _) => RunAsAdminRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(runAsAdmin);
            }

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

                if (IsMultiPaneActive)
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
                var pasteIntoItem = new MenuFlyoutItem
                {
                    Text = "貼上到此資料夾",
                    Icon = new FontIcon { Glyph = "\uE77F" },
                    IsEnabled = canPaste
                };
                pasteIntoItem.Click += (_, _) => PasteIntoFolderRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(pasteIntoItem);
            }

            var duplicateItem = new MenuFlyoutItem { Text = "建立複本", Icon = new FontIcon { Glyph = "\uF413" } };
            duplicateItem.Click += (_, _) => DuplicateRequested?.Invoke(this, selected);
            flyout.Items.Add(duplicateItem);

            var copyToFolder = new MenuFlyoutItem { Text = "複製到...", Icon = new FontIcon { Glyph = "\uE8F4" } };
            copyToFolder.Click += (_, _) => CopyToFolderRequested?.Invoke(this, selected);
            flyout.Items.Add(copyToFolder);

            var moveToFolder = new MenuFlyoutItem { Text = "移動到...", Icon = new FontIcon { Glyph = "\uE8DE" } };
            moveToFolder.Click += (_, _) => MoveToFolderRequested?.Invoke(this, selected);
            flyout.Items.Add(moveToFolder);

            if (IsMultiPaneActive)
            {
                var copyOther = new MenuFlyoutItem { Text = "複製到另一窗格 (F6)", Icon = new FontIcon { Glyph = "\uE8C8" } };
                copyOther.Click += (_, _) => CopyToOtherPaneRequested?.Invoke(this, selected);
                flyout.Items.Add(copyOther);

                var moveOther = new MenuFlyoutItem { Text = "移動到另一窗格 (Shift+F6)", Icon = new FontIcon { Glyph = "\uE8DE" } };
                moveOther.Click += (_, _) => MoveToOtherPaneRequested?.Invoke(this, selected);
                flyout.Items.Add(moveOther);
            }

            var copyInfoSub = new MenuFlyoutSubItem { Text = "複製路徑與名稱", Icon = new FontIcon { Glyph = "\uE71B" } };

            var copyFullPathItem = new MenuFlyoutItem { Text = "複製完整路徑 (Ctrl+Shift+C)" };
            copyFullPathItem.Click += (_, _) => CopyPathRequested?.Invoke(this, selected.Select(i => i.FullPath).ToList());
            copyInfoSub.Items.Add(copyFullPathItem);

            var copyNameItem = new MenuFlyoutItem { Text = "複製名稱" };
            copyNameItem.Click += (_, _) => CopyNameRequested?.Invoke(this, selected.Select(i => i.Name).ToList());
            copyInfoSub.Items.Add(copyNameItem);

            if (!string.IsNullOrWhiteSpace(currentDir))
            {
                var copyParentPathItem = new MenuFlyoutItem { Text = "複製所在資料夾路徑" };
                copyParentPathItem.Click += (_, _) => CopyPathRequested?.Invoke(this, [currentDir]);
                copyInfoSub.Items.Add(copyParentPathItem);
            }

            flyout.Items.Add(copyInfoSub);

            flyout.Items.Add(new MenuFlyoutSeparator());

            var compressZipItem = new MenuFlyoutItem { Text = "壓縮成 ZIP 檔案", Icon = new FontIcon { Glyph = "\uF012" } };
            compressZipItem.Click += (_, _) => CompressToZipRequested?.Invoke(this, selected);
            flyout.Items.Add(compressZipItem);

            if (selected.Count == 1 && IsZipFile(primary))
            {
                var extractHereItem = new MenuFlyoutItem { Text = "解壓縮至此", Icon = new FontIcon { Glyph = "\uE8B7" } };
                extractHereItem.Click += (_, _) => ExtractZipHereRequested?.Invoke(this, primary);
                flyout.Items.Add(extractHereItem);

                var extractToFolderItem = new MenuFlyoutItem { Text = "解壓縮至資料夾...", Icon = new FontIcon { Glyph = "\uE8F4" } };
                extractToFolderItem.Click += (_, _) => ExtractZipToFolderRequested?.Invoke(this, primary);
                flyout.Items.Add(extractToFolderItem);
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

            var terminalDir = selected.Count == 1 && primary.IsDirectory ? primary.FullPath : currentDir;
            if (!string.IsNullOrWhiteSpace(terminalDir))
            {
                var openTerminal = new MenuFlyoutItem { Text = "在此開啟終端機", Icon = new FontIcon { Glyph = "\uE756" } };
                openTerminal.Click += (_, _) => OpenInTerminalRequested?.Invoke(this, terminalDir);
                flyout.Items.Add(openTerminal);
            }

            var showExplorer = new MenuFlyoutItem { Text = "在檔案總管中顯示", Icon = new FontIcon { Glyph = "\uEC50" } };
            showExplorer.Click += (_, _) => OpenInExplorerRequested?.Invoke(this, primary.FullPath);
            flyout.Items.Add(showExplorer);

            var sameParent = HaveSameParent(selected);
            if (sameParent)
            {
                AppendConfiguredFirstLevelSystemItems(flyout, selected);
            }

            var systemMenu = new MenuFlyoutItem { Text = "顯示更多系統選項 (Windows 選單)", Icon = new FontIcon { Glyph = "\uE712" } };
            systemMenu.Click += (_, _) => SystemContextMenuRequested?.Invoke(this, selected.Select(i => i.FullPath).ToList());
            if (sameParent)
            {
                flyout.Items.Add(systemMenu);
            }

            if (selected.Count == 1)
            {
                var propertiesItem = new MenuFlyoutItem { Text = "內容 (Alt+Enter)", Icon = new FontIcon { Glyph = "\uE946" } };
                propertiesItem.Click += (_, _) => ShowPropertiesRequested?.Invoke(this, primary.FullPath);
                flyout.Items.Add(propertiesItem);
            }
        }
        else
        {
            // View mode submenu
            if (tab is not null)
            {
                var viewSub = new MenuFlyoutSubItem { Text = "檢視方式", Icon = new FontIcon { Glyph = "\uE8FD" } };

                var detailsMode = new ToggleMenuFlyoutItem
                {
                    Text = "詳細資料",
                    IsChecked = tab.ViewMode == FileViewMode.Details
                };
                detailsMode.Click += (_, _) =>
                {
                    tab.ViewMode = FileViewMode.Details;
                    SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
                };
                viewSub.Items.Add(detailsMode);

                var thumbMode = new ToggleMenuFlyoutItem
                {
                    Text = "縮圖檢視",
                    IsChecked = tab.ViewMode == FileViewMode.Thumbnails
                };
                thumbMode.Click += (_, _) =>
                {
                    tab.ViewMode = FileViewMode.Thumbnails;
                    SelectionOrNavigationChanged?.Invoke(this, EventArgs.Empty);
                };
                viewSub.Items.Add(thumbMode);

                viewSub.Items.Add(new MenuFlyoutSeparator());

                var hiddenToggle = new ToggleMenuFlyoutItem
                {
                    Text = "顯示隱藏檔",
                    IsChecked = tab.ShowHiddenFiles
                };
                hiddenToggle.Click += (_, _) => ToggleHiddenFilesRequested?.Invoke(this, EventArgs.Empty);
                viewSub.Items.Add(hiddenToggle);

                flyout.Items.Add(viewSub);

                // Sort submenu
                var sortSub = new MenuFlyoutSubItem { Text = "排序方式", Icon = new FontIcon { Glyph = "\uE8CB" } };
                var effectiveDir = tab.SortDirection == FileSortDirection.None
                    ? FileSortDirection.Ascending
                    : tab.SortDirection;

                AddSortColumnMenuItem(sortSub, "名稱", FileSortColumn.Name, tab, effectiveDir);
                AddSortColumnMenuItem(sortSub, "修改日期", FileSortColumn.DateModified, tab, effectiveDir);
                AddSortColumnMenuItem(sortSub, "類型", FileSortColumn.Type, tab, effectiveDir);
                AddSortColumnMenuItem(sortSub, "大小", FileSortColumn.Size, tab, effectiveDir);

                sortSub.Items.Add(new MenuFlyoutSeparator());

                var ascItem = new ToggleMenuFlyoutItem
                {
                    Text = "升冪（目錄優先）",
                    IsChecked = tab.SortDirection == FileSortDirection.Ascending
                };
                ascItem.Click += (_, _) => tab.SetSort(tab.SortColumn, FileSortDirection.Ascending);
                sortSub.Items.Add(ascItem);

                var descItem = new ToggleMenuFlyoutItem
                {
                    Text = "降冪（檔案優先）",
                    IsChecked = tab.SortDirection == FileSortDirection.Descending
                };
                descItem.Click += (_, _) => tab.SetSort(tab.SortColumn, FileSortDirection.Descending);
                sortSub.Items.Add(descItem);

                var noneItem = new ToggleMenuFlyoutItem
                {
                    Text = "取消排序",
                    IsChecked = tab.SortDirection == FileSortDirection.None
                };
                noneItem.Click += (_, _) => tab.SetSort(tab.SortColumn, FileSortDirection.None);
                sortSub.Items.Add(noneItem);

                flyout.Items.Add(sortSub);
            }

            var refreshItem = new MenuFlyoutItem { Text = "重新整理 (F5)", Icon = new FontIcon { Glyph = "\uE72C" } };
            refreshItem.Click += async (_, _) => await RefreshAsync();
            flyout.Items.Add(refreshItem);

            if (UndoDescriptionProvider?.Invoke() is { } undoDescription)
            {
                var undoItem = new MenuFlyoutItem { Text = $"復原{undoDescription} (Ctrl+Z)", Icon = new FontIcon { Glyph = "\uE7A7" } };
                undoItem.Click += (_, _) => UndoRequested?.Invoke(this, EventArgs.Empty);
                flyout.Items.Add(undoItem);
            }

            flyout.Items.Add(new MenuFlyoutSeparator());

            var pasteItem = new MenuFlyoutItem
            {
                Text = "貼上 (Ctrl+V)",
                Icon = new FontIcon { Glyph = "\uE77F" },
                IsEnabled = canPaste
            };
            pasteItem.Click += (_, _) => PasteRequested?.Invoke(this, EventArgs.Empty);
            flyout.Items.Add(pasteItem);

            var selectAllItem = new MenuFlyoutItem { Text = "全選 (Ctrl+A)", Icon = new FontIcon { Glyph = "\uE8B3" } };
            selectAllItem.Click += (_, _) => SelectAll();
            flyout.Items.Add(selectAllItem);

            var invertSelectItem = new MenuFlyoutItem { Text = "反選", Icon = new FontIcon { Glyph = "\uE762" } };
            invertSelectItem.Click += (_, _) => InvertSelection();
            flyout.Items.Add(invertSelectItem);

            flyout.Items.Add(new MenuFlyoutSeparator());

            var newSub = new MenuFlyoutSubItem { Text = "新增", Icon = new FontIcon { Glyph = "\uE710" } };

            var newFolder = new MenuFlyoutItem { Text = "資料夾", Icon = new FontIcon { Glyph = "\uE8F4" } };
            newFolder.Click += (_, _) => NewFolderRequested?.Invoke(this, EventArgs.Empty);
            newSub.Items.Add(newFolder);

            newSub.Items.Add(new MenuFlyoutSeparator());

            var newTxt = new MenuFlyoutItem { Text = "文字文件 (.txt)", Icon = new FontIcon { Glyph = "\uE8A5" } };
            newTxt.Click += (_, _) => NewQuickFileRequested?.Invoke(this, "新增文字文件.txt");
            newSub.Items.Add(newTxt);

            var newMd = new MenuFlyoutItem { Text = "Markdown 文件 (.md)", Icon = new FontIcon { Glyph = "\uE8A5" } };
            newMd.Click += (_, _) => NewQuickFileRequested?.Invoke(this, "新文件.md");
            newSub.Items.Add(newMd);

            foreach (var (text, fileName, glyph) in new[]
            {
                ("Word 文件 (.docx)", "新增 Word 文件.docx", "\uE8A5"),
                ("Excel 文件 (.xlsx)", "新增 Excel 工作表.xlsx", "\uE80A"),
                ("PPT 文件 (.pptx)", "新增 PowerPoint 簡報.pptx", "\uE786")
            })
            {
                var office = new MenuFlyoutItem { Text = text, Icon = new FontIcon { Glyph = glyph } };
                office.Click += (_, _) => NewQuickFileRequested?.Invoke(this, fileName);
                newSub.Items.Add(office);
            }

            var newFile = new MenuFlyoutItem { Text = "自訂檔名...", Icon = new FontIcon { Glyph = "\uE70F" } };
            newFile.Click += (_, _) => NewFileRequested?.Invoke(this, EventArgs.Empty);
            newSub.Items.Add(newFile);

            flyout.Items.Add(newSub);

            flyout.Items.Add(new MenuFlyoutSeparator());

            if (!string.IsNullOrWhiteSpace(currentDir))
            {
                var copyCurrentPath = new MenuFlyoutItem { Text = "複製目前路徑 (Ctrl+Shift+C)", Icon = new FontIcon { Glyph = "\uE71B" } };
                copyCurrentPath.Click += (_, _) => CopyPathRequested?.Invoke(this, [currentDir]);
                flyout.Items.Add(copyCurrentPath);

                var pinCurrentFolder = new MenuFlyoutItem { Text = "將目前資料夾加入書籤列", Icon = new FontIcon { Glyph = "\uE734" } };
                pinCurrentFolder.Click += (_, _) => PinBookmarkRequested?.Invoke(this, currentDir);
                flyout.Items.Add(pinCurrentFolder);
            }

            var openTerminal = new MenuFlyoutItem { Text = "在此開啟終端機", Icon = new FontIcon { Glyph = "\uE756" } };
            openTerminal.Click += (_, _) => OpenInTerminalRequested?.Invoke(this, currentDir);
            flyout.Items.Add(openTerminal);

            var openExplorer = new MenuFlyoutItem { Text = "在檔案總管中開啟", Icon = new FontIcon { Glyph = "\uEC50" } };
            openExplorer.Click += (_, _) => OpenInExplorerRequested?.Invoke(this, currentDir);
            flyout.Items.Add(openExplorer);

            if (!string.IsNullOrWhiteSpace(currentDir))
            {
                var systemBgMenu = new MenuFlyoutItem { Text = "顯示更多系統選項 (Windows 選單)", Icon = new FontIcon { Glyph = "\uE712" } };
                systemBgMenu.Click += (_, _) => SystemBackgroundContextMenuRequested?.Invoke(this, currentDir);
                flyout.Items.Add(systemBgMenu);

                var propertiesItem = new MenuFlyoutItem { Text = "內容 (Alt+Enter)", Icon = new FontIcon { Glyph = "\uE946" } };
                propertiesItem.Click += (_, _) => ShowPropertiesRequested?.Invoke(this, currentDir);
                flyout.Items.Add(propertiesItem);
            }
        }

        return flyout;
    }

    private async Task OpenContainingFolderAsync(FileSystemItem item)
    {
        if (Pane?.SelectedTab is not { } tab || Path.GetDirectoryName(item.FullPath) is not { } folder)
        {
            return;
        }

        await RunSafeAsync(
            async () =>
            {
                await tab.NavigateAsync(folder);
                tab.RequestReveal([item.FullPath]);
            },
            "開啟所在資料夾");
    }

    private void AppendConfiguredFirstLevelSystemItems(MenuFlyout flyout, IReadOnlyList<FileSystemItem> selected)
    {
        if (FirstLevelSystemMenuProvider is null || selected.Count == 0)
        {
            return;
        }

        var (session, matchedItems, ownerHwnd) = FirstLevelSystemMenuProvider(selected);
        if (session is null)
        {
            return;
        }

        if (matchedItems.Count == 0)
        {
            session.Dispose();
            return;
        }

        flyout.Items.Add(new MenuFlyoutSeparator());

        foreach (var item in matchedItems)
        {
            var menuElement = CreateShellMenuElement(item, session, ownerHwnd);
            if (menuElement is not null)
            {
                flyout.Items.Add(menuElement);
            }
        }

        flyout.Closed += (_, _) =>
        {
            // Defer disposal so MenuFlyoutItem.Click executes before the COM session is released.
            if (!DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () => session.Dispose()))
            {
                session.Dispose();
            }
        };
    }

    private MenuFlyoutItemBase? CreateShellMenuElement(
        ShellMenuItemInfo item,
        IShellContextMenuSession session,
        IntPtr ownerHwnd)
    {
        if (item.IsSeparator)
        {
            return new MenuFlyoutSeparator();
        }

        if (string.IsNullOrWhiteSpace(item.DisplayName))
        {
            return null;
        }

        if (item.HasSubMenu && item.SubItems.Count > 0)
        {
            var subMenu = new MenuFlyoutSubItem
            {
                Text = item.DisplayName,
                IsEnabled = item.IsEnabled,
                Icon = new FontIcon { Glyph = ResolveShellMenuIconGlyph(item, isSubMenu: true) }
            };

            foreach (var child in item.SubItems)
            {
                var childElement = CreateShellMenuElement(child, session, ownerHwnd);
                if (childElement is not null)
                {
                    subMenu.Items.Add(childElement);
                }
            }

            return subMenu.Items.Count > 0 ? subMenu : null;
        }

        var menuItem = new MenuFlyoutItem
        {
            Text = item.DisplayName,
            IsEnabled = item.IsEnabled,
            Icon = new FontIcon { Glyph = ResolveShellMenuIconGlyph(item, isSubMenu: false) }
        };
        var commandId = item.CommandId;
        var label = item.DisplayName;
        menuItem.Click += (_, _) =>
        {
            DiagnosticTrace.Record($"ShellMenuClick cmd={commandId} text={label}");
            session.InvokeCommand(commandId, ownerHwnd);
            DiagnosticTrace.Record($"ShellMenuClickDone cmd={commandId}");
        };
        return menuItem;
    }

    private static string ResolveShellMenuIconGlyph(ShellMenuItemInfo item, bool isSubMenu)
    {
        var text = $"{item.DisplayName} {item.Verb}".ToLowerInvariant();

        if (text.Contains("7-zip") || text.Contains("7zip") || text.Contains("winrar")
            || text.Contains("bandizip") || text.Contains("zip") || text.Contains("rar")
            || text.Contains("壓縮") || text.Contains("解壓縮") || text.Contains("extract")
            || text.Contains("archive"))
        {
            return "\uF012";
        }

        if (text.Contains("code") || text.Contains("notepad") || text.Contains("sublime")
            || text.Contains("cursor") || text.Contains("編輯") || text.Contains("edit"))
        {
            return "\uE943";
        }

        if (text.Contains("terminal") || text.Contains("powershell") || text.Contains("cmd")
            || text.Contains("bash") || text.Contains("終端機"))
        {
            return "\uE756";
        }

        if (text.Contains("傳送到") || text.Contains("send to") || text.Contains("sendto")
            || text.Contains("共用") || text.Contains("share"))
        {
            return "\uE72D";
        }

        if (text.Contains("defender") || text.Contains("掃描") || text.Contains("scan")
            || text.Contains("安全") || text.Contains("security") || text.Contains("病毒"))
        {
            return "\uE7EF";
        }

        return isSubMenu ? "\uEA86" : "\uE8A7";
    }

    private static void AddSortColumnMenuItem(
        MenuFlyoutSubItem sortSub,
        string label,
        FileSortColumn column,
        ExplorerTabViewModel tab,
        FileSortDirection directionToApply)
    {
        var item = new ToggleMenuFlyoutItem
        {
            Text = label,
            IsChecked = tab.SortDirection != FileSortDirection.None && tab.SortColumn == column
        };
        item.Click += (_, _) => tab.SetSort(column, directionToApply);
        sortSub.Items.Add(item);
    }

}
