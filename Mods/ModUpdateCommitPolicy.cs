namespace ZomboidManager;

/// <summary>
/// Auto-restart state policy. When an auto-restart cannot be scheduled because
/// another server operation is running, keep the previous Workshop timestamps so
/// the next mod check reports the same update again instead of losing it.
/// </summary>
public static class ModUpdateCommitPolicy
{
    public static bool ShouldDefer(
        bool hasUpdates,
        bool autoRestartEnabled,
        bool maintenanceActive) =>
        hasUpdates
        && autoRestartEnabled
        && maintenanceActive;

    public static bool CanStartAutoRestart(
        ServerBootState state,
        bool rconConfigured) =>
        state != ServerBootState.Offline
        && rconConfigured;

    public static bool RequiresNewLaunch(bool? overrideValue) => overrideValue ?? true;

    public static bool ShouldAnnouncePendingUpdate(string? lastNotifiedMods, string currentMods) =>
        !string.Equals(lastNotifiedMods, currentMods, StringComparison.Ordinal);

    public static bool ShouldCommitDeferred(
        ServerBootState state,
        long launchId,
        long deferredLaunchId,
        bool requiresNewLaunch,
        bool isManagedLaunch) =>
        isManagedLaunch
        && (state == ServerBootState.Online || state == ServerBootState.Unverified)
        && launchId != 0
        && (launchId > deferredLaunchId
            || (!requiresNewLaunch && launchId == deferredLaunchId));
}
