namespace Com.MiniExplorer.Models;

/// <summary>Items the view should select and scroll to once the list shows them.</summary>
public sealed record RevealRequest(IReadOnlyList<string> Paths, double? VerticalOffset = null, bool BeginRename = false);
