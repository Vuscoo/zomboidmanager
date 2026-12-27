namespace ZomboidManager;

/// <summary>
/// Server lifecycle policy: only one operation that owns the server process or its files
/// may run at a time. A SteamCMD update rewrites server files, so Start, Stop, Restart,
/// and mod-update restarts must wait until the update finishes. The same applies while a
/// backup restore replaces the world and config files.
/// </summary>
public static class ServerMaintenanceGuard
{
    public static bool IsActive(
        bool steamCmdUpdateInFlight,
        bool restartInProgress,
        bool userStopInProgress,
        bool modUpdateRestartActive,
        bool modWorkshopDownloadInFlight = false,
        bool backupRestoreInFlight = false,
        bool worldResetInFlight = false,
        bool mapReloadInFlight = false) =>
        steamCmdUpdateInFlight
        || restartInProgress
        || userStopInProgress
        || modUpdateRestartActive
        || modWorkshopDownloadInFlight
        || backupRestoreInFlight
        || worldResetInFlight
        || mapReloadInFlight;
}
