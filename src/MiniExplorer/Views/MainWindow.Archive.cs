using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Com.MiniExplorer.ViewModels;
using Com.MiniExplorer.Views.Controls;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Com.MiniExplorer.Views;

public sealed partial class MainWindow
{
    private async Task HandleCompressToZipAsync(ExplorerPaneControl paneControl, IReadOnlyList<FileSystemItem> items)
    {
        var tab = paneControl.Pane?.SelectedTab;
        if (tab is null || string.IsNullOrWhiteSpace(tab.CurrentPath) || items.Count == 0)
        {
            return;
        }

        var defaultZipBaseName = items.Count == 1
            ? (items[0].IsDirectory ? items[0].Name : Path.GetFileNameWithoutExtension(items[0].Name))
            : PathHelper.GetDisplayName(tab.CurrentPath);
        if (string.IsNullOrWhiteSpace(defaultZipBaseName))
        {
            defaultZipBaseName = "壓縮檔";
        }

        var defaultZipName = $"{defaultZipBaseName}.zip";
        var inputBox = new TextBox
        {
            Text = defaultZipName,
            MinWidth = 320
        };

        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = _localizationService.GetString("CompressZip_Title", "壓縮成 ZIP 檔案"),
            PrimaryButtonText = _localizationService.GetString("CompressZip_Primary", "壓縮"),
            CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
            DefaultButton = ContentDialogButton.Primary,
            Content = inputBox
        };

        inputBox.Select(0, defaultZipBaseName.Length);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var fileName = inputBox.Text.Trim();
        if (!fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            fileName += ".zip";
        }

        if (!PathHelper.IsValidFileName(fileName))
        {
            ViewModel.ShowBanner("壓縮檔名稱無效或包含不允許字元。");
            return;
        }

        try
        {
            var destZip = Path.Combine(tab.CurrentPath, fileName);
            var createdPath = string.Empty;
            var completed = await RunFileTaskAsync(
                _localizationService.GetFormatted("Task_Compressing", "正在壓縮「{0}」", fileName),
                async (token, progress) => createdPath = await _fileOperationService.CompressToZipAsync(
                    items.Select(i => i.FullPath).ToList(),
                    destZip,
                    token,
                    progress));
            await tab.RefreshAsync();
            if (!completed)
            {
                return;
            }

            ViewModel.ShowBanner($"已壓縮為「{Path.GetFileName(createdPath)}」。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "壓縮 ZIP 失敗。");
            ViewModel.ShowBanner($"壓縮失敗：{ex.Message}");
        }
    }

    private async Task HandleExtractZipHereAsync(ExplorerPaneControl paneControl, FileSystemItem zipItem)
    {
        var tab = paneControl.Pane?.SelectedTab;
        if (tab is null || string.IsNullOrWhiteSpace(tab.CurrentPath))
        {
            return;
        }

        try
        {
            var folderName = Path.GetFileNameWithoutExtension(zipItem.Name);
            if (string.IsNullOrWhiteSpace(folderName))
            {
                folderName = "解壓縮結果";
            }

            var targetDir = PathHelper.EnsureUniquePath(Path.Combine(tab.CurrentPath, folderName));
            var completed = await ExtractWithProgressAsync(zipItem, targetDir);
            await tab.RefreshAsync();
            if (!completed)
            {
                return;
            }

            ViewModel.ShowBanner($"已解壓縮至「{Path.GetFileName(targetDir)}」。");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "解壓縮 ZIP 失敗。");
            ViewModel.ShowBanner($"解壓縮失敗：{ex.Message}");
        }
    }

    private async Task HandleExtractZipToFolderAsync(ExplorerPaneControl paneControl, FileSystemItem zipItem)
    {
        try
        {
            var picker = new FolderPicker
            {
                SuggestedStartLocation = PickerLocationId.ComputerFolder
            };
            picker.FileTypeFilter.Add("*");
            InitializeWithWindow.Initialize(picker, WindowNative.GetWindowHandle(this));

            var folder = await picker.PickSingleFolderAsync();
            if (folder is null || string.IsNullOrWhiteSpace(folder.Path))
            {
                return;
            }

            var completed = await ExtractWithProgressAsync(zipItem, folder.Path);
            if (paneControl.Pane?.SelectedTab is not null)
            {
                await paneControl.Pane.SelectedTab.RefreshAsync();
            }

            if (completed)
            {
                ViewModel.ShowBanner($"已解壓縮至「{folder.Name}」。");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "解壓縮至指定資料夾失敗。");
            ViewModel.ShowBanner($"解壓縮失敗：{ex.Message}");
        }
    }

    private Task<bool> ExtractWithProgressAsync(FileSystemItem zipItem, string destination) => RunFileTaskAsync(
        _localizationService.GetFormatted("Task_Extracting", "正在解壓縮「{0}」", zipItem.Name),
        (token, progress) => _fileOperationService.ExtractZipAsync(zipItem.FullPath, destination, token, progress));

    /// <returns>False when the user cancelled.</returns>
    private async Task<bool> RunFileTaskAsync(string title, Func<CancellationToken, IProgress<ArchiveProgress>, Task> work)
    {
        using var task = new FileTaskViewModel(title);
        ViewModel.FileTasks.Add(task);
        try
        {
            var running = work(task.Token, new Progress<ArchiveProgress>(task.Report));
            task.Completion = running;
            await running;
            return true;
        }
        catch (OperationCanceledException)
        {
            ViewModel.ShowBanner(_localizationService.GetString("Task_Cancelled", "已取消，未完成的檔案已清除。"));
            return false;
        }
        finally
        {
            ViewModel.FileTasks.Remove(task);
        }
    }

    // Closing mid-task would leave a half-written file behind.
    private async Task ConfirmCloseWithRunningTasksAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = _localizationService.GetString("Task_CloseTitle", "壓縮／解壓縮尚未完成"),
            Content = _localizationService.GetString("Task_CloseContent", "要取消進行中的工作並關閉程式嗎？"),
            PrimaryButtonText = _localizationService.GetString("Task_ClosePrimary", "取消工作並關閉"),
            CloseButtonText = _localizationService.GetString("Dialog_Cancel", "取消"),
            DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var running = ViewModel.FileTasks.ToList();
        running.ForEach(t => t.Cancel());
        try
        {
            await Task.WhenAll(running.Select(t => t.Completion));
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "關閉前取消工作。");
        }

        ViewModel.FileTasks.Clear();
        Close();
    }

}
