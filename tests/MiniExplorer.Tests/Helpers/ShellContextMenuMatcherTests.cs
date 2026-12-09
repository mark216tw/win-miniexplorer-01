using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using Xunit;

namespace Com.MiniExplorer.Tests.Helpers;

public sealed class ShellContextMenuMatcherTests
{
    [Theory]
    [InlineData("&Edit with Notepad++", "Edit with Notepad++")]
    [InlineData("開啟(&O)", "開啟")]
    [InlineData("使用 &Code 開啟", "使用 Code 開啟")]
    [InlineData("複製(&C)\tCtrl+C", "複製")]
    [InlineData("Compare && Merge", "Compare & Merge")]
    [InlineData("  7-Zip  ", "7-Zip")]
    [InlineData(null, "")]
    public void NormalizeMenuText_CleansMnemonicsAndShortcuts(string? input, string expected)
    {
        Assert.Equal(expected, ShellContextMenuMatcher.NormalizeMenuText(input));
    }

    [Fact]
    public void IsBuiltInRedundant_DetectsStandardVerbsAndLabels()
    {
        Assert.True(ShellContextMenuMatcher.IsBuiltInRedundant(new ShellMenuItemInfo { DisplayName = "開啟", Verb = "open" }));
        Assert.True(ShellContextMenuMatcher.IsBuiltInRedundant(new ShellMenuItemInfo { DisplayName = "複製", Verb = string.Empty }));
        Assert.True(ShellContextMenuMatcher.IsBuiltInRedundant(new ShellMenuItemInfo { IsSeparator = true }));
        Assert.False(ShellContextMenuMatcher.IsBuiltInRedundant(new ShellMenuItemInfo { DisplayName = "7-Zip", Verb = string.Empty }));
        Assert.False(ShellContextMenuMatcher.IsBuiltInRedundant(new ShellMenuItemInfo { DisplayName = "使用 Code 開啟", Verb = "VSCode" }));
    }

    [Fact]
    public void MatchesAny_MatchesByVerbExactLabelOrKeyword()
    {
        var codeItem = new ShellMenuItemInfo { DisplayName = "使用 Code 開啟", Verb = "VSCode" };
        var sevenZipItem = new ShellMenuItemInfo { DisplayName = "7-Zip", Verb = string.Empty, HasSubMenu = true };
        var defenderItem = new ShellMenuItemInfo { DisplayName = "掃描使用 Microsoft Defender...", Verb = "WindowsDefender" };

        Assert.True(ShellContextMenuMatcher.MatchesAny(codeItem, ["vscode"]));
        Assert.True(ShellContextMenuMatcher.MatchesAny(codeItem, ["Code"]));
        Assert.True(ShellContextMenuMatcher.MatchesAny(sevenZipItem, ["7-zip"]));
        Assert.True(ShellContextMenuMatcher.MatchesAny(defenderItem, ["掃描使用 Microsoft Defender"]));
        Assert.False(ShellContextMenuMatcher.MatchesAny(sevenZipItem, ["WinRAR", "VSCode"]));
        Assert.False(ShellContextMenuMatcher.MatchesAny(new ShellMenuItemInfo { IsSeparator = true }, ["7-Zip"]));
    }

    [Fact]
    public void NormalizeRules_TrimsAndDeduplicatesCaseInsensitively()
    {
        var normalized = ShellContextMenuMatcher.NormalizeRules(["  7-Zip ", "7-zip", "", "   ", "VSCode"]);
        Assert.Equal(["7-Zip", "VSCode"], normalized);
    }
}
