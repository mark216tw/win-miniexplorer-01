using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class MainViewModel
{
    public void UpdateStatusFromActivePane()
    {
        var tab = ActivePane.SelectedTab;
        if (tab is null)
        {
            StatusText = "就緒";
            DriveFreeSpaceText = string.Empty;
            _lastDriveSpacePath = null;
            return;
        }

        CurrentViewMode = tab.ViewMode;
        StatusText = tab.GetStatusSummary();
        UpdateDriveFreeSpaceAsync(tab.CurrentPath);
        _ = PreviewPane.UpdateSelectionAsync(tab.SelectedItem);
    }

    private void UpdateDriveFreeSpaceAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            DriveFreeSpaceText = string.Empty;
            _lastDriveSpacePath = null;
            return;
        }

        if (string.Equals(_lastDriveSpacePath, path, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrEmpty(DriveFreeSpaceText))
        {
            return;
        }

        _lastDriveSpacePath = path;
        _driveSpaceCts?.Cancel();
        _driveSpaceCts?.Dispose();
        var cts = new CancellationTokenSource();
        _driveSpaceCts = cts;
        var token = cts.Token;

        _ = Task.Run(() =>
        {
            if (token.IsCancellationRequested)
            {
                return;
            }

            var display = _fileSystemService.GetDriveFreeSpaceDisplay(path) ?? string.Empty;
            if (token.IsCancellationRequested || _disposed)
            {
                return;
            }

            Action apply = () =>
            {
                if (!token.IsCancellationRequested && !_disposed &&
                    string.Equals(_lastDriveSpacePath, path, StringComparison.OrdinalIgnoreCase))
                {
                    DriveFreeSpaceText = display;
                }
            };

            if (_uiDispatch is not null)
            {
                _uiDispatch(apply);
            }
            else
            {
                apply();
            }
        }, token);
    }

    /// <summary>Reports what a file operation really did, including cancelled, skipped or unrecyclable items.</summary>
    public void ShowOperationResult(FileOperationResult result, string successMessage, bool isRecycle = false)
    {
        if (result.RequestedCount == 0)
        {
            return;
        }

        string message;
        if (result.WasCancelled)
        {
            message = _localizationService.GetFormatted(
                "FileOperation_Cancelled",
                "操作已取消，已完成 {0}／{1} 個項目。",
                result.CompletedCount,
                result.RequestedCount);
        }
        else if (result.CompletedCount < result.RequestedCount)
        {
            message = _localizationService.GetFormatted(
                "FileOperation_Partial",
                "已完成 {0}／{1} 個項目，其餘已略過。",
                result.CompletedCount,
                result.RequestedCount);
        }
        else
        {
            message = successMessage;
        }

        if (isRecycle && result.PermanentlyDeletedCount > 0)
        {
            message = _localizationService.GetFormatted(
                "FileOperation_NotRecycled",
                "已刪除 {0} 個項目，其中 {1} 個無法放入資源回收筒，已永久刪除。",
                result.CompletedCount,
                result.PermanentlyDeletedCount);
        }

        ShowBanner(message);
    }

    public void ShowBanner(string message)
    {
        if (_disposed)
        {
            return;
        }

        CancelBannerDismissTimer();
        BannerMessage = message;
        IsBannerOpen = true;

        if (BannerAutoHideDelay <= TimeSpan.Zero)
        {
            return;
        }

        var cts = new CancellationTokenSource();
        _bannerDismissCts = cts;
        _ = AutoDismissBannerAsync(cts, BannerAutoHideDelay);
    }

    partial void OnIsBannerOpenChanged(bool value)
    {
        if (!value)
        {
            CancelBannerDismissTimer();
        }
    }

    private async Task AutoDismissBannerAsync(CancellationTokenSource cts, TimeSpan delay)
    {
        try
        {
            await Task.Delay(delay, cts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_disposed || !ReferenceEquals(_bannerDismissCts, cts))
        {
            return;
        }

        Action dismiss = () =>
        {
            if (!_disposed && ReferenceEquals(_bannerDismissCts, cts))
            {
                IsBannerOpen = false;
            }
        };

        if (_uiDispatch is not null)
        {
            _uiDispatch(dismiss);
        }
        else
        {
            dismiss();
        }
    }

    private void CancelBannerDismissTimer()
    {
        var previous = Interlocked.Exchange(ref _bannerDismissCts, null);
        if (previous is not null)
        {
            try
            {
                previous.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                previous.Dispose();
            }
        }
    }

    public async Task SaveSettingsAsync(WindowStateSettings? windowState = null)
    {
        if (!_isInitialized || _disposed)
        {
            return;
        }

        // Capture a fresh snapshot on the caller thread so concurrent UI changes never mutate
        // an instance while it is being serialized on a background thread.
        var snapshot = CreateSettingsSnapshot(windowState);
        _settings = snapshot;

        var previous = Interlocked.Exchange(ref _saveSettingsCts, null);
        if (previous is not null)
        {
            try
            {
                previous.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                previous.Dispose();
            }
        }

        var delay = SaveSettingsDebounceDelay;
        if (delay <= TimeSpan.Zero)
        {
            await _settingsService.SaveAsync(snapshot);
            return;
        }

        var cts = new CancellationTokenSource();
        _saveSettingsCts = cts;
        var token = cts.Token;
        try
        {
            await Task.Delay(delay, token);
            if (!token.IsCancellationRequested && !_disposed)
            {
                await _settingsService.SaveAsync(snapshot, token);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            if (ReferenceEquals(_saveSettingsCts, cts))
            {
                _saveSettingsCts = null;
            }

            cts.Dispose();
        }
    }

    public void SaveSettingsSync(WindowStateSettings? windowState = null)
    {
        if (!_isInitialized)
        {
            return;
        }

        CancelPendingSaveSettings();
        var snapshot = CreateSettingsSnapshot(windowState);
        _settings = snapshot;
        _settingsService.Save(snapshot);
    }

    private void CancelPendingSaveSettings()
    {
        var previous = Interlocked.Exchange(ref _saveSettingsCts, null);
        if (previous is not null)
        {
            try
            {
                previous.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
            finally
            {
                previous.Dispose();
            }
        }
    }

    private AppSettings CreateSettingsSnapshot(WindowStateSettings? windowState)
    {
        var existingWindowState = windowState ?? _settings.WindowState;
        return new AppSettings
        {
            DisplayMode = Settings.DisplayMode,
            ThemePreset = Settings.ThemePreset,
            DisplayFontSize = DisplayTypographyViewModel.Normalize(Settings.DisplayFontSize),
            ShowHiddenFiles = ShowHiddenFiles,
            AutoSyncTreeToFolder = Settings.AutoSyncTreeToFolder,
            AutoRefreshDrives = Settings.AutoRefreshDrives,
            DefaultViewMode = Settings.DefaultViewMode,
            PaneCount = PaneLayout.Normalize(PaneCount),
            IsDualPaneEnabled = PaneLayout.Normalize(PaneCount) >= 2,
            IsPreviewPaneVisible = IsPreviewPaneVisible,
            IsSidebarVisible = IsSidebarVisible,
            SidebarWidth = Math.Clamp(SidebarWidth, MinSidebarWidth, MaxSidebarWidth),
            PreviewPaneWidth = Math.Clamp(PreviewPaneWidth, MinPreviewPaneWidth, MaxPreviewPaneWidth),
            LeftPaneWeight = NormalizePaneWeight(LeftPaneWeight),
            RightPaneWeight = NormalizePaneWeight(RightPaneWeight),
            ThirdPaneWeight = NormalizePaneWeight(ThirdPaneWeight),
            ColumnWidths = ColumnLayout.Export(),
            RightPaneColumnWidths = RightColumnLayout.Export(),
            ThirdPaneColumnWidths = ThirdColumnLayout.Export(),
            Bookmarks = BookmarksBar.Bookmarks.Select(b => new BookmarkItem
            {
                Id = b.Id,
                Name = b.Name,
                Path = b.Path
            }).ToList(),
            DirectorySortPreferences = _directorySortService.Export(),
            SystemContextMenu = Settings.ExportSystemContextMenuSettings(),
            LeftPaneTabs = LeftPane.ExportSession(),
            LeftActiveTabIndex = LeftPane.SelectedTab is null ? 0 : Math.Max(0, LeftPane.Tabs.IndexOf(LeftPane.SelectedTab)),
            RightPaneTabs = RightPane.ExportSession(),
            RightActiveTabIndex = RightPane.SelectedTab is null ? 0 : Math.Max(0, RightPane.Tabs.IndexOf(RightPane.SelectedTab)),
            ThirdPaneTabs = ThirdPane.ExportSession(),
            ThirdActiveTabIndex = ThirdPane.SelectedTab is null ? 0 : Math.Max(0, ThirdPane.Tabs.IndexOf(ThirdPane.SelectedTab)),
            WindowState = new WindowStateSettings
            {
                X = existingWindowState.X,
                Y = existingWindowState.Y,
                Width = existingWindowState.Width,
                Height = existingWindowState.Height,
                IsMaximized = existingWindowState.IsMaximized
            }
        };
    }

    private void OnBookmarksChanged(object? sender, EventArgs e)
    {
        if (_isInitialized)
        {
            _ = SaveSettingsAsync();
        }
    }

    private void OnDirectorySortPreferenceChanged(object? sender, string directoryPath)
    {
        if (_isInitialized)
        {
            _ = SaveSettingsAsync();
        }
    }

    private void OnSettingsViewModelChanged(object? sender, EventArgs e)
    {
        if (!_isInitialized)
        {
            return;
        }

        if (ShowHiddenFiles != Settings.ShowHiddenFiles)
        {
            ShowHiddenFiles = Settings.ShowHiddenFiles;
            FolderTree.ShowHiddenFiles = ShowHiddenFiles;
            LeftPane.ShowHiddenFiles = ShowHiddenFiles;
            RightPane.ShowHiddenFiles = ShowHiddenFiles;
            ThirdPane.ShowHiddenFiles = ShowHiddenFiles;
        }

        LeftPane.DefaultViewMode = Settings.DefaultViewMode;
        RightPane.DefaultViewMode = Settings.DefaultViewMode;
        ThirdPane.DefaultViewMode = Settings.DefaultViewMode;
        _ = SaveSettingsAsync();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        BookmarksBar.BookmarksChanged -= OnBookmarksChanged;
        _directorySortService.PreferenceChanged -= OnDirectorySortPreferenceChanged;
        Settings.SettingsChanged -= OnSettingsViewModelChanged;
        CancelPendingSaveSettings();
        CancelBannerDismissTimer();
        _driveSpaceCts?.Cancel();
        _driveSpaceCts?.Dispose();
        _driveSpaceCts = null;
        LeftPane.Dispose();
        RightPane.Dispose();
        ThirdPane.Dispose();
        PreviewPane.Dispose();
    }
}
