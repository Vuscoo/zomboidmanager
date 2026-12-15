namespace ZomboidManager;

/// <summary>
/// Start-button policy. A dead Java process must not block a new start just because
/// an old cmd.exe launcher is still alive; StartServer cleans that launcher itself.
/// </summary>
public static class ServerStartGuard
{
    public static bool ShouldBlockStart(ServerBootState state, bool javaRunning) =>
        javaRunning
        || state is ServerBootState.Starting
            or ServerBootState.Online
            or ServerBootState.Unverified;
}
