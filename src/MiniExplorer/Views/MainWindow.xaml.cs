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
        ILogger<MainWindow> logger)
    {
        ViewModel = viewModel;
        _fileOperationService = fileOperationService;
        _shellContextMenuService = shellContextMenuService;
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
        WirePaneEvents(ThirdPaneControl);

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
        if (e.PropertyName is nameof(MainViewModel.PaneCount)
            or nameof(MainViewModel.IsPreviewPaneVisible)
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
        var sidebarWidth = Math.Clamp(ViewModel.SidebarWidth, MainViewModel.MinSidebarWidth, MainViewModel.MaxSidebarWidth);
        SidebarColumn.Width = new GridLength(sidebarWidth, GridUnitType.Pixel);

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
            Title = "壓縮成 ZIP 檔案",
            PrimaryButtonText = "壓縮",
            CloseButtonText = "取消",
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

    private async void OnCyclePaneCountClick(object sender, RoutedEventArgs e) => await ViewModel.CyclePaneCountAsync();
    private async void OnTogglePreviewPaneClick(object sender, RoutedEventArgs e) => await ViewModel.TogglePreviewPaneAsync();
    private void OnToggleViewModeClick(object sender, RoutedEventArgs e) => ViewModel.ToggleViewMode();
    private async void OnToggleHiddenFilesClick(object sender, RoutedEventArgs e) => await ViewModel.ToggleHiddenFilesAsync();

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
            Text = "mini檔案總管 (MiniExplorer)",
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

    private async void OnFolderTreeOpenClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node } && ViewModel.ActiveTab is not null)
        {
            await ViewModel.ActiveTab.NavigateAsync(node.FullPath);
        }
    }

    private async void OnFolderTreeOpenNewTabClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            await ViewModel.ActivePane.OpenNewTabAsync(node.FullPath);
        }
    }

    private async void OnFolderTreePinBookmarkClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: FolderTreeNode node })
        {
            await HandlePinBookmarkAsync(node.FullPath);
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
            (AppThemePreset.NeutralGray, "中性灰"),
            (AppThemePreset.SakuraPink, "櫻花粉"),
            (AppThemePreset.OceanTeal, "海洋青"),
            (AppThemePreset.SunsetOrange, "日落橘"),
            (AppThemePreset.CrimsonRed, "緋紅焰"),
            (AppThemePreset.MidnightIndigo, "午夜靛")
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
            (FileSortColumn.Name, "名稱"),
            (FileSortColumn.DateModified, "修改日期"),
            (FileSortColumn.Type, "類型"),
            (FileSortColumn.Size, "大小")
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
            Text = "清單顯示欄位",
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
            Text = "顯示字型大小",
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
        systemMenuTextStack.Children.Add(new TextBlock { Text = "右鍵選單第一層系統選項", FontSize = 13 });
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
            Title = "偏好設定",
            CloseButtonText = "關閉",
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
            Title = "右鍵選單第一層系統選項設定",
            PrimaryButtonText = "儲存",
            CloseButtonText = "取消",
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
            await ViewModel.CyclePaneCountAsync();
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
        else if (ctrl && !alt && e.Key is VirtualKey.Add or (VirtualKey)187 && e.OriginalSource is not TextBox)
        {
            ViewModel.StepDisplayFontSize(1);
            e.Handled = true;
        }
        else if (ctrl && !alt && e.Key is VirtualKey.Subtract or (VirtualKey)189 && e.OriginalSource is not TextBox)
        {
            ViewModel.StepDisplayFontSize(-1);
            e.Handled = true;
        }
        else if (ctrl && !alt && e.Key is VirtualKey.Number0 or VirtualKey.NumberPad0 && e.OriginalSource is not TextBox)
        {
            ViewModel.ResetDisplayFontSize();
            e.Handled = true;
        }
    }
}
