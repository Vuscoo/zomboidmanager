namespace ZomboidManager.Tests.Scheduling;

public sealed class BroadcastManagerTests
{
    [Fact]
    public void FailedMessageIsRetriedAfterAMinuteAndReportedOnce()
    {
        var manager = new BroadcastManager();
        manager.UpdateSlots(new[]
        {
            new BroadcastMessageSlot
            {
                Enabled = true,
                Message = "Hi",
                Mode = "oneTime",
                ScheduledTime = "2026-01-01T12:00"
            }
        });
        int due = 0;
        manager.BroadcastDue += (_, _) => due++;
        var now = new DateTime(2026, 1, 1, 12, 0, 0);

        manager.Tick(now.AddSeconds(-5));
        Assert.Equal(0, due);

        manager.Tick(now);
        Assert.Equal(1, due);
        Assert.True(manager.MarkFailed(0, now));

        manager.Tick(now.AddSeconds(55));
        Assert.Equal(1, due);

        manager.Tick(now.AddSeconds(60));
        Assert.Equal(2, due);
        Assert.False(manager.MarkFailed(0, now.AddSeconds(60)));

        manager.Tick(now.AddSeconds(120));
        manager.MarkSent(0);
        manager.Tick(now.AddSeconds(300));
        Assert.Equal(3, due);
    }
}
