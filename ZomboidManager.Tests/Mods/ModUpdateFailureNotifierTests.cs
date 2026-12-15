namespace ZomboidManager.Tests;

public class ModUpdateFailureNotifierTests
{
    [Fact]
    public void ShouldNotify_SuppressesRepeatedFailures()
    {
        var notifier = new ModUpdateFailureNotifier();

        Assert.True(notifier.ShouldNotify("RCON unavailable"));
        Assert.False(notifier.ShouldNotify("RCON unavailable"));
        Assert.True(notifier.ShouldNotify("Server is offline"));
    }

    [Fact]
    public void Reset_AllowsTheSameFailureAgain()
    {
        var notifier = new ModUpdateFailureNotifier();
        Assert.True(notifier.ShouldNotify("RCON unavailable"));

        notifier.Reset();

        Assert.True(notifier.ShouldNotify("RCON unavailable"));
    }
}
