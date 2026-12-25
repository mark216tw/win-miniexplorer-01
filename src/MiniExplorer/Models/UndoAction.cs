namespace Com.MiniExplorer.Models;

public sealed record UndoAction(UndoKind Kind, IReadOnlyList<FileTransfer> Transfers)
{
    public string Description => Kind switch
    {
        UndoKind.Move => $"移動 {Transfers.Count} 個項目",
        UndoKind.Rename => $"重新命名「{Path.GetFileName(Transfers[0].Destination)}」",
        _ => $"刪除 {Transfers.Count} 個項目"
    };
}
