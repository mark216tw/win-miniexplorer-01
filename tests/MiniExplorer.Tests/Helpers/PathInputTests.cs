using Com.MiniExplorer.Helpers;
using Xunit;

namespace Com.MiniExplorer.Tests.Helpers;

public sealed class PathInputTests
{
    [Fact]
    public void Expand_ResolvesVariablesQuotesAndBareDrive()
    {
        var temp = Environment.GetEnvironmentVariable("TEMP")!;

        Assert.Equal(temp + "\\x", PathInput.Expand("\"%TEMP%\\x\" "));
        Assert.Equal("C:\\", PathInput.Expand("C:"));
        Assert.Equal(string.Empty, PathInput.Expand("   "));
    }

    [Fact]
    public void GetSuggestions_KeepsTheTypedParent()
    {
        var name = "MiniExplorerSuggest_" + Guid.NewGuid().ToString("N");
        var root = Path.Combine(Path.GetTempPath(), name);
        Directory.CreateDirectory(Path.Combine(root, "data10"));
        Directory.CreateDirectory(Path.Combine(root, "data2"));
        Directory.CreateDirectory(Path.Combine(root, "other"));
        try
        {
            var typed = $"%TEMP%\\{name}\\";

            Assert.Equal([typed + "data2", typed + "data10"], PathInput.GetSuggestions(typed + "DA", includeHidden: false));
            Assert.Contains("%TEMP%", PathInput.GetSuggestions("%TEM", includeHidden: false));
            Assert.Empty(PathInput.GetSuggestions("relative", includeHidden: false));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
