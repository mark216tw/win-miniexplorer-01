using System.Collections.Concurrent;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Com.MiniExplorer.Services;

/// <summary>Writes log entries to a size-capped local file from a background thread.</summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    public const long DefaultMaxBytes = 1024 * 1024;
    private const int MaxQueuedEntries = 1000;

    private readonly string _filePath;
    private readonly long _maxBytes;
    private readonly BlockingCollection<string> _queue = new(MaxQueuedEntries);
    private readonly Thread _writer;
    private int _disposed;

    public FileLoggerProvider(string filePath, long maxBytes = DefaultMaxBytes)
    {
        _filePath = filePath;
        _maxBytes = maxBytes;
        _writer = new Thread(WriteLoop) { IsBackground = true, Name = "FileLogger" };
        _writer.Start();
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        _queue.CompleteAdding();
        _writer.Join(TimeSpan.FromSeconds(2));
    }

    private void Enqueue(string entry)
    {
        if (_queue.IsAddingCompleted)
        {
            return;
        }

        try
        {
            // Drop entries rather than block the caller when the disk cannot keep up.
            _queue.TryAdd(entry);
        }
        catch (InvalidOperationException)
        {
            // Completed between the check and the add: the app is shutting down.
        }
    }

    private void WriteLoop()
    {
        foreach (var entry in _queue.GetConsumingEnumerable())
        {
            try
            {
                var info = new FileInfo(_filePath);
                info.Directory?.Create();
                if (info.Exists && info.Length >= _maxBytes)
                {
                    File.Move(_filePath, _filePath + ".bak", overwrite: true);
                }

                File.AppendAllText(_filePath, entry, Encoding.UTF8);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // The log itself is unavailable, so there is nowhere left to report this.
            }
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string categoryName) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var entry = new StringBuilder()
                .Append($"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff} [{logLevel}] {categoryName}: ")
                .AppendLine(formatter(state, exception));
            if (exception is not null)
            {
                entry.AppendLine(exception.ToString());
            }

            provider.Enqueue(entry.ToString());
        }
    }
}
