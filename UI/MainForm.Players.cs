using System.Text.Json;

namespace ZomboidManager;

/// <summary>Player history, notes, punishments, and temporary bans.</summary>
public partial class MainForm
{
    private readonly PlayerPresenceTracker _playerPresence = new();
    private readonly PlayerHistoryStore _playerHistory = new();
    private const int MaxBanMinutes = 365 * 24 * 60;
    private bool _playerCheckInFlight;

    /// <summary>Asks the server who is online and runs everything that depends on it.</summary>
    private async Task CheckPlayersAsync()
    {
        if (_playerCheckInFlight)
            return;

        if (!IsRconConfigured() || _serverBootMonitor.Snapshot.State != ServerBootState.Online)
        {
            _playerPresence.Reset();
            _ = SyncDiscordStatusAsync();
            return;
        }

        _playerCheckInFlight = true;
        try
        {
            string response = await SendRconAsync("players", TimeSpan.FromSeconds(5));

            // Anything else is an error or a cut-off answer and says nothing about who is online.
            if (response.Contains("Players connected", StringComparison.OrdinalIgnoreCase))
            {
                List<string> online = PlayerListParser.Parse(response).Select(player => player.Name).ToList();
                (IReadOnlyList<string> joined, IReadOnlyList<string> left) = _playerPresence.Update(online);
                _playerHistory.RecordOnline(online, DateTime.UtcNow);
                foreach (string player in joined)
                    await RunJoinCommandsAsync(player, online.Count);
                await NotifyPlayersAsync(DiscordEventCatalog.PlayerJoined, joined, online.Count);
                await NotifyPlayersAsync(DiscordEventCatalog.PlayerLeft, left, online.Count);
            }

            await LiftExpiredBansAsync();
        }
        catch (Exception ex)
        {
            AppLog.Write("Player check failed: " + ex.Message);
        }
        finally
        {
            _playerCheckInFlight = false;
            _ = SyncDiscordStatusAsync();
        }
    }

    private Task<string> SendRconAsync(string command, TimeSpan timeout) =>
        _rconManager.SendCommandAsync(
            _config.RconHost,
            _config.RconPort,
            _config.RconPassword,
            command,
            timeout);

    private Task NotifyPlayersAsync(string eventKey, IReadOnlyList<string> players, int onlineCount) =>
        players.Count == 0
            ? Task.CompletedTask
            : NotifyDiscordEventAsync(eventKey, new Dictionary<string, string>
            {
                ["count"] = onlineCount.ToString(),
                ["player"] = string.Join(", ", players.Select(DiscordEventCatalog.EscapePlayerName))
            });

    private void RecordPunishment(PlayerActionRequest request, string response)
    {
        if (!RconResponse.IsSuccess(response) || PlayerActionCommand.IsUnknownPlayer(response))
            return;

        string action = request.Action.Trim().ToLowerInvariant();
        DateTime now = DateTime.UtcNow;
        switch (action)
        {
            case PunishmentKinds.Warning or PunishmentKinds.Kick or PunishmentKinds.Ban or PunishmentKinds.BanSteamId:
                DateTime? expires = PunishmentKinds.IsBan(action) && request.BanMinutes > 0
                    ? now.AddMinutes(request.BanMinutes)
                    : null;
                _playerHistory.AddPunishment(
                    action,
                    PlayerActionCommand.Token(request.Player),
                    request.SteamId,
                    request.Reason,
                    now,
                    expires);
                break;
            case "unban":
                _playerHistory.EndBans(PunishmentKinds.Ban, PlayerActionCommand.Token(request.Player), now);
                break;
            case "unbanid":
                _playerHistory.EndBans(PunishmentKinds.BanSteamId, request.SteamId, now);
                break;
            default:
                return;
        }

        SendPlayerHistory();
    }

    /// <summary>A ban stays open until the server has answered, so it is also lifted after a restart of the app.</summary>
    private async Task LiftExpiredBansAsync()
    {
        foreach (PunishmentEntry ban in _playerHistory.GetExpiredBans(DateTime.UtcNow))
        {
            bool bySteamId = ban.Kind == PunishmentKinds.BanSteamId;
            string command = PlayerActionCommand.Build(new PlayerActionRequest
            {
                Action = bySteamId ? "unbanid" : "unban",
                Player = ban.Player,
                SteamId = ban.SteamId
            });
            string response = await SendRconAsync(command, TimeSpan.FromSeconds(10));
            if (!RconResponse.IsSuccess(response))
                return;

            string target = bySteamId ? ban.SteamId : ban.Player;
            _playerHistory.EndBans(ban.Kind, target, DateTime.UtcNow);
            string line = Ui("player.banExpired", ban.Player.Length > 0 ? ban.Player : target);
            SendToWeb("server_console", new { line = $"> {command}" });
            SendToWeb("server_console", new { line = response });
            SendToWeb("log", line);
            SendPlayerHistory();
        }
    }

    private void SendPlayerHistory()
    {
        try
        {
            SendToWeb("player_history", new
            {
                success = true,
                players = _playerHistory.GetPlayers().Select(player => new
                {
                    name = player.Name,
                    firstSeen = player.FirstSeenUtc,
                    lastSeen = player.LastSeenUtc,
                    playMinutes = (long)player.Playtime.TotalMinutes,
                    sessions = player.SessionCount,
                    note = player.Note,
                    online = _playerPresence.IsOnline(player.Name)
                }),
                punishments = _playerHistory.GetPunishments().Select(entry => new
                {
                    time = entry.Utc,
                    player = entry.Player,
                    steamId = entry.SteamId,
                    kind = entry.Kind,
                    reason = entry.Reason,
                    expires = entry.ExpiresUtc,
                    ended = entry.EndedUtc
                })
            });
        }
        catch (Exception ex)
        {
            SendToWeb("player_history", new { success = false, message = ex.Message });
        }
    }

    private void HandleGetPlayerSessions(JsonElement data)
    {
        string name = ReadJsonString(data, "name");
        SendToWeb("player_sessions", new
        {
            name,
            sessions = _playerHistory.GetSessions(name).Select(session => new
            {
                start = session.StartUtc,
                end = session.LastSeenUtc
            })
        });
    }

    private void HandleSavePlayerNote(JsonElement data)
    {
        try
        {
            _playerHistory.SaveNote(ReadJsonString(data, "name"), ReadJsonString(data, "note"));
            SendToWeb("player_note_saved", new { success = true, message = Ui("player.noteSaved") });
            SendPlayerHistory();
        }
        catch (Exception ex)
        {
            SendToWeb("player_note_saved", new { success = false, message = ex.Message });
        }
    }
}
