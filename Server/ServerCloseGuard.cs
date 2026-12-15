namespace ZomboidManager;

public enum ServerCloseDecision
{
    Close,
    PromptServerRunning,
    BlockMaintenance
}

/// <summary>
/// Close-button policy. A pending restart or SteamCMD update owns the server process
/// or its files, so a user close must wait instead of letting that work continue after
/// the manager exits.
/// </summary>
public static class ServerCloseGuard
{
    public static ServerCloseDecision Decide(
        bool allowClose,
        bool userClosing,
        bool maintenanceActive,
        bool serverRunning)
    {
        if (allowClose || !userClosing)
            return ServerCloseDecision.Close;

        if (maintenanceActive)
            return ServerCloseDecision.BlockMaintenance;

        return serverRunning
            ? ServerCloseDecision.PromptServerRunning
            : ServerCloseDecision.Close;
    }
}
