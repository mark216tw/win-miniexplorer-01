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
    private static Border CreateSettingsDivider()
    {
        var divider = new Border
        {
            Height = 1,
            Margin = new Thickness(0, 2, 0, 2),
            Opacity = 0.65
        };
        if (Application.Current.Resources.TryGetValue("AppBorderBrush", out var borderObj) && borderObj is Microsoft.UI.Xaml.Media.Brush borderBrush)
        {
            divider.Background = borderBrush;
        }

        return divider;
    }

    private FrameworkElement BuildAboutSection()
    {
        var headerPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        headerPanel.Children.Add(new Image
        {
            Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri("ms-appx:///Assets/AppIcon.png")),
            Width = 32,
            Height = 32,
            VerticalAlignment = VerticalAlignment.Center
        });

        var titleStack = new StackPanel { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = $"{_localizationService.GetString("AppTitle", "mini檔案總管")} (MiniExplorer)",
            FontSize = 14,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = $"版本 {ViewModel.Settings.AppVersion}（FileVersion {ViewModel.Settings.FileVersion}）",
            FontSize = 11,
            Opacity = 0.8
        });
        headerPanel.Children.Add(titleStack);

        var descriptionText = new TextBlock
        {
            Text = "輕量、高資訊密度的 Windows 11 多頁籤檔案總管，支援 1～3 窗格循環、書籤列匯入／匯出、即時預覽窗格、每個目錄排序記憶與十款自訂主題。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.9
        };

        var licenseText = new TextBlock
        {
            Text = "平台支援：Windows 11 x64／ARM64（.NET 10 / WinUI 3）｜授權：MIT License\n隱私說明：完全於本機運作，不收集或傳送個人資料，設定僅儲存於 %AppData%\\MiniExplorer。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 11,
            LineHeight = 16,
            Opacity = 0.78
        };

        var section = new StackPanel { Spacing = 4 };
        section.Children.Add(headerPanel);
        section.Children.Add(descriptionText);
        section.Children.Add(licenseText);
        return section;
    }

    // Settings dialog
    private async void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        await RunSafeAsync(ShowSettingsDialogAsync, "開啟偏好設定");
    }

    private async Task ShowSettingsDialogAsync()
    {
        var displayModeOptions = new (AppDisplayMode Mode, string Label)[]
        {
            (AppDisplayMode.System, _localizationService.GetString("DisplayMode_System", "跟隨系統")),
            (AppDisplayMode.Light, _localizationService.GetString("DisplayMode_Light", "淺色")),
            (AppDisplayMode.Dark, _localizationService.GetString("DisplayMode_Dark", "深色"))
        };

        var displayModeCombo = new ComboBox
        {
            Header = _localizationService.GetString("Settings_DisplayMode.Text", "顯示模式"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        foreach (var (mode, label) in displayModeOptions)
        {
            displayModeCombo.Items.Add(new ComboBoxItem { Content = label, Tag = mode });
        }

        var selectedDisplayIndex = Array.FindIndex(displayModeOptions, o => o.Mode == ViewModel.Settings.DisplayMode);
        displayModeCombo.SelectedIndex = selectedDisplayIndex >= 0 ? selectedDisplayIndex : 0;
        displayModeCombo.SelectionChanged += (_, _) =>
        {
            if (displayModeCombo.SelectedItem is ComboBoxItem { Tag: AppDisplayMode mode })
            {
                ViewModel.Settings.DisplayMode = mode;
            }
        };

        var themeOptions = new (AppThemePreset Preset, string Label)[]
        {
            (AppThemePreset.ClassicBlue, _localizationService.GetString("Theme_ClassicBlue", "經典藍")),
            (AppThemePreset.EyeCareYellow, _localizationService.GetString("Theme_EyeCareYellow", "黃色護眼")),
            (AppThemePreset.ForestGreen, _localizationService.GetString("Theme_ForestGreen", "森林綠")),
            (AppThemePreset.TwilightPurple, _localizationService.GetString("Theme_TwilightPurple", "暮色紫")),
            (AppThemePreset.NeutralGray, _localizationService.GetString("Theme_NeutralGray", "中性灰")),
            (AppThemePreset.SakuraPink, _localizationService.GetString("Theme_SakuraPink", "櫻花粉")),
            (AppThemePreset.OceanTeal, _localizationService.GetString("Theme_OceanTeal", "海洋青")),
            (AppThemePreset.SunsetOrange, _localizationService.GetString("Theme_SunsetOrange", "日落橘")),
            (AppThemePreset.CrimsonRed, _localizationService.GetString("Theme_CrimsonRed", "緋紅焰")),
            (AppThemePreset.MidnightIndigo, _localizationService.GetString("Theme_MidnightIndigo", "午夜靛"))
        };

        var themeCombo = new ComboBox
        {
            Header = _localizationService.GetString("Settings_ThemePreset.Text", "主題色彩"),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        foreach (var (preset, label) in themeOptions)
        {
            themeCombo.Items.Add(new ComboBoxItem { Content = label, Tag = preset });
        }

        var selectedThemeIndex = Array.FindIndex(themeOptions, o => o.Preset == ViewModel.Settings.ThemePreset);
        themeCombo.SelectedIndex = selectedThemeIndex >= 0 ? selectedThemeIndex : 0;
        themeCombo.SelectionChanged += (_, _) =>
        {
            if (themeCombo.SelectedItem is ComboBoxItem { Tag: AppThemePreset preset })
            {
                ViewModel.Settings.ThemePreset = preset;
            }
        };

        var appearanceGrid = new Grid { ColumnSpacing = 8 };
        appearanceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        appearanceGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(displayModeCombo, 0);
        Grid.SetColumn(themeCombo, 1);
        appearanceGrid.Children.Add(displayModeCombo);
        appearanceGrid.Children.Add(themeCombo);

        var hiddenLabel = new TextBlock
        {
            Text = "顯示隱藏檔案與資料夾",
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        };
        var hiddenToggle = new ToggleSwitch
        {
            IsOn = ViewModel.Settings.ShowHiddenFiles,
            OnContent = string.Empty,
            OffContent = string.Empty,
            MinWidth = 0,
            Padding = new Thickness(0),
            Margin = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(hiddenToggle, "顯示隱藏檔案與資料夾");
        hiddenToggle.Toggled += (_, _) => ViewModel.Settings.ShowHiddenFiles = hiddenToggle.IsOn;

        var hiddenRow = new Grid { ColumnSpacing = 8, MinHeight = 28 };
        hiddenRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        hiddenRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(hiddenLabel, 0);
        Grid.SetColumn(hiddenToggle, 1);
        hiddenRow.Children.Add(hiddenLabel);
        hiddenRow.Children.Add(hiddenToggle);

        static Grid CreateToggleRow(string labelText, bool isOn, Action<bool> onChanged)
        {
            var label = new TextBlock
            {
                Text = labelText,
                FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center
            };
            var toggle = new ToggleSwitch
            {
                IsOn = isOn,
                OnContent = string.Empty,
                OffContent = string.Empty,
                MinWidth = 0,
                Padding = new Thickness(0),
                Margin = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(toggle, labelText);
            toggle.Toggled += (_, _) => onChanged(toggle.IsOn);

            var row = new Grid { ColumnSpacing = 8, MinHeight = 28 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(label, 0);
            Grid.SetColumn(toggle, 1);
            row.Children.Add(label);
            row.Children.Add(toggle);
            return row;
        }

        var autoSyncTreeRow = CreateToggleRow(
            _localizationService.GetString("Settings_AutoSyncTreeToFolder.Text", "左側樹跟隨目前資料夾"),
            ViewModel.Settings.AutoSyncTreeToFolder,
            isOn => ViewModel.Settings.AutoSyncTreeToFolder = isOn);

        var autoRefreshDrivesRow = CreateToggleRow(
            _localizationService.GetString("Settings_AutoRefreshDrives.Text", "磁碟清單自動更新"),
            ViewModel.Settings.AutoRefreshDrives,
            isOn => ViewModel.Settings.AutoRefreshDrives = isOn);

        var columnsChanged = false;
        var columnsCheckPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right
        };

        var columnOptions = new (FileSortColumn Column, string Label)[]
        {
            (FileSortColumn.Name, _localizationService.GetString("Column_Name.Text", "名稱")),
            (FileSortColumn.DateModified, _localizationService.GetString("Column_DateModified.Text", "修改日期")),
            (FileSortColumn.Type, _localizationService.GetString("Column_Type.Text", "類型")),
            (FileSortColumn.Size, _localizationService.GetString("Column_Size.Text", "大小"))
        };

        foreach (var (column, label) in columnOptions)
        {
            var isLocked = column == FileSortColumn.Name;
            var checkBox = new CheckBox
            {
                Content = label,
                IsChecked = ViewModel.ColumnLayout.IsColumnVisible(column),
                IsEnabled = !isLocked,
                MinWidth = 0,
                MinHeight = 24,
                Padding = new Thickness(4, 0, 0, 0),
                FontSize = 12
            };
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(checkBox, $"顯示{label}欄位");
            if (!isLocked)
            {
                void ApplyColumnCheck()
                {
                    if (ViewModel.ColumnLayout.SetColumnVisible(column, checkBox.IsChecked == true))
                    {
                        columnsChanged = true;
                    }
                }

                checkBox.Checked += (_, _) => ApplyColumnCheck();
                checkBox.Unchecked += (_, _) => ApplyColumnCheck();
            }

            columnsCheckPanel.Children.Add(checkBox);
        }

        var columnsLabel = new TextBlock
        {
            Text = _localizationService.GetString("Settings_Columns.Text", "清單顯示欄位"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        };
        var columnsSection = new Grid { ColumnSpacing = 8, MinHeight = 28 };
        columnsSection.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        columnsSection.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(columnsLabel, 0);
        Grid.SetColumn(columnsCheckPanel, 1);
        columnsSection.Children.Add(columnsLabel);
        columnsSection.Children.Add(columnsCheckPanel);

        static string FormatFontSizeLabel(double size)
        {
            var rounded = (int)DisplayTypographyViewModel.Normalize(size);
            return rounded == (int)DisplayTypographyViewModel.DefaultFontSize
                ? $"{rounded} pt（預設）"
                : $"{rounded} pt";
        }

        var fontSizeValueText = new TextBlock
        {
            Text = FormatFontSizeLabel(ViewModel.Settings.DisplayFontSize),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Opacity = 0.85
        };

        var resetFontButton = new Button
        {
            Content = "重設",
            Padding = new Thickness(8, 1, 8, 1),
            MinHeight = 22,
            FontSize = 11,
            IsEnabled = Math.Abs(ViewModel.Settings.DisplayFontSize - DisplayTypographyViewModel.DefaultFontSize) > 0.001
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(resetFontButton, "重設顯示字型大小");

        var fontSizeHeaderGrid = new Grid { ColumnSpacing = 8 };
        fontSizeHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        fontSizeHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        fontSizeHeaderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var fontSizeTitle = new TextBlock
        {
            Text = _localizationService.GetString("Settings_DisplayFontSize.Text", "顯示字型大小"),
            FontSize = 13,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(fontSizeTitle, 0);
        Grid.SetColumn(fontSizeValueText, 1);
        Grid.SetColumn(resetFontButton, 2);
        fontSizeHeaderGrid.Children.Add(fontSizeTitle);
        fontSizeHeaderGrid.Children.Add(fontSizeValueText);
        fontSizeHeaderGrid.Children.Add(resetFontButton);

        var fontSizePreviewText = new TextBlock
        {
            Text = "預覽：範例資料夾 / Report.txt",
            FontSize = ViewModel.Settings.DisplayFontSize,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Opacity = 0.85
        };

        var fontSizeSlider = new Slider
        {
            Minimum = DisplayTypographyViewModel.MinFontSize,
            Maximum = DisplayTypographyViewModel.MaxFontSize,
            StepFrequency = 1,
            TickFrequency = 1,
            TickPlacement = Microsoft.UI.Xaml.Controls.Primitives.TickPlacement.BottomRight,
            Value = ViewModel.Settings.DisplayFontSize,
            Margin = new Thickness(0, -4, 0, -4),
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(fontSizeSlider, "顯示字型大小");

        fontSizeSlider.ValueChanged += (_, args) =>
        {
            var normalized = DisplayTypographyViewModel.Normalize(args.NewValue);
            ViewModel.Settings.DisplayFontSize = normalized;
            fontSizeValueText.Text = FormatFontSizeLabel(normalized);
            fontSizePreviewText.FontSize = normalized;
            resetFontButton.IsEnabled = Math.Abs(normalized - DisplayTypographyViewModel.DefaultFontSize) > 0.001;
        };

        resetFontButton.Click += (_, _) =>
        {
            fontSizeSlider.Value = DisplayTypographyViewModel.DefaultFontSize;
        };

        var fontSizeHintText = new TextBlock
        {
            Text = "Ctrl + / - / 滑鼠滾輪調整大小，Ctrl + 0 還原預設",
            FontSize = 11,
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.7
        };

        var fontSizeSection = new StackPanel { Spacing = 2 };
        fontSizeSection.Children.Add(fontSizeHeaderGrid);
        fontSizeSection.Children.Add(fontSizeSlider);
        fontSizeSection.Children.Add(fontSizePreviewText);
        fontSizeSection.Children.Add(fontSizeHintText);

        var systemMenuSummary = new TextBlock
        {
            Text = $"已啟用：目錄 {ViewModel.Settings.FolderSystemMenuItems.Count} 項、檔案 {ViewModel.Settings.FileSystemMenuItems.Count} 項",
            FontSize = 11,
            Opacity = 0.78
        };

        var openSystemMenuConfig = false;
        ContentDialog? settingsDialog = null;

        var configureSystemMenuButton = new Button
        {
            Content = "設定...",
            Padding = new Thickness(12, 4, 12, 4),
            MinHeight = 28,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(configureSystemMenuButton, "設定目錄與檔案第一層系統選項");
        configureSystemMenuButton.Click += (_, _) =>
        {
            openSystemMenuConfig = true;
            settingsDialog?.Hide();
        };

        var systemMenuTextStack = new StackPanel
        {
            Spacing = 0,
            VerticalAlignment = VerticalAlignment.Center
        };
        systemMenuTextStack.Children.Add(new TextBlock
        {
            Text = _localizationService.GetString("Settings_SystemContextMenu.Text", "右鍵選單第一層系統選項"),
            FontSize = 13
        });
        systemMenuTextStack.Children.Add(systemMenuSummary);

        var systemMenuSection = new Grid { ColumnSpacing = 8 };
        systemMenuSection.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        systemMenuSection.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(systemMenuTextStack, 0);
        Grid.SetColumn(configureSystemMenuButton, 1);
        systemMenuSection.Children.Add(systemMenuTextStack);
        systemMenuSection.Children.Add(configureSystemMenuButton);

        var panel = new StackPanel
        {
            Spacing = 8,
            MinWidth = 420,
            Margin = new Thickness(0, 0, 12, 0)
        };
        panel.Children.Add(appearanceGrid);
        panel.Children.Add(CreateSettingsDivider());
        panel.Children.Add(fontSizeSection);
        panel.Children.Add(CreateSettingsDivider());
        panel.Children.Add(hiddenRow);
        panel.Children.Add(autoSyncTreeRow);
        panel.Children.Add(autoRefreshDrivesRow);
        panel.Children.Add(columnsSection);
        panel.Children.Add(CreateSettingsDivider());
        panel.Children.Add(systemMenuSection);
        panel.Children.Add(CreateSettingsDivider());
        panel.Children.Add(BuildAboutSection());

        var availableHeight = RootGrid.ActualHeight > 0 ? RootGrid.ActualHeight : 720;
        var panelScrollViewer = new ScrollViewer
        {
            Content = panel,
            MaxHeight = Math.Max(240, availableHeight - 160),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };

        settingsDialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = _localizationService.GetString("Settings_Title", "偏好設定"),
            CloseButtonText = _localizationService.GetString("Dialog_Close", "關閉"),
            Content = panelScrollViewer
        };

        await settingsDialog.ShowAsync();

        if (columnsChanged)
        {
            await ViewModel.SaveSettingsAsync();
        }

        if (openSystemMenuConfig)
        {
            await ShowSystemContextMenuSettingsDialogAsync();
        }
    }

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
