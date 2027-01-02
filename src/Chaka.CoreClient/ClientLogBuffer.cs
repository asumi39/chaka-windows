namespace Chaka.CoreClient;

/// <summary>
/// Bounded, thread-safe in-memory ring buffer for client-side diagnostic logs.
/// </summary>
public sealed class ClientLogBuffer
{
    private const ulong SeqNamespaceBase = 1_000_000_000UL;
    private const int MaxMessageLength = 1024;

    private readonly int _capacity;
    private readonly object _lock = new();
    private readonly List<LogEntry> _entries = [];
    private ulong _seq;

    public ClientLogBuffer(int capacity = 300)
    {
        _capacity = Math.Max(1, capacity);
    }

    public void Append(string level, string message)
    {
        var trimmed = message?.Trim() ?? "";
        if (trimmed.Length == 0) return;
        if (trimmed.Length > MaxMessageLength)
            trimmed = trimmed[..(MaxMessageLength - 3)] + "...";
        var normLevel = NormalizeLevel(level);
        var ts = DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

        lock (_lock)
        {
            _seq++;
            _entries.Add(new LogEntry(SeqNamespaceBase + _seq, ts, normLevel, "client", trimmed));
            if (_entries.Count > _capacity)
                _entries.RemoveRange(0, _entries.Count - _capacity);
        }
    }

    public IReadOnlyList<LogEntry> Snapshot()
    {
        lock (_lock)
        {
            return _entries.ToArray();
        }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _entries.Clear();
        }
    }

    private static string NormalizeLevel(string? raw) => (raw?.Trim().ToLowerInvariant()) switch
    {
        "debug" => "debug",
        "warn" or "warning" => "warn",
        "error" or "err" => "error",
        _ => "info",
    };
}
