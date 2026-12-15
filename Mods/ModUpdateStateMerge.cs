namespace ZomboidManager;

/// <summary>
/// Merges a mod-update state snapshot with the current on-disk state.
/// Timestamps are monotonic, so a concurrent writer must never roll one back,
/// and IDs removed from the configured Workshop list are dropped.
/// </summary>
public static class ModUpdateStateMerge
{
    public static Dictionary<string, long> Merge(
        IEnumerable<string> configuredIds,
        IReadOnlyDictionary<string, long> current,
        IReadOnlyDictionary<string, long> next)
    {
        var merged = new Dictionary<string, long>(StringComparer.Ordinal);

        foreach (string id in configuredIds.Distinct(StringComparer.Ordinal))
        {
            bool hasNext = next.TryGetValue(id, out long nextValue);
            bool hasCurrent = current.TryGetValue(id, out long currentValue);
            if (!hasNext && !hasCurrent)
                continue;

            merged[id] = Math.Max(hasNext ? nextValue : 0, hasCurrent ? currentValue : 0);
        }

        return merged;
    }

    public static bool HasPending(
        IReadOnlyDictionary<string, long> current,
        IReadOnlyDictionary<string, long> next,
        IEnumerable<string> updatedIds) =>
        updatedIds.Any(id =>
            !current.TryGetValue(id, out long currentTime)
            || (next.TryGetValue(id, out long nextTime) && currentTime < nextTime));
}
