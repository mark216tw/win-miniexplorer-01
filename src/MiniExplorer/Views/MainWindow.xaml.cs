using System.ComponentModel;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Com.MiniExplorer.Views.Controls;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Storage.Pickers;
using Windows.System;
using Windows.UI.Core;
using WinRT.Interop;

namespace Com.MiniExplorer.Views;

public sealed partial class MainWindow : Window
{
    private readonly IFileOperationService _fileOperationService;
    private readonly IThemeService _themeService;
    private readonly IWindowStateService _windowStateService;
    private readonly ILogger<MainWindow> _logger;
    private readonly AppSettings _preloadedSettings;
    private double _dragStartSidebarWidth;
    private double _dragStartPreviewWidth;
    private bool _hasSavedOnClose;

    public MainWindow(
        MainViewModel viewModel,
        IFileOperationService fileOperationService,
        IThemeService themeService,
        IWindowStateService windowStateService,
        ILogger<MainWindow> logger)
    {
        ViewModel = viewModel;
        _fileOperationService = fileOperationService;
        _themeService = themeService;
        _windowStateService = windowStateService;
        _logger = logger;

        InitializeComponent();

        Title = "mini檔案總管";
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);

        TrySetWindowIcon();
        _themeService.Initialize(this);

        // Preload settings and restore window bounds before Activate() to avoid visible jumping on startup.
        _preloadedSettings = ViewModel.PreloadSettings();
        _windowStateService.AttachAndRestore(this, _preloadedSettings.WindowState);
        UpdateLayoutColumns();

        ViewModel.ConfigureDispatcher(action => DispatcherQueue.TryEnqueue(() => action()));
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;

        WirePaneEvents(LeftPaneControl);
        WirePaneEvents(RightPaneControl);

        RootGrid.Loaded += OnRootLoaded;
        AppWindow.Closing += OnAppWindowClosing;
        Closed += OnWindowClosed;
    }

    public MainViewModel ViewModel { get; }

    private void TrySetWindowIcon()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                AppWindow.SetIcon(iconPath);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "設定視窗圖示失敗。");
        }
    }

    private async void OnRootLoaded(object sender, RoutedEventArgs e)
    {
        RootGrid.Loaded -= OnRootLoaded;
        await ViewModel.InitializeAsync(_preloadedSettings);
        UpdateLayoutColumns();
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        SaveStateBeforeClose(captureWindowState: true);
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        SaveStateBeforeClose(captureWindowState: false);
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.Dispose();
    }

    private void SaveStateBeforeClose(bool captureWindowState)
    {
        if (_hasSavedOnClose)
        {
            return;
        }

        _hasSavedOnClose = true;
        try
        {
            var windowState = captureWindowState ? _windowStateService.CaptureState(this) : null;
            ViewModel.SaveSettingsSync(windowState);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "關閉視窗時儲存設定失敗。");
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsDualPaneEnabled)
            or nameof(MainViewModel.IsPreviewPaneVisible)
            or nameof(MainViewModel.SidebarWidth)
            or nameof(MainViewModel.PreviewPaneWidth))
        {
            UpdateLayoutColumns();
        }
        else if (e.PropertyName == nameof(MainViewModel.IsBannerOpen))
        {
            BannerContainer.Visibility = ViewModel.IsBannerOpen ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    private void UpdateLayoutColumns()
    {
        var sidebarWidth = Math.Clamp(ViewModel.SidebarWidth, MainViewModel.MinSidebarWidth, MainViewModel.MaxSidebarWidth);
        SidebarColumn.Width = new GridLength(sidebarWidth, GridUnitType.Pixel);

        RightPaneControl.Visibility = ViewModel.IsDualPaneEnabled ? Visibility.Visible : Visibility.Collapsed;
        RightPaneColumn.Width = ViewModel.IsDualPaneEnabled
            ? new GridLength(1, GridUnitType.Star)
            : new GridLength(0);

        var showPreview = ViewModel.IsPreviewPaneVisible;
        PreviewResizeGrip.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
        PreviewResizeGripColumn.Width = showPreview
            ? new GridLength(6, GridUnitType.Pixel)
            : new GridLength(0);

        PreviewPaneControl.Visibility = showPreview ? Visibility.Visible : Visibility.Collapsed;
        var previewWidth = Math.Clamp(ViewModel.PreviewPaneWidth, MainViewModel.MinPreviewPaneWidth, MainViewModel.MaxPreviewPaneWidth);
        PreviewPaneColumn.Width = showPreview
            ? new GridLength(previewWidth, GridUnitType.Pixel)
            : new GridLength(0);
    }

    private void OnSidebarResizeStarted(object? sender, EventArgs e)
    {
        _dragStartSidebarWidth = SidebarColumn.ActualWidth > 0 ? SidebarColumn.ActualWidth : ViewModel.SidebarWidth;
    }

    private void OnSidebarResizeDelta(object? sender, double totalDelta)
    {
        var clamped = Math.Clamp(_dragStartSidebarWidth + totalDelta, MainViewModel.MinSidebarWidth, MainViewModel.MaxSidebarWidth);
        ViewModel.SidebarWidth = Math.Round(clamped);
    }

    private void OnPreviewResizeStarted(object? sender, EventArgs e)
    {
        _dragStartPreviewWidth = PreviewPaneColumn.ActualWidth > 0 ? PreviewPaneColumn.ActualWidth : ViewModel.PreviewPaneWidth;
    }

    private void OnPreviewResizeDelta(object? sender, double totalDelta)
    {
        var clamped = Math.Clamp(_dragStartPreviewWidth - totalDelta, MainViewModel.MinPreviewPaneWidth, MainViewModel.MaxPreviewPaneWidth);
        ViewModel.PreviewPaneWidth = Math.Round(clamped);
    }

    private async void OnPaneResizeCompleted(object? sender, EventArgs e)
    {
        await ViewModel.SaveSettingsAsync();
    }

    private void WirePaneEvents(ExplorerPaneControl paneControl)
    {
        paneControl.PaneActivated += (_, pane) => ViewModel.SetActivePane(pane);
        paneControl.SelectionOrNavigationChanged += (_, _) => ViewModel.UpdateStatusFromActivePane();
        paneControl.OpenItemRequested += async (_, item) => await HandleOpenItemAsync(paneControl, item);
        paneControl.OpenWithRequested += (_, path) => HandleOpenWith(path);
        paneControl.OpenInNewTabRequested += async (_, path) =>
        {
            if (paneControl.Pane is not null)
            {
                await paneControl.Pane.OpenNewTabAsync(path);
            }
        };
        paneControl.OpenInOtherPaneRequested += async (_, path) => await HandleOpenInOtherPaneAsync(paneControl, path);
        paneControl.PinBookmarkRequested += async (_, path) => await HandlePinBookmarkAsync(path);
        paneControl.CopyRequested += async (_, items) => await HandleCopyOrCutAsync(items, isCut: false);
        paneControl.CutRequested += async (_, items) => await HandleCopyOrCutAsync(items, isCut: true);
        paneControl.PasteRequested += async (_, _) => await HandlePasteAsync(paneControl);
        paneControl.PasteIntoFolderRequested += async (_, dir) => await HandlePasteIntoFolderAsync(paneControl, dir);
        paneControl.CopyPathRequested += (_, paths) => HandleCopyPaths(paths);
        paneControl.CopyToOtherPaneRequested += async (_, items) =>
            await ViewModel.CopyOrMoveToOtherPaneAsync(items.Select(i => i.FullPath).ToList(), isMove: false);
        paneControl.MoveToOtherPaneRequested += async (_, items) =>
            await ViewModel.CopyOrMoveToOtherPaneAsync(items.Select(i => i.FullPath).ToList(), isMove: true);
        paneControl.RenameRequested += async (_, item) => await HandleRenameAsync(paneControl, item);
        paneControl.DeleteRequested += async (_, req) => await HandleDeleteAsync(paneControl, req.Items, req.Permanent);
        paneControl.NewFolderRequested += async (_, _) => await HandleCreateNewItemAsync(paneControl, isFolder: true);
        paneControl.NewFileRequested += async (_, _) => await HandleCreateNewItemAsync(paneControl, isFolder: false);
        paneControl.OpenInExplorerRequested += (_, path) => _fileOperationService.OpenInExplorer(path);
        paneControl.OpenInTerminalRequested += (_, dir) => _fileOperationService.OpenInTerminal(dir);
        paneControl.ShowPropertiesRequested += (_, path) => HandleShowProperties(path);
        paneControl.FilesDropped += async (_, drop) => await HandleFilesDroppedAsync(paneControl, drop.Paths, drop.Destination, drop.IsMove);
        paneControl.ColumnWidthsChanged += async (_, _) => await ViewModel.SaveSettingsAsync();
    }

    private ExplorerPaneControl GetActivePaneControl()
    {
        return ReferenceEquals(ViewModel.ActivePane, ViewModel.RightPane) && ViewModel.IsDualPaneEnabled
            ? RightPaneControl
            : LeftPaneControl;
    }

    private async Task HandleOpenItemAsync(ExplorerPaneControl paneControl, FileSystemItem item)
    {
        if (item.IsDirectory)
        {
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.NavigateAsync(item.FullPath);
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

    private async Task HandleCopyOrCutAsync(IReadOnlyList<FileSystemItem> items, bool isCut)
    {
        if (items.Count == 0)
        {
            return;
        }

        try
        {
            await _fileOperationService.CopyToClipboardAsync(items.Select(i => i.FullPath).ToList(), isCut);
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

    private async Task HandleOpenInOtherPaneAsync(ExplorerPaneControl sourcePaneControl, string path)
    {
        if (!ViewModel.IsDualPaneEnabled)
        {
            return;
        }

        var targetPane = ReferenceEquals(sourcePaneControl.Pane, ViewModel.LeftPane)
            ? ViewModel.RightPane
            : ViewModel.LeftPane;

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
            var count = await _fileOperationService.PasteFromClipboardAsync(targetDirectory);
            if (count > 0)
            {
                if (paneControl.Pane?.SelectedTab is not null)
                {
                    await paneControl.Pane.SelectedTab.RefreshAsync();
                }

                ViewModel.ShowBanner($"已貼上 {count} 個項目至「{PathHelper.GetDisplayName(targetDirectory)}」。");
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
            var count = await _fileOperationService.PasteFromClipboardAsync(tab.CurrentPath);
            if (count > 0)
            {
                await tab.RefreshAsync();
                ViewModel.ShowBanner($"已貼上 {count} 個項目。");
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
            if (isMove)
            {
                await _fileOperationService.MoveItemsAsync(paths, destination);
            }
            else
            {
                await _fileOperationService.CopyItemsAsync(paths, destination);
            }

            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            ViewModel.ShowBanner(isMove
                ? $"已移動 {paths.Count} 個項目。"
                : $"已複製 {paths.Count} 個項目。");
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
            Title = "重新命名",
            PrimaryButtonText = "確定",
            CloseButtonText = "取消",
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
        if (!PathHelper.IsValidFileName(newName))
        {
            ViewModel.ShowBanner("檔名無效或包含不允許字元。");
            return;
        }

        try
        {
            await _fileOperationService.RenameItemAsync(item.FullPath, newName);
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"重新命名失敗：{ex.Message}");
        }
    }

    private async Task HandleDeleteAsync(
        ExplorerPaneControl paneControl,
        IReadOnlyList<FileSystemItem> items,
        bool permanent)
    {
        if (items.Count == 0)
        {
            return;
        }

        if (permanent)
        {
            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = "確認永久刪除",
                Content = $"確定要永久刪除選取的 {items.Count} 個項目嗎？此操作無法復原。",
                PrimaryButtonText = "永久刪除",
                CloseButtonText = "取消",
                DefaultButton = ContentDialogButton.Close
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            {
                return;
            }
        }

        try
        {
            await _fileOperationService.DeleteItemsAsync(items.Select(i => i.FullPath).ToList(), permanent);
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            ViewModel.ShowBanner(permanent
                ? $"已永久刪除 {items.Count} 個項目。"
                : $"已將 {items.Count} 個項目移至資源回收筒。");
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

        var inputBox = new TextBox
        {
            Text = isFolder ? "新資料夾" : "新增文字文件.txt",
            MinWidth = 320
        };

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = isFolder ? "新增資料夾" : "新增空白檔案",
            PrimaryButtonText = "建立",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            Content = inputBox
        };

        inputBox.SelectAll();
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        try
        {
            if (isFolder)
            {
                await _fileOperationService.CreateFolderAsync(tab.CurrentPath, inputBox.Text);
            }
            else
            {
                await _fileOperationService.CreateFileAsync(tab.CurrentPath, inputBox.Text);
            }

            await tab.RefreshAsync();
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"建立失敗：{ex.Message}");
        }
    }

    // Toolbar handlers
    private async void OnNewTabClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.ActivePane.OpenNewTabAsync();
    }

    private async void OnReopenTabClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.ActivePane.ReopenClosedTabAsync();
    }

    private async void OnPinBookmarkClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.PinCurrentFolderAsync();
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
                Title = "匯入書籤",
                Content = "請選擇書籤匯入方式：",
                PrimaryButtonText = "合併至現有書籤",
                SecondaryButtonText = "取代全部書籤",
                CloseButtonText = "取消",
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

    private async void OnToggleDualPaneClick(object sender, RoutedEventArgs e) => await ViewModel.ToggleDualPaneAsync();
    private async void OnTogglePreviewPaneClick(object sender, RoutedEventArgs e) => await ViewModel.TogglePreviewPaneAsync();
    private void OnToggleViewModeClick(object sender, RoutedEventArgs e) => ViewModel.ToggleViewMode();
    private async void OnToggleHiddenFilesClick(object sender, RoutedEventArgs e) => await ViewModel.ToggleHiddenFilesAsync();

    private async void OnAboutClick(object sender, RoutedEventArgs e)
    {
        var headerPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        headerPanel.Children.Add(new Image
        {
            Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri("ms-appx:///Assets/AppIcon.png")),
            Width = 40,
            Height = 40,
            VerticalAlignment = VerticalAlignment.Center
        });

        var titleStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        titleStack.Children.Add(new TextBlock
        {
            Text = "mini檔案總管 (MiniExplorer)",
            FontSize = 16,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = $"版本 {ViewModel.Settings.AppVersion}（FileVersion {ViewModel.Settings.FileVersion}）",
            FontSize = 12,
            Opacity = 0.8
        });
        headerPanel.Children.Add(titleStack);

        var descriptionText = new TextBlock
        {
            Text = "輕量、高資訊密度的 Windows 11 多頁籤檔案總管，支援雙窗格、書籤列匯入／匯出、即時預覽窗格與五款自訂主題。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 13
        };

        var licenseText = new TextBlock
        {
            Text = "平台支援：Windows 11 x64（.NET 10 / WinUI 3）\n授權條款：MIT License\n隱私說明：本應用程式完全於本機運作，不收集或傳送任何個人資料，所有設定僅儲存於本機 %AppData%\\MiniExplorer。",
            TextWrapping = TextWrapping.Wrap,
            FontSize = 12,
            Opacity = 0.85
        };

        var panel = new StackPanel { Spacing = 12, MinWidth = 360 };
        panel.Children.Add(headerPanel);
        panel.Children.Add(descriptionText);
        panel.Children.Add(new Border { Height = 1, Opacity = 0.2 });
        panel.Children.Add(licenseText);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "關於 mini檔案總管",
            CloseButtonText = "關閉",
            DefaultButton = ContentDialogButton.Close,
            Content = panel
        };

        await dialog.ShowAsync();
    }

    // Bookmarks bar handlers
    private async void OnBookmarkClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookmarkItem bookmark } && ViewModel.ActiveTab is not null)
        {
            await ViewModel.ActiveTab.NavigateAsync(bookmark.Path);
        }
    }

    private async void OnBookmarkPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        var props = e.GetCurrentPoint(null).Properties;
        if (props.IsMiddleButtonPressed && sender is FrameworkElement { Tag: BookmarkItem bookmark })
        {
            await ViewModel.ActivePane.OpenNewTabAsync(bookmark.Path);
            e.Handled = true;
        }
    }

    private async void OnBookmarkOpenNewTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookmarkItem bookmark })
        {
            await ViewModel.ActivePane.OpenNewTabAsync(bookmark.Path);
        }
    }

    private async void OnBookmarkRenameClick(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: BookmarkItem bookmark })
        {
            return;
        }

        var box = new TextBox { Text = bookmark.Name, MinWidth = 280 };
        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "重新命名書籤",
            PrimaryButtonText = "確定",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
            Content = box
        };

        if (await dialog.ShowAsync() == ContentDialogResult.Primary && !string.IsNullOrWhiteSpace(box.Text))
        {
            ViewModel.BookmarksBar.RenameBookmark(bookmark, box.Text);
        }
    }

    private void OnBookmarkRemoveClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: BookmarkItem bookmark })
        {
            ViewModel.BookmarksBar.RemoveBookmark(bookmark);
        }
    }

    // Folder tree handlers
    private async void OnFolderTreeExpanding(TreeView sender, TreeViewExpandingEventArgs args)
    {
        if (args.Item is FolderTreeNode node)
        {
            await ViewModel.FolderTree.LoadChildrenAsync(node);
        }
    }

    private async void OnFolderTreeItemInvoked(TreeView sender, TreeViewItemInvokedEventArgs args)
    {
        if (args.InvokedItem is FolderTreeNode node && ViewModel.ActiveTab is not null)
        {
            await ViewModel.ActiveTab.NavigateAsync(node.FullPath);
        }
    }

    // Settings dialog
    private async void OnOpenSettingsClick(object sender, RoutedEventArgs e)
    {
        var displayModeOptions = new (AppDisplayMode Mode, string Label)[]
        {
            (AppDisplayMode.System, "跟隨系統"),
            (AppDisplayMode.Light, "淺色"),
            (AppDisplayMode.Dark, "深色")
        };

        var displayModeCombo = new ComboBox
        {
            Header = "顯示模式",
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
            (AppThemePreset.ClassicBlue, "經典藍"),
            (AppThemePreset.EyeCareYellow, "黃色護眼"),
            (AppThemePreset.ForestGreen, "森林綠"),
            (AppThemePreset.TwilightPurple, "暮色紫"),
            (AppThemePreset.NeutralGray, "中性灰")
        };

        var themeCombo = new ComboBox
        {
            Header = "主題色彩",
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

        var hiddenToggle = new ToggleSwitch
        {
            Header = "顯示隱藏檔案與資料夾",
            IsOn = ViewModel.Settings.ShowHiddenFiles
        };
        hiddenToggle.Toggled += (_, _) => ViewModel.Settings.ShowHiddenFiles = hiddenToggle.IsOn;

        var aboutText = new TextBlock
        {
            Text = $"mini檔案總管 v{ViewModel.Settings.AppVersion} (FileVersion {ViewModel.Settings.FileVersion})\n本機檔案管理應用，所有設定僅儲存於本機 %AppData%\\MiniExplorer。",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.8,
            FontSize = 12
        };

        var panel = new StackPanel { Spacing = 12, MinWidth = 360 };
        panel.Children.Add(displayModeCombo);
        panel.Children.Add(themeCombo);
        panel.Children.Add(hiddenToggle);
        panel.Children.Add(new Border { Height = 1, Opacity = 0.2 });
        panel.Children.Add(aboutText);

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "設定與外觀",
            CloseButtonText = "關閉",
            Content = panel
        };

        await dialog.ShowAsync();
    }

    // Global keyboard shortcuts
    private async void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        var ctrl = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Control).HasFlag(CoreVirtualKeyStates.Down);
        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        var alt = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Menu).HasFlag(CoreVirtualKeyStates.Down);

        var activePaneControl = GetActivePaneControl();
        var activeTab = ViewModel.ActiveTab;

        if (ctrl && !shift && e.Key == VirtualKey.T)
        {
            await ViewModel.ActivePane.OpenNewTabAsync();
            e.Handled = true;
        }
        else if (ctrl && shift && e.Key == VirtualKey.T)
        {
            await ViewModel.ActivePane.ReopenClosedTabAsync();
            e.Handled = true;
        }
        else if (ctrl && e.Key == VirtualKey.W)
        {
            ViewModel.ActivePane.CloseTab(activeTab);
            e.Handled = true;
        }
        else if (ctrl && e.Key == VirtualKey.L)
        {
            activePaneControl.FocusAddressBar();
            e.Handled = true;
        }
        else if (ctrl && e.Key == VirtualKey.F)
        {
            activePaneControl.FocusFilterBox();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.F3)
        {
            await ViewModel.ToggleDualPaneAsync();
            e.Handled = true;
        }
        else if (alt && e.Key == VirtualKey.P)
        {
            await ViewModel.TogglePreviewPaneAsync();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.F5 && activeTab is not null)
        {
            await activeTab.RefreshAsync();
            e.Handled = true;
        }
        else if (alt && e.Key == VirtualKey.Left && activeTab is not null)
        {
            await activeTab.GoBackAsync();
            e.Handled = true;
        }
        else if (alt && e.Key == VirtualKey.Right && activeTab is not null)
        {
            await activeTab.GoForwardAsync();
            e.Handled = true;
        }
        else if (alt && e.Key == VirtualKey.Up && activeTab is not null)
        {
            await activeTab.GoUpAsync();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.F2)
        {
            var selected = activePaneControl.GetSelectedItems();
            if (selected.Count == 1)
            {
                await HandleRenameAsync(activePaneControl, selected[0]);
                e.Handled = true;
            }
        }
        else if (alt && e.Key == VirtualKey.Enter && e.OriginalSource is not TextBox)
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
        else if (ctrl && shift && e.Key == VirtualKey.C && e.OriginalSource is not TextBox)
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
        else if (ctrl && !shift && e.Key == VirtualKey.C && e.OriginalSource is not TextBox)
        {
            await HandleCopyOrCutAsync(activePaneControl.GetSelectedItems(), isCut: false);
            e.Handled = true;
        }
        else if (ctrl && !shift && e.Key == VirtualKey.A && e.OriginalSource is not TextBox)
        {
            activePaneControl.SelectAll();
            e.Handled = true;
        }
        else if (ctrl && e.Key == VirtualKey.X && e.OriginalSource is not TextBox)
        {
            await HandleCopyOrCutAsync(activePaneControl.GetSelectedItems(), isCut: true);
            e.Handled = true;
        }
        else if (ctrl && e.Key == VirtualKey.V && e.OriginalSource is not TextBox)
        {
            await HandlePasteAsync(activePaneControl);
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Delete && e.OriginalSource is not TextBox)
        {
            var selected = activePaneControl.GetSelectedItems();
            if (selected.Count > 0)
            {
                await HandleDeleteAsync(activePaneControl, selected, permanent: shift);
                e.Handled = true;
            }
        }
    }
}
