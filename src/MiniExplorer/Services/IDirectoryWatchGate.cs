namespace Com.MiniExplorer.Services;

public interface IDirectoryWatchGate
{
    /// <summary>Stops watching the given folders and everything inside them until the result is disposed.</summary>
    IDisposable Suspend(IReadOnlyList<string> folders);
}
