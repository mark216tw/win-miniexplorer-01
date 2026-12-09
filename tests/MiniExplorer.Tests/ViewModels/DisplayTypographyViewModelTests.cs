using Com.MiniExplorer.ViewModels;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class DisplayTypographyViewModelTests
{
    [Fact]
    public void Defaults_MatchCompactBaseline()
    {
        var vm = new DisplayTypographyViewModel();

        Assert.Equal(DisplayTypographyViewModel.DefaultFontSize, vm.BodyFontSize);
        Assert.Equal(12, vm.CaptionFontSize);
        Assert.Equal(14, vm.TitleFontSize);
        Assert.Equal(11, vm.ThumbnailFontSize);
        Assert.Equal(28, vm.RowHeight);
        Assert.Equal(28, vm.InputHeight);
        Assert.Equal(16, vm.ListIconSize);
        Assert.Equal(88, vm.ThumbnailTileWidth);
        Assert.Equal(88, vm.ThumbnailTileHeight);
    }

    [Theory]
    [InlineData(0, 13)]
    [InlineData(-5, 13)]
    [InlineData(double.NaN, 13)]
    [InlineData(double.PositiveInfinity, 13)]
    [InlineData(6, 10)]
    [InlineData(10, 10)]
    [InlineData(15.4, 15)]
    [InlineData(15.6, 16)]
    [InlineData(30, 22)]
    public void Normalize_ClampsAndRounds(double input, double expected)
    {
        Assert.Equal(expected, DisplayTypographyViewModel.Normalize(input));
    }

    [Fact]
    public void ApplyFontSize_ScalesDerivedMetricsAndRaisesNotifications()
    {
        var vm = new DisplayTypographyViewModel();
        var changed = new HashSet<string>();
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not null)
            {
                changed.Add(e.PropertyName);
            }
        };

        vm.ApplyFontSize(18);

        Assert.Equal(18, vm.BodyFontSize);
        Assert.Equal(17, vm.CaptionFontSize);
        Assert.Equal(19, vm.TitleFontSize);
        Assert.Equal(16, vm.ThumbnailFontSize);
        Assert.Equal(38, vm.RowHeight);
        Assert.Equal(38, vm.InputHeight);
        Assert.Equal(20, vm.ListIconSize);
        Assert.True(vm.ThumbnailTileWidth > 88);
        Assert.True(vm.ThumbnailTileHeight > 88);

        Assert.Contains(nameof(DisplayTypographyViewModel.BodyFontSize), changed);
        Assert.Contains(nameof(DisplayTypographyViewModel.CaptionFontSize), changed);
        Assert.Contains(nameof(DisplayTypographyViewModel.TitleFontSize), changed);
        Assert.Contains(nameof(DisplayTypographyViewModel.RowHeight), changed);
        Assert.Contains(nameof(DisplayTypographyViewModel.InputHeight), changed);
    }

    [Fact]
    public void StepAndReset_RespectBoundsAndRestoreDefault()
    {
        var vm = new DisplayTypographyViewModel();

        vm.Step(-10);
        Assert.Equal(DisplayTypographyViewModel.MinFontSize, vm.BodyFontSize);
        Assert.Equal(24, vm.RowHeight);

        vm.Step(50);
        Assert.Equal(DisplayTypographyViewModel.MaxFontSize, vm.BodyFontSize);

        vm.Reset();
        Assert.Equal(DisplayTypographyViewModel.DefaultFontSize, vm.BodyFontSize);
    }
}
