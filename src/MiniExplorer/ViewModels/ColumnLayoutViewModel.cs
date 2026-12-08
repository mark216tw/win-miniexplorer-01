using Com.MiniExplorer.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class ColumnLayoutViewModel : ObservableObject
{
    public const double MinNameWidth = 100;
    public const double MaxNameWidth = 1200;
    public const double MinDateModifiedWidth = 80;
    public const double MaxDateModifiedWidth = 400;
    public const double MinTypeWidth = 60;
    public const double MaxTypeWidth = 400;
    public const double MinSizeWidth = 60;
    public const double MaxSizeWidth = 300;

    [ObservableProperty]
    public partial double NameWidth { get; set; } = 280;

    [ObservableProperty]
    public partial double DateModifiedWidth { get; set; } = 132;

    [ObservableProperty]
    public partial double TypeWidth { get; set; } = 108;

    [ObservableProperty]
    public partial double SizeWidth { get; set; } = 88;

    public void LoadFrom(ColumnWidthsSettings? settings)
    {
        if (settings is null)
        {
            return;
        }

        NameWidth = Math.Clamp(settings.NameWidth, MinNameWidth, MaxNameWidth);
        DateModifiedWidth = Math.Clamp(settings.DateModifiedWidth, MinDateModifiedWidth, MaxDateModifiedWidth);
        TypeWidth = Math.Clamp(settings.TypeWidth, MinTypeWidth, MaxTypeWidth);
        SizeWidth = Math.Clamp(settings.SizeWidth, MinSizeWidth, MaxSizeWidth);
    }

    public ColumnWidthsSettings Export() => new()
    {
        NameWidth = Math.Clamp(NameWidth, MinNameWidth, MaxNameWidth),
        DateModifiedWidth = Math.Clamp(DateModifiedWidth, MinDateModifiedWidth, MaxDateModifiedWidth),
        TypeWidth = Math.Clamp(TypeWidth, MinTypeWidth, MaxTypeWidth),
        SizeWidth = Math.Clamp(SizeWidth, MinSizeWidth, MaxSizeWidth)
    };
}
