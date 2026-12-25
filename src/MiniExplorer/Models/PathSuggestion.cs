namespace Com.MiniExplorer.Models;

/// <summary>One address-bar completion, listed by its last segment so long paths stay distinguishable.</summary>
public sealed record PathSuggestion(string FullPath)
{
    public string Name => Path.GetFileName(FullPath) is { Length: > 0 } name ? name : FullPath;
}
