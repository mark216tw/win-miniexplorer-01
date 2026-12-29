using System.Reflection;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeService _themeService;
    private readonly DisplayTypographyViewModel _typography;
    private List<string> _folderSystemMenuItems = [];
    private List<string> _fileSystemMenuItems = [];
    private bool _isLoadingSettings;

    public SettingsViewModel(IThemeService themeService, DisplayTypographyViewModel typography)
    {
        _themeService = themeService;
        _typography = typography;

        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version;
        var fileVersionAttr = assembly.GetCustomAttribute<AssemblyFileVersionAttribute>();
        var infoVersionAttr = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();

        AppVersion = infoVersionAttr?.InformationalVersion?.Split('+')[0]
            ?? version?.ToString(3)
            ?? "1.0.0";
        FileVersion = fileVersionAttr?.Version ?? "1.0.0.0";
    }

    [ObservableProperty]
    public partial AppDisplayMode DisplayMode { get; set; } = AppDisplayMode.System;

    [ObservableProperty]
    public partial AppThemePreset ThemePreset { get; set; } = AppThemePreset.ClassicBlue;

    [ObservableProperty]
    public partial double DisplayFontSize { get; set; } = DisplayTypographyViewModel.DefaultFontSize;

    [ObservableProperty]
    public partial bool ShowHiddenFiles { get; set; }

    [ObservableProperty]
    public partial bool PreferAppContextMenu { get; set; }

    [ObservableProperty]
    public partial bool AutoSyncTreeToFolder { get; set; }

    [ObservableProperty]
    public partial bool AutoRefreshDrives { get; set; } = true;

    [ObservableProperty]
    public partial FileViewMode DefaultViewMode { get; set; } = FileViewMode.Details;

    public string AppVersion { get; }

    public string FileVersion { get; }

    public IReadOnlyList<string> FolderSystemMenuItems => _folderSystemMenuItems;

    public IReadOnlyList<string> FileSystemMenuItems => _fileSystemMenuItems;

    public event EventHandler? SettingsChanged;

    partial void OnDisplayModeChanged(AppDisplayMode value)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        _themeService.ApplyTheme(DisplayMode, ThemePreset);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnThemePresetChanged(AppThemePreset value)
    {
        if (_isLoadingSettings)
        {
            return;
        }

        _themeService.ApplyTheme(DisplayMode, ThemePreset);
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnDisplayFontSizeChanged(double value)
    {
        var normalized = DisplayTypographyViewModel.Normalize(value);
        if (Math.Abs(normalized - value) > 0.001)
        {
            DisplayFontSize = normalized;
            return;
        }

        _typography.ApplyFontSize(normalized);
        if (!_isLoadingSettings)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnShowHiddenFilesChanged(bool value)
    {
        if (!_isLoadingSettings)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnPreferAppContextMenuChanged(bool value)
    {
        if (!_isLoadingSettings)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnAutoSyncTreeToFolderChanged(bool value)
    {
        if (!_isLoadingSettings)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnAutoRefreshDrivesChanged(bool value)
    {
        if (!_isLoadingSettings)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    partial void OnDefaultViewModeChanged(FileViewMode value)
    {
        if (!_isLoadingSettings)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public void UpdateSystemContextMenuItems(IEnumerable<string> folderItems, IEnumerable<string> fileItems)
    {
        _folderSystemMenuItems = ShellContextMenuMatcher.NormalizeRules(folderItems);
        _fileSystemMenuItems = ShellContextMenuMatcher.NormalizeRules(fileItems);
        OnPropertyChanged(nameof(FolderSystemMenuItems));
        OnPropertyChanged(nameof(FileSystemMenuItems));

        if (!_isLoadingSettings)
        {
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public SystemContextMenuSettings ExportSystemContextMenuSettings() => new()
    {
        FolderMenuItems = [.. _folderSystemMenuItems],
        FileMenuItems = [.. _fileSystemMenuItems]
    };

    public void LoadFrom(AppSettings settings)
    {
        _isLoadingSettings = true;
        try
        {
            DisplayMode = settings.DisplayMode;
            ThemePreset = settings.ThemePreset;
            DisplayFontSize = DisplayTypographyViewModel.Normalize(settings.DisplayFontSize);
            _typography.ApplyFontSize(DisplayFontSize);
            ShowHiddenFiles = settings.ShowHiddenFiles;
            PreferAppContextMenu = settings.PreferAppContextMenu;
            AutoSyncTreeToFolder = settings.AutoSyncTreeToFolder;
            AutoRefreshDrives = settings.AutoRefreshDrives;
            DefaultViewMode = settings.DefaultViewMode;
            _folderSystemMenuItems = ShellContextMenuMatcher.NormalizeRules(settings.SystemContextMenu?.FolderMenuItems);
            _fileSystemMenuItems = ShellContextMenuMatcher.NormalizeRules(settings.SystemContextMenu?.FileMenuItems);
            OnPropertyChanged(nameof(FolderSystemMenuItems));
            OnPropertyChanged(nameof(FileSystemMenuItems));
        }
        finally
        {
            _isLoadingSettings = false;
        }
    }
}
