using System.Diagnostics;

namespace ZomboidManager;

public enum ServerExitOutcome
{
    /// <summary>The server shut down by itself.</summary>
    Clean,

    /// <summary>The server had to be terminated and is confirmed gone.</summary>
    Forced,

    /// <summary>The server is still running, or its state could not be read.</summary>
    Unverified
}

/// <summary>
/// Waits for the server process to really be gone instead of sleeping for a fixed time. A server
/// with many mods or a large heap can need far longer than a few seconds, both to shut down
/// cleanly and to disappear after it was terminated.
/// </summary>
internal static class ServerExitWaiter
{
    public static readonly TimeSpan DefaultGracePeriod = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan DefaultKillWait = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan DefaultInterval = TimeSpan.FromSeconds(1);

    /// <param name="hasTrackedProcessExited">
    /// State of the server process seen before the stop: true when it exited, false while it runs,
    /// null when there was none or its state cannot be read.
    /// </param>
    public static async Task<ServerExitOutcome> WaitAsync(
        Func<PzServerProcessLookupResult> lookup,
        Func<bool?> hasTrackedProcessExited,
        Action forceStop,
        TimeSpan gracePeriod,
        TimeSpan killWait,
        TimeSpan interval)
    {
        if (await WaitUntilGoneAsync(lookup, hasTrackedProcessExited, gracePeriod, interval).ConfigureAwait(false))
            return ServerExitOutcome.Clean;

        forceStop();

        return await WaitUntilGoneAsync(lookup, hasTrackedProcessExited, killWait, interval).ConfigureAwait(false)
            ? ServerExitOutcome.Forced
            : ServerExitOutcome.Unverified;
    }

    /// <summary>
    /// An unreadable process list alone never counts as stopped. It does when the process that was
    /// the server is confirmed gone: then the unreadable process is some other Java program.
    /// </summary>
    internal static bool IsGone(PzServerProcessLookupStatus status, bool? trackedExited) => status switch
    {
        PzServerProcessLookupStatus.Missing => trackedExited != false,
        PzServerProcessLookupStatus.Indeterminate => trackedExited == true,
        _ => false
    };

    private static async Task<bool> WaitUntilGoneAsync(
        Func<PzServerProcessLookupResult> lookup,
        Func<bool?> hasTrackedProcessExited,
        TimeSpan timeout,
        TimeSpan interval)
    {
        var elapsed = Stopwatch.StartNew();
        while (true)
        {
            if (IsGone(lookup().Status, hasTrackedProcessExited()))
                return true;
            if (elapsed.Elapsed >= timeout)
                return false;
            await Task.Delay(interval).ConfigureAwait(false);
        }
    }
}
