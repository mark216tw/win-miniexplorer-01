using Com.MiniExplorer.Helpers;
using Xunit;

namespace Com.MiniExplorer.Tests.Helpers;

public sealed class SingleInstanceGuardTests
{
    private readonly string _name = "MiniExplorerTests." + Guid.NewGuid().ToString("N");

    [Fact]
    public void SecondInstance_SignalsPrimary_EvenBeforeItListens()
    {
        using var primary = new SingleInstanceGuard(_name);
        using var second = new SingleInstanceGuard(_name);
        using var activated = new ManualResetEventSlim();

        Assert.True(primary.IsPrimary);
        Assert.False(second.IsPrimary);

        second.SignalPrimary();
        primary.OnActivationRequested(activated.Set);

        Assert.True(activated.Wait(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void AfterPrimaryCloses_NextInstanceBecomesPrimary()
    {
        new SingleInstanceGuard(_name).Dispose();

        using var next = new SingleInstanceGuard(_name);

        Assert.True(next.IsPrimary);
    }
}
