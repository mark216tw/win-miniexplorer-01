using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly IFileSystemService _fileSystemService;
    private readonly IFileOperationService _fileOperationService;
    private readonly IShellIconService _shellIconService;
    private readonly IDirectorySortService _directorySortService;
    private readonly IThemeService _themeService;
    private readonly ILocalizationService _localizationService;
    private readonly ILogger<MainViewModel> _logger;

    public const double MinSidebarWidth = 140;
    public const double MaxSidebarWidth = 480;
    public const double MinPreviewPaneWidth = 180;
    public const double MaxPreviewPaneWidth = 640;
    public const double MinExplorerPaneWidth = 120;
    public const double MinPaneWeight = 0.1;
    public const double MaxPaneWeight = 20.0;
    public static readonly TimeSpan DefaultBannerAutoHideDelay = TimeSpan.FromSeconds(3);

    private AppSettings _settings = new();
    private Action<Action>? _uiDispatch;
    private CancellationTokenSource? _bannerDismissCts;
    private CancellationTokenSource? _driveSpaceCts;
    private CancellationTokenSource? _saveSettingsCts;
    private string? _lastDriveSpacePath;
    private bool _isInitialized;
    private TabCollectionViewModel _tabs = new();
    private bool _disposed;

    public MainViewModel(
        ISettingsService settingsService,
        IFileSystemService fileSystemService,
        IFileOperationService fileOperationService,
        IShellIconService shellIconService,
        IDirectorySortService directorySortService,
        IThemeService themeService,
        FolderTreeViewModel folderTree,
        BookmarksBarViewModel bookmarksBar,
        PreviewPaneViewModel previewPane,
        SettingsViewModel settingsViewModel,
        ColumnLayoutViewModel columnLayout,
        DisplayTypographyViewModel typography,
        ILocalizationService localizationService,
        ILogger<MainViewModel> logger,
        CutItemsTracker? cutItems = null)
    {
        CutItems = cutItems ?? new CutItemsTracker();
        _settingsService = settingsService;
        _fileSystemService = fileSystemService;
        _fileOperationService = fileOperationService;
        _shellIconService = shellIconService;
        _directorySortService = directorySortService;
        _themeService = themeService;
        _localizationService = localizationService;
        _logger = logger;

        FolderTree = folderTree;
        BookmarksBar = bookmarksBar;
        PreviewPane = previewPane;
        Settings = settingsViewModel;
        ColumnLayout = columnLayout;
        Typography = typography;

        LeftPane = CreatePane("Left", null);
        RightPane = CreatePane("Right", null);
        ThirdPane = CreatePane("Third", null);
        ActivePane = LeftPane;
        LeftPane.IsActive = true;

        BookmarksBar.BookmarksChanged += OnBookmarksChanged;
        _directorySortService.PreferenceChanged += OnDirectorySortPreferenceChanged;
        Settings.SettingsChanged += OnSettingsViewModelChanged;
    }

    public CutItemsTracker CutItems { get; }

    public System.Collections.ObjectModel.ObservableCollection<FileTaskViewModel> FileTasks { get; } = [];

    public FolderTreeViewModel FolderTree { get; }

    public BookmarksBarViewModel BookmarksBar { get; }

    public PreviewPaneViewModel PreviewPane { get; }

    public SettingsViewModel Settings { get; }

    public ColumnLayoutViewModel ColumnLayout { get; }

    public ColumnLayoutViewModel RightColumnLayout { get; } = new();

    public ColumnLayoutViewModel ThirdColumnLayout { get; } = new();

    public DisplayTypographyViewModel Typography { get; }

    /// <summary>The tab list shared by all panes.</summary>
    public TabCollectionViewModel Tabs => _tabs;

    public ExplorerPaneViewModel LeftPane { get; private set; }

    public ExplorerPaneViewModel RightPane { get; private set; }

    public ExplorerPaneViewModel ThirdPane { get; private set; }

    public AppSettings CurrentSettings => _settings;

    [ObservableProperty]
    public partial ExplorerPaneViewModel ActivePane { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMultiPaneActive))]
    [NotifyPropertyChangedFor(nameof(PaneModeToolTip))]
    public partial int PaneCount { get; set; } = PaneLayout.MinPaneCount;

    [ObservableProperty]
    public partial bool IsPreviewPaneVisible { get; set; }

    [ObservableProperty]
    public partial bool IsSidebarVisible { get; set; } = true;

    [ObservableProperty]
    public partial double SidebarWidth { get; set; } = 204;

    [ObservableProperty]
    public partial double PreviewPaneWidth { get; set; } = 280;

    [ObservableProperty]
    public partial double LeftPaneWeight { get; set; } = 1.0;

    [ObservableProperty]
    public partial double RightPaneWeight { get; set; } = 1.0;

    [ObservableProperty]
    public partial double ThirdPaneWeight { get; set; } = 1.0;

    [ObservableProperty]
    public partial bool ShowHiddenFiles { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ViewModeIconGlyph))]
    [NotifyPropertyChangedFor(nameof(ViewModeToolTip))]
    public partial FileViewMode CurrentViewMode { get; set; } = FileViewMode.Details;

    public string ViewModeIconGlyph => CurrentViewMode == FileViewMode.Thumbnails ? "\uE8A9" : "\uE8FD";

    public string ViewModeToolTip => CurrentViewMode == FileViewMode.Thumbnails
        ? "檢視模式：縮圖（點擊切換為詳細資料）"
        : "檢視模式：詳細資料（點擊切換為縮圖）";

    [ObservableProperty]
    public partial string StatusText { get; set; } = "就緒";

    [ObservableProperty]
    public partial string DriveFreeSpaceText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string BannerMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsBannerOpen { get; set; }

    public ExplorerPaneViewModel InactivePane => GetOtherPane(ActivePane) ?? LeftPane;

    public bool IsMultiPaneActive => PaneCount > 1;

    public string PaneModeToolTip => PaneCount switch
    {
        1 => "窗格模式：1 窗格（點擊切換為 2 窗格，F3）",
        2 => "窗格模式：2 窗格（點擊切換為 3 窗格，F3）",
        _ => "窗格模式：3 窗格（點擊切換回 1 窗格，F3）"
    };

    public ExplorerTabViewModel? ActiveTab => ActivePane.SelectedTab;

    public TimeSpan BannerAutoHideDelay { get; set; } = DefaultBannerAutoHideDelay;

    public TimeSpan SaveSettingsDebounceDelay { get; set; } = TimeSpan.FromMilliseconds(200);

    private ExplorerPaneViewModel CreatePane(string paneId, Action<Action>? uiDispatch)
    {
        var pane = new ExplorerPaneViewModel(paneId, _fileSystemService, _shellIconService, _logger, uiDispatch, _directorySortService, CutItems, _tabs);
        pane.SelectedTabChanged += (_, _) => UpdateStatusFromActivePane();
        return pane;
    }

    public void ConfigureDispatcher(Action<Action> uiDispatch)
    {
        _uiDispatch = uiDispatch;
        LeftPane.Dispose();
        RightPane.Dispose();
        ThirdPane.Dispose();
        _tabs.Dispose();
        _tabs = new TabCollectionViewModel();

        LeftPane = CreatePane("Left", uiDispatch);
        RightPane = CreatePane("Right", uiDispatch);
        ThirdPane = CreatePane("Third", uiDispatch);

        ActivePane = LeftPane;
        LeftPane.IsActive = true;
        RightPane.IsActive = false;
        ThirdPane.IsActive = false;

        OnPropertyChanged(nameof(Tabs));
        OnPropertyChanged(nameof(LeftPane));
        OnPropertyChanged(nameof(RightPane));
        OnPropertyChanged(nameof(ThirdPane));
    }

    public AppSettings PreloadSettings()
    {
        _settings = _settingsService.Load();
        ApplyVisualSettings(_settings);
        return _settings;
    }

    public async Task<AppSettings> InitializeAsync(AppSettings? preloadedSettings = null)
    {
        if (preloadedSettings is null)
        {
            _settings = await _settingsService.LoadAsync();
            ApplyVisualSettings(_settings);
        }
        else
        {
            _settings = preloadedSettings;
        }

        BookmarksBar.Load(_settings.Bookmarks);
        _directorySortService.Load(_settings.DirectorySortPreferences);
        FolderTree.ShowHiddenFiles = _settings.ShowHiddenFiles;

        LeftPane.ShowHiddenFiles = _settings.ShowHiddenFiles;
        LeftPane.DefaultViewMode = _settings.DefaultViewMode;
        RightPane.ShowHiddenFiles = _settings.ShowHiddenFiles;
        RightPane.DefaultViewMode = _settings.DefaultViewMode;
        ThirdPane.ShowHiddenFiles = _settings.ShowHiddenFiles;
        ThirdPane.DefaultViewMode = _settings.DefaultViewMode;

        await Task.WhenAll(FolderTree.InitializeAsync(), RestoreTabsAsync());

        _isInitialized = true;
        UpdateStatusFromActivePane();
        return _settings;
    }

    private async Task RestoreTabsAsync()
    {
        var session = _settings.ResolveTabSession();
        var entries = LeftPane.RecreateTabs(session.Tabs);
        ExplorerTabViewModel? At(int index) => index >= 0 && index < entries.Count ? entries[index]?.Tab : null;

        var paneCount = _settings.ResolvePaneCount();
        LeftPane.SelectedTab = At(session.LeftIndex) ?? Tabs.Items.FirstOrDefault();
        ExplorerPaneViewModel[] others = [RightPane, ThirdPane];
        int[] indexes = [session.RightIndex, session.ThirdIndex];
        for (var i = 0; i < others.Length; i++)
        {
            var tab = At(indexes[i]);
            others[i].LastTab = tab;
            if (paneCount >= i + 2 && tab is not null && Tabs.FindPaneShowing(tab) is null)
            {
                others[i].SelectedTab = tab;
            }
        }

        // Tabs on screen start loading first.
        await Task.WhenAll(entries
            .OfType<(ExplorerTabViewModel Tab, string Path)>()
            .OrderByDescending(e => e.Tab.IsSelected)
            .Select(e => e.Tab.NavigateAsync(e.Path))
            .ToList());

        await EnsurePaneTabsAsync(paneCount);
    }

    // Every visible pane shows a tab: the one it had last, or a new one.
    private async Task EnsurePaneTabsAsync(int paneCount)
    {
        ExplorerPaneViewModel[] panes = [LeftPane, RightPane, ThirdPane];
        foreach (var pane in panes.Take(paneCount))
        {
            if (pane.SelectedTab is not null)
            {
                continue;
            }

            if (pane.LastTab is { } last && Tabs.Items.Contains(last) && Tabs.FindPaneShowing(last) is null)
            {
                pane.SelectedTab = last;
            }
            else
            {
                await pane.OpenNewTabAsync(ActiveTab?.CurrentPath
                    ?? LeftPane.SelectedTab?.CurrentPath
                    ?? _fileSystemService.GetDefaultStartPath());
            }
        }
    }

    private void ReleaseHiddenPanes()
    {
        if (PaneCount < 3)
        {
            ThirdPane.SelectedTab = null;
        }

        if (PaneCount < 2)
        {
            RightPane.SelectedTab = null;
        }
    }

    private void ApplyVisualSettings(AppSettings settings)
    {
        Settings.LoadFrom(settings);

        PaneCount = settings.ResolvePaneCount();
        IsPreviewPaneVisible = settings.IsPreviewPaneVisible;
        IsSidebarVisible = settings.IsSidebarVisible;
        SidebarWidth = Math.Clamp(settings.SidebarWidth, MinSidebarWidth, MaxSidebarWidth);
        PreviewPaneWidth = Math.Clamp(settings.PreviewPaneWidth, MinPreviewPaneWidth, MaxPreviewPaneWidth);
        LeftPaneWeight = NormalizePaneWeight(settings.LeftPaneWeight);
        RightPaneWeight = NormalizePaneWeight(settings.RightPaneWeight);
        ThirdPaneWeight = NormalizePaneWeight(settings.ThirdPaneWeight);
        ColumnLayout.LoadFrom(settings.ColumnWidths);
        RightColumnLayout.LoadFrom(settings.RightPaneColumnWidths ?? settings.ColumnWidths);
        ThirdColumnLayout.LoadFrom(settings.ThirdPaneColumnWidths ?? settings.ColumnWidths);
        ShowHiddenFiles = settings.ShowHiddenFiles;
        CurrentViewMode = settings.DefaultViewMode;
        PreviewPane.IsVisible = settings.IsPreviewPaneVisible;

        _themeService.ApplyTheme(settings.DisplayMode, settings.ThemePreset);
    }

    public void SetActivePane(ExplorerPaneViewModel pane)
    {
        if (ReferenceEquals(ActivePane, pane))
        {
            return;
        }

        ActivePane.IsActive = false;
        ActivePane = pane;
        ActivePane.IsActive = true;
        OnPropertyChanged(nameof(InactivePane));
        OnPropertyChanged(nameof(ActiveTab));
        UpdateStatusFromActivePane();
    }

    public ExplorerPaneViewModel? GetOtherPane(ExplorerPaneViewModel? sourcePane)
    {
        var source = sourcePane ?? ActivePane;
        var visiblePaneCount = PaneLayout.Normalize(PaneCount);
        if (visiblePaneCount <= 1)
        {
            return null;
        }

        var sourceIndex = ReferenceEquals(source, LeftPane)
            ? 0
            : ReferenceEquals(source, RightPane)
                ? 1
                : 2;
        var targetIndex = PaneLayout.ResolveOtherPaneIndex(sourceIndex, visiblePaneCount);
        return targetIndex switch
        {
            0 => LeftPane,
            1 => RightPane,
            2 => ThirdPane,
            _ => null
        };
    }

    [RelayCommand]
    public async Task CyclePaneCountAsync()
    {
        var nextPaneCount = PaneLayout.Next(PaneCount);
        await EnsurePaneTabsAsync(nextPaneCount);

        PaneCount = nextPaneCount;
        if (nextPaneCount == PaneLayout.MinPaneCount)
        {
            SetActivePane(LeftPane);
        }

        ReleaseHiddenPanes();
        OnPropertyChanged(nameof(InactivePane));
        await SaveSettingsAsync();
    }

    public static double NormalizePaneWeight(double weight)
    {
        if (double.IsNaN(weight) || double.IsInfinity(weight) || weight <= 0)
        {
            return 1.0;
        }

        return Math.Clamp(weight, MinPaneWeight, MaxPaneWeight);
    }

    public async Task ClosePaneAsync(ExplorerPaneViewModel pane)
    {
        var currentCount = PaneLayout.Normalize(PaneCount);
        if (currentCount <= PaneLayout.MinPaneCount)
        {
            return;
        }

        if (ReferenceEquals(pane, ThirdPane))
        {
            if (currentCount < 3)
            {
                return;
            }

            if (ReferenceEquals(ActivePane, ThirdPane))
            {
                SetActivePane(RightPane);
            }
        }
        else if (ReferenceEquals(pane, RightPane))
        {
            if (currentCount == 3)
            {
                RightPane.SwapStateWith(ThirdPane);
                (RightPaneWeight, ThirdPaneWeight) = (ThirdPaneWeight, 1.0);
                if (ReferenceEquals(ActivePane, ThirdPane))
                {
                    SetActivePane(RightPane);
                }
            }
            else if (ReferenceEquals(ActivePane, RightPane))
            {
                SetActivePane(LeftPane);
            }
        }
        else if (ReferenceEquals(pane, LeftPane))
        {
            if (currentCount == 3)
            {
                var wasRightActive = ReferenceEquals(ActivePane, RightPane);
                var wasThirdActive = ReferenceEquals(ActivePane, ThirdPane);
                var wasLeftActive = ReferenceEquals(ActivePane, LeftPane);

                LeftPane.SwapStateWith(RightPane);
                RightPane.SwapStateWith(ThirdPane);
                (LeftPaneWeight, RightPaneWeight, ThirdPaneWeight) = (RightPaneWeight, ThirdPaneWeight, 1.0);

                if (wasThirdActive)
                {
                    SetActivePane(RightPane);
                }
                else if (wasRightActive || wasLeftActive)
                {
                    SetActivePane(LeftPane);
                }
            }
            else
            {
                LeftPane.SwapStateWith(RightPane);
                (LeftPaneWeight, RightPaneWeight) = (RightPaneWeight, 1.0);
                SetActivePane(LeftPane);
            }
        }
        else
        {
            return;
        }

        PaneCount = currentCount - 1;
        if (PaneCount == PaneLayout.MinPaneCount)
        {
            LeftPaneWeight = 1.0;
            RightPaneWeight = 1.0;
            ThirdPaneWeight = 1.0;
            SetActivePane(LeftPane);
        }

        ReleaseHiddenPanes();
        OnPropertyChanged(nameof(InactivePane));
        UpdateStatusFromActivePane();
        await SaveSettingsAsync();
    }

    [RelayCommand]
    public async Task TogglePreviewPaneAsync()
    {
        IsPreviewPaneVisible = !IsPreviewPaneVisible;
        PreviewPane.IsVisible = IsPreviewPaneVisible;
        await PreviewPane.UpdateSelectionAsync(ActiveTab?.SelectedItem);
        await SaveSettingsAsync();
    }

    [RelayCommand]
    public async Task ToggleSidebarAsync()
    {
        IsSidebarVisible = !IsSidebarVisible;
        await SaveSettingsAsync();
    }

    [RelayCommand]
    public async Task ToggleHiddenFilesAsync()
    {
        ShowHiddenFiles = !ShowHiddenFiles;
        Settings.ShowHiddenFiles = ShowHiddenFiles;
        FolderTree.ShowHiddenFiles = ShowHiddenFiles;
        LeftPane.ShowHiddenFiles = ShowHiddenFiles;
        RightPane.ShowHiddenFiles = ShowHiddenFiles;
        ThirdPane.ShowHiddenFiles = ShowHiddenFiles;
        await SaveSettingsAsync();
    }

    [RelayCommand]
    public void ToggleViewMode()
    {
        var next = CurrentViewMode == FileViewMode.Details
            ? FileViewMode.Thumbnails
            : FileViewMode.Details;
        CurrentViewMode = next;
        if (ActiveTab is not null)
        {
            ActiveTab.ViewMode = next;
        }
    }

    public void StepDisplayFontSize(double delta)
    {
        var next = DisplayTypographyViewModel.Normalize(Settings.DisplayFontSize + delta);
        if (Math.Abs(next - Settings.DisplayFontSize) > 0.001)
        {
            Settings.DisplayFontSize = next;
        }

        ShowBanner($"顯示字型大小：{(int)Settings.DisplayFontSize} pt");
    }

    public void ResetDisplayFontSize()
    {
        Settings.DisplayFontSize = DisplayTypographyViewModel.DefaultFontSize;
        ShowBanner($"已重設顯示字型大小為預設（{(int)DisplayTypographyViewModel.DefaultFontSize} pt）");
    }

    [RelayCommand]
    public async Task PinCurrentFolderAsync()
    {
        var currentPath = ActiveTab?.CurrentPath;
        if (string.IsNullOrWhiteSpace(currentPath))
        {
            return;
        }

        if (BookmarksBar.AddBookmark(currentPath))
        {
            ShowBanner($"已將「{ActiveTab?.Title}」加入書籤列。");
            await SaveSettingsAsync();
        }
        else
        {
            ShowBanner("此資料夾已在書籤列中。");
        }
    }

    public async Task CopyOrMoveToOtherPaneAsync(IReadOnlyList<string> sourcePaths, bool isMove)
    {
        var targetPane = GetOtherPane(ActivePane);
        if (targetPane is null || sourcePaths.Count == 0)
        {
            return;
        }

        var targetDir = targetPane.SelectedTab?.CurrentPath;
        if (string.IsNullOrWhiteSpace(targetDir))
        {
            return;
        }

        var targetTab = targetPane.SelectedTab!;
        var before = targetTab.Items.Select(i => i.FullPath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        try
        {
            var result = isMove
                ? await _fileOperationService.MoveItemsAsync(sourcePaths, targetDir)
                : await _fileOperationService.CopyItemsAsync(sourcePaths, targetDir);
            ShowOperationResult(result, isMove
                ? $"已移動 {result.CompletedCount} 個項目至另一窗格。"
                : $"已複製 {result.CompletedCount} 個項目至另一窗格。");

            if (ActiveTab is not null)
            {
                await ActiveTab.RefreshAsync();
            }

            await targetTab.RefreshAsync();
            var added = targetTab.Items.Select(i => i.FullPath).Where(p => !before.Contains(p)).ToList();
            if (added.Count > 0 && string.Equals(targetTab.CurrentPath, targetDir, StringComparison.OrdinalIgnoreCase))
            {
                targetTab.RequestReveal(added);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "跨窗格檔案操作失敗。");
            ShowBanner($"檔案操作失敗：{ex.Message}");
        }
    }

}
