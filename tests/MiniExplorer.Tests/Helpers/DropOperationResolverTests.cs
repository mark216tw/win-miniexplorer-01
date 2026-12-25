using Com.MiniExplorer.Helpers;
using Windows.ApplicationModel.DataTransfer;
using Xunit;

namespace Com.MiniExplorer.Tests.Helpers;

public sealed class DropOperationResolverTests
{
    private const DataPackageOperation Both = DataPackageOperation.Copy | DataPackageOperation.Move;

    [Theory]
    [InlineData(@"C:\a.txt", @"c:\Dest", false, false, Both, DataPackageOperation.Move)]
    [InlineData(@"E:\a.txt", @"C:\Dest", false, false, Both, DataPackageOperation.Copy)]
    [InlineData(@"\\nas\share\a.txt", @"C:\Dest", false, false, Both, DataPackageOperation.Copy)]
    [InlineData(@"C:\a.txt", @"C:\Dest", true, false, Both, DataPackageOperation.Copy)]
    [InlineData(@"E:\a.txt", @"C:\Dest", false, true, Both, DataPackageOperation.Move)]
    [InlineData(@"C:\a.txt", @"C:\Dest", false, false, DataPackageOperation.Copy, DataPackageOperation.Copy)]
    public void Resolve_FollowsWindowsConvention(
        string source,
        string destination,
        bool ctrl,
        bool shift,
        DataPackageOperation allowed,
        DataPackageOperation expected)
    {
        Assert.Equal(expected, DropOperationResolver.Resolve([source], destination, ctrl, shift, allowed));
    }

    [Fact]
    public void IsPointless_RejectsDropIntoItselfAndMoveInPlace()
    {
        Assert.True(DropOperationResolver.IsPointless([@"C:\a\b"], @"C:\a\b\c", isMove: false));
        Assert.True(DropOperationResolver.IsPointless([@"C:\a\x.txt"], @"C:\a", isMove: true));
        Assert.False(DropOperationResolver.IsPointless([@"C:\a\x.txt"], @"C:\a", isMove: false));
        Assert.False(DropOperationResolver.IsPointless([@"C:\a\x.txt"], @"C:\ab", isMove: true));
    }
}
