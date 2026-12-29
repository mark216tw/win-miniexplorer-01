using Com.MiniExplorer.Models;
using Xunit;

namespace Com.MiniExplorer.Tests.Models;

public sealed class PaneLayoutTests
{
    [Theory]
    [InlineData(1, false, 1)]
    [InlineData(2, false, 2)]
    [InlineData(3, false, 3)]
    [InlineData(0, false, 1)]
    [InlineData(0, true, 2)]
    [InlineData(-1, true, 2)]
    [InlineData(4, true, 2)]
    [InlineData(3, true, 3)]
    public void Normalize_ResolvesValidCountsAndLegacyFlag(int paneCount, bool legacyDualPaneEnabled, int expected)
    {
        Assert.Equal(expected, PaneLayout.Normalize(paneCount, legacyDualPaneEnabled));
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 1)]
    [InlineData(0, 2)]
    public void Next_CyclesOneToThreeAndWraps(int current, int expected)
    {
        Assert.Equal(expected, PaneLayout.Next(current));
    }

    [Theory]
    [InlineData(0, 1, -1)]
    [InlineData(0, 2, 1)]
    [InlineData(1, 2, 0)]
    [InlineData(0, 3, 1)]
    [InlineData(1, 3, 2)]
    [InlineData(2, 3, 0)]
    [InlineData(5, 3, 0)]
    public void ResolveOtherPaneIndex_TargetsNextVisiblePane(int sourceIndex, int paneCount, int expected)
    {
        Assert.Equal(expected, PaneLayout.ResolveOtherPaneIndex(sourceIndex, paneCount));
    }

    [Fact]
    public void AppSettings_ResolvePaneCount_UsesPaneCountWhenPresent()
    {
        var settings = new AppSettings { PaneCount = 3, IsDualPaneEnabled = false };

        Assert.Equal(3, settings.ResolvePaneCount());
    }

    [Fact]
    public void AppSettings_ResolvePaneCount_MigratesLegacyDualPaneFlag()
    {
        var settings = new AppSettings { IsDualPaneEnabled = true };

        Assert.Equal(2, settings.ResolvePaneCount());
    }

    [Fact]
    public void ResolveTabSession_MergesPerPaneTabsFromOlderSettings()
    {
        var settings = new AppSettings
        {
            LeftPaneTabs = [new TabSessionState { Path = "a" }, new TabSessionState { Path = "b" }],
            LeftActiveTabIndex = 1,
            RightPaneTabs = [new TabSessionState { Path = "c" }]
        };

        var session = settings.ResolveTabSession();

        Assert.Equal(["a", "b", "c"], session.Tabs.Select(t => t.Path));
        Assert.Equal((1, 2, -1), (session.LeftIndex, session.RightIndex, session.ThirdIndex));
    }
}
