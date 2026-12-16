using System.Text.Json;

namespace ZomboidManager;

/// <summary>RCON commands that run at fixed times or on events.</summary>
public partial class MainForm
{
    private readonly CommandScheduler _commandScheduler = new();

    private void RestoreScheduledCommandsFromConfig()
    {
        _config.ScheduledCommands = CommandScheduler.Normalize(_config.ScheduledCommands);
        _commandScheduler.Update(_config.ScheduledCommands);
    }

    private void TickScheduledCommands()
    {
        bool online = IsRconConfigured() && _serverBootMonitor.Snapshot.State == ServerBootState.Online;
        IReadOnlyList<string> due = _commandScheduler.Tick(DateTime.Now, online);
        if (due.Count > 0)
            _ = RunCommandsAsync(due);
    }

    private Task RunJoinCommandsAsync(string player, int onlineCount) =>
        RunCommandsAsync(_commandScheduler.GetJoinCommands(player, onlineCount));

    private async Task RunServerOnlineCommandsAsync()
    {
        IReadOnlyList<string> commands = _commandScheduler.GetServerOnlineCommands();
        if (commands.Count == 0 || !IsRconConfigured())
            return;

        // The log can report a finished start shortly before RCON accepts connections.
        for (int attempt = 0; attempt < 6; attempt++)
        {
            if (RconResponse.IsSuccess(await SendRconAsync("players", TimeSpan.FromSeconds(5))))
                break;
            await Task.Delay(TimeSpan.FromSeconds(5));
            if (IsDisposed || _serverBootMonitor.Snapshot.State != ServerBootState.Online)
                return;
        }

        await RunCommandsAsync(commands);
    }

    private async Task RunCommandsAsync(IReadOnlyList<string> commands)
    {
        foreach (string command in commands)
            await RunScheduledCommandAsync(command);
    }

    private async Task<string> RunScheduledCommandAsync(string command)
    {
        NoteDeliberateQuit(command);
        string shown = PlayerActionCommand.MaskSecrets(command);
        string response;
        try
        {
            response = await SendRconAsync(command, TimeSpan.FromSeconds(10));
        }
        catch (Exception ex)
        {
            response = "RCON error: " + ex.Message;
        }

        SendToWeb("server_console", new { line = $"> {shown}" });
        SendToWeb("server_console", new { line = response });
        if (RconResponse.IsError(response))
            SendToWeb("log", Ui("commands.failed", shown, response));
        return response;
    }

    /// <summary>A server that was told to quit has not crashed.</summary>
    private void NoteDeliberateQuit(string command)
    {
        if (string.Equals(command.Trim().TrimStart('/'), "quit", StringComparison.OrdinalIgnoreCase))
            _expectedServerExitPid = _serverBootMonitor.Snapshot.ProcessId;
    }

    private void SendScheduledCommands(string message = "") => SendToWeb("scheduled_commands", new
    {
        message,
        commands = _config.ScheduledCommands.Select(command => new
        {
            enabled = command.Enabled,
            trigger = command.Trigger,
            time = command.Time,
            days = command.Days,
            intervalMinutes = command.IntervalMinutes,
            command = command.Command
        })
    });

    private void HandleSaveScheduledCommands(JsonElement data)
    {
        _config.ScheduledCommands = data.GetProperty("commands").Deserialize<List<ScheduledCommand>>(JsonOptions) ?? [];
        RestoreScheduledCommandsFromConfig();
        ConfigManager.Save(_config);
        SendScheduledCommands(Ui("commands.saved"));
    }

    private async Task HandleTestScheduledCommandAsync(JsonElement data)
    {
        string command = CommandScheduler.CleanCommand(ReadJsonString(data, "command"))
            .Replace("{player}", "Test", StringComparison.OrdinalIgnoreCase)
            .Replace("{count}", (_playerPresence.Count ?? 0).ToString(), StringComparison.OrdinalIgnoreCase);
        if (command.Length == 0)
            return;

        string response = await RunScheduledCommandAsync(command);
        SendToWeb("scheduled_command_result", new
        {
            success = !RconResponse.IsError(response),
            message = string.IsNullOrWhiteSpace(response) ? Ui("rcon.emptyResponse") : response
        });
    }
}
