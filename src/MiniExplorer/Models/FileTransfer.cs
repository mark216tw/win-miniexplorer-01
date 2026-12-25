namespace Com.MiniExplorer.Models;

/// <summary>Where one top-level item was and where an operation put it.</summary>
public sealed record FileTransfer(string Source, string Destination);
