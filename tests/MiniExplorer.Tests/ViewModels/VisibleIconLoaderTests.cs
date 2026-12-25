using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Com.MiniExplorer.ViewModels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.UI.Xaml.Media;
using Xunit;

namespace Com.MiniExplorer.Tests.ViewModels;

public sealed class VisibleIconLoaderTests
{
    private readonly FakeIconService _icons = new();
    private readonly VisibleIconLoader _loader;

    public VisibleIconLoaderTests()
    {
        _loader = new VisibleIconLoader(_icons, NullLogger.Instance);
    }

    [Fact]
    public void Request_LimitsConcurrencyAndSkipsItemsScrolledAway()
    {
        var items = CreateItems(6);
        foreach (var item in items)
        {
            _loader.Request(item, large: true);
        }

        Assert.Equal(["0", "1", "2", "3"], _icons.Requested);

        _loader.Cancel(items[4]);
        _icons.CompleteNext();

        Assert.Equal(["0", "1", "2", "3", "5"], _icons.Requested);
    }

    [Fact]
    public void Reset_DropsQueuedItems()
    {
        foreach (var item in CreateItems(6))
        {
            _loader.Request(item, large: false);
        }

        _loader.Reset();
        for (var i = 0; i < 4; i++)
        {
            _icons.CompleteNext();
        }

        Assert.Equal(4, _icons.Requested.Count);
    }

    private static List<FileSystemItem> CreateItems(int count) =>
        Enumerable.Range(0, count).Select(i => new FileSystemItem { Name = $"{i}" }).ToList();

    private sealed class FakeIconService : IShellIconService
    {
        private readonly Queue<TaskCompletionSource<ImageSource?>> _running = new();

        public List<string> Requested { get; } = [];

        public ImageSource? TryGetCachedIcon(FileSystemItem item, bool large) => null;

        public Task<ImageSource?> GetIconAsync(FileSystemItem item, bool large, CancellationToken cancellationToken = default)
        {
            Requested.Add(item.Name);
            var completion = new TaskCompletionSource<ImageSource?>();
            _running.Enqueue(completion);
            return completion.Task;
        }

        public void CompleteNext() => _running.Dequeue().SetResult(null);
    }
}
