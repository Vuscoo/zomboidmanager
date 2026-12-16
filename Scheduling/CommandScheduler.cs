using System.Globalization;

namespace ZomboidManager;

public static class CommandTriggers
{
    public const string Time = "time";
    public const string Interval = "interval";
    public const string ServerOnline = "online";
    public const string PlayerJoined = "join";
}

/// <summary>Decides when saved RCON commands are due. Nothing is made up for while the server was offline.</summary>
public sealed class CommandScheduler
{
    public const int MaxCommands = 20;
    public const int MaxCommandLength = 500;
    public const int MaxIntervalMinutes = 24 * 60;

    /// <summary>Longest gap between two ticks that is made up for, e.g. while the window was blocked.</summary>
    private static readonly TimeSpan MaxCatchUp = TimeSpan.FromMinutes(3);

    private readonly Dictionary<ScheduledCommand, DateTime> _nextInterval = new(ReferenceEqualityComparer.Instance);
    private List<ScheduledCommand> _commands = [];
    private DateTime? _lastMinute;

    public void Update(IEnumerable<ScheduledCommand> commands)
    {
        _commands = commands.ToList();
        _nextInterval.Clear();
    }

    /// <summary>Drops rows without a usable command and puts every value into its valid range.</summary>
    public static List<ScheduledCommand> Normalize(IEnumerable<ScheduledCommand>? commands) =>
        (commands ?? [])
            .Select(command => new ScheduledCommand
            {
                Enabled = command.Enabled,
                Trigger = command.Trigger is CommandTriggers.Interval
                    or CommandTriggers.ServerOnline
                    or CommandTriggers.PlayerJoined
                        ? command.Trigger
                        : CommandTriggers.Time,
                Time = TimeOnly.TryParse(command.Time, CultureInfo.InvariantCulture, out TimeOnly time) ? time.ToString("HH:mm", CultureInfo.InvariantCulture) : "12:00",
                Days = (command.Days ?? []).Where(day => day is >= 0 and <= 6).Distinct().Order().ToList(),
                IntervalMinutes = Math.Clamp(command.IntervalMinutes, 1, MaxIntervalMinutes),
                Command = CleanCommand(command.Command)
            })
            .Where(command => command.Command.Length > 0)
            .Take(MaxCommands)
            .ToList();

    /// <returns>The commands for fixed times and intervals that are due now.</returns>
    public IReadOnlyList<string> Tick(DateTime now, bool serverOnline)
    {
        DateTime minute = now.Date.AddHours(now.Hour).AddMinutes(now.Minute);
        DateTime from = _lastMinute is { } last && minute >= last && minute - last <= MaxCatchUp
            ? last.AddMinutes(1)
            : minute;
        _lastMinute = minute;
        if (!serverOnline)
        {
            _nextInterval.Clear();
            return [];
        }

        var due = new List<string>();
        foreach (ScheduledCommand command in _commands.Where(command => command.Enabled))
        {
            if (command.Trigger == CommandTriggers.Time)
            {
                for (DateTime current = from; current <= minute; current = current.AddMinutes(1))
                {
                    if (current.ToString("HH:mm", CultureInfo.InvariantCulture) == command.Time
                        && (command.Days.Count == 0 || command.Days.Contains((int)current.DayOfWeek)))
                    {
                        due.Add(command.Command);
                    }
                }
            }
            else if (command.Trigger == CommandTriggers.Interval)
            {
                if (!_nextInterval.TryGetValue(command, out DateTime next))
                {
                    _nextInterval[command] = now.AddMinutes(command.IntervalMinutes);
                }
                else if (now >= next)
                {
                    due.Add(command.Command);
                    _nextInterval[command] = now.AddMinutes(command.IntervalMinutes);
                }
            }
        }

        return due;
    }

    public IReadOnlyList<string> GetServerOnlineCommands() => GetByTrigger(CommandTriggers.ServerOnline);

    /// <summary>Replaces {player} and {count}. Names cannot leave a quoted argument or add a second command.</summary>
    public IReadOnlyList<string> GetJoinCommands(string player, int onlineCount) =>
        GetByTrigger(CommandTriggers.PlayerJoined)
            .Select(command => command
                .Replace("{count}", onlineCount.ToString(), StringComparison.OrdinalIgnoreCase)
                .Replace("{player}", PlayerActionCommand.Token(player), StringComparison.OrdinalIgnoreCase))
            .ToList();

    /// <summary>One line without the slash of the in-game chat.</summary>
    public static string CleanCommand(string? command)
    {
        string text = string.Join(' ', (command ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            .Trim()
            .TrimStart('/');
        return text.Length > MaxCommandLength ? text[..MaxCommandLength] : text;
    }

    private List<string> GetByTrigger(string trigger) => _commands
        .Where(command => command.Enabled && command.Trigger == trigger)
        .Select(command => command.Command)
        .ToList();
}
