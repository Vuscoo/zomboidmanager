namespace ZomboidManager.Tests;

public class ModUpdateCommitPolicyTests
{
    [Theory]
    [InlineData(true, true, true, true)]
    [InlineData(false, true, true, false)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    public void ShouldDefer_OnlyWhenAutoRestartIsBlockedByMaintenance(
        bool hasUpdates,
        bool autoRestartEnabled,
        bool maintenanceActive,
        bool expected)
    {
        Assert.Equal(
            expected,
            ModUpdateCommitPolicy.ShouldDefer(
                hasUpdates,
                autoRestartEnabled,
                maintenanceActive));
    }

    [Theory]
    [InlineData(ServerBootState.Online, true, true)]
    [InlineData(ServerBootState.Starting, true, true)]
    [InlineData(ServerBootState.Unverified, true, true)]
    [InlineData(ServerBootState.Offline, true, false)]
    [InlineData(ServerBootState.Offline, false, false)]
    [InlineData(ServerBootState.Online, false, false)]
    public void CanStartAutoRestart_RequiresARunningServerAndRcon(
        ServerBootState state,
        bool rconConfigured,
        bool expected)
    {
        Assert.Equal(
            expected,
            ModUpdateCommitPolicy.CanStartAutoRestart(state, rconConfigured));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void RequiresNewLaunch_DefaultsToTrueWhenNotOverridden(
        bool? overrideValue,
        bool expected)
    {
        Assert.Equal(expected, ModUpdateCommitPolicy.RequiresNewLaunch(overrideValue));
    }

    [Theory]
    [InlineData(null, "A", true)]
    [InlineData("A", "A", false)]
    [InlineData("A", "B", true)]
    public void ShouldAnnouncePendingUpdate_OnlyForANewModSet(
        string? lastNotifiedMods,
        string currentMods,
        bool expected)
    {
        Assert.Equal(
            expected,
            ModUpdateCommitPolicy.ShouldAnnouncePendingUpdate(
                lastNotifiedMods,
                currentMods));
    }

    [Theory]
    [InlineData(ServerBootState.Online, 5, 5, false, true, true)]
    [InlineData(ServerBootState.Unverified, 5, 5, false, true, true)]
    [InlineData(ServerBootState.Online, 5, 5, true, true, false)]
    [InlineData(ServerBootState.Online, 6, 5, true, true, true)]
    [InlineData(ServerBootState.Online, 6, 5, false, true, true)]
    [InlineData(ServerBootState.Starting, 5, 5, false, true, false)]
    [InlineData(ServerBootState.Offline, 5, 5, false, true, false)]
    [InlineData(ServerBootState.Online, 0, 0, false, true, false)]
    [InlineData(ServerBootState.Online, 5, 5, false, false, false)]
    [InlineData(ServerBootState.Online, 6, 5, true, false, false)]
    public void ShouldCommitDeferred_OnlyWhenTheManagedLaunchThatLoadedModsIsReady(
        ServerBootState state,
        long launchId,
        long deferredLaunchId,
        bool requiresNewLaunch,
        bool isManagedLaunch,
        bool expected)
    {
        Assert.Equal(
            expected,
            ModUpdateCommitPolicy.ShouldCommitDeferred(
                state,
                launchId,
                deferredLaunchId,
                requiresNewLaunch,
                isManagedLaunch));
    }
}
