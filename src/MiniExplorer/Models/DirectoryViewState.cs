namespace Com.MiniExplorer.Models;

/// <summary>Where the user was in a folder, kept so that coming back looks the same.</summary>
public sealed record DirectoryViewState(double VerticalOffset, IReadOnlyList<string> SelectedPaths);
