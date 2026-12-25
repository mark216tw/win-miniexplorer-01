namespace Com.MiniExplorer.Models;

/// <summary>Outcome of a Shell copy / move / delete, counted by top-level items.</summary>
public sealed record FileOperationResult(
    int RequestedCount,
    int CompletedCount,
    int PermanentlyDeletedCount,
    bool WasCancelled)
{
    public static readonly FileOperationResult Nothing = new(0, 0, 0, false);

    /// <summary>Moved or recycled items that can be put back.</summary>
    public IReadOnlyList<FileTransfer> Transfers { get; init; } = [];

    // The outcome is its counts; the transfer list is bookkeeping for undo.
    public bool Equals(FileOperationResult? other) =>
        other is not null
        && RequestedCount == other.RequestedCount
        && CompletedCount == other.CompletedCount
        && PermanentlyDeletedCount == other.PermanentlyDeletedCount
        && WasCancelled == other.WasCancelled;

    public override int GetHashCode() =>
        HashCode.Combine(RequestedCount, CompletedCount, PermanentlyDeletedCount, WasCancelled);
}
