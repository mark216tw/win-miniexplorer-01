using System.Runtime.InteropServices;

namespace Com.MiniExplorer.Helpers;

/// <summary>
/// Lets one process per user session own the app. Later launches signal the owner to show its window.
/// </summary>
public sealed class SingleInstanceGuard : IDisposable
{
    private const int AsfwAny = -1;

    private readonly EventWaitHandle? _activateEvent;
    private RegisteredWaitHandle? _registration;

    public SingleInstanceGuard(string name)
    {
        try
        {
            _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, $@"Local\{name}.Activate", out var createdNew);
            IsPrimary = createdNew;
        }
        catch (UnauthorizedAccessException)
        {
            // The owner runs elevated and cannot be signalled; starting normally beats not starting at all.
            IsPrimary = true;
        }
    }

    public bool IsPrimary { get; }

    public void SignalPrimary()
    {
        // The process the user just launched holds the foreground right; pass it on.
        AllowSetForegroundWindow(AsfwAny);
        _activateEvent?.Set();
    }

    public void OnActivationRequested(Action callback)
    {
        if (_activateEvent is not null)
        {
            _registration = ThreadPool.RegisterWaitForSingleObject(
                _activateEvent,
                (_, _) => callback(),
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
    }

    public void Dispose()
    {
        _registration?.Unregister(null);
        _registration = null;
        _activateEvent?.Dispose();
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);
}
