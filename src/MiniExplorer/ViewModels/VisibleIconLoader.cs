using Com.MiniExplorer.Models;
using Com.MiniExplorer.Services;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.ViewModels;

/// <summary>
/// Loads icons only for items that currently have a container on screen. Items scrolled away
/// before their turn are dropped, so huge picture folders never load every thumbnail.
/// </summary>
public sealed class VisibleIconLoader(IShellIconService iconService, ILogger logger)
{
    private const int MaxConcurrentLoads = 4;

    private readonly object _gate = new();
    private readonly LinkedList<(FileSystemItem Item, bool Large)> _pending = new();
    private readonly Dictionary<FileSystemItem, LinkedListNode<(FileSystemItem Item, bool Large)>> _pendingNodes = [];
    private CancellationTokenSource _cts = new();
    private int _activeLoads;

    public void Request(FileSystemItem item, bool large)
    {
        if (item.Icon is not null)
        {
            return;
        }

        if (iconService.TryGetCachedIcon(item, large) is { } cached)
        {
            item.Icon = cached;
            return;
        }

        lock (_gate)
        {
            if (_pendingNodes.ContainsKey(item))
            {
                return;
            }

            _pendingNodes[item] = _pending.AddLast((item, large));
        }

        StartPendingLoads();
    }

    public void Cancel(FileSystemItem item)
    {
        lock (_gate)
        {
            if (_pendingNodes.Remove(item, out var node))
            {
                _pending.Remove(node);
            }
        }
    }

    /// <summary>Drops everything queued and ignores the results of loads already running.</summary>
    public void Reset()
    {
        CancellationTokenSource previous;
        lock (_gate)
        {
            _pending.Clear();
            _pendingNodes.Clear();
            previous = _cts;
            _cts = new CancellationTokenSource();
        }

        previous.Cancel();
        previous.Dispose();
    }

    private void StartPendingLoads()
    {
        while (true)
        {
            (FileSystemItem Item, bool Large) next;
            CancellationToken token;
            lock (_gate)
            {
                if (_activeLoads >= MaxConcurrentLoads || _pending.First is not { } node)
                {
                    return;
                }

                next = node.Value;
                _pending.RemoveFirst();
                _pendingNodes.Remove(next.Item);
                _activeLoads++;
                token = _cts.Token;
            }

            _ = LoadAsync(next.Item, next.Large, token);
        }
    }

    private async Task LoadAsync(FileSystemItem item, bool large, CancellationToken token)
    {
        try
        {
            var icon = await iconService.GetIconAsync(item, large, token);
            if (icon is not null && !token.IsCancellationRequested)
            {
                item.Icon = icon;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "延遲載入圖示略過：{Path}", item.FullPath);
        }
        finally
        {
            lock (_gate)
            {
                _activeLoads--;
            }

            StartPendingLoads();
        }
    }
}
