namespace ZomboidManager.Tests;

public class PlayerPresenceTrackerTests
{
    [Fact]
    public void Update_ReportsChangesAfterTheBaseline()
    {
        var tracker = new PlayerPresenceTracker();

        var (joined, left) = tracker.Update(["Anna", "Ben"]);
        Assert.Empty(joined);
        Assert.Empty(left);

        (joined, left) = tracker.Update(["anna", "Cara"]);
        Assert.Equal(["Cara"], joined);
        Assert.Equal(["Ben"], left);
    }

    [Fact]
    public void Reset_DoesNotReportEveryoneAsLeftOrJoined()
    {
        var tracker = new PlayerPresenceTracker();
        tracker.Update(["Anna"]);
        tracker.Reset();

        var (joined, left) = tracker.Update(["Ben"]);
        Assert.Empty(joined);
        Assert.Empty(left);
    }
}
