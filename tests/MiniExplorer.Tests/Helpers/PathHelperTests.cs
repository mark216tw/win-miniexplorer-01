using Com.MiniExplorer.Helpers;
using Xunit;

namespace Com.MiniExplorer.Tests.Helpers;

public sealed class PathHelperTests
{
    [Theory]
    [InlineData(@"C:\a", @"C:\a", true)]
    [InlineData(@"C:\A\b", @"C:\a", true)]
    [InlineData(@"C:\ab", @"C:\a", false)]
    [InlineData(@"C:\", @"C:\a", false)]
    public void IsSameOrInside_ComparesWholeSegments(string path, string folder, bool expected)
    {
        Assert.Equal(expected, PathHelper.IsSameOrInside(path, folder));
    }
}
