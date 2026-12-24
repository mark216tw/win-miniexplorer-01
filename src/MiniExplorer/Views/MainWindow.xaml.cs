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
    private readonly IShellContextMenuService _shellContextMenuService;
    private readonly IThemeService _themeService;
    private readonly IWindowStateService _windowStateService;
    private readonly ILocalizationService _localizationService;
    private readonly ILogger<MainWindow> _logger;
    private readonly AppSettings _preloadedSettings;
    private double _dragStartSidebarWidth;
    private double _dragStartPreviewWidth;
    private double _dragStartFirstPaneWidth;
    private double _dragStartSecondPaneWidth;
    private double _dragCombinedPaneWeight;
    private bool _hasSavedOnClose;

    public MainWindow(
        MainViewModel viewModel,
        IFileOperationService fileOperationService,
        IShellContextMenuService shellContextMenuService,
        IThemeService themeService,
        IWindowStateService windowStateService,
        ILocalizationService localizationService,
        ILogger<MainWindow> logger)
    {
        ViewModel = viewModel;
        _fileOperationService = fileOperationService;
        _shellContextMenuService = shellContextMenuService;
        _themeService = themeService;
        _windowStateService = windowStateService;
        _localizationService = localizationService;
        _logger = logger;

        InitializeComponent();

        Title = _localizationService.GetString("AppTitle", "mini檔案總管");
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
        ViewModel.BookmarksBar.PropertyChanged += OnBookmarksBarPropertyChanged;
        UpdateBookmarksBarVisibility();

        WirePaneEvents(LeftPaneControl);
        WirePaneEvents(RightPaneControl);
        WirePaneEvents(ThirdPaneControl);
        PreviewPaneControl.CopyPathRequested += (_, path) => HandleCopyPaths([path]);

        RootGrid.AddHandler(
            UIElement.PointerWheelChangedEvent,
            new PointerEventHandler(OnRootPointerWheelChanged),
            handledEventsToo: true);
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
        ViewModel.BookmarksBar.PropertyChanged -= OnBookmarksBarPropertyChanged;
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

    private void OnBookmarksBarPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BookmarksBarViewModel.HasBookmarks))
        {
            UpdateBookmarksBarVisibility();
        }
    }

    private void UpdateBookmarksBarVisibility()
    {
        BookmarksBarBorder.Visibility = ViewModel.BookmarksBar.HasBookmarks
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.PaneCount)
            or nameof(MainViewModel.IsPreviewPaneVisible)
            or nameof(MainViewModel.IsSidebarVisible)
            or nameof(MainViewModel.SidebarWidth)
            or nameof(MainViewModel.PreviewPaneWidth)
            or nameof(MainViewModel.LeftPaneWeight)
            or nameof(MainViewModel.RightPaneWeight)
            or nameof(MainViewModel.ThirdPaneWeight))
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
        var showSidebar = ViewModel.IsSidebarVisible;
        SidebarBorder.Visibility = showSidebar ? Visibility.Visible : Visibility.Collapsed;
        SidebarColumn.MinWidth = showSidebar ? MainViewModel.MinSidebarWidth : 0;
        var sidebarWidth = Math.Clamp(ViewModel.SidebarWidth, MainViewModel.MinSidebarWidth, MainViewModel.MaxSidebarWidth);
        SidebarColumn.Width = showSidebar
            ? new GridLength(sidebarWidth, GridUnitType.Pixel)
            : new GridLength(0);
        SidebarResizeGrip.Visibility = showSidebar ? Visibility.Visible : Visibility.Collapsed;
        SidebarResizeGripColumn.Width = showSidebar
            ? new GridLength(6, GridUnitType.Pixel)
            : new GridLength(0);

        var paneCount = PaneLayout.Normalize(ViewModel.PaneCount);
        var showRight = paneCount >= 2;
        var showThird = paneCount >= 3;

        LeftPaneColumn.MinWidth = MainViewModel.MinExplorerPaneWidth;
        LeftPaneColumn.Width = showRight
            ? new GridLength(MainViewModel.NormalizePaneWeight(ViewModel.LeftPaneWeight), GridUnitType.Star)
            : new GridLength(1, GridUnitType.Star);

        LeftRightResizeGrip.Visibility = showRight ? Visibility.Visible : Visibility.Collapsed;
        LeftRightResizeGripColumn.Width = showRight
            ? new GridLength(6, GridUnitType.Pixel)
            : new GridLength(0);

        RightPaneControl.Visibility = showRight ? Visibility.Visible : Visibility.Collapsed;
        RightPaneColumn.MinWidth = showRight ? MainViewModel.MinExplorerPaneWidth : 0;
        RightPaneColumn.Width = showRight
            ? new GridLength(MainViewModel.NormalizePaneWeight(ViewModel.RightPaneWeight), GridUnitType.Star)
            : new GridLength(0);

        RightThirdResizeGrip.Visibility = showThird ? Visibility.Visible : Visibility.Collapsed;
        RightThirdResizeGripColumn.Width = showThird
            ? new GridLength(6, GridUnitType.Pixel)
            : new GridLength(0);

        ThirdPaneControl.Visibility = showThird ? Visibility.Visible : Visibility.Collapsed;
        ThirdPaneColumn.MinWidth = showThird ? MainViewModel.MinExplorerPaneWidth : 0;
        ThirdPaneColumn.Width = showThird
            ? new GridLength(MainViewModel.NormalizePaneWeight(ViewModel.ThirdPaneWeight), GridUnitType.Star)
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

    private void OnLeftRightResizeStarted(object? sender, EventArgs e)
    {
        _dragStartFirstPaneWidth = LeftPaneColumn.ActualWidth;
        _dragStartSecondPaneWidth = RightPaneColumn.ActualWidth;
        _dragCombinedPaneWeight = MainViewModel.NormalizePaneWeight(ViewModel.LeftPaneWeight)
            + MainViewModel.NormalizePaneWeight(ViewModel.RightPaneWeight);
    }

    private void OnLeftRightResizeDelta(object? sender, double totalDelta)
    {
        var (firstWeight, secondWeight) = ComputePairWeights(
            _dragStartFirstPaneWidth,
            _dragStartSecondPaneWidth,
            _dragCombinedPaneWeight,
            totalDelta);
        if (firstWeight is null || secondWeight is null)
        {
            return;
        }

        ViewModel.LeftPaneWeight = firstWeight.Value;
        ViewModel.RightPaneWeight = secondWeight.Value;
    }

    private void OnRightThirdResizeStarted(object? sender, EventArgs e)
    {
        _dragStartFirstPaneWidth = RightPaneColumn.ActualWidth;
        _dragStartSecondPaneWidth = ThirdPaneColumn.ActualWidth;
        _dragCombinedPaneWeight = MainViewModel.NormalizePaneWeight(ViewModel.RightPaneWeight)
            + MainViewModel.NormalizePaneWeight(ViewModel.ThirdPaneWeight);
    }

    private void OnRightThirdResizeDelta(object? sender, double totalDelta)
    {
        var (firstWeight, secondWeight) = ComputePairWeights(
            _dragStartFirstPaneWidth,
            _dragStartSecondPaneWidth,
            _dragCombinedPaneWeight,
            totalDelta);
        if (firstWeight is null || secondWeight is null)
        {
            return;
        }

        ViewModel.RightPaneWeight = firstWeight.Value;
        ViewModel.ThirdPaneWeight = secondWeight.Value;
    }

    private static (double? First, double? Second) ComputePairWeights(
        double startFirstWidth,
        double startSecondWidth,
        double combinedWeight,
        double totalDelta)
    {
        var totalWidth = startFirstWidth + startSecondWidth;
        if (totalWidth < MainViewModel.MinExplorerPaneWidth * 2 || combinedWeight <= 0)
        {
            return (null, null);
        }

        var nextFirst = Math.Clamp(
            startFirstWidth + totalDelta,
            MainViewModel.MinExplorerPaneWidth,
            totalWidth - MainViewModel.MinExplorerPaneWidth);
        var nextSecond = totalWidth - nextFirst;
        return (
            combinedWeight * (nextFirst / totalWidth),
            combinedWeight * (nextSecond / totalWidth));
    }

    private async void OnPaneResizeCompleted(object? sender, EventArgs e)
    {
        await ViewModel.SaveSettingsAsync();
    }

    private void WirePaneEvents(ExplorerPaneControl paneControl)
    {
        paneControl.PaneActivated += (_, pane) => ViewModel.SetActivePane(pane);
        paneControl.ClosePaneRequested += async (_, pane) => await ViewModel.ClosePaneAsync(pane);
        paneControl.SelectionOrNavigationChanged += (_, _) => ViewModel.UpdateStatusFromActivePane();
        paneControl.OpenItemRequested += async (_, item) => await HandleOpenItemAsync(paneControl, item);
        paneControl.RunAsAdminRequested += (_, path) => HandleRunAsAdmin(path);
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
        paneControl.DuplicateRequested += async (_, items) => await HandleDuplicateAsync(paneControl, items);
        paneControl.CopyToFolderRequested += async (_, items) => await HandleCopyOrMoveToFolderAsync(paneControl, items, isMove: false);
        paneControl.MoveToFolderRequested += async (_, items) => await HandleCopyOrMoveToFolderAsync(paneControl, items, isMove: true);
        paneControl.CopyPathRequested += (_, paths) => HandleCopyPaths(paths);
        paneControl.CopyNameRequested += (_, names) => HandleCopyNames(names);
        paneControl.CopyToOtherPaneRequested += async (_, items) =>
            await ViewModel.CopyOrMoveToOtherPaneAsync(items.Select(i => i.FullPath).ToList(), isMove: false);
        paneControl.MoveToOtherPaneRequested += async (_, items) =>
            await ViewModel.CopyOrMoveToOtherPaneAsync(items.Select(i => i.FullPath).ToList(), isMove: true);
        paneControl.CompressToZipRequested += async (_, items) => await HandleCompressToZipAsync(paneControl, items);
        paneControl.ExtractZipHereRequested += async (_, item) => await HandleExtractZipHereAsync(paneControl, item);
        paneControl.ExtractZipToFolderRequested += async (_, item) => await HandleExtractZipToFolderAsync(paneControl, item);
        paneControl.RenameRequested += async (_, item) => await HandleRenameAsync(paneControl, item);
        paneControl.DeleteRequested += async (_, req) => await HandleDeleteAsync(paneControl, req.Items, req.Permanent);
        paneControl.NewFolderRequested += async (_, _) => await HandleCreateNewItemAsync(paneControl, isFolder: true);
        paneControl.NewFileRequested += async (_, _) => await HandleCreateNewItemAsync(paneControl, isFolder: false);
        paneControl.NewQuickFileRequested += async (_, defaultName) => await HandleCreateQuickFileAsync(paneControl, defaultName);
        paneControl.ToggleHiddenFilesRequested += async (_, _) => await ViewModel.ToggleHiddenFilesAsync();
        paneControl.OpenInExplorerRequested += (_, path) => _fileOperationService.OpenInExplorer(path);
        paneControl.OpenInTerminalRequested += (_, dir) => _fileOperationService.OpenInTerminal(dir);
        paneControl.SystemContextMenuRequested += (_, paths) => HandleShowSystemContextMenu(paths);
        paneControl.SystemBackgroundContextMenuRequested += (_, dir) => HandleShowSystemBackgroundContextMenu(dir);
        paneControl.ShowPropertiesRequested += (_, path) => HandleShowProperties(path);
        paneControl.FilesDropped += async (_, drop) => await HandleFilesDroppedAsync(paneControl, drop.Paths, drop.Destination, drop.IsMove);
        paneControl.ColumnWidthsChanged += async (_, _) => await ViewModel.SaveSettingsAsync();
        paneControl.FirstLevelSystemMenuProvider = ResolveFirstLevelSystemMenu;
        paneControl.InlineRenameHandler = (item, newName) => CommitRenameAsync(paneControl, item, newName);
    }

    private (IShellContextMenuSession? Session, IReadOnlyList<ShellMenuItemInfo> MatchedItems, IntPtr OwnerHwnd)
        ResolveFirstLevelSystemMenu(IReadOnlyList<FileSystemItem> selected)
    {
        if (selected.Count == 0)
        {
            return (null, [], IntPtr.Zero);
        }

        var hasDirectories = selected.Any(i => i.IsDirectory);
        var hasFiles = selected.Any(i => !i.IsDirectory);

        IReadOnlyList<string> rules;
        if (hasDirectories && !hasFiles)
        {
            rules = ViewModel.Settings.FolderSystemMenuItems;
        }
        else if (hasFiles && !hasDirectories)
        {
            rules = ViewModel.Settings.FileSystemMenuItems;
        }
        else
        {
            rules = ShellContextMenuMatcher.NormalizeRules(
                ViewModel.Settings.FolderSystemMenuItems.Concat(ViewModel.Settings.FileSystemMenuItems));
        }

        if (rules.Count == 0)
        {
            return (null, [], IntPtr.Zero);
        }

        var hwnd = WindowNative.GetWindowHandle(this);
        var paths = selected.Select(i => i.FullPath).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
        var session = _shellContextMenuService.OpenContextMenuSession(hwnd, paths, extendedVerbs: false);
        if (session is null)
        {
            return (null, [], hwnd);
        }

        var matched = session.Items
            .Where(item => ShellContextMenuMatcher.MatchesAny(item, rules))
            .ToList();

        if (matched.Count == 0)
        {
            session.Dispose();
            return (null, [], hwnd);
        }

        return (session, matched, hwnd);
    }

    private ExplorerPaneControl GetActivePaneControl()
    {
        if (ReferenceEquals(ViewModel.ActivePane, ViewModel.RightPane) && ViewModel.PaneCount >= 2)
        {
            return RightPaneControl;
        }

        if (ReferenceEquals(ViewModel.ActivePane, ViewModel.ThirdPane) && ViewModel.PaneCount >= 3)
        {
            return ThirdPaneControl;
        }

        return LeftPaneControl;
    }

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
            var count = await _fileOperationService.DuplicateItemsAsync(items.Select(i => i.FullPath).ToList());
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            ViewModel.ShowBanner($"已建立 {count} 個項目複本。");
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
            if (isMove)
            {
                await _fileOperationService.MoveItemsAsync(paths, folder.Path);
                ViewModel.ShowBanner($"已移動 {paths.Count} 個項目至「{folder.Name}」。");
            }
            else
            {
                await _fileOperationService.CopyItemsAsync(paths, folder.Path);
                ViewModel.ShowBanner($"已複製 {paths.Count} 個項目至「{folder.Name}」。");
            }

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

    private async Task HandleCompressToZipAsync(ExplorerPaneControl paneControl, IReadOnlyList<FileSystemItem> items)
    {
        var tab = paneControl.Pane?.SelectedTab;
        if (tab is null || string.IsNullOrWhiteSpace(tab.CurrentPath) || items.Count == 0)
        {
            return;
        }

        var defaultZipBaseName = items.Count == 1
            ? (items[0].IsDirectory ? items[0].Name : Path.GetFileNameWithoutExtension(items[0].Name))
            : PathHelper.GetDisplayName(tab.CurrentPath);
        if (string.IsNullOrWhiteSpace(defaultZipBaseName))
        {
            defaultZipBaseName = "壓縮檔";
        }

        var defaultZipName = $"{defaultZipBaseName}.zip";
        var inputBox = new TextBox
        {
            Text = defaultZipName,
            MinWidth = 320
        };

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = _localizationService.GetString("CompressZip_Title", "壓縮成 ZIP 檔案"),
            PrimaryButtonText = _localizationService.GetString("CompressZip_Primary", "壓縮"),
            CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
            DefaultButton = ContentDialogButton.Primary,
            Content = inputBox
        };

        inputBox.Select(0, defaultZipBaseName.Length);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var fileName = inputBox.Text.Trim();
        if (!fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            fileName += ".zip";
        }

        if (!PathHelper.IsValidFileName(fileName))
        {
            ViewModel.ShowBanner("壓縮檔名稱無效或包含不允許字元。");
            return;
        }

        try
        {
            var destZip = Path.Combine(tab.CurrentPath, fileName);
            var createdPath = await _fileOperationService.CompressToZipAsync(
                items.Select(i => i.FullPath).ToList(),
                destZip);
            await tab.RefreshAsync();
            ViewModel.ShowBanner($"已壓縮為「{Path.GetFileName(createdPath)}」。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "壓縮 ZIP 失敗。");
            ViewModel.ShowBanner($"壓縮失敗：{ex.Message}");
        }
    }

    private async Task HandleExtractZipHereAsync(ExplorerPaneControl paneControl, FileSystemItem zipItem)
    {
        var tab = paneControl.Pane?.SelectedTab;
        if (tab is null || string.IsNullOrWhiteSpace(tab.CurrentPath))
        {
            return;
        }

        try
        {
            var folderName = Path.GetFileNameWithoutExtension(zipItem.Name);
            if (string.IsNullOrWhiteSpace(folderName))
            {
                folderName = "解壓縮結果";
            }

            var targetDir = PathHelper.EnsureUniquePath(Path.Combine(tab.CurrentPath, folderName));
            await _fileOperationService.ExtractZipAsync(zipItem.FullPath, targetDir);
            await tab.RefreshAsync();
            ViewModel.ShowBanner($"已解壓縮至「{Path.GetFileName(targetDir)}」。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "解壓縮 ZIP 失敗。");
            ViewModel.ShowBanner($"解壓縮失敗：{ex.Message}");
        }
    }

    private async Task HandleExtractZipToFolderAsync(ExplorerPaneControl paneControl, FileSystemItem zipItem)
    {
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

            await _fileOperationService.ExtractZipAsync(zipItem.FullPath, folder.Path);
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            ViewModel.ShowBanner($"已解壓縮至「{folder.Name}」。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "解壓縮至指定資料夾失敗。");
            ViewModel.ShowBanner($"解壓縮失敗：{ex.Message}");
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
            await tab.RefreshAsync();
            ViewModel.ShowBanner($"已建立「{Path.GetFileName(createdPath)}」。");
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"建立失敗：{ex.Message}");
        }
    }

    private void HandleShowSystemContextMenu(IReadOnlyList<string> paths)
    {
        if (paths.Count == 0)
        {
            return;
        }

        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        var hwnd = WindowNative.GetWindowHandle(this);
        if (!_shellContextMenuService.ShowContextMenu(hwnd, paths, extendedVerbs: shift))
        {
            ViewModel.ShowBanner("無法顯示 Windows 系統右鍵選單。");
        }
    }

    private void HandleShowSystemBackgroundContextMenu(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            return;
        }

        var shift = InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift).HasFlag(CoreVirtualKeyStates.Down);
        var hwnd = WindowNative.GetWindowHandle(this);
        if (!_shellContextMenuService.ShowBackgroundContextMenu(hwnd, directoryPath, extendedVerbs: shift))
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

    private async Task<bool> CommitRenameAsync(ExplorerPaneControl paneControl, FileSystemItem item, string newName)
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
            await _fileOperationService.RenameItemAsync(item.FullPath, trimmed);
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            return true;
        }
        catch (Exception ex)
        {
            ViewModel.ShowBanner($"重新命名失敗：{ex.Message}");
            return false;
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
                Title = _localizationService.GetString("ConfirmDeleteTitle", "確認永久刪除"),
                Content = $"確定要永久刪除選取的 {items.Count} 個項目嗎？此操作無法復原。",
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
            Title = isFolder
                ? _localizationService.GetString("NewFolder_Title", "新增資料夾")
                : _localizationService.GetString("NewFile_Title", "新增空白檔案"),
            PrimaryButtonText = _localizationService.GetString("Dialog_Create", "建立"),
            CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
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

    private async Task RunSafeAsync(Func<Task> action, string operationName)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "{Operation}失敗。", operationName);
            ViewModel.ShowBanner($"{operationName}失敗：{ex.Message}");
        }
    }

    // Toolbar handlers
    private async void OnNewTabClick(object sender, RoutedEventArgs e)
    {
        await RunSafeAsync(() => ViewModel.ActivePane.OpenNewTabAsync(), "新增頁籤");
    }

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
            HandleShowSystemContextMenu([node.FullPath]);
        }
    }

    private void OnFolderTreePropertiesClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            HandleShowProperties(node.FullPath);
        }
    }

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
            await RunSafeAsync(() => activeTab.RefreshAsync(), "重新整理");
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
        else if (!ctrl && !alt && !shift && e.Key == VirtualKey.Enter && !isTextBox && e.OriginalSource is not Button)
        {
            var selected = activePaneControl.GetSelectedItems();
            if (selected.Count == 1)
            {
                e.Handled = true;
                await RunSafeAsync(() => HandleOpenItemAsync(activePaneControl, selected[0]), "開啟項目");
            }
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
            await RunSafeAsync(() => HandlePasteAsync(activePaneControl), "貼上項目");
        }
        else if (e.Key == VirtualKey.Delete && !isTextBox)
        {
            var selected = activePaneControl.GetSelectedItems();
            if (selected.Count > 0)
            {
                e.Handled = true;
                await RunSafeAsync(() => HandleDeleteAsync(activePaneControl, selected, permanent: shift), "刪除項目");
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
