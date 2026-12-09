using System.ComponentModel;
using Com.MiniExplorer.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Com.MiniExplorer.Views.Controls;

public sealed partial class PreviewPaneControl : UserControl
{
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
            control.UpdateImageSource();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PreviewPaneViewModel.Preview))
        {
            UpdateImageSource();
        }
    }

    private void UpdateImageSource()
    {
        var path = ViewModel?.Preview.ImagePath;
        if (ViewModel?.HasImage == true && !string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                var bitmap = new BitmapImage
                {
                    DecodePixelWidth = 480,
                    UriSource = new Uri(path)
                };
                PreviewImage.Source = bitmap;
                return;
            }
            catch
            {
            }
        }

        PreviewImage.Source = null;
    }
}
