using Com.MiniExplorer.Services;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Com.MiniExplorer.Tests.Services;

public sealed class FileLoggerProviderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "MiniExplorerLogTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void Dispose_FlushesEntriesWithException()
    {
        var path = Path.Combine(_root, "logs", "app.log");
        var provider = new FileLoggerProvider(path);
        var logger = provider.CreateLogger("Category");

        logger.LogError(new InvalidOperationException("boom"), "失敗：{Path}", "x");
        provider.Dispose();
        logger.LogError("ignored after dispose");

        var text = File.ReadAllText(path);
        Assert.Contains("[Error] Category: 失敗：x", text);
        Assert.Contains("boom", text);
        Assert.DoesNotContain("ignored", text);
    }

    [Fact]
    public void Write_RotatesWhenLimitIsReached()
    {
        var path = Path.Combine(_root, "app.log");
        using (var provider = new FileLoggerProvider(path, maxBytes: 10))
        {
            var logger = provider.CreateLogger("C");
            logger.LogWarning("first");
            logger.LogWarning("second");
        }

        Assert.Contains("first", File.ReadAllText(path + ".bak"));
        Assert.Contains("second", File.ReadAllText(path));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
