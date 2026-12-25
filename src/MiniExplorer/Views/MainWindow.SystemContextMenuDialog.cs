using Com.MiniExplorer.Models;
using Com.MiniExplorer.ViewModels;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using Windows.System;
using WinRT.Interop;

namespace Com.MiniExplorer.Views;

public sealed partial class MainWindow
{
    private async Task ShowSystemContextMenuSettingsDialogAsync()
    {
        var hwnd = WindowNative.GetWindowHandle(this);

        var folderSelected = new List<string>(ViewModel.Settings.FolderSystemMenuItems);
        var fileSelected = new List<string>(ViewModel.Settings.FileSystemMenuItems);

        var folderCandidates = QuerySampleFolderMenuItems(hwnd);
        var fileCandidates = QuerySampleFileMenuItems(hwnd);

        var isFolderTab = true;

        var folderTabButton = new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton
        {
            Content = $"目錄 ({folderSelected.Count})",
            IsChecked = true,
            MinWidth = 110
        };
        var fileTabButton = new Microsoft.UI.Xaml.Controls.Primitives.ToggleButton
        {
            Content = $"檔案 ({fileSelected.Count})",
            IsChecked = false,
            MinWidth = 110
        };

        var scanSampleFileButton = new Button
        {
            Content = "從範例檔案掃描...",
            Visibility = Visibility.Collapsed
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(scanSampleFileButton, "從範例檔案掃描系統右鍵選項");

        var clearCurrentButton = new Button
        {
            Content = "全部取消"
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(clearCurrentButton, "取消目前類別所有已勾選項目");

        var tabBar = new Grid { ColumnSpacing = 8 };
        tabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        tabBar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(folderTabButton, 0);
        Grid.SetColumn(fileTabButton, 1);
        Grid.SetColumn(scanSampleFileButton, 3);
        Grid.SetColumn(clearCurrentButton, 4);
        tabBar.Children.Add(folderTabButton);
        tabBar.Children.Add(fileTabButton);
        tabBar.Children.Add(scanSampleFileButton);
        tabBar.Children.Add(clearCurrentButton);

        var descriptionText = new TextBlock
        {
            Text = "勾選要直接顯示於右鍵選單第一層的 Windows 系統選項（例如 7-Zip、使用 Code 開啟、掃描、傳送到等），或輸入關鍵字自行新增。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.85
        };

        var itemsPanel = new StackPanel
        {
            Spacing = 4,
            Margin = new Thickness(0, 0, 16, 0)
        };
        var itemsScroll = new ScrollViewer
        {
            Content = itemsPanel,
            MaxHeight = 280,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(4)
        };
        var listBorder = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(4),
            Child = itemsScroll
        };
        if (Application.Current.Resources.TryGetValue("AppBorderBrush", out var borderObj) && borderObj is Microsoft.UI.Xaml.Media.Brush borderBrush)
        {
            listBorder.BorderBrush = borderBrush;
        }

        var customInputBox = new TextBox
        {
            PlaceholderText = "輸入系統選項關鍵字或命令名稱（如 7-Zip、Notepad++、Code）",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(customInputBox, "輸入自訂系統選項關鍵字");

        var addCustomButton = new Button
        {
            Content = "新增"
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(addCustomButton, "新增自訂系統選項");

        var customAddGrid = new Grid { ColumnSpacing = 8 };
        customAddGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        customAddGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(customInputBox, 0);
        Grid.SetColumn(addCustomButton, 1);
        customAddGrid.Children.Add(customInputBox);
        customAddGrid.Children.Add(addCustomButton);

        void UpdateTabCounts()
        {
            folderTabButton.Content = $"目錄 ({folderSelected.Count})";
            fileTabButton.Content = $"檔案 ({fileSelected.Count})";
        }

        void RenderCurrentList()
        {
            itemsPanel.Children.Clear();
            var candidates = isFolderTab ? folderCandidates : fileCandidates;
            var selectedList = isFolderTab ? folderSelected : fileSelected;
            scanSampleFileButton.Visibility = isFolderTab ? Visibility.Collapsed : Visibility.Visible;

            var matchedRules = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in candidates)
            {
                var isChecked = selectedList.Any(rule =>
                    string.Equals(rule, item.MatchKey, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(rule, item.DisplayName, StringComparison.OrdinalIgnoreCase));

                if (isChecked)
                {
                    foreach (var rule in selectedList)
                    {
                        if (string.Equals(rule, item.MatchKey, StringComparison.OrdinalIgnoreCase)
                            || string.Equals(rule, item.DisplayName, StringComparison.OrdinalIgnoreCase))
                        {
                            matchedRules.Add(rule);
                        }
                    }
                }

                var label = item.HasSubMenu ? $"{item.DisplayName} ▸" : item.DisplayName;
                if (!string.IsNullOrWhiteSpace(item.Verb)
                    && !string.Equals(item.Verb, item.DisplayName, StringComparison.OrdinalIgnoreCase))
                {
                    label = $"{label}（{item.Verb}）";
                }

                var checkBox = new CheckBox
                {
                    Content = label,
                    IsChecked = isChecked,
                    MinHeight = 28
                };

                var capturedItem = item;
                checkBox.Checked += (_, _) =>
                {
                    if (!selectedList.Any(r => string.Equals(r, capturedItem.MatchKey, StringComparison.OrdinalIgnoreCase)))
                    {
                        selectedList.Add(capturedItem.MatchKey);
                    }

                    UpdateTabCounts();
                };
                checkBox.Unchecked += (_, _) =>
                {
                    selectedList.RemoveAll(r =>
                        string.Equals(r, capturedItem.MatchKey, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(r, capturedItem.DisplayName, StringComparison.OrdinalIgnoreCase));
                    UpdateTabCounts();
                };

                itemsPanel.Children.Add(checkBox);
            }

            // Show saved custom keywords that didn't appear in the current scan so users can manage them too.
            var customEntries = selectedList
                .Where(rule => !matchedRules.Contains(rule))
                .ToList();

            if (customEntries.Count > 0)
            {
                itemsPanel.Children.Add(new TextBlock
                {
                    Text = "已新增的自訂關鍵字／其他副檔名項目：",
                    FontSize = 12,
                    Opacity = 0.75,
                    Margin = new Thickness(0, 6, 0, 2)
                });

                foreach (var customRule in customEntries)
                {
                    var capturedRule = customRule;
                    var customCheck = new CheckBox
                    {
                        Content = capturedRule,
                        IsChecked = true,
                        MinHeight = 28
                    };
                    customCheck.Checked += (_, _) =>
                    {
                        if (!selectedList.Any(r => string.Equals(r, capturedRule, StringComparison.OrdinalIgnoreCase)))
                        {
                            selectedList.Add(capturedRule);
                        }

                        UpdateTabCounts();
                    };
                    customCheck.Unchecked += (_, _) =>
                    {
                        selectedList.RemoveAll(r => string.Equals(r, capturedRule, StringComparison.OrdinalIgnoreCase));
                        UpdateTabCounts();
                    };
                    itemsPanel.Children.Add(customCheck);
                }
            }

            if (itemsPanel.Children.Count == 0)
            {
                itemsPanel.Children.Add(new TextBlock
                {
                    Text = "未偵測到額外的系統選項，可於下方輸入關鍵字手動新增。",
                    FontSize = 12,
                    Opacity = 0.75,
                    Margin = new Thickness(4)
                });
            }

            UpdateTabCounts();
        }

        void AddCustomKeyword()
        {
            var text = customInputBox.Text?.Trim();
            if (string.IsNullOrWhiteSpace(text))
            {
                return;
            }

            var selectedList = isFolderTab ? folderSelected : fileSelected;
            if (!selectedList.Any(r => string.Equals(r, text, StringComparison.OrdinalIgnoreCase)))
            {
                selectedList.Add(text);
            }

            customInputBox.Text = string.Empty;
            RenderCurrentList();
        }

        folderTabButton.Click += (_, _) =>
        {
            isFolderTab = true;
            folderTabButton.IsChecked = true;
            fileTabButton.IsChecked = false;
            RenderCurrentList();
        };

        fileTabButton.Click += (_, _) =>
        {
            isFolderTab = false;
            folderTabButton.IsChecked = false;
            fileTabButton.IsChecked = true;
            RenderCurrentList();
        };

        clearCurrentButton.Click += (_, _) =>
        {
            if (isFolderTab)
            {
                folderSelected.Clear();
            }
            else
            {
                fileSelected.Clear();
            }

            RenderCurrentList();
        };

        addCustomButton.Click += (_, _) => AddCustomKeyword();
        customInputBox.KeyDown += (_, args) =>
        {
            if (args.Key == VirtualKey.Enter)
            {
                AddCustomKeyword();
                args.Handled = true;
            }
        };

        scanSampleFileButton.Click += async (_, _) =>
        {
            try
            {
                var picker = new FileOpenPicker
                {
                    SuggestedStartLocation = PickerLocationId.Desktop
                };
                picker.FileTypeFilter.Add("*");
                InitializeWithWindow.Initialize(picker, hwnd);

                var picked = await picker.PickSingleFileAsync();
                if (picked is null || !File.Exists(picked.Path))
                {
                    return;
                }

                var scanned = _shellContextMenuService.QueryAvailableMenuItems(hwnd, [picked.Path]);
                var existingKeys = new HashSet<string>(fileCandidates.Select(c => c.MatchKey), StringComparer.OrdinalIgnoreCase);
                foreach (var item in scanned)
                {
                    if (existingKeys.Add(item.MatchKey))
                    {
                        fileCandidates.Add(item);
                    }
                }

                RenderCurrentList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "從範例檔案掃描系統右鍵選單失敗。");
            }
        };

        RenderCurrentList();

        var rootPanel = new StackPanel { Spacing = 10, MinWidth = 460 };
        rootPanel.Children.Add(descriptionText);
        rootPanel.Children.Add(tabBar);
        rootPanel.Children.Add(listBorder);
        rootPanel.Children.Add(customAddGrid);

        var configDialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = _localizationService.GetString("SystemMenuSettings_Title", "右鍵選單第一層系統選項設定"),
            PrimaryButtonText = _localizationService.GetString("Dialog_Save", "儲存"),
            CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
            DefaultButton = ContentDialogButton.Primary,
            Content = rootPanel
        };

        if (await configDialog.ShowAsync() == ContentDialogResult.Primary)
        {
            ViewModel.Settings.UpdateSystemContextMenuItems(folderSelected, fileSelected);
            ViewModel.ShowBanner($"已更新第一層系統選項設定（目錄 {ViewModel.Settings.FolderSystemMenuItems.Count} 項、檔案 {ViewModel.Settings.FileSystemMenuItems.Count} 項）。");
        }
    }

    private List<ShellMenuItemInfo> QuerySampleFolderMenuItems(IntPtr hwnd)
    {
        var sampleDir = ViewModel.ActiveTab?.CurrentPath;
        if (string.IsNullOrWhiteSpace(sampleDir) || !Directory.Exists(sampleDir))
        {
            sampleDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        }

        if (string.IsNullOrWhiteSpace(sampleDir) || !Directory.Exists(sampleDir))
        {
            return [];
        }

        return _shellContextMenuService.QueryAvailableMenuItems(hwnd, [sampleDir]).ToList();
    }

    private List<ShellMenuItemInfo> QuerySampleFileMenuItems(IntPtr hwnd)
    {
        var selectedFile = GetActivePaneControl().GetSelectedItems()
            .FirstOrDefault(i => !i.IsDirectory && File.Exists(i.FullPath))?.FullPath;
        var tabFile = ViewModel.ActiveTab?.Items
            .FirstOrDefault(i => !i.IsDirectory && File.Exists(i.FullPath))?.FullPath;

        var existingSample = selectedFile ?? tabFile;
        if (!string.IsNullOrWhiteSpace(existingSample))
        {
            return _shellContextMenuService.QueryAvailableMenuItems(hwnd, [existingSample]).ToList();
        }

        var tempFile = Path.Combine(Path.GetTempPath(), $"MiniExplorerSample_{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(tempFile, string.Empty);
            return _shellContextMenuService.QueryAvailableMenuItems(hwnd, [tempFile]).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "建立暫存範例檔案掃描系統右鍵選單失敗。");
            return [];
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }
            }
            catch
            {
            }
        }
    }
}
