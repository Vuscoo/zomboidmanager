namespace ZomboidManager;

public enum BackupPreSaveOutcome
{
    /// <summary>The server is offline, so the files on disk are already final.</summary>
    ServerOffline,
    Saved,
    RconNotConfigured,
    NotConfirmed
}

public sealed record BackupPreSaveResult(BackupPreSaveOutcome Outcome, string Response = "")
{
    /// <summary>The backup still runs, but may miss progress since the server's last own save.</summary>
    public bool MayBeOutdated =>
        Outcome is BackupPreSaveOutcome.RconNotConfigured or BackupPreSaveOutcome.NotConfirmed;
}

/// <summary>
/// Asks a running server to save before its files are copied. A failed save never prevents
/// the backup: a slightly older backup is better than none.
/// </summary>
public static class BackupPreSave
{
    /// <summary>The server may still flush files shortly after it acknowledges the save.</summary>
    public static readonly TimeSpan DefaultSettleDelay = TimeSpan.FromSeconds(5);

    public static async Task<BackupPreSaveResult> RunAsync(
        bool serverRunning,
        bool rconConfigured,
        Func<CancellationToken, Task<string>> sendSave,
        TimeSpan settleDelay,
        CancellationToken cancellationToken)
    {
        if (!serverRunning)
            return new(BackupPreSaveOutcome.ServerOffline);
        if (!rconConfigured)
            return new(BackupPreSaveOutcome.RconNotConfigured);

        string response;
        try
        {
            response = await sendSave(cancellationToken);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new(BackupPreSaveOutcome.NotConfirmed, ex.Message);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (!RconResponse.IsSaveConfirmed(response))
            return new(BackupPreSaveOutcome.NotConfirmed, response);

        await Task.Delay(settleDelay, cancellationToken);
        return new(BackupPreSaveOutcome.Saved, response);
    }
}
