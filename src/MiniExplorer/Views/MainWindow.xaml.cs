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
        SetTitleBar(TitleDragRegion);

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
        InitializeTabStrip();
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
        UpdateTitleBarInset();
        RootGrid.XamlRoot.Changed += (_, _) => UpdateTitleBarInset();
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

    // Keeps the toolbar clear of the system's minimise, maximise and close buttons.
    private void UpdateTitleBarInset()
    {
        var inset = AppWindow.TitleBar.RightInset / (RootGrid.XamlRoot?.RasterizationScale ?? 1.0);
        CaptionButtonsColumn.Width = new GridLength(inset > 0 ? inset : 138);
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
        paneControl.DeleteRequested += async (_, req) => await HandleDeleteAsync(paneControl, req.Items.Select(i => i.FullPath).ToList(), req.Permanent);
        paneControl.NewFolderRequested += async (_, _) => await HandleCreateNewItemAsync(paneControl, isFolder: true);
        paneControl.NewFileRequested += async (_, _) => await HandleCreateNewItemAsync(paneControl, isFolder: false);
        paneControl.NewQuickFileRequested += async (_, defaultName) => await HandleCreateQuickFileAsync(paneControl, defaultName);
        paneControl.ToggleHiddenFilesRequested += async (_, _) => await ViewModel.ToggleHiddenFilesAsync();
        paneControl.OpenInExplorerRequested += (_, path) => _fileOperationService.OpenInExplorer(path);
        paneControl.OpenInTerminalRequested += (_, dir) => _fileOperationService.OpenInTerminal(dir);
        paneControl.DirectSystemContextMenuRequested += (_, items) => HandleDirectSystemContextMenu(paneControl, items);
        paneControl.SystemContextMenuRequested += (_, paths) => HandleShowSystemContextMenu(
            paneControl,
            paths,
            rename: paths.Count == 1
                ? () => paneControl.Pane?.SelectedTab?.RequestReveal([paths[0]], beginRename: true)
                : null);
        paneControl.SystemBackgroundContextMenuRequested += (_, dir) => HandleShowSystemBackgroundContextMenu(paneControl, dir);
        paneControl.ShowPropertiesRequested += (_, path) => HandleShowProperties(path);
        paneControl.FilesDropped += async (_, drop) => await RevealingNewItemsAsync(paneControl, () => HandleFilesDroppedAsync(paneControl, drop.Paths, drop.Destination, drop.IsMove));
        paneControl.ColumnWidthsChanged += async (_, _) => await ViewModel.SaveSettingsAsync();
        paneControl.FirstLevelSystemMenuProvider = ResolveFirstLevelSystemMenu;
        paneControl.PreferAppContextMenuProvider = () => ViewModel.Settings.PreferAppContextMenu;
        paneControl.UndoDescriptionProvider = () => _fileOperationService.History.Peek()?.Description;
        paneControl.UndoRequested += async (_, _) => await RunSafeAsync(HandleUndoAsync, "復原");
        paneControl.InlineRenameHandler = (item, newName, keepSelection) => CommitRenameAsync(paneControl, item, newName, keepSelection);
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

}
