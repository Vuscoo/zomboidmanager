namespace ZomboidManager;

/// <summary>
/// Known Discord notification events, default templates, and placeholder substitution.
/// Only the active events are exposed in the Discord Events UI.
/// </summary>
public class DiscordEventSlot
{
    public string EventKey { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;
    public string Template { get; set; } = string.Empty;
}

public sealed class DiscordEventDefinition
{
    public required string EventKey { get; init; }
    public required string DisplayName { get; init; }
    public required string DefaultTemplate { get; init; }
    public required string[] Placeholders { get; init; }
    public required string PlaceholderHelp { get; init; }
    public bool DefaultEnabled { get; init; } = true;
}

public static class DiscordEventCatalog
{
    // Active (UI) events
    public const string PreRestartWarning = "pre_restart_warning";
    public const string ServerRestarting = "server_restarting";
    public const string ServerUpdating = "server_updating";
    public const string ServerCrashed = "server_crashed";
    public const string ServerCrashLoop = "server_crash_loop";
    public const string ServerRestarted = "server_restarted";
    public const string ModsUpdated = "mods_updated";
    public const string PlayerJoined = "player_joined";
    public const string PlayerLeft = "player_left";

    // Legacy keys — kept so old call sites / configs compile; no longer in Definitions.
    public const string RestartRoutineStarted = "restart_routine_started";
    public const string ScheduledRestart = "scheduled_restart";
    public const string ServerShuttingDown = "server_shutting_down";
    public const string CustomHourly = "custom_hourly";

    private static readonly Dictionary<string, string[]> LegacyDefaultTemplates =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [PreRestartWarning] = new[]
            {
                "⏰ **Game Server** – Restart in {minutes} minutes"
            },
            [ServerRestarting] = new[]
            {
                "🔴 **Game Server** – Server restarting",
                "🔴 **Game Server** – Server is restarting",
                "🔴 **Game Server** – Server shutting down"
            },
            [ServerRestarted] = new[]
            {
                "🟢 **Game Server** – Server is back online",
                "▶️ Server restarted"
            },
            [ModsUpdated] = new[]
            {
                "🔔 **Game Server** – Mod Update: {mods}",
                "🔄 Mods updated: {mods}"
            }
        };

    public static readonly DiscordEventDefinition[] Definitions =
    {
        new()
        {
            EventKey = PreRestartWarning,
            DisplayName = "Restart in 5 minutes",
            DefaultTemplate = "⏰ **Game Server** – Restart in 5 minutes",
            Placeholders = new[] { "time", "date", "datetime", "minutes" },
            PlaceholderHelp = "{time}, {date}, {datetime}, {minutes} — Discord only for the 5-minute warning"
        },
        new()
        {
            EventKey = ServerRestarting,
            DisplayName = "Server restarting",
            DefaultTemplate = "🔴 **Game Server** – Server is restarting (takes up to 10 minutes)",
            Placeholders = new[] { "time", "date", "datetime" },
            PlaceholderHelp = "{time}, {date}, {datetime}"
        },
        new()
        {
            EventKey = ServerUpdating,
            DisplayName = "Updating the server",
            DefaultTemplate = "🛠️ **Game Server** – Updating the server",
            Placeholders = new[] { "time", "date", "datetime" },
            PlaceholderHelp = "{time}, {date}, {datetime} — sent when a SteamCMD server update starts"
        },
        new()
        {
            EventKey = ServerCrashed,
            DisplayName = "Server crashed",
            DefaultTemplate = "💥 **Game Server** – Server crashed and is restarting",
            Placeholders = new[] { "time", "date", "datetime" },
            PlaceholderHelp = "{time}, {date}, {datetime} — sent when \"Restart after a crash\" starts the server again"
        },
        new()
        {
            EventKey = ServerCrashLoop,
            DisplayName = "Server keeps crashing",
            DefaultTemplate = "🛑 **Game Server** – Server keeps crashing, automatic restart paused",
            Placeholders = new[] { "time", "date", "datetime" },
            PlaceholderHelp = "{time}, {date}, {datetime} — sent when the crash restart limit is reached"
        },
        new()
        {
            EventKey = ServerRestarted,
            DisplayName = "Server is back online",
            DefaultTemplate = "🟢 **Game Server** – Server is back online",
            Placeholders = new[] { "time", "date", "datetime", "mods" },
            PlaceholderHelp = "{time}, {date}, {datetime}, {mods} — sent after *** SERVER STARTED *** in the server log"
        },
        new()
        {
            EventKey = ModsUpdated,
            DisplayName = "Mods updated",
            DefaultTemplate = "🔔 **Game Server** – Mod Update: {mods}",
            Placeholders = new[] { "time", "date", "datetime", "mods" },
            PlaceholderHelp = "{time}, {date}, {datetime}, {mods} — only sent when Workshop mods changed"
        },
        new()
        {
            EventKey = PlayerJoined,
            DisplayName = "Player joined",
            DefaultTemplate = "👋 **Game Server** – {player} joined ({count} online)",
            Placeholders = new[] { "time", "date", "datetime", "player", "count" },
            PlaceholderHelp = "{time}, {date}, {datetime}, {player}, {count} — needs RCON; checked every 30 seconds",
            DefaultEnabled = false
        },
        new()
        {
            EventKey = PlayerLeft,
            DisplayName = "Player left",
            DefaultTemplate = "🚪 **Game Server** – {player} left ({count} online)",
            Placeholders = new[] { "time", "date", "datetime", "player", "count" },
            PlaceholderHelp = "{time}, {date}, {datetime}, {player}, {count} — needs RCON; checked every 30 seconds",
            DefaultEnabled = false
        }
    };

    public static List<DiscordEventSlot> Normalize(
        IEnumerable<DiscordEventSlot>? slots,
        string? legacyCustomMessage = null)
    {
        _ = legacyCustomMessage;

        var byKey = (slots ?? Enumerable.Empty<DiscordEventSlot>())
            .Where(s => !string.IsNullOrWhiteSpace(s.EventKey))
            .GroupBy(s => s.EventKey.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Last(), StringComparer.OrdinalIgnoreCase);

        var result = new List<DiscordEventSlot>(Definitions.Length);
        foreach (DiscordEventDefinition def in Definitions)
        {
            if (byKey.TryGetValue(def.EventKey, out DiscordEventSlot? existing))
            {
                string template = string.IsNullOrWhiteSpace(existing.Template)
                    ? def.DefaultTemplate
                    : existing.Template;

                if (IsLegacyDefaultTemplate(def.EventKey, template))
                    template = def.DefaultTemplate;

                result.Add(new DiscordEventSlot
                {
                    EventKey = def.EventKey,
                    Enabled = existing.Enabled,
                    Template = template
                });
            }
            else
            {
                result.Add(new DiscordEventSlot
                {
                    EventKey = def.EventKey,
                    Enabled = def.DefaultEnabled,
                    Template = def.DefaultTemplate
                });
            }
        }

        return result;
    }

    private static bool IsLegacyDefaultTemplate(string eventKey, string template)
    {
        if (!LegacyDefaultTemplates.TryGetValue(eventKey, out string[]? legacy))
            return false;

        string trimmed = (template ?? string.Empty).Trim();
        return legacy.Any(old => string.Equals(old, trimmed, StringComparison.Ordinal));
    }

    public static string ApplyTemplate(string template, IReadOnlyDictionary<string, string> placeholders)
    {
        string result = template ?? string.Empty;
        foreach (KeyValuePair<string, string> pair in placeholders)
        {
            result = result.Replace(
                "{" + pair.Key + "}",
                pair.Value ?? string.Empty,
                StringComparison.OrdinalIgnoreCase);
        }

        return result.Trim();
    }

    /// <summary>
    /// Players choose their own names, so a name must not be able to ping the Discord server
    /// or change the formatting of the message.
    /// </summary>
    public static string EscapePlayerName(string name)
    {
        var result = new System.Text.StringBuilder(name.Length);
        foreach (char character in name)
        {
            if (character is '\\' or '*' or '_' or '~' or '`' or '|' or '>' or '<' or '[' or ']' or '#')
                result.Append('\\');
            result.Append(character);
            if (character == '@')
                result.Append('\u200B');
        }

        return result.ToString();
    }

    public static object BuildUiPayload(IEnumerable<DiscordEventSlot>? slots, string? legacyCustomMessage = null)
    {
        List<DiscordEventSlot> normalized = Normalize(slots, legacyCustomMessage);
        return normalized.Select(slot =>
        {
            DiscordEventDefinition def = Definitions.First(d => d.EventKey == slot.EventKey);
            return new
            {
                eventKey = slot.EventKey,
                enabled = slot.Enabled,
                template = slot.Template,
                displayName = def.DisplayName,
                placeholders = def.Placeholders,
                placeholderHelp = def.PlaceholderHelp,
                defaultTemplate = def.DefaultTemplate
            };
        }).ToList();
    }
}
