using System.Reflection;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly IThemeService _themeService;
    private bool _isLoadingSettings;

    public SettingsViewModel(IThemeService themeService)
    {
        _themeService = themeService;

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
    public partial bool ShowHiddenFiles { get; set; }

    [ObservableProperty]
    public partial FileViewMode DefaultViewMode { get; set; } = FileViewMode.Details;

    public string AppVersion { get; }

    public string FileVersion { get; }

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

    partial void OnShowHiddenFilesChanged(bool value)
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

    public void LoadFrom(AppSettings settings)
    {
        _isLoadingSettings = true;
        try
        {
            DisplayMode = settings.DisplayMode;
            ThemePreset = settings.ThemePreset;
            ShowHiddenFiles = settings.ShowHiddenFiles;
            DefaultViewMode = settings.DefaultViewMode;
        }
        finally
        {
            _isLoadingSettings = false;
        }
    }
}
