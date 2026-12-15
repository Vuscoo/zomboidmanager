namespace ZomboidManager.Tests;

public class ServerStartGuardTests
{
    [Theory]
    [InlineData(ServerBootState.Offline, false, false)]
    [InlineData(ServerBootState.Offline, true, true)]
    [InlineData(ServerBootState.Starting, false, true)]
    [InlineData(ServerBootState.Online, false, true)]
    [InlineData(ServerBootState.Unverified, false, true)]
    public void ShouldBlockStart_FollowsMonitorState(
        ServerBootState state,
        bool javaRunning,
        bool expected)
    {
        Assert.Equal(expected, ServerStartGuard.ShouldBlockStart(state, javaRunning));
    }
}
