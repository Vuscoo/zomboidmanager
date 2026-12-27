using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private void StartSchedulerHeartbeat()
    {
        _schedulerHeartbeat.Register(() => _scheduleManager.Tick());
        _schedulerHeartbeat.Register(() => _backupScheduler.Tick());
        _schedulerHeartbeat.Register(() => _broadcastManager.Tick());
        _schedulerHeartbeat.Register(TickDiscordCustomHourly);
        _schedulerHeartbeat.Register(TickScheduledCommands);
        _schedulerHeartbeat.Start();
    }

    /// <summary>
    /// Start schedule heartbeat + stats sampling as soon as the UI is ready —
    /// not in the constructor — so launch stays responsive without missing due work.
    /// </summary>
    private void WireScheduleEvents()
    {
        _scheduleManager.LogMessage += message =>
        {
            string line = ResolveSchedulerLog(message);
            SendToWeb("log", line);
            SendToWeb("server_console", new { line = line });
        };
        _scheduleManager.RestartTriggered += time =>
        {
            string msg = Ui("scheduler.scheduledRestart", time);
            SendToWeb("log", msg);
            SendToWeb("server_console", new { line = msg });
            PushSchedulerStatus();
            _ = ExecuteRestartRoutine(RestartReasons.Scheduled);
        };
        _scheduleManager.WarningAnnouncementTriggered += minutesBefore =>
        {
            _ = SendPreRestartAnnouncementAsync(minutesBefore);
        };
    }

    private object BuildRestartTimesPayload() =>
        ScheduleManager.NormalizeCustomTimes(_config.RestartTimes)
            .Select(slot => new { time = slot.Time, days = slot.Days });

    private object? BuildNextRestartPayload()
    {
        if (!_config.SchedulerActive || _scheduleManager.GetNextRestart(DateTime.Now) is not { } next)
            return null;

        return new
        {
            time = next.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture),
            day = (int)next.DayOfWeek,
            daysAhead = (next.Date - DateTime.Today).Days
        };
    }

    private void PushSchedulerStatus() =>
        SendToWeb("scheduler_status", new
        {
            active = _config.SchedulerActive,
            nextRestart = BuildNextRestartPayload()
        });

    private void HandleSaveCrashRestart(JsonElement data)
    {
        _config.RestartAfterCrash = ReadSteamCmdFlag(data, "enabled");
        ConfigManager.Save(_config);
        _crashRestartPolicy.Reset();
        string message = Ui(_config.RestartAfterCrash ? "crash.enabled" : "crash.disabled");
        SendToWeb("toast_success", new { message });
        SendToWeb("log", message);
    }

    private void RestoreSchedulerFromConfig()
    {
        _config.RestartTimes = ScheduleManager.NormalizeCustomTimes(_config.RestartTimes);
        _scheduleManager.UpdateSelectedHours(_config.SelectedHours ?? new List<int>());
        _scheduleManager.UpdateCustomTimes(_config.RestartTimes);
        _scheduleManager.UpdateWarningSettings(
            _config.Announce10MinBeforeRestart,
            _config.Announce5MinBeforeRestart);
        if (_config.SchedulerActive)
            _scheduleManager.Start();
    }

    private void HandleSaveHours(JsonElement data)
    {
        List<int> hours = new();

        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("hours", out JsonElement hoursElement))
        {
            hours = JsonSerializer.Deserialize<List<int>>(hoursElement.GetRawText(), JsonOptions) ?? new List<int>();
        }
        else if (data.ValueKind == JsonValueKind.Array)
        {
            hours = JsonSerializer.Deserialize<List<int>>(data.GetRawText(), JsonOptions) ?? new List<int>();
        }

        hours = hours.Where(h => h is >= 0 and <= 23).Distinct().OrderBy(h => h).ToList();
        _config.SelectedHours = hours;
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("times", out JsonElement timesElement)
            && timesElement.ValueKind == JsonValueKind.Array)
        {
            _config.RestartTimes = ScheduleManager.NormalizeCustomTimes(
                JsonSerializer.Deserialize<List<RestartTimeSlot>>(timesElement.GetRawText(), JsonOptions));
        }

        ConfigManager.Save(_config);
        _scheduleManager.UpdateSelectedHours(hours);
        _scheduleManager.UpdateCustomTimes(_config.RestartTimes);
        _scheduleManager.UpdateWarningSettings(
            _config.Announce10MinBeforeRestart,
            _config.Announce5MinBeforeRestart);

        List<string> saved = hours.Select(h => $"{h:00}:00")
            .Concat(_config.RestartTimes.Select(slot =>
                slot.Days.Count == 0 ? slot.Time : $"{slot.Time} ({slot.Days.Count}/7)"))
            .ToList();
        string summary = Ui("hours.saved", saved.Count == 0 ? Ui("hours.none") : string.Join(", ", saved));
        SendToWeb("restart_times_saved", new { times = BuildRestartTimesPayload() });
        SendToWeb("toast_success", new { message = summary });
        SendToWeb("log", summary);
        PushSchedulerStatus();
    }

    private void HandleSaveRestartWarnings(JsonElement data)
    {
        string? requestId = ReadRequestId(data);

        bool GetBool(string name, bool fallback)
        {
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty(name, out JsonElement value))
                return fallback;
            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => bool.TryParse(value.GetString(), out bool b) && b,
                _ => fallback
            };
        }

        try
        {
            AppConfig candidate = _config.CloneForSave();
            candidate.Announce10MinBeforeRestart = GetBool(
                "announce10MinBeforeRestart",
                _config.Announce10MinBeforeRestart);
            candidate.Announce5MinBeforeRestart = GetBool(
                "announce5MinBeforeRestart",
                _config.Announce5MinBeforeRestart);

            ConfigManager.SaveImmediately(candidate);
            _config.Announce10MinBeforeRestart = candidate.Announce10MinBeforeRestart;
            _config.Announce5MinBeforeRestart = candidate.Announce5MinBeforeRestart;
            _scheduleManager.UpdateWarningSettings(
                _config.Announce10MinBeforeRestart,
                _config.Announce5MinBeforeRestart);

            SendToWeb("restart_warnings_saved", new { success = true, requestId });
        }
        catch (Exception ex)
        {
            SendToWeb("restart_warnings_saved", new
            {
                success = false,
                message = ex.Message,
                requestId,
                announce10MinBeforeRestart = _config.Announce10MinBeforeRestart,
                announce5MinBeforeRestart = _config.Announce5MinBeforeRestart
            });
        }
    }

    private bool IsRconConfigured() =>
        RconSettings.IsConfigured(_config.RconHost, _config.RconPort, _config.RconPassword);

    private async Task SendPreRestartAnnouncementAsync(int minutesBefore)
    {
        // Fixed messages per warning checkbox (independent of each other).
        // The existing 1-minute warning in ExecuteRestartRoutine is unchanged.
        string text = minutesBefore switch
        {
            10 => Ui("restart.warning10"),
            5 => Ui("restart.warning5"),
            _ => Ui("restart.warningOther", minutesBefore)
        };

        string escaped = text.Replace("\"", "\\\"");
        string command = $"servermsg \"{escaped}\"";

        if (!IsRconConfigured())
        {
            SendToWeb("log", Ui("server.rconRequiredRestart"));
            return;
        }

        // Discord: only the 5-minute warning (10-min / 1-min stay in-game only).
        if (minutesBefore == 5)
        {
            _ = NotifyDiscordEventAsync(
                DiscordEventCatalog.PreRestartWarning,
                new Dictionary<string, string> { ["minutes"] = "5" });
        }

        SendToWeb("log", Ui("rcon.prefix", command));
        try
        {
            string response = await _rconManager.SendCommandAsync(
                _config.RconHost,
                _config.RconPort,
                _config.RconPassword,
                command,
                TimeSpan.FromSeconds(5));
            SendToWeb("log", Ui("scheduler.preAnnounceResponse", minutesBefore, response));
        }
        catch (Exception ex)
        {
            SendToWeb("log", Ui("scheduler.preAnnounceFailed", minutesBefore, ex.Message));
        }
    }

    private void HandleToggleScheduler()
    {
        if (_scheduleManager.IsRunning)
        {
            _scheduleManager.Stop();
            _config.SchedulerActive = false;
        }
        else
        {
            _scheduleManager.UpdateSelectedHours(_config.SelectedHours ?? new List<int>());
            _scheduleManager.UpdateWarningSettings(
                _config.Announce10MinBeforeRestart,
                _config.Announce5MinBeforeRestart);
            _scheduleManager.Start();
            _config.SchedulerActive = true;
        }

        ConfigManager.Save(_config);
        PushSchedulerStatus();
    }

    private async Task RunCleanSaveQuitStartAsync(
        string batPath,
        CancellationToken ct = default,
        string? restartReason = null,
        IReadOnlyList<StatsRestartMod>? restartMods = null)
    {
        void Mirror(string text)
        {
            SendToWeb("log", text);
            SendToWeb("server_console", new { line = text });
        }

        string host = _config.RconHost;
        int port = _config.RconPort;
        string password = _config.RconPassword;

        if (!IsRconConfigured())
            throw new InvalidOperationException(Ui("server.rconRequiredRestart"));

        ct.ThrowIfCancellationRequested();

        // A backup and a restart are often scheduled for the same time.
        if (_backupInProgress)
        {
            Mirror(Ui("restart.waitingForBackup"));
            DateTime giveUp = DateTime.UtcNow.AddMinutes(30);
            while (_backupInProgress && DateTime.UtcNow < giveUp)
                await Task.Delay(500, ct);
        }

        Mirror(Ui("rcon.prefix", "save"));
        string saveResponse = await _rconManager.SendCommandAsync(
            host,
            port,
            password,
            "save",
            TimeSpan.FromSeconds(15),
            allowRetry: true);
        Mirror(Ui("rcon.response", saveResponse));

        if (!RconResponse.IsSaveConfirmed(saveResponse))
        {
            string aborted = Ui("restart.saveFailedAbort", saveResponse);
            Mirror(aborted);
            throw new InvalidOperationException(aborted);
        }

        CancelServerStartedDiscordWatch();
        _ = HandleGetServerStatusAsync(includePlayers: false);
        await NotifyDiscordEventAsync(DiscordEventCatalog.ServerRestarting);

        Mirror(Ui("restart.waiting5"));
        await Task.Delay(TimeSpan.FromSeconds(5), ct);

        PzServerProcessInfo? tracked =
            (await Task.Run(() => _serverProcessManager.LookupOwnedServer())).Process;
        Mirror(Ui("rcon.prefix", "quit"));
        string quitResponse = await _rconManager.SendCommandAsync(
            host,
            port,
            password,
            "quit",
            TimeSpan.FromSeconds(10),
            allowRetry: true);
        Mirror(Ui("rcon.response", quitResponse));

        if (!RconResponse.IsSuccess(quitResponse))
            Mirror(Ui("restart.quitRconFailed", quitResponse));

        // Without an accepted quit there is no shutdown worth a long wait.
        TimeSpan? grace = RconResponse.IsSuccess(quitResponse) ? null : TimeSpan.FromSeconds(15);
        if (await WaitForServerExitAsync(tracked, Mirror, grace) == ServerExitOutcome.Unverified)
        {
            string unverified = Ui("restart.stopUnverified");
            Mirror(unverified);
            throw new InvalidOperationException(unverified);
        }

        if (_steamCmdUpdateInFlight)
            throw new InvalidOperationException(Ui("steamcmd.alreadyRunning"));

        Mirror(Ui("restart.startingServer", batPath));
        if (_modUpdateRestartFlow.Phase == ModUpdateRestartPhase.ShuttingDown)
            _modUpdateRestartFlow.NotifyEnteringStartPhase();

        ServerBootOptions bootOptions = BuildServerBootOptions();
        _serverExitCodes.Clear();
        long launchId = _serverBootMonitor.BeginManagedLaunch(bootOptions);
        _pendingRestartReadyLaunchId = launchId;

        Process started;
        try
        {
            started = _serverProcessManager.StartServer(
                batPath,
                embedConsole: true,
                launchId: launchId);
        }
        catch
        {
            _pendingRestartReadyLaunchId = 0;
            _serverBootMonitor.CancelManagedLaunch();
            throw;
        }

        Mirror(Ui("restart.serverStarted", started.Id));
        SendToWeb("server_console", new { line = Ui("process.embeddedPid", started.Id) });
        _lastRestartTime = DateTime.Now;
        if (!string.IsNullOrWhiteSpace(restartReason))
        {
            try
            {
                _statsHistory.AddRestart(DateTime.UtcNow, restartReason, restartMods);
            }
            catch
            {
                // never fail a restart because history logging failed
            }
        }
        await HandleGetServerStatusAsync();
    }

    private async Task ExecuteRestartRoutine(string reason = RestartReasons.Manual)
    {
        if (IsServerMaintenanceActive)
        {
            SendToWeb("log", ResolveMaintenanceBlockMessage("restart.skippedInProgress"));
            return;
        }

        if (!IsJavaServerOnline() && !_serverProcessManager.IsManagedProcessRunning)
        {
            string skip = Ui("restart.skipped");
            SendToWeb("log", skip);
            SendToWeb("server_console", new { line = skip });
            return;
        }

        if (!IsRconConfigured())
        {
            string blocked = Ui("server.rconRequiredRestart");
            SendToWeb("log", blocked);
            SendToWeb("server_console", new { line = blocked });
            if (reason == RestartReasons.Manual)
                SendToWeb("server_action_result", new { success = false, message = blocked });
            return;
        }

        string batPath = Path.Combine(_config.ServerPath ?? string.Empty, _config.StartBat ?? string.Empty);
        if (!File.Exists(batPath))
        {
            SendToWeb("log", Ui("restart.startAborted", batPath));
            return;
        }

        _restartInProgress = true;
        bool releasedEarly = false;
        try
        {
            void Mirror(string text)
            {
                SendToWeb("log", text);
                SendToWeb("server_console", new { line = text });
            }

            string host = _config.RconHost;
            int port = _config.RconPort;
            string password = _config.RconPassword;

            Mirror(Ui("restart.routineStarted"));
            Mirror(Ui("restart.startFile", batPath));

            bool warningSent = false;
            string oneMinuteCommand = $"servermsg \"{Ui("restart.warning1")}\"";
            Mirror(Ui("rcon.prefix", oneMinuteCommand));
            string msgResponse = await _rconManager.SendCommandAsync(
                host,
                port,
                password,
                oneMinuteCommand,
                TimeSpan.FromSeconds(5));
            Mirror(Ui("rcon.response", msgResponse));
            warningSent = RconResponse.IsSuccess(msgResponse);
            if (!warningSent)
                Mirror(Ui("restart.warningRconUnavailable", msgResponse));

            if (warningSent)
            {
                Mirror(Ui("restart.waiting55"));
                await Task.Delay(TimeSpan.FromSeconds(55));
            }

            await RunCleanSaveQuitStartAsync(batPath, restartReason: reason);
            _restartInProgress = false;
            releasedEarly = true;

            IReadOnlyList<string> updatedMods = Array.Empty<string>();
            try
            {
                ModUpdateChecker.ModUpdateCheckResult modCheck =
                    await ModUpdateChecker.CheckForUpdatedModsWithoutCommitAsync(
                        GetConfiguredWorkshopIds(),
                        msg => Mirror(msg),
                        FormatUpdatedModLabel);
                updatedMods = modCheck.UpdatedNames;
                if (modCheck.HasState)
                {
                    if (updatedMods.Count == 0)
                    {
                        modCheck.Commit(msg => Mirror(msg));
                        _deferredModUpdateCheck = null;
                    }
                    else
                    {
                        StoreDeferredModUpdateCheck(modCheck, requiresNewLaunchOverride: false);
                    }
                }
                if (updatedMods.Count > 0)
                    Mirror(Ui("restart.discordModUpdateNote", string.Join(", ", updatedMods)));
            }
            catch (Exception modEx)
            {
                Mirror(Ui("restart.modUpdateCheckSkipped", modEx.Message));
            }

            if (updatedMods.Count > 0)
            {
                await NotifyDiscordEventAsync(
                    DiscordEventCatalog.ModsUpdated,
                    new Dictionary<string, string> { ["mods"] = string.Join(", ", updatedMods) });
            }

        }
        catch (Exception ex)
        {
            SendToWeb("log", Ui("restart.error", ex.Message));
            SendToWeb("server_console", new { line = Ui("restart.error", ex.Message) });
        }
        finally
        {
            if (!releasedEarly)
                _restartInProgress = false;
        }
    }

}
