using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Com.MiniExplorer.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml;

namespace Com.MiniExplorer;

public partial class App : Application
{
    private readonly IHost _host;
    private Window? _window;

    public App()
    {
        InitializeComponent();

        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
#if DEBUG
                logging.AddDebug();
#endif
            })
            .ConfigureServices((_, services) =>
            {
                services.AddSingleton<ILocalizationService, LocalizationService>();
                services.AddSingleton<ISettingsService, JsonSettingsService>();
                services.AddSingleton<IFileSystemService, FileSystemService>();
                services.AddSingleton<IFileOperationService, ShellFileOperationService>();
                services.AddSingleton<IShellContextMenuService, ShellContextMenuService>();
                services.AddSingleton<IFilePreviewService, FilePreviewService>();
                services.AddSingleton<IShellIconService, ShellIconService>();
                services.AddSingleton<IDirectorySortService, DirectorySortService>();
                services.AddSingleton<IThemeService, ThemeService>();
                services.AddSingleton<IWindowStateService, WindowStateService>();

                services.AddSingleton<FolderTreeViewModel>();
                services.AddSingleton<BookmarksBarViewModel>();
                services.AddSingleton<PreviewPaneViewModel>();
                services.AddSingleton<SettingsViewModel>();
                services.AddSingleton<ColumnLayoutViewModel>();
                services.AddSingleton<MainViewModel>();

                services.AddSingleton<MainWindow>();
            })
            .Build();

        UnhandledException += OnUnhandledException;
    }

    public IServiceProvider Services => _host.Services;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _host.Start();
        Resources["SharedColumnLayout"] = _host.Services.GetRequiredService<ColumnLayoutViewModel>();
        _window = _host.Services.GetRequiredService<MainWindow>();
        _window.Closed += OnMainWindowClosed;
        _window.Activate();
    }

    private void OnMainWindowClosed(object sender, WindowEventArgs args)
    {
        if (_window is not null)
        {
            _window.Closed -= OnMainWindowClosed;
            _window = null;
        }

        var logger = _host.Services.GetService<ILogger<App>>();
        try
        {
            _host.Dispose();
        }
        catch (Exception ex)
        {
            logger?.LogWarning(ex, "結束應用程式主機時發生例外。");
        }
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        var logger = _host.Services.GetService<ILogger<App>>();
        logger?.LogCritical(e.Exception, "發生未處理的應用程式例外。");
    }
}
