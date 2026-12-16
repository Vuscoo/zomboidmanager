using System.Text.RegularExpressions;

namespace ZomboidManager;

public sealed record PlayerActionRequest
{
    public string Action { get; init; } = "";
    public string Player { get; init; } = "";
    public string Reason { get; init; } = "";
    public string Level { get; init; } = "";
    public string Password { get; init; } = "";
    public string Message { get; init; } = "";
    public string SteamId { get; init; } = "";
    public string ItemId { get; init; } = "";
    public string Quantity { get; init; } = "";
    public string Skill { get; init; } = "";
    public string XpAmount { get; init; } = "";
    public string TargetPlayer { get; init; } = "";
    public string Flag { get; init; } = "";
    /// <summary>Length of a temporary ban; 0 bans permanently. Only the manager knows about it.</summary>
    public int BanMinutes { get; init; }
}

/// <summary>
/// Builds the RCON command for a Player Management action. Returns an empty string
/// when the action is unknown or a required field is missing or invalid.
/// Argument shapes follow the game's own command classes (zombie.commands.serverCommands):
/// banuser takes a name plus optional -ip / -r "reason", banid a SteamID only,
/// setaccesslevel a name plus a \w+ level, and addxp a name plus one Perk=amount token.
/// </summary>
public static class PlayerActionCommand
{
    public static readonly IReadOnlyList<string> AccessLevels =
        ["admin", "moderator", "overseer", "gm", "observer", "none"];

    private static readonly Regex SteamIdRegex = new(@"^[0-9]{17}$", RegexOptions.Compiled);
    private static readonly Regex PerkIdRegex = new(@"^[A-Za-z][A-Za-z0-9_]*$", RegexOptions.Compiled);
    private static readonly Regex ItemIdRegex = new(@"^[A-Za-z0-9_.\-]+$", RegexOptions.Compiled);

    /// <summary>Actions after which the player list and whitelist should be reloaded.</summary>
    public static bool RefreshesPlayerData(string action) =>
        Normalize(action) is "kick" or "ban" or "banid" or "unban" or "unbanid"
            or "setaccess" or "whitelist_add" or "whitelist_remove";

    public static string Build(PlayerActionRequest request)
    {
        string player = Token(request.Player);
        string reason = Token(request.Reason);
        string target = Token(request.TargetPlayer);
        string message = Token(request.Message);
        string password = Token(request.Password);
        string steamId = (request.SteamId ?? "").Trim();
        string flag = request.Flag is "-false" ? "-false" : "-true";

        return Normalize(request.Action) switch
        {
            "kick" when player.Length > 0 =>
                reason.Length == 0
                    ? $"kickuser \"{player}\""
                    : $"kickuser \"{player}\" -r \"{reason}\"",
            "ban" when player.Length > 0 =>
                reason.Length == 0
                    ? $"banuser \"{player}\""
                    : $"banuser \"{player}\" -r \"{reason}\"",
            "banid" when SteamIdRegex.IsMatch(steamId) => $"banid {steamId}",
            "unban" when player.Length > 0 => $"unbanuser \"{player}\"",
            "unbanid" when SteamIdRegex.IsMatch(steamId) => $"unbanid {steamId}",
            "setaccess" when player.Length > 0 && NormalizeLevel(request.Level) is { } level =>
                $"setaccesslevel \"{player}\" {level}",
            "godmode" when player.Length > 0 => $"godmodeplayer \"{player}\" {flag}",
            "invisible" when player.Length > 0 => $"invisibleplayer \"{player}\" {flag}",
            "teleport_to" when player.Length > 0 && target.Length > 0 =>
                $"teleportplayer \"{player}\" \"{target}\"",
            "additem" when player.Length > 0
                           && ItemId(request.ItemId) is { } item
                           && ItemQuantity(request.Quantity) is { } quantity =>
                $"additem \"{player}\" \"{item}\" {quantity}",
            "addxp" when player.Length > 0
                         && PerkId(request.Skill) is { } perk
                         && PositiveInt(request.XpAmount) is { } xp =>
                $"addxp \"{player}\" {perk}={xp}",
            // A password is never altered: one that would need quotes stripped is refused instead.
            "whitelist_add" when player.Length > 0 && password.Length > 0 && password == (request.Password ?? "").Trim() =>
                $"adduser \"{player}\" \"{password}\"",
            "whitelist_remove" when player.Length > 0 => $"removeuserfromwhitelist \"{player}\"",
            // The game has no private RCON message, so a warning is shown in the chat.
            "warn" when player.Length > 0 && reason.Length > 0 && message.Length > 0 => $"servermsg \"{message}\"",
            "servermsg" when message.Length > 0 => $"servermsg \"{message}\"",
            _ => string.Empty
        };
    }

    /// <summary>The server answers a command for a player it does not know with a normal text.</summary>
    public static bool IsUnknownPlayer(string? response) =>
        response is not null
        && (response.Contains("doesn't exist", StringComparison.OrdinalIgnoreCase)
            || response.Contains("does not exist", StringComparison.OrdinalIgnoreCase));

    /// <summary>Hides the password of an adduser command before it is shown or logged.</summary>
    public static string MaskSecrets(string command)
    {
        if (!command.StartsWith("adduser ", StringComparison.OrdinalIgnoreCase))
            return command;
        int lastOpen = command.LastIndexOf(" \"", StringComparison.Ordinal);
        return lastOpen > "adduser ".Length ? command[..lastOpen] + " \"***\"" : command;
    }

    /// <summary>Strips characters that would break out of a quoted RCON argument.</summary>
    public static string Token(string? value) =>
        (value ?? "").Replace("\"", "").Replace("\r", "").Replace("\n", "").Trim();

    private static string Normalize(string? action) => (action ?? "").Trim().ToLowerInvariant();

    private static string? NormalizeLevel(string? level)
    {
        string value = (level ?? "").Trim().ToLowerInvariant();
        return AccessLevels.Contains(value) ? value : null;
    }

    private static string? PerkId(string? skill)
    {
        string value = (skill ?? "").Trim();
        // Older UI builds sent "Perks.Strength"; the addxp command expects the bare perk ID.
        if (value.StartsWith("Perks.", StringComparison.OrdinalIgnoreCase))
            value = value["Perks.".Length..];
        return PerkIdRegex.IsMatch(value) ? value : null;
    }

    private static string? ItemId(string? itemId)
    {
        string value = (itemId ?? "").Trim();
        return ItemIdRegex.IsMatch(value) ? value : null;
    }

    /// <summary>An empty quantity means one item; anything else must be a positive whole number.</summary>
    private static int? ItemQuantity(string? value) =>
        string.IsNullOrWhiteSpace(value) ? 1 : PositiveInt(value);

    private static int? PositiveInt(string? value) =>
        int.TryParse((value ?? "").Trim(), out int parsed) && parsed > 0 ? parsed : null;
}
