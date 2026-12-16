namespace ZomboidManager;

/// <summary>Keeps one Discord message up to date with the server status.</summary>
public partial class MainForm
{
    /// <summary>Also without a change, so the message shows that the manager is still running.</summary>
    private static readonly TimeSpan DiscordStatusRefresh = TimeSpan.FromMinutes(10);

    private DiscordStatusInfo? _sentDiscordStatus;
    private string _sentDiscordStatusLanguage = "";
    private DateTime _sentDiscordStatusAt;
    private bool _discordStatusInFlight;
    private bool _discordStatusAgain;
    private bool _discordStatusFailureLogged;

    private async Task SyncDiscordStatusAsync()
    {
        if (_discordStatusInFlight)
        {
            _discordStatusAgain = true;
            return;
        }

        _discordStatusInFlight = true;
        try
        {
            do
            {
                _discordStatusAgain = false;
                string error = await SyncDiscordStatusOnceAsync();
                if (error.Length > 0 && !_discordStatusFailureLogged)
                    SendToWeb("log", Ui("discordStatus.failed", error));
                _discordStatusFailureLogged = error.Length > 0;
            }
            while (_discordStatusAgain && !IsDisposed);
        }
        catch (Exception ex)
        {
            AppLog.Write("Discord status update failed: " + ex.Message);
        }
        finally
        {
            _discordStatusInFlight = false;
        }
    }

    /// <returns>Why the message could not be updated, or an empty text. The next tick tries again.</returns>
    private async Task<string> SyncDiscordStatusOnceAsync()
    {
        string webhookUrl = _config.DiscordNotifyEnabled && _config.DiscordStatusEnabled
            ? _config.DiscordWebhookUrl.Trim()
            : "";

        // Switched off or moved to another webhook: the old message would keep an outdated status.
        if (_config.DiscordStatusMessageId.Length > 0 && _config.DiscordStatusWebhookUrl != webhookUrl)
        {
            DiscordMessageResult deleted = await DiscordNotifier.DeleteMessageAsync(
                _config.DiscordStatusWebhookUrl,
                _config.DiscordStatusMessageId);
            if (deleted.Outcome == DiscordMessageOutcome.Failed)
                return deleted.Detail;
            StoreDiscordStatusMessage("", "");
        }

        if (webhookUrl.Length == 0)
            return "";

        DiscordStatusInfo status = BuildDiscordStatus();
        string language = _config.UiLanguage;
        bool current = _config.DiscordStatusMessageId.Length > 0
            && status == _sentDiscordStatus
            && language == _sentDiscordStatusLanguage
            && DateTime.UtcNow - _sentDiscordStatusAt < DiscordStatusRefresh;
        if (current)
            return "";

        object payload = DiscordStatusMessage.BuildPayload(status, language, DateTime.Now);
        DiscordMessageResult result = _config.DiscordStatusMessageId.Length > 0
            ? await DiscordNotifier.EditMessageAsync(webhookUrl, _config.DiscordStatusMessageId, payload)
            : new DiscordMessageResult(DiscordMessageOutcome.Missing);
        if (result.Outcome == DiscordMessageOutcome.Missing)
        {
            result = await DiscordNotifier.CreateMessageAsync(webhookUrl, payload);
            if (result.Outcome == DiscordMessageOutcome.Done)
                StoreDiscordStatusMessage(webhookUrl, result.Detail);
        }

        if (result.Outcome != DiscordMessageOutcome.Done)
            return result.Detail;

        _sentDiscordStatus = status;
        _sentDiscordStatusLanguage = language;
        _sentDiscordStatusAt = DateTime.UtcNow;
        return "";
    }

    private void StoreDiscordStatusMessage(string webhookUrl, string messageId)
    {
        _config.DiscordStatusWebhookUrl = webhookUrl;
        _config.DiscordStatusMessageId = messageId;
        ConfigManager.Save(_config);
    }

    private DiscordStatusInfo BuildDiscordStatus()
    {
        string name = "";
        string iniPath = _config.LastIniFilePath;
        if (File.Exists(iniPath))
            name = IniManager.ReadIni(iniPath).GetValueOrDefault("PublicName", "");

        return new DiscordStatusInfo(
            name,
            BootStateToStatus(_serverBootMonitor.Snapshot.State),
            _playerPresence.Count,
            TryGetConfiguredMaxPlayers(),
            _scheduleManager.IsRunning ? _scheduleManager.GetNextRestart(DateTime.Now) : null);
    }
}
