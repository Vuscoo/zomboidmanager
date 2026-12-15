using System.Globalization;

namespace ZomboidManager;

public class ScheduleManager
{
    public const int MaxCustomTimes = 20;

    /// <summary>Longest gap between two ticks that is made up for, e.g. while the window was blocked.</summary>
    private static readonly TimeSpan MaxCatchUp = TimeSpan.FromMinutes(3);

    private readonly HashSet<int> _selectedHours = new();
    private readonly List<(TimeSpan Time, HashSet<int> Days)> _customTimes = new();
    private bool _announce10Min;
    private bool _announce5Min;
    private bool _active;
    private DateTime? _lastMinute;

    /// <summary>Fired with the scheduled time as HH:mm.</summary>
    public event Action<string>? RestartTriggered;
    /// <summary>Fired with minutes-before (10 or 5) when a pre-restart announcement should be sent.</summary>
    public event Action<int>? WarningAnnouncementTriggered;
    public event Action<string>? LogMessage;

    public bool IsRunning => _active;

    public void UpdateSelectedHours(IEnumerable<int> hours)
    {
        _selectedHours.Clear();
        foreach (int hour in hours)
        {
            if (hour is >= 0 and <= 23)
                _selectedHours.Add(hour);
        }
    }

    public void UpdateCustomTimes(IEnumerable<RestartTimeSlot>? slots)
    {
        _customTimes.Clear();
        foreach (RestartTimeSlot slot in NormalizeCustomTimes(slots))
        {
            if (!TryParseTime(slot.Time, out TimeSpan time))
                continue;
            IEnumerable<int> days = slot.Days.Count == 0 ? Enumerable.Range(0, 7) : slot.Days;
            _customTimes.Add((time, days.ToHashSet()));
        }
    }

    /// <summary>Drops invalid times, merges duplicates, and sorts. No days means every day.</summary>
    public static List<RestartTimeSlot> NormalizeCustomTimes(IEnumerable<RestartTimeSlot>? slots)
    {
        var result = new SortedDictionary<TimeSpan, HashSet<int>>();
        foreach (RestartTimeSlot? slot in slots ?? Enumerable.Empty<RestartTimeSlot>())
        {
            if (slot is null || !TryParseTime(slot.Time, out TimeSpan time))
                continue;

            List<int> days = (slot.Days ?? new List<int>()).Where(day => day is >= 0 and <= 6).ToList();
            if (days.Count == 0)
                days = Enumerable.Range(0, 7).ToList();
            if (result.TryGetValue(time, out HashSet<int>? existing))
                existing.UnionWith(days);
            else if (result.Count < MaxCustomTimes)
                result[time] = days.ToHashSet();
        }

        return result.Select(entry => new RestartTimeSlot
        {
            Time = entry.Key.ToString(@"hh\:mm", CultureInfo.InvariantCulture),
            Days = entry.Value.Count == 7 ? new List<int>() : entry.Value.Order().ToList()
        }).ToList();
    }

    public void UpdateWarningSettings(bool announce10Min, bool announce5Min)
    {
        _announce10Min = announce10Min;
        _announce5Min = announce5Min;
    }

    public void Start()
    {
        _active = true;
        _lastMinute = null;
        LogMessage?.Invoke("scheduler.started");
    }

    public void Stop()
    {
        _active = false;
        LogMessage?.Invoke("scheduler.stopped");
    }

    /// <summary>The next scheduled restart after <paramref name="now"/>, or null without any time.</summary>
    public DateTime? GetNextRestart(DateTime now)
    {
        for (int offset = 0; offset <= 7; offset++)
        {
            DateTime day = now.Date.AddDays(offset);
            DateTime? next = _selectedHours
                .Select(hour => day.AddHours(hour))
                .Concat(_customTimes
                    .Where(slot => slot.Days.Contains((int)day.DayOfWeek))
                    .Select(slot => day + slot.Time))
                .Where(candidate => candidate > now)
                .Select(candidate => (DateTime?)candidate)
                .Min();
            if (next is not null)
                return next;
        }

        return null;
    }

    /// <summary>Invoked by <see cref="SchedulerHeartbeat"/>; no-op while the restart scheduler is off.</summary>
    public void Tick() => Tick(DateTime.Now);

    internal void Tick(DateTime now)
    {
        if (!_active)
            return;

        DateTime minute = now.Date.AddHours(now.Hour).AddMinutes(now.Minute);
        if (_lastMinute == minute)
            return;

        // Handle every minute once. A short gap is made up for; after sleep or a clock change
        // only the current minute counts, so old restarts are not fired late.
        DateTime from = _lastMinute is { } last && minute > last && minute - last <= MaxCatchUp
            ? last.AddMinutes(1)
            : minute;
        _lastMinute = minute;

        for (DateTime current = from; current <= minute; current = current.AddMinutes(1))
            ProcessMinute(current);
    }

    private void ProcessMinute(DateTime minute)
    {
        if (_announce10Min)
            AnnounceIfDue(minute, 10);
        if (_announce5Min)
            AnnounceIfDue(minute, 5);

        if (!IsDue(minute))
            return;

        string time = minute.ToString("HH:mm", CultureInfo.InvariantCulture);
        RestartTriggered?.Invoke(time);
        LogMessage?.Invoke($"scheduler.restartHour|{time}");
    }

    private void AnnounceIfDue(DateTime minute, int minutesBefore)
    {
        DateTime target = minute.AddMinutes(minutesBefore);
        if (!IsDue(target))
            return;

        WarningAnnouncementTriggered?.Invoke(minutesBefore);
        LogMessage?.Invoke(
            $"scheduler.preAnnounce|{minutesBefore}|{target.ToString("HH:mm", CultureInfo.InvariantCulture)}");
    }

    private bool IsDue(DateTime minute) =>
        (minute.Minute == 0 && _selectedHours.Contains(minute.Hour))
        || _customTimes.Any(slot =>
            slot.Time == minute.TimeOfDay && slot.Days.Contains((int)minute.DayOfWeek));

    private static bool TryParseTime(string? value, out TimeSpan time) =>
        TimeSpan.TryParseExact(
            value?.Trim(),
            new[] { @"hh\:mm", @"h\:mm" },
            CultureInfo.InvariantCulture,
            out time);
}
