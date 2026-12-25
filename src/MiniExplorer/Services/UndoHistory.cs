using Com.MiniExplorer.Models;

namespace Com.MiniExplorer.Services;

/// <summary>In-memory undo stack; nothing survives a restart.</summary>
public sealed class UndoHistory
{
    public const int Capacity = 50;

    private readonly LinkedList<UndoAction> _actions = new();
    private readonly Lock _lock = new();

    public UndoAction? Peek()
    {
        lock (_lock)
        {
            return _actions.Last?.Value;
        }
    }

    public void Push(UndoKind kind, IReadOnlyList<FileTransfer> transfers)
    {
        if (transfers.Count == 0)
        {
            return;
        }

        lock (_lock)
        {
            _actions.AddLast(new UndoAction(kind, transfers));
            if (_actions.Count > Capacity)
            {
                _actions.RemoveFirst();
            }
        }
    }

    public UndoAction? Pop()
    {
        lock (_lock)
        {
            var action = _actions.Last?.Value;
            if (action is not null)
            {
                _actions.RemoveLast();
            }

            return action;
        }
    }
}
