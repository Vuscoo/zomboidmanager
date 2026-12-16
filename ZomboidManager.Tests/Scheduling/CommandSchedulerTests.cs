namespace ZomboidManager.Tests;

public class CommandSchedulerTests
{
    // A Tuesday.
    private static readonly DateTime Noon = new(2026, 12, 1, 12, 0, 0);

    private static CommandScheduler With(params ScheduledCommand[] commands)
    {
        var scheduler = new CommandScheduler();
        scheduler.Update(commands);
        return scheduler;
    }

    [Fact]
    public void FixedTime_RunsOncePerDay()
    {
        CommandScheduler scheduler = With(new ScheduledCommand { Time = "12:00", Command = "save" });

        Assert.Empty(scheduler.Tick(Noon.AddSeconds(-20), true));
        Assert.Equal(["save"], scheduler.Tick(Noon.AddSeconds(10), true));
        Assert.Empty(scheduler.Tick(Noon.AddSeconds(40), true));
        Assert.Empty(scheduler.Tick(Noon.AddMinutes(1), true));
        Assert.Empty(scheduler.Tick(Noon.AddDays(1).AddMinutes(-1), true));
        Assert.Equal(["save"], scheduler.Tick(Noon.AddDays(1), true));
    }

    [Fact]
    public void FixedTime_IsCaughtUpAfterAShortPause_ButNotAfterALongOne()
    {
        CommandScheduler scheduler = With(new ScheduledCommand { Time = "12:00", Command = "save" });

        scheduler.Tick(Noon.AddMinutes(-1), true);
        Assert.Equal(["save"], scheduler.Tick(Noon.AddMinutes(1), true));
        scheduler.Tick(Noon.AddDays(1).AddMinutes(-1), true);
        Assert.Empty(scheduler.Tick(Noon.AddDays(1).AddHours(2), true));
    }

    [Fact]
    public void FixedTime_FollowsWeekdaysAndSkipsWhileOffline()
    {
        CommandScheduler scheduler = With(
            new ScheduledCommand { Time = "12:00", Days = [(int)DayOfWeek.Tuesday], Command = "tuesday" },
            new ScheduledCommand { Time = "12:00", Days = [(int)DayOfWeek.Monday], Command = "monday" },
            new ScheduledCommand { Time = "12:01", Command = "offline" },
            new ScheduledCommand { Time = "12:00", Enabled = false, Command = "disabled" });

        Assert.Equal(["tuesday"], scheduler.Tick(Noon, true));
        Assert.Empty(scheduler.Tick(Noon.AddMinutes(1), false));
        Assert.Empty(scheduler.Tick(Noon.AddMinutes(2), true));
    }

    [Fact]
    public void Interval_CountsFromTheServerStart()
    {
        CommandScheduler scheduler = With(
            new ScheduledCommand { Trigger = CommandTriggers.Interval, IntervalMinutes = 30, Command = "tip" });

        Assert.Empty(scheduler.Tick(Noon, true));
        Assert.Empty(scheduler.Tick(Noon.AddMinutes(29), true));
        Assert.Equal(["tip"], scheduler.Tick(Noon.AddMinutes(30), true));
        Assert.Empty(scheduler.Tick(Noon.AddMinutes(31), true));
        scheduler.Tick(Noon.AddMinutes(32), false);
        Assert.Empty(scheduler.Tick(Noon.AddMinutes(61), true));
        Assert.Equal(["tip"], scheduler.Tick(Noon.AddMinutes(91), true));
    }

    [Fact]
    public void JoinCommand_FillsPlaceholders_AndANameCannotBreakOut()
    {
        CommandScheduler scheduler = With(
            new ScheduledCommand { Trigger = CommandTriggers.PlayerJoined, Command = "servermsg \"Hi {player} ({count})\"" },
            new ScheduledCommand { Trigger = CommandTriggers.ServerOnline, Command = "save" });

        Assert.Equal(["servermsg \"Hi Anna quit (3)\""], scheduler.GetJoinCommands("Anna\"\n quit", 3));
        Assert.Equal(["save"], scheduler.GetServerOnlineCommands());
    }

    [Fact]
    public void Normalize_RepairsValuesAndDropsEmptyRows()
    {
        List<ScheduledCommand> commands = CommandScheduler.Normalize(
        [
            new ScheduledCommand { Command = "  " },
            new ScheduledCommand { Trigger = "x", Time = "x", Days = [6, 9, 6, -1, 0], IntervalMinutes = 0, Command = " /save\r\nquit " },
            new ScheduledCommand { Time = "7:05", Command = "a" }
        ]);

        Assert.Equal(2, commands.Count);
        Assert.Equal((CommandTriggers.Time, "12:00", 1, "save quit"),
            (commands[0].Trigger, commands[0].Time, commands[0].IntervalMinutes, commands[0].Command));
        Assert.Equal([0, 6], commands[0].Days);
        Assert.Equal("07:05", commands[1].Time);
        Assert.Empty(CommandScheduler.Normalize(null));
        Assert.Equal(
            CommandScheduler.MaxCommands,
            CommandScheduler.Normalize(Enumerable.Repeat(new ScheduledCommand { Command = "a" }, 50)).Count);
    }
}
