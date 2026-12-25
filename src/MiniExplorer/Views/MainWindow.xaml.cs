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
using Windows.ApplicationModel.DataTransfer;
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
    private bool _isUndoing;
    private string? _treePath;
    private CancellationTokenSource? _treeSyncCts;
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _driveTimer;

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

        _fileOperationService.OwnerWindow = WindowNative.GetWindowHandle(this);
        TrySetWindowIcon();
        _themeService.Initialize(this);

        // Preload settings and restore window bounds before Activate() to avoid visible jumping on startup.
        _preloadedSettings = ViewModel.PreloadSettings();
        _windowStateService.AttachAndRestore(this, _preloadedSettings.WindowState);
        UpdateLayoutColumns();

        ViewModel.ConfigureDispatcher(action => DispatcherQueue.TryEnqueue(() => action()));
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        ViewModel.Settings.PropertyChanged += OnSettingsPropertyChanged;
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
        RootGrid.AddHandler(
            UIElement.PointerPressedEvent,
            new PointerEventHandler(OnRootPointerPressed),
            handledEventsToo: true);
        RootGrid.AddHandler(UIElement.KeyDownEvent, new KeyEventHandler(OnRootEnterKeyDown), handledEventsToo: true);
        Clipboard.ContentChanged += OnClipboardContentChanged;
        Activated += OnWindowActivated;
        _driveTimer = DispatcherQueue.CreateTimer();
        _driveTimer.Interval = TimeSpan.FromSeconds(5);
        _driveTimer.Tick += OnDriveTimerTick;
        RootGrid.Loaded += OnRootLoaded;
        AppWindow.Closing += OnAppWindowClosing;
        Closed += OnWindowClosed;
    }

    public MainViewModel ViewModel { get; }

    /// <summary>Shows the existing window when the user launches the app again.</summary>
    public void BringToFront()
    {
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Minimized } presenter)
        {
            presenter.Restore();
        }

        Activate();
        SetForegroundWindow(WindowNative.GetWindowHandle(this));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr windowHandle);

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
        if (ViewModel.Settings.AutoRefreshDrives)
        {
            _driveTimer.Start();
        }

        if (ViewModel.Settings.AutoSyncTreeToFolder)
        {
            await SyncTreeToActiveFolderAsync();
        }
    }

    private async void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (ViewModel.FileTasks.Count > 0)
        {
            args.Cancel = true;
            await RunSafeAsync(ConfirmCloseWithRunningTasksAsync, "關閉程式");
            return;
        }

        SaveStateBeforeClose(captureWindowState: true);
    }

    private void OnWindowClosed(object sender, WindowEventArgs args)
    {
        SaveStateBeforeClose(captureWindowState: false);
        _driveTimer.Stop();
        _treeSyncCts?.Cancel();
        Clipboard.ContentChanged -= OnClipboardContentChanged;
        Activated -= OnWindowActivated;
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.Settings.PropertyChanged -= OnSettingsPropertyChanged;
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
        paneControl.PaneActivated += async (_, pane) =>
        {
            ViewModel.SetActivePane(pane);
            await SyncTreeToActiveFolderAsync();
        };
        paneControl.ClosePaneRequested += async (_, pane) => await ViewModel.ClosePaneAsync(pane);
        paneControl.SelectionOrNavigationChanged += async (_, _) =>
        {
            ViewModel.UpdateStatusFromActivePane();
            await SyncTreeToActiveFolderAsync();
        };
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
        paneControl.PasteRequested += async (_, _) => await RevealingNewItemsAsync(paneControl, () => HandlePasteAsync(paneControl));
        paneControl.PasteIntoFolderRequested += async (_, dir) => await HandlePasteIntoFolderAsync(paneControl, dir);
        paneControl.DuplicateRequested += async (_, items) => await RevealingNewItemsAsync(paneControl, () => HandleDuplicateAsync(paneControl, items));
        paneControl.CopyToFolderRequested += async (_, items) => await HandleCopyOrMoveToFolderAsync(paneControl, items, isMove: false);
        paneControl.MoveToFolderRequested += async (_, items) => await HandleCopyOrMoveToFolderAsync(paneControl, items, isMove: true);
        paneControl.CopyPathRequested += (_, paths) => HandleCopyPaths(paths);
        paneControl.CopyNameRequested += (_, names) => HandleCopyNames(names);
        paneControl.CopyToOtherPaneRequested += async (_, items) =>
            await ViewModel.CopyOrMoveToOtherPaneAsync(items.Select(i => i.FullPath).ToList(), isMove: false);
        paneControl.MoveToOtherPaneRequested += async (_, items) =>
            await ViewModel.CopyOrMoveToOtherPaneAsync(items.Select(i => i.FullPath).ToList(), isMove: true);
        paneControl.CompressToZipRequested += async (_, items) => await RevealingNewItemsAsync(paneControl, () => HandleCompressToZipAsync(paneControl, items));
        paneControl.ExtractZipHereRequested += async (_, item) => await RevealingNewItemsAsync(paneControl, () => HandleExtractZipHereAsync(paneControl, item));
        paneControl.ExtractZipToFolderRequested += async (_, item) => await RevealingNewItemsAsync(paneControl, () => HandleExtractZipToFolderAsync(paneControl, item));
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
        paneControl.FilesDropped += async (_, drop) => await RevealingNewItemsAsync(paneControl, () => HandleFilesDroppedAsync(paneControl, drop.Paths, drop.Destination, drop.IsMove));
        paneControl.ColumnWidthsChanged += async (_, _) => await ViewModel.SaveSettingsAsync();
        paneControl.FirstLevelSystemMenuProvider = ResolveFirstLevelSystemMenu;
        paneControl.UndoDescriptionProvider = () => _fileOperationService.History.Peek()?.Description;
        paneControl.UndoRequested += async (_, _) => await RunSafeAsync(HandleUndoAsync, "復原");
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
            var createdPath = string.Empty;
            var completed = await RunFileTaskAsync(
                _localizationService.GetFormatted("Task_Compressing", "正在壓縮「{0}」", fileName),
                async (token, progress) => createdPath = await _fileOperationService.CompressToZipAsync(
                    items.Select(i => i.FullPath).ToList(),
                    destZip,
                    token,
                    progress));
            await tab.RefreshAsync();
            if (!completed)
            {
                return;
            }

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
            var completed = await ExtractWithProgressAsync(zipItem, targetDir);
            await tab.RefreshAsync();
            if (!completed)
            {
                return;
            }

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

            var completed = await ExtractWithProgressAsync(zipItem, folder.Path);
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            if (completed)
            {
                ViewModel.ShowBanner($"已解壓縮至「{folder.Name}」。");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "解壓縮至指定資料夾失敗。");
            ViewModel.ShowBanner($"解壓縮失敗：{ex.Message}");
        }
    }

    private Task<bool> ExtractWithProgressAsync(FileSystemItem zipItem, string destination) => RunFileTaskAsync(
        _localizationService.GetFormatted("Task_Extracting", "正在解壓縮「{0}」", zipItem.Name),
        (token, progress) => _fileOperationService.ExtractZipAsync(zipItem.FullPath, destination, token, progress));

    /// <returns>False when the user cancelled.</returns>
    private async Task<bool> RunFileTaskAsync(string title, Func<CancellationToken, IProgress<ArchiveProgress>, Task> work)
    {
        using var task = new FileTaskViewModel(title);
        ViewModel.FileTasks.Add(task);
        try
        {
            var running = work(task.Token, new Progress<ArchiveProgress>(task.Report));
            task.Completion = running;
            await running;
            return true;
        }
        catch (OperationCanceledException)
        {
            ViewModel.ShowBanner(_localizationService.GetString("Task_Cancelled", "已取消，未完成的檔案已清除。"));
            return false;
        }
        finally
        {
            ViewModel.FileTasks.Remove(task);
        }
    }

    // Closing mid-task would leave a half-written file behind.
    private async Task ConfirmCloseWithRunningTasksAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = _localizationService.GetString("Task_CloseTitle", "壓縮／解壓縮尚未完成"),
            Content = _localizationService.GetString("Task_CloseContent", "要取消進行中的工作並關閉程式嗎？"),
            PrimaryButtonText = _localizationService.GetString("Task_ClosePrimary", "取消工作並關閉"),
            CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var running = ViewModel.FileTasks.ToList();
        running.ForEach(t => t.Cancel());
        try
        {
            await Task.WhenAll(running.Select(t => t.Completion));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "關閉前取消工作。");
        }

        ViewModel.FileTasks.Clear();
        Close();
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
            var result = await _fileOperationService.UndoAsync();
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
            // Committing by clicking elsewhere must not pull the selection back.
            var wasSelected = paneControl.GetSelectedItems().Contains(item);
            var newPath = await _fileOperationService.RenameItemAsync(item.FullPath, trimmed);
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
            var result = await _fileOperationService.DeleteItemsAsync(
                items.Select(i => i.FullPath).ToList(),
                permanent);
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

    // Drop targets outside the panes
    private async void OnDropTargetDragEnter(object sender, DragEventArgs e)
    {
        await RunSafeAsync(() => FileDragDrop.ReadExternalPathsAsync(e), "讀取拖曳項目");
    }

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
            var node = await ViewModel.FolderTree.RevealAsync(path, cts.Token);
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
