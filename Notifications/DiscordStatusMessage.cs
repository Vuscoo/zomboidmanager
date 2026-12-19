using Vusco.Library;

namespace ZomboidManager;

/// <param name="State">online, starting, unverified or offline.</param>
/// <param name="Players">Null when the player count is unknown.</param>
public sealed record DiscordStatusInfo(
    string ServerName,
    string State,
    int? Players,
    int MaxPlayers,
    DateTime? NextRestart);

/// <summary>Content of the one Discord message that always shows the current server status.</summary>
public static class DiscordStatusMessage
{
    // Discord expects 0xRRGGBB without the alpha channel.
    private static readonly int Green = VuscoColors.DiscordGreen.ToArgb() & 0xFFFFFF;
    private static readonly int Yellow = VuscoColors.DiscordYellow.ToArgb() & 0xFFFFFF;
    private static readonly int Red = VuscoColors.DiscordRed.ToArgb() & 0xFFFFFF;

    public static object BuildPayload(DiscordStatusInfo info, string language, DateTime now)
    {
        string Ui(string key) => AppLocalizer.Get(language, key);

        string title = info.ServerName.Trim();
        if (title.Length == 0)
            title = "Project Zomboid";
        bool online = info.State == "online";
        string players = online && info.Players is { } count
            ? info.MaxPlayers > 0 ? $"{count} / {info.MaxPlayers}" : count.ToString()
            : "–";

        return new
        {
            embeds = new[]
            {
                new
                {
                    title = title.Length > 200 ? title[..200] : title,
                    color = online ? Green : info.State == "offline" ? Red : Yellow,
                    description = AppLocalizer.Format(language, "discordStatus.updated", Relative(now)),
                    fields = new[]
                    {
                        new { name = Ui("discordStatus.state"), value = Ui("discordStatus." + info.State), inline = true },
                        new { name = Ui("discordStatus.players"), value = players, inline = true },
                        new
                        {
                            name = Ui("discordStatus.nextRestart"),
                            value = info.NextRestart is { } next ? Relative(next) : "–",
                            inline = true
                        }
                    }
                }
            },
            // The server name is free text and must never ping anyone.
            allowed_mentions = new { parse = Array.Empty<string>() }
        };
    }

    /// <summary>Discord shows this in the reader's own time zone and keeps it current.</summary>
    private static string Relative(DateTime local) =>
        $"<t:{new DateTimeOffset(local).ToUnixTimeSeconds()}:R>";
}
