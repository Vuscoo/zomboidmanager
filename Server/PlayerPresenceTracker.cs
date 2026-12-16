namespace ZomboidManager;

/// <summary>
/// Compares consecutive player lists. The first list after a reset is only the baseline, so
/// opening the manager or restarting the server does not report everyone as joined or left.
/// </summary>
public sealed class PlayerPresenceTracker
{
    private HashSet<string>? _known;

    public void Reset() => _known = null;

    /// <summary>Null until the first list after a reset.</summary>
    public int? Count => _known?.Count;

    public bool IsOnline(string name) => _known?.Contains(name) == true;

    public (IReadOnlyList<string> Joined, IReadOnlyList<string> Left) Update(IEnumerable<string> online)
    {
        var current = new HashSet<string>(online, StringComparer.OrdinalIgnoreCase);
        HashSet<string>? previous = _known;
        _known = current;
        if (previous is null)
            return ([], []);

        return (
            current.Where(name => !previous.Contains(name)).ToList(),
            previous.Where(name => !current.Contains(name)).ToList());
    }
}
