using System.Reflection;
using Com.MiniExplorer.Helpers;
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
    private readonly SingleInstanceGuard _instanceGuard = new("Com.MiniExplorer");
    private MainWindow? _window;

    public App()
    {
        if (!_instanceGuard.IsPrimary)
        {
            // Two instances would overwrite each other's settings; show the running one instead.
            _instanceGuard.SignalPrimary();
            Environment.Exit(0);
        }

        InitializeComponent();

        _host = Host.CreateDefaultBuilder()
            .ConfigureLogging(logging =>
            {
                logging.ClearProviders();
#if DEBUG
                logging.AddDebug();
#endif
                // Registered through a factory so the host disposes it and flushes pending entries.
                logging.Services.AddSingleton<ILoggerProvider>(_ => new FileLoggerProvider(
                    Path.Combine(GetAppDataDirectory(), "logs", "app.log")));
                logging.AddFilter<FileLoggerProvider>(null, LogLevel.Warning);
            })
            .ConfigureServices((_, services) =>
            {
                services.AddSingleton<ILocalizationService, LocalizationService>();
                services.AddSingleton<ISettingsService, JsonSettingsService>();
                services.AddSingleton<FileSystemService>();
                services.AddSingleton<IFileSystemService>(p => p.GetRequiredService<FileSystemService>());
                services.AddSingleton<IDirectoryWatchGate>(p => p.GetRequiredService<FileSystemService>());
                services.AddSingleton<IFileOperationService>(p => new ShellFileOperationService(
                    p.GetRequiredService<ILogger<ShellFileOperationService>>(),
                    watchGate: p.GetRequiredService<IDirectoryWatchGate>()));
                services.AddSingleton<IShellContextMenuService, ShellContextMenuService>();
                services.AddSingleton<IFilePreviewService, FilePreviewService>();
                services.AddSingleton<IShellIconService, ShellIconService>();
                services.AddSingleton<IDirectorySortService, DirectorySortService>();
                services.AddSingleton<CutItemsTracker>();
                services.AddSingleton<IThemeService, ThemeService>();
                services.AddSingleton<IWindowStateService, WindowStateService>();

                services.AddSingleton<FolderTreeViewModel>();
                services.AddSingleton<BookmarksBarViewModel>();
                services.AddSingleton<PreviewPaneViewModel>();
                services.AddSingleton<SettingsViewModel>();
                services.AddSingleton<ColumnLayoutViewModel>();
                services.AddSingleton<DisplayTypographyViewModel>();
                services.AddSingleton<MainViewModel>();

                services.AddSingleton<MainWindow>();
            })
            .Build();

        UnhandledException += OnUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
    }

    public IServiceProvider Services => _host.Services;

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        _host.Start();
        Resources["SharedColumnLayout"] = _host.Services.GetRequiredService<ColumnLayoutViewModel>();
        Resources["SharedTypography"] = _host.Services.GetRequiredService<DisplayTypographyViewModel>();
        _window = _host.Services.GetRequiredService<MainWindow>();
        _window.Closed += OnMainWindowClosed;
        _window.Activate();

        var window = _window;
        _instanceGuard.OnActivationRequested(() => window.DispatcherQueue.TryEnqueue(window.BringToFront));
    }

    private void OnMainWindowClosed(object sender, WindowEventArgs args)
    {
        if (_window is not null)
        {
            _window.Closed -= OnMainWindowClosed;
            _window = null;
        }

        // Settings are saved by now; a new launch should start fresh instead of signalling a closing process.
        _instanceGuard.Dispose();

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
        WriteCrashLog("XamlUnhandledException", e.Exception, e.Message);
    }

    private void OnDomainUnhandledException(object sender, System.UnhandledExceptionEventArgs e)
    {
        var ex = e.ExceptionObject as Exception;
        WriteCrashLog("DomainUnhandledException", ex, ex?.Message ?? e.ExceptionObject?.ToString());
    }

    private static string GetAppDataDirectory() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "MiniExplorer");

    private const long MaxCrashLogBytes = 1024 * 1024;

    private static void WriteCrashLog(string source, Exception? exception, string? message)
    {
        try
        {
            var dir = GetAppDataDirectory();
            Directory.CreateDirectory(dir);
            var logPath = Path.Combine(dir, "crash.log");
            RotateLogIfNeeded(logPath, MaxCrashLogBytes);
            var asm = typeof(App).Assembly;
            var version = asm.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version
                ?? asm.GetName().Version?.ToString()
                ?? "unknown";
            var trace = DiagnosticTrace.Dump();
            var entry =
                $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] v{version} {source}{Environment.NewLine}" +
                $"Message: {message}{Environment.NewLine}" +
                $"HResult: 0x{(exception?.HResult ?? 0):X8}{Environment.NewLine}" +
                $"{exception}{Environment.NewLine}" +
                $"RecentTrace:{Environment.NewLine}{trace}{Environment.NewLine}" +
                $"------------------------------------------------------------{Environment.NewLine}";
            File.AppendAllText(logPath, entry);
        }
        catch
        {
        }
    }

    private static void RotateLogIfNeeded(string logPath, long maxBytes)
    {
        var info = new FileInfo(logPath);
        if (!info.Exists || info.Length < maxBytes)
        {
            return;
        }

        var backupPath = logPath + ".bak";
        File.Move(logPath, backupPath, overwrite: true);
    }
}
