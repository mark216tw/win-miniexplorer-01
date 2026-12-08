using Com.MiniExplorer.Models;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Graphics;

namespace Com.MiniExplorer.Services;

public sealed class WindowStateService : IWindowStateService
{
    private const int MinWidth = 800;
    private const int MinHeight = 560;

    private readonly ILogger<WindowStateService> _logger;
    private RectInt32? _lastNormalBounds;

    public WindowStateService(ILogger<WindowStateService> logger)
    {
        _logger = logger;
    }

    public void AttachAndRestore(Window window, WindowStateSettings state)
    {
        try
        {
            var appWindow = window.AppWindow;
            appWindow.Changed += (_, args) =>
            {
                if (args.DidPositionChange || args.DidSizeChange)
                {
                    if (appWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Restored)
                    {
                        _lastNormalBounds = new RectInt32(
                            appWindow.Position.X,
                            appWindow.Position.Y,
                            appWindow.Size.Width,
                            appWindow.Size.Height);
                    }
                }
            };

            var width = Math.Max(MinWidth, state.Width > 0 ? state.Width : 1280);
            var height = Math.Max(MinHeight, state.Height > 0 ? state.Height : 760);

            var primaryWorkArea = DisplayArea.Primary.WorkArea;
            width = Math.Min(width, primaryWorkArea.Width);
            height = Math.Min(height, primaryWorkArea.Height);

            var hasSavedPosition = state.X >= -10000 && state.Y >= -10000 && (state.X != -1 || state.Y != -1);
            RectInt32 targetRect;

            if (hasSavedPosition)
            {
                var candidate = new RectInt32(state.X, state.Y, width, height);
                var displayArea = DisplayArea.GetFromRect(candidate, DisplayAreaFallback.Nearest);
                var workArea = displayArea.WorkArea;

                var clampedWidth = Math.Min(width, workArea.Width);
                var clampedHeight = Math.Min(height, workArea.Height);
                var clampedX = Math.Clamp(candidate.X, workArea.X, workArea.X + workArea.Width - clampedWidth);
                var clampedY = Math.Clamp(candidate.Y, workArea.Y, workArea.Y + workArea.Height - clampedHeight);

                targetRect = new RectInt32(clampedX, clampedY, clampedWidth, clampedHeight);
            }
            else
            {
                var centeredX = primaryWorkArea.X + (primaryWorkArea.Width - width) / 2;
                var centeredY = primaryWorkArea.Y + (primaryWorkArea.Height - height) / 2;
                targetRect = new RectInt32(centeredX, centeredY, width, height);
            }

            appWindow.MoveAndResize(targetRect);
            _lastNormalBounds = targetRect;

            if (state.IsMaximized && appWindow.Presenter is OverlappedPresenter presenter)
            {
                presenter.Maximize();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "還原視窗狀態失敗，使用預設視窗位置。");
        }
    }

    public WindowStateSettings CaptureState(Window window)
    {
        try
        {
            var appWindow = window.AppWindow;
            var isMaximized = appWindow.Presenter is OverlappedPresenter presenter
                && presenter.State == OverlappedPresenterState.Maximized;

            var bounds = isMaximized && _lastNormalBounds.HasValue
                ? _lastNormalBounds.Value
                : new RectInt32(
                    appWindow.Position.X,
                    appWindow.Position.Y,
                    appWindow.Size.Width,
                    appWindow.Size.Height);

            return new WindowStateSettings
            {
                X = bounds.X,
                Y = bounds.Y,
                Width = Math.Max(MinWidth, bounds.Width),
                Height = Math.Max(MinHeight, bounds.Height),
                IsMaximized = isMaximized
            };
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "擷取視窗狀態失敗。");
            return new WindowStateSettings();
        }
    }
}
