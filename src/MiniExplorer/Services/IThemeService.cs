using Com.MiniExplorer.Models;
using Microsoft.UI.Xaml;

namespace Com.MiniExplorer.Services;

public interface IThemeService
{
    AppDisplayMode CurrentDisplayMode { get; }

    AppThemePreset CurrentThemePreset { get; }

    void Initialize(Window window);

    void ApplyTheme(AppDisplayMode displayMode, AppThemePreset themePreset);
}
