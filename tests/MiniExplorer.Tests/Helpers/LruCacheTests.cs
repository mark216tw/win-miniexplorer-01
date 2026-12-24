using Com.MiniExplorer.Helpers;
using Xunit;

namespace Com.MiniExplorer.Tests.Helpers;

public sealed class LruCacheTests
{
    [Fact]
    public void Set_EvictsLeastRecentlyUsedEntry_WhenCapacityExceeded()
    {
        var cache = new LruCache<string, int>(2, StringComparer.OrdinalIgnoreCase);

        cache.Set("a", 1);
        cache.Set("b", 2);
        // Access "a" so "b" becomes the least recently used entry.
        Assert.True(cache.TryGet("a", out var valueA));
        Assert.Equal(1, valueA);

        cache.Set("c", 3);

        Assert.Equal(2, cache.Count);
        Assert.True(cache.TryGet("a", out _));
        Assert.True(cache.TryGet("c", out _));
        Assert.False(cache.TryGet("b", out _));
    }

    [Fact]
    public void Set_UpdatesExistingKey_WithoutIncreasingCount()
    {
        var cache = new LruCache<string, string>(2);

        cache.Set("k1", "v1");
        cache.Set("k1", "v2");

        Assert.Equal(1, cache.Count);
        Assert.True(cache.TryGet("k1", out var value));
        Assert.Equal("v2", value);
    }

    [Fact]
    public void Clear_RemovesAllEntries()
    {
        var cache = new LruCache<string, int>(2);
        cache.Set("a", 1);
        cache.Set("b", 2);

        cache.Clear();

        Assert.Equal(0, cache.Count);
        Assert.False(cache.TryGet("a", out _));
    }

    [Fact]
    public void Constructor_Throws_WhenCapacityIsNotPositive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new LruCache<string, int>(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new LruCache<string, int>(-1));
    }
}
