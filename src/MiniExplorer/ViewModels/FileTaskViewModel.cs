using Com.MiniExplorer.Helpers;
using Com.MiniExplorer.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Com.MiniExplorer.ViewModels;

/// <summary>One running compress or extract, shown with its progress and a cancel button.</summary>
public sealed partial class FileTaskViewModel(string title) : ObservableObject, IDisposable
{
    private readonly CancellationTokenSource _cancellation = new();
    private bool _disposed;

    public string Title { get; } = title;

    [ObservableProperty]
    public partial double Percent { get; set; }

    [ObservableProperty]
    public partial string Detail { get; set; } = "準備中...";

    public CancellationToken Token => _cancellation.Token;

    /// <summary>The running work, so closing the window can wait for it to clean up.</summary>
    public Task Completion { get; set; } = Task.CompletedTask;

    public void Report(ArchiveProgress progress)
    {
        // A late report must not overwrite the "cancelling" text.
        if (_disposed || _cancellation.IsCancellationRequested)
        {
            return;
        }

        Percent = progress.Percent;
        Detail = $"{progress.Percent:0}%　{ByteSizeFormatter.Format(progress.ProcessedBytes)} / {ByteSizeFormatter.Format(progress.TotalBytes)}　{progress.CurrentName}";
    }

    [RelayCommand]
    public void Cancel()
    {
        if (!_disposed)
        {
            Detail = "正在取消...";
            _cancellation.Cancel();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _cancellation.Dispose();
    }
}
