using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class PreviewPaneViewModel : ObservableObject, IDisposable
{
    public static readonly TimeSpan DefaultSelectionDebounceDelay = TimeSpan.FromMilliseconds(120);

    private readonly IFilePreviewService _previewService;
    private readonly ILogger<PreviewPaneViewModel> _logger;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    public PreviewPaneViewModel(
        IFilePreviewService previewService,
        ILogger<PreviewPaneViewModel> logger)
    {
        _previewService = previewService;
        _logger = logger;
    }

    public TimeSpan SelectionDebounceDelay { get; set; } = DefaultSelectionDebounceDelay;

    [ObservableProperty]
    public partial bool IsVisible { get; set; }

    [ObservableProperty]
    public partial bool IsLoading { get; set; }

    [ObservableProperty]
    public partial FilePreviewData Preview { get; set; } = new();

    public bool HasImage => Preview.Kind == FilePreviewKind.Image && !string.IsNullOrEmpty(Preview.ImagePath);

    public bool HasText => Preview.Kind == FilePreviewKind.Text;

    public bool HasMetadata => Preview.Kind != FilePreviewKind.None;

    public bool IsUnsupported => Preview.Kind == FilePreviewKind.Unsupported;

    public bool IsTooLarge => Preview.Kind == FilePreviewKind.TooLarge;

    public bool IsDirectory => Preview.Kind == FilePreviewKind.Directory;

    public bool IsEmptySelection => Preview.Kind == FilePreviewKind.None;

    partial void OnPreviewChanged(FilePreviewData value)
    {
        OnPropertyChanged(nameof(HasImage));
        OnPropertyChanged(nameof(HasText));
        OnPropertyChanged(nameof(HasMetadata));
        OnPropertyChanged(nameof(IsUnsupported));
        OnPropertyChanged(nameof(IsTooLarge));
        OnPropertyChanged(nameof(IsDirectory));
        OnPropertyChanged(nameof(IsEmptySelection));
    }

    public async Task UpdateSelectionAsync(FileSystemItem? item)
    {
        if (_disposed)
        {
            return;
        }

        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        if (!IsVisible || item is null)
        {
            Preview = new FilePreviewData { Kind = FilePreviewKind.None };
            IsLoading = false;
            return;
        }

        IsLoading = true;
        try
        {
            if (SelectionDebounceDelay > TimeSpan.Zero)
            {
                await Task.Delay(SelectionDebounceDelay, token);
            }

            var data = await _previewService.LoadPreviewAsync(item, token);
            if (!token.IsCancellationRequested)
            {
                Preview = data;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "更新預覽窗格失敗：{Path}", item.FullPath);
            Preview = new FilePreviewData { Kind = FilePreviewKind.None };
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                IsLoading = false;
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;
    }
}
