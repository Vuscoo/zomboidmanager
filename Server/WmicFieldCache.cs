namespace ZomboidManager;

internal readonly record struct WmicFieldResult(string? Value, bool Failed);

internal sealed class WmicFieldCache
{
    private const int MaxEntries = 128;
    private static readonly TimeSpan DefaultFailureRetry = TimeSpan.FromSeconds(30);

    private readonly TimeSpan _failureRetry;
    private readonly object _sync = new();
    private readonly Dictionary<(int Pid, string Field), CacheEntry> _entries = new();

    public WmicFieldCache(TimeSpan? failureRetry = null)
    {
        _failureRetry = failureRetry ?? DefaultFailureRetry;
    }

    public WmicFieldResult GetOrProbe(
        int pid,
        string field,
        DateTime startedUtc,
        DateTime nowUtc,
        Func<WmicFieldResult> probe)
    {
        var key = (pid, field);

        lock (_sync)
        {
            if (_entries.TryGetValue(key, out CacheEntry cached)
                && cached.StartedUtc == startedUtc
                && (nowUtc - cached.ProbedUtc < _failureRetry
                    || (!cached.Result.Failed && startedUtc != DateTime.MinValue)))
            {
                return cached.Result;
            }
        }

        WmicFieldResult result = probe();

        lock (_sync)
        {
            bool hasExisting = _entries.TryGetValue(key, out CacheEntry existing);

            // Same process: a concurrent probe that already succeeded is authoritative.
            // Unknown start time is intentionally refreshed, so it does not follow this rule.
            if (hasExisting && existing.StartedUtc == startedUtc && !existing.Result.Failed
                && startedUtc != DateTime.MinValue)
                return existing.Result;

            if (!hasExisting && _entries.Count >= MaxEntries)
                _entries.Clear();

            _entries[key] = new CacheEntry(startedUtc, nowUtc, result);
            return result;
        }
    }

    private readonly record struct CacheEntry(
        DateTime StartedUtc,
        DateTime ProbedUtc,
        WmicFieldResult Result);
}
