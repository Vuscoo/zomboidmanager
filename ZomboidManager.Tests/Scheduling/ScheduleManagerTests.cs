namespace ZomboidManager.Tests;

public class ScheduleManagerTests
{
    // 2026-12-15 is a Tuesday (DayOfWeek 2).
    private static readonly DateTime Tuesday = new(2026, 12, 15);

    private static (ScheduleManager Manager, List<string> Events) Create(
        int[]? hours = null, params RestartTimeSlot[] times)
    {
        var manager = new ScheduleManager();
        var events = new List<string>();
        manager.RestartTriggered += time => events.Add("restart " + time);
        manager.WarningAnnouncementTriggered += minutes => events.Add("warn " + minutes);
        manager.UpdateSelectedHours(hours ?? []);
        manager.UpdateCustomTimes(times);
        manager.Start();
        return (manager, events);
    }

    private static RestartTimeSlot At(string time, params int[] days) => new() { Time = time, Days = days.ToList() };

    private static void Run(ScheduleManager manager, DateTime from, DateTime to)
    {
        for (DateTime now = from; now <= to; now = now.AddSeconds(5))
            manager.Tick(now);
    }

    [Fact]
    public void HoursAndCustomTimes_FireOncePerMinute_WithWarnings()
    {
        (ScheduleManager manager, List<string> events) = Create([4], At("04:30"));
        manager.UpdateWarningSettings(announce10Min: true, announce5Min: true);

        Run(manager, Tuesday.AddHours(3.5), Tuesday.AddHours(5));

        Assert.Equal(
            ["warn 10", "warn 5", "restart 04:00", "warn 10", "warn 5", "restart 04:30"],
            events);
    }

    [Fact]
    public void Days_AreRespected_AlsoForWarningsAcrossMidnight()
    {
        (ScheduleManager manager, List<string> events) = Create(null, At("00:03", 3));
        manager.UpdateWarningSettings(announce10Min: false, announce5Min: true);

        Run(manager, Tuesday, Tuesday.AddMinutes(10));
        Assert.Empty(events);

        Run(manager, Tuesday.AddHours(23.9), Tuesday.AddDays(1).AddMinutes(10));
        Assert.Equal(["warn 5", "restart 00:03"], events);
    }

    [Fact]
    public void ShortGap_IsCaughtUp_ButSleepIsNot()
    {
        (ScheduleManager manager, List<string> events) = Create(null, At("04:30"), At("06:00"));

        manager.Tick(Tuesday.AddHours(4).AddMinutes(29));
        manager.Tick(Tuesday.AddHours(4).AddMinutes(31));
        manager.Tick(Tuesday.AddHours(8));

        Assert.Equal(["restart 04:30"], events);
    }

    [Fact]
    public void SameTimeAsHourAndCustomSlot_RestartsOnce()
    {
        (ScheduleManager manager, List<string> events) = Create([4], At("04:00"));

        Run(manager, Tuesday.AddHours(3.9), Tuesday.AddHours(4.1));

        Assert.Single(events);
    }

    [Fact]
    public void GetNextRestart_FindsTheNearestTime()
    {
        (ScheduleManager manager, _) = Create([6], At("04:30", 4));

        Assert.Equal(Tuesday.AddHours(6), manager.GetNextRestart(Tuesday.AddHours(5)));
        Assert.Equal(Tuesday.AddDays(1).AddHours(6), manager.GetNextRestart(Tuesday.AddHours(6)));
        Assert.Equal(Tuesday.AddDays(2).AddHours(4.5), manager.GetNextRestart(Tuesday.AddDays(1).AddHours(7)));
        Assert.Null(Create().Manager.GetNextRestart(Tuesday));

        // Only once a week, asked right after it ran.
        Assert.Equal(
            Tuesday.AddDays(7).AddHours(5),
            Create(null, At("05:00", 2)).Manager.GetNextRestart(Tuesday.AddHours(5)));
    }

    [Fact]
    public void Normalize_DropsInvalidTimes_AndMergesDuplicates()
    {
        List<RestartTimeSlot> slots = ScheduleManager.NormalizeCustomTimes(
        [
            At("25:00"), At("abc"), At(""), null!,
            At("18:15", 1, 9), At("4:30", 0, 1, 2, 3, 4, 5, 6), At("18:15", 5), new RestartTimeSlot { Time = "07:00", Days = null! }
        ]);

        Assert.Equal(["04:30:", "07:00:", "18:15:1,5"], slots.Select(s => $"{s.Time}:{string.Join(",", s.Days)}"));
        Assert.Empty(ScheduleManager.NormalizeCustomTimes(null));
    }
}
