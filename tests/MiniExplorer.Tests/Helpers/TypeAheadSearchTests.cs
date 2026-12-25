using Com.MiniExplorer.Helpers;
using Xunit;

namespace Com.MiniExplorer.Tests.Helpers;

public sealed class TypeAheadSearchTests
{
    private static readonly string[] Names = ["alpha", "apple", "beta", "bravo"];
    private static readonly DateTime Start = new(2026, 1, 1);

    [Fact]
    public void QuickTyping_NarrowsThePrefix()
    {
        var search = new TypeAheadSearch();

        Assert.Equal(0, search.Find(Names, -1, 'a', Start));
        Assert.Equal(1, search.Find(Names, 0, 'p', Start.AddMilliseconds(100)));
    }

    [Fact]
    public void RepeatingOneLetter_CyclesThroughMatches()
    {
        var search = new TypeAheadSearch();

        Assert.Equal(2, search.Find(Names, -1, 'b', Start));
        Assert.Equal(3, search.Find(Names, 2, 'B', Start.AddMilliseconds(100)));
        Assert.Equal(2, search.Find(Names, 3, 'b', Start.AddMilliseconds(200)));
    }

    [Fact]
    public void PauseStartsAgain_AndNoMatchReturnsMinusOne()
    {
        var search = new TypeAheadSearch();
        search.Find(Names, -1, 'a', Start);

        Assert.Equal(2, search.Find(Names, 0, 'b', Start.AddSeconds(2)));
        Assert.Equal(-1, search.Find(Names, 0, 'z', Start.AddSeconds(4)));
    }
}
