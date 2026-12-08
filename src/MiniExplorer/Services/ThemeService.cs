using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.UI;
using Windows.UI.ViewManagement;

namespace Com.MiniExplorer.Services;

public sealed class ThemeService : IThemeService
{
    private readonly ILogger<ThemeService> _logger;
    private readonly UISettings _uiSettings = new();
    private Window? _window;
    private ResourceDictionary? _activeThemeDictionary;

    public ThemeService(ILogger<ThemeService> logger)
    {
        _logger = logger;
    }

    public AppDisplayMode CurrentDisplayMode { get; private set; } = AppDisplayMode.System;

    public AppThemePreset CurrentThemePreset { get; private set; } = AppThemePreset.ClassicBlue;

    public void Initialize(Window window)
    {
        _window = window;
        _uiSettings.ColorValuesChanged += OnSystemColorValuesChanged;
        window.Closed += (_, _) => _uiSettings.ColorValuesChanged -= OnSystemColorValuesChanged;
    }

    public void ApplyTheme(AppDisplayMode displayMode, AppThemePreset themePreset)
    {
        CurrentDisplayMode = displayMode;
        CurrentThemePreset = themePreset;

        if (_window?.Content is not FrameworkElement root)
        {
            return;
        }

        try
        {
            var themeUri = GetThemeDictionaryUri(themePreset);
            var newDictionary = new ResourceDictionary { Source = themeUri };
            var merged = Application.Current.Resources.MergedDictionaries;

            if (_activeThemeDictionary is not null)
            {
                merged.Remove(_activeThemeDictionary);
            }

            merged.Add(newDictionary);
            _activeThemeDictionary = newDictionary;

            var targetTheme = MapElementTheme(displayMode);
            // Force WinUI 3 to re-evaluate ThemeResource bindings when switching theme presets.
            var oppositeTheme = ResolveActualDark(displayMode) ? ElementTheme.Light : ElementTheme.Dark;
            root.RequestedTheme = oppositeTheme;
            root.RequestedTheme = targetTheme;

            UpdateTitleBarColors(ResolveActualDark(displayMode));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "套用主題失敗：{DisplayMode} / {ThemePreset}", displayMode, themePreset);
        }
    }

    private void OnSystemColorValuesChanged(UISettings sender, object args)
    {
        if (CurrentDisplayMode != AppDisplayMode.System || _window is null)
        {
            return;
        }

        _window.DispatcherQueue.TryEnqueue(() =>
        {
            ApplyTheme(CurrentDisplayMode, CurrentThemePreset);
        });
    }

    private void UpdateTitleBarColors(bool isDark)
    {
        if (_window?.AppWindow is null || !AppWindowTitleBar.IsCustomizationSupported())
        {
            return;
        }

        var titleBar = _window.AppWindow.TitleBar;
        titleBar.ButtonBackgroundColor = Colors.Transparent;
        titleBar.ButtonInactiveBackgroundColor = Colors.Transparent;
        titleBar.ButtonForegroundColor = isDark ? Colors.White : Color.FromArgb(255, 24, 24, 24);
        titleBar.ButtonInactiveForegroundColor = isDark
            ? Color.FromArgb(255, 160, 160, 160)
            : Color.FromArgb(255, 110, 110, 110);
    }

    private bool ResolveActualDark(AppDisplayMode mode)
    {
        if (mode == AppDisplayMode.Dark)
        {
            return true;
        }

        if (mode == AppDisplayMode.Light)
        {
            return false;
        }

        var background = _uiSettings.GetColorValue(UIColorType.Background);
        return background.R < 128 && background.G < 128 && background.B < 128;
    }

    private static ElementTheme MapElementTheme(AppDisplayMode mode) => mode switch
    {
        AppDisplayMode.Light => ElementTheme.Light,
        AppDisplayMode.Dark => ElementTheme.Dark,
        _ => ElementTheme.Default
    };

    private static Uri GetThemeDictionaryUri(AppThemePreset preset) => preset switch
    {
        AppThemePreset.EyeCareYellow => new Uri("ms-appx:///Styles/Themes/EyeCareYellowTheme.xaml"),
        AppThemePreset.ForestGreen => new Uri("ms-appx:///Styles/Themes/ForestGreenTheme.xaml"),
        AppThemePreset.TwilightPurple => new Uri("ms-appx:///Styles/Themes/TwilightPurpleTheme.xaml"),
        AppThemePreset.NeutralGray => new Uri("ms-appx:///Styles/Themes/NeutralGrayTheme.xaml"),
        AppThemePreset.SakuraPink => new Uri("ms-appx:///Styles/Themes/SakuraPinkTheme.xaml"),
        AppThemePreset.OceanTeal => new Uri("ms-appx:///Styles/Themes/OceanTealTheme.xaml"),
        AppThemePreset.SunsetOrange => new Uri("ms-appx:///Styles/Themes/SunsetOrangeTheme.xaml"),
        AppThemePreset.CrimsonRed => new Uri("ms-appx:///Styles/Themes/CrimsonRedTheme.xaml"),
        AppThemePreset.MidnightIndigo => new Uri("ms-appx:///Styles/Themes/MidnightIndigoTheme.xaml"),
        _ => new Uri("ms-appx:///Styles/Themes/ClassicBlueTheme.xaml")
    };
}
