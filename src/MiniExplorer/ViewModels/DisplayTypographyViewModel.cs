using CommunityToolkit.Mvvm.ComponentModel;

namespace Com.MiniExplorer.ViewModels;

public sealed partial class DisplayTypographyViewModel : ObservableObject
{
    public const double MinFontSize = 10;
    public const double MaxFontSize = 22;
    public const double DefaultFontSize = 13;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CaptionFontSize))]
    [NotifyPropertyChangedFor(nameof(TitleFontSize))]
    [NotifyPropertyChangedFor(nameof(ThumbnailFontSize))]
    [NotifyPropertyChangedFor(nameof(RowHeight))]
    [NotifyPropertyChangedFor(nameof(InputHeight))]
    [NotifyPropertyChangedFor(nameof(ListIconSize))]
    [NotifyPropertyChangedFor(nameof(ThumbnailTileWidth))]
    [NotifyPropertyChangedFor(nameof(ThumbnailTileHeight))]
    public partial double BodyFontSize { get; set; } = DefaultFontSize;

    public double CaptionFontSize => Math.Max(9, BodyFontSize - 1);

    public double TitleFontSize => BodyFontSize + 1;

    public double ThumbnailFontSize => Math.Max(9, BodyFontSize - 2);

    public double RowHeight => Math.Max(24, Math.Round(28 + (BodyFontSize - DefaultFontSize) * 2));

    public double InputHeight => Math.Max(26, Math.Round(28 + (BodyFontSize - DefaultFontSize) * 2));

    public double ListIconSize => Math.Clamp(Math.Round(16 + Math.Max(0, BodyFontSize - DefaultFontSize) * 0.8), 16, 24);

    public double ThumbnailTileWidth => Math.Max(88, Math.Round(88 + Math.Max(0, BodyFontSize - DefaultFontSize) * 3));

    public double ThumbnailTileHeight => Math.Max(88, Math.Round(88 + Math.Max(0, BodyFontSize - DefaultFontSize) * 4));

    public static double Normalize(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
        {
            return DefaultFontSize;
        }

        return Math.Clamp(Math.Round(value), MinFontSize, MaxFontSize);
    }

    public void ApplyFontSize(double fontSize)
    {
        BodyFontSize = Normalize(fontSize);
    }

    public void Step(double delta)
    {
        ApplyFontSize(BodyFontSize + delta);
    }

    public void Reset()
    {
        BodyFontSize = DefaultFontSize;
    }
}
