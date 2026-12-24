using System.ComponentModel;
using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Com.MiniExplorer.Views.Controls;

public sealed partial class PreviewPaneControl : UserControl
{
    private const int MinDecodePixelWidth = 480;
    private const int MaxDecodePixelWidth = 1600;
    private const int RedecodeThresholdPixels = 160;

    private string? _lastImagePath;
    private int _lastDecodedPixelWidth;
    private CancellationTokenSource? _imageLoadCts;

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(PreviewPaneViewModel),
        typeof(PreviewPaneControl),
        new PropertyMetadata(null, OnViewModelChanged));

    public PreviewPaneControl()
    {
        InitializeComponent();
    }

    public PreviewPaneViewModel? ViewModel
    {
        get => (PreviewPaneViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public event EventHandler<string>? CopyPathRequested;

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        var control = (PreviewPaneControl)d;
        if (e.OldValue is PreviewPaneViewModel oldVm)
        {
            oldVm.PropertyChanged -= control.OnViewModelPropertyChanged;
        }

        if (e.NewValue is PreviewPaneViewModel newVm)
        {
            newVm.PropertyChanged += control.OnViewModelPropertyChanged;
            control.UpdateImageSource(forceReload: true);
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PreviewPaneViewModel.Preview))
        {
            UpdateImageSource(forceReload: true);
        }
    }

    private void OnPreviewImageContainerSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (ViewModel?.HasImage != true || string.IsNullOrWhiteSpace(_lastImagePath))
        {
            return;
        }

        var targetWidth = ComputeDecodePixelWidth();
        if (targetWidth > _lastDecodedPixelWidth && targetWidth - _lastDecodedPixelWidth >= RedecodeThresholdPixels)
        {
            UpdateImageSource(forceReload: false);
        }
    }

    private int ComputeDecodePixelWidth()
    {
        var dipWidth = PreviewImageContainer.ActualWidth > 0
            ? PreviewImageContainer.ActualWidth
            : ActualWidth;
        var scale = XamlRoot?.RasterizationScale ?? 1.0;
        if (dipWidth <= 0)
        {
            return MinDecodePixelWidth;
        }

        return Math.Clamp((int)Math.Ceiling(dipWidth * scale), MinDecodePixelWidth, MaxDecodePixelWidth);
    }

    private void UpdateImageSource(bool forceReload)
    {
        var path = ViewModel?.Preview.ImagePath;
        if (ViewModel?.HasImage == true && !string.IsNullOrWhiteSpace(path))
        {
            var decodeWidth = ComputeDecodePixelWidth();
            if (!forceReload
                && string.Equals(_lastImagePath, path, StringComparison.OrdinalIgnoreCase)
                && decodeWidth <= _lastDecodedPixelWidth)
            {
                return;
            }

            _ = LoadImageFromStreamAsync(path, decodeWidth);
            return;
        }

        CancelPendingImageLoad();
        PreviewImage.Source = null;
        _lastImagePath = null;
        _lastDecodedPixelWidth = 0;
    }

    private async Task LoadImageFromStreamAsync(string path, int decodeWidth)
    {
        CancelPendingImageLoad();
        var cts = new CancellationTokenSource();
        _imageLoadCts = cts;
        var token = cts.Token;

        try
        {
            // Read image bytes on a background thread and close the file handle immediately
            // so the file can still be renamed, overwritten, or deleted while previewed.
            var bytes = await Task.Run(() => File.ReadAllBytes(path), token);
            if (token.IsCancellationRequested)
            {
                return;
            }

            using var memoryStream = new MemoryStream(bytes, writable: false);
            using var randomAccessStream = memoryStream.AsRandomAccessStream();
            var bitmap = new BitmapImage
            {
                DecodePixelWidth = decodeWidth
            };
            await bitmap.SetSourceAsync(randomAccessStream);

            if (!token.IsCancellationRequested)
            {
                PreviewImage.Source = bitmap;
                _lastImagePath = path;
                _lastDecodedPixelWidth = decodeWidth;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DiagnosticTrace.Record($"Preview image load failed: {path} ({ex.Message})");
            if (!token.IsCancellationRequested)
            {
                PreviewImage.Source = null;
                _lastImagePath = null;
                _lastDecodedPixelWidth = 0;
            }
        }
        finally
        {
            if (ReferenceEquals(_imageLoadCts, cts))
            {
                _imageLoadCts = null;
            }

            cts.Dispose();
        }
    }

    private void CancelPendingImageLoad()
    {
        var previous = _imageLoadCts;
        _imageLoadCts = null;
        if (previous is not null)
        {
            try
            {
                previous.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }

    private void OnWordWrapToggleClick(object sender, RoutedEventArgs e)
    {
        PreviewTextBox.TextWrapping = WordWrapToggleButton.IsChecked == true
            ? TextWrapping.Wrap
            : TextWrapping.NoWrap;
    }

    private void OnCopyPathClick(object sender, RoutedEventArgs e)
    {
        var path = ViewModel?.Preview.FullPath;
        if (!string.IsNullOrWhiteSpace(path))
        {
            CopyPathRequested?.Invoke(this, path);
        }
    }
}
