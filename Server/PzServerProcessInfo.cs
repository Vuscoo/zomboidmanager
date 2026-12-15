namespace ZomboidManager;

/// <summary>Identity of the Project Zomboid Java process currently serving this manager instance.</summary>
public sealed record PzServerProcessInfo(
    int Pid,
    DateTime StartedUtc,
    string? CommandLine);

public enum PzServerProcessLookupStatus
{
    Found,
    Missing,
    Indeterminate
}

/// <summary>
/// A process lookup distinguishes a confirmed absence from an inspection failure.
/// A transient access-denied or WMI failure must not be treated as "server stopped".
/// </summary>
public sealed record PzServerProcessLookupResult(
    PzServerProcessLookupStatus Status,
    PzServerProcessInfo? Process)
{
    public static PzServerProcessLookupResult FromProcess(PzServerProcessInfo process) =>
        new(PzServerProcessLookupStatus.Found, process);

    public static PzServerProcessLookupResult Missing { get; } =
        new(PzServerProcessLookupStatus.Missing, null);

    public static PzServerProcessLookupResult Indeterminate { get; } =
        new(PzServerProcessLookupStatus.Indeterminate, null);
}
