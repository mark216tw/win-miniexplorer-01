namespace Com.MiniExplorer.Models;

/// <summary>Result of one undo: the items back in place and the ones that could not be restored.</summary>
public sealed record UndoResult(UndoAction Action, IReadOnlyList<string> RestoredPaths, int FailedCount);
