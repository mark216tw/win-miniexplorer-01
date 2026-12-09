using System.Collections.Concurrent;

namespace Com.MiniExplorer.Helpers;

public static class DiagnosticTrace
{
    private const int MaxEntries = 40;
    private static readonly ConcurrentQueue<string> Entries = new();

    public static void Record(string message)
    {
        var line = $"{DateTime.Now:HH:mm:ss.fff} [T{Environment.CurrentManagedThreadId}] {message}";
        Entries.Enqueue(line);
        while (Entries.Count > MaxEntries && Entries.TryDequeue(out _))
        {
        }
    }

    public static string Dump()
    {
        return string.Join(Environment.NewLine, Entries);
    }
}
