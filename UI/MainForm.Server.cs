using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private bool IsServerMaintenanceActive => ServerMaintenanceGuard.IsActive(
        steamCmdUpdateInFlight: _steamCmdUpdateInFlight,
        restartInProgress: _restartInProgress,
        userStopInProgress: _userStopInProgress,
        modUpdateRestartActive: _modUpdateRestartFlow.IsActive,
        modWorkshopDownloadInFlight: _modAddDownloadInFlight || IsModAddDownloadOrphanAlive(),
        backupRestoreInFlight: _backupRestoreInFlight);

    private bool IsServerMaintenanceActiveForClose => ServerMaintenanceGuard.IsActive(
        steamCmdUpdateInFlight: _steamCmdUpdateInFlight,
        restartInProgress: _restartInProgress,
        userStopInProgress: _userStopInProgress,
        modUpdateRestartActive: _modUpdateRestartFlow.IsActive,
        modWorkshopDownloadInFlight: _modAddDownloadInFlight,
        backupRestoreInFlight: _backupRestoreInFlight);

    private string ResolveMaintenanceBlockMessage(string fallbackKey) =>
        Ui(_steamCmdUpdateInFlight
            ? "steamcmd.alreadyRunning"
            : _backupRestoreInFlight ? "backup.restoreRunning" : fallbackKey);

    private readonly PlayerPresenceTracker _playerPresence = new();
    private bool _playerPresenceInFlight;

    private void WireServerProcessEvents()
    {
        _serverProcessManager.LogReceived += line =>
        {
            try
            {
                SendToWeb("server_console", new { line });
            }
            catch
            {
                // never crash host from console piping
            }
        };
        _serverProcessManager.ProcessExited += (pid, launchId) =>
        {
            _ = HandleManagedConsoleExitedAsync(launchId);
        };
    }

    private async Task HandleManagedConsoleExitedAsync(long launchId)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(3));
            if (IsDisposed)
                return;

            await _serverBootMonitor.EvaluateAsync();
            bool handled = _serverBootMonitor.NotifyManagedConsoleExited(launchId);
            ServerBootSnapshot snapshot = _serverBootMonitor.Snapshot;
            bool javaStillRunning = snapshot.ProcessId.HasValue
                || _serverProcessManager.IsPzServerJavaRunning();

            SendToWeb(
                "server_console",
                new
                {
                    line = javaStillRunning
                        ? Ui("server.consoleExited")
                        : Ui("server.processExited")
                });

            if (!handled)
                return;

            if (!_restartInProgress
                && !_userStopInProgress
                && !_steamCmdUpdateInFlight
                && !_modUpdateRestartFlow.IsActive)
            {
                NotifyUnexpectedExitOnce(launchId);
            }

            await HandleGetServerStatusAsync(includePlayers: false);
        }
        catch
        {
            // ignore
        }
    }

    private string? ResolveStartBatPath()
    {
        string batPath = Path.Combine(_config.ServerPath ?? string.Empty, _config.StartBat ?? string.Empty);
        return File.Exists(batPath) ? batPath : null;
    }

    private void HandleStartServer()
    {
        _crashRestartPolicy.Reset();
        StartConfiguredServer();
    }

    private void StartConfiguredServer()
    {
        try
        {
            if (IsServerMaintenanceActive)
            {
                SendToWeb("server_action_result", new
                {
                    success = false,
                    message = ResolveMaintenanceBlockMessage("restart.inProgress")
                });
                return;
            }

            string? batPath = ResolveStartBatPath();
            if (batPath is null)
            {
                SendToWeb("server_action_result", new
                {
                    success = false,
                    message = Ui("server.startBatMissing")
                });
                return;
            }

            bool javaRunning = _serverProcessManager.IsPzServerJavaRunning();
            ServerBootState bootState = _serverBootMonitor.Snapshot.State;

            if (ServerStartGuard.ShouldBlockStart(bootState, javaRunning))
            {
                SendToWeb("server_console", new
                {
                    line = Ui("server.alreadyOnline")
                });
                SendToWeb("server_action_result", new
                {
                    success = false,
                    message = Ui("server.alreadyOnlineShort")
                });
                return;
            }

            SendToWeb("server_console", new { line = Ui("server.starting", batPath) });
            ServerBootOptions bootOptions = BuildServerBootOptions();
            _serverExitCodes.Clear();
            long launchId = _serverBootMonitor.BeginManagedLaunch(bootOptions);

            Process process;
            try
            {
                process = _serverProcessManager.StartServer(
                    batPath,
                    embedConsole: true,
                    launchId: launchId);
            }
            catch
            {
                _serverBootMonitor.CancelManagedLaunch();
                throw;
            }

            SendToWeb("server_console", new { line = Ui("server.consoleOpened", process.Id) });
            SendToWeb("server_action_result", new
            {
                success = true,
                message = Ui("server.startRequested")
            });
            _ = HandleGetServerStatusAsync();
        }
        catch (Exception ex)
        {
            SendToWeb("server_console", new { line = Ui("server.startFailed", ex.Message) });
            SendToWeb("server_action_result", new { success = false, message = ex.Message });
        }
    }

    private async Task HandleStopServerAsync()
    {
        if (IsServerMaintenanceActive)
        {
            SendToWeb("server_action_result", new
            {
                success = false,
                message = ResolveMaintenanceBlockMessage("restart.inProgress")
            });
            return;
        }

        _userStopInProgress = true;
        try
        {
            // The page also writes the result message to the console, so it is not logged here.
            string? error = await SaveAndStopServerAsync();
            if (error is not null)
            {
                SendToWeb("server_action_result", new { success = false, message = error });
                return;
            }

            SendToWeb("server_action_result", new { success = true, message = Ui("server.stopCompleted") });
            await HandleGetServerStatusAsync();
        }
        catch (Exception ex)
        {
            SendToWeb("server_action_result", new { success = false, message = ex.Message });
        }
        finally
        {
            _userStopInProgress = false;
        }
    }

    /// <summary>
    /// Saves, quits over RCON, and waits until the server process is gone. The caller owns the
    /// in-progress flag. Returns null on success, otherwise the message to show.
    /// </summary>
    private async Task<string?> SaveAndStopServerAsync()
    {
        if (!IsRconConfigured())
            return Ui("server.rconRequiredStop");

        SendToWeb("server_console", new { line = Ui("server.stoppingRcon") });
        PzServerProcessInfo? tracked =
            (await Task.Run(() => _serverProcessManager.LookupOwnedServer())).Process;

        SendToWeb("server_console", new { line = Ui("rcon.prefix", "save") });
        string saveResponse = await _rconManager.SendCommandAsync(
            _config.RconHost,
            _config.RconPort,
            _config.RconPassword,
            "save",
            TimeSpan.FromSeconds(15),
            allowRetry: true);
        SendToWeb("server_console", new { line = Ui("rcon.response", saveResponse) });
        if (!RconResponse.IsSaveConfirmed(saveResponse))
            return Ui("server.rconSaveFailed", saveResponse);

        string response = await _rconManager.SendCommandAsync(
            _config.RconHost,
            _config.RconPort,
            _config.RconPassword,
            "quit",
            TimeSpan.FromSeconds(10),
            allowRetry: true);
        SendToWeb("server_console", new { line = Ui("rcon.prefix", response) });
        if (!RconResponse.IsSuccess(response))
            return Ui("server.rconStopFailed", response);

        CancelServerStartedDiscordWatch();
        ServerExitOutcome outcome = await WaitForServerExitAsync(
            tracked,
            line => SendToWeb("server_console", new { line }));
        return outcome == ServerExitOutcome.Unverified ? Ui("server.stopUnverified") : null;
    }

    /// <summary>
    /// Waits for a server that was told to quit, terminates it when it does not, and closes its
    /// leftover console. Runs off the UI thread so the window stays responsive.
    /// </summary>
    private async Task<ServerExitOutcome> WaitForServerExitAsync(
        PzServerProcessInfo? tracked,
        Action<string> log,
        TimeSpan? gracePeriod = null)
    {
        TimeSpan grace = gracePeriod ?? ServerExitWaiter.DefaultGracePeriod;
        long launchId = _serverBootMonitor.Snapshot.LaunchId;
        log(Ui("restart.waitingCleanShutdown", (int)grace.TotalSeconds));

        ServerExitOutcome outcome = await Task.Run(() => ServerExitWaiter.WaitAsync(
            () => _serverProcessManager.LookupOwnedServer(),
            () => ServerProcessManager.HasProcessExited(tracked),
            () =>
            {
                log(Ui("restart.javaKill"));
                foreach (string message in _serverProcessManager.KillServerTree())
                    log(message);
            },
            grace,
            ServerExitWaiter.DefaultKillWait,
            ServerExitWaiter.DefaultInterval));

        if (outcome == ServerExitOutcome.Unverified)
            return outcome;

        // The exit events can arrive after the in-progress flag is cleared again; this launch
        // ended on purpose and must not be recorded as a crash.
        if (launchId > 0)
            Interlocked.Exchange(ref _lastUnexpectedExitLaunchId, launchId);
        _expectedServerExitPid = tracked?.Pid;

        if (outcome == ServerExitOutcome.Clean)
        {
            log(Ui("restart.cleanShutdown"));
            foreach (string message in await Task.Run(_serverProcessManager.CloseOrphanServerConsoles))
                log(message);
        }

        // Let the status follow right away instead of at the next poll.
        await Task.Run(() => _serverBootMonitor.EvaluateAsync());
        return outcome;
    }

    /// <summary>Like <see cref="SaveAndStopServerAsync"/>, but succeeds right away when no server runs.</summary>
    private async Task<string?> EnsureServerStoppedAsync()
    {
        PzServerProcessLookupResult lookup =
            await Task.Run(() => _serverProcessManager.LookupOwnedServer());
        if (lookup.Status == PzServerProcessLookupStatus.Missing)
        {
            // A server that was just launched has no Java process yet, but is not stopped either.
            await Task.Run(() => _serverBootMonitor.EvaluateAsync());
            return _serverBootMonitor.Snapshot.State == ServerBootState.Offline
                ? null
                : Ui("server.stopUnverified");
        }

        string? error = await SaveAndStopServerAsync();
        if (error is null)
            await HandleGetServerStatusAsync();
        return error;
    }

    private async Task HandleUpdateServerAsync()
    {
        if (_steamCmdUpdateInFlight)
        {
            SendToWeb("log", Ui("steamcmd.alreadyRunning"));
            PushSteamCmdUpdateStatus(true, Ui("steamcmd.statusInProgress"));
            return;
        }

        if (IsServerMaintenanceActive)
        {
            SendToWeb("log", Ui("steamcmd.blockedByMaintenance"));
            return;
        }

        if (_steamCmdDownloadInFlight)
        {
            SendToWeb("log", Ui("steamcmd.downloadBusy"));
            return;
        }

        if (await ResolveSteamCmdPathAsync() is null)
        {
            SendToWeb("confirm_steamcmd_download", new
            {
                message = Ui("steamcmd.downloadOffer")
            });
            return;
        }

        SendToWeb("confirm_update", new
        {
            message = Ui("steamcmd.confirm"),
            backupFirst = _config.UpdateBackupFirst,
            warnPlayers = _config.UpdateWarnPlayers,
            startAfter = _config.UpdateStartAfter
        });
    }

    private void PushSteamCmdUpdateStatus(bool active, string? label = null)
    {
        SendToWeb("steamcmd_update_status", new
        {
            active,
            label = label ?? string.Empty
        });
    }

    private void ForwardSteamCmdLine(string? line)
    {
        if (string.IsNullOrEmpty(line))
            return;

        if (!SteamCmdConsoleFilter.ShouldForwardToConsole(line))
            return;

        string? progress = SteamCmdConsoleFilter.FormatProgressLine(line);
        SendToWeb("server_console", new { line = progress ?? line });
    }

    private async Task HandleUpdateServerConfirmedAsync(JsonElement data)
    {
        bool backupFirst = ReadSteamCmdFlag(data, "backupFirst");
        bool warnPlayers = ReadSteamCmdFlag(data, "warnPlayers");
        bool startAfter = ReadSteamCmdFlag(data, "startAfter");
        _config.UpdateBackupFirst = backupFirst;
        _config.UpdateWarnPlayers = warnPlayers;
        _config.UpdateStartAfter = startAfter;
        ConfigManager.Save(_config);

        if (_steamCmdUpdateInFlight)
        {
            SendToWeb("log", Ui("steamcmd.alreadyRunning"));
            return;
        }

        if (IsServerMaintenanceActive)
        {
            SendToWeb("log", Ui("steamcmd.blockedByMaintenance"));
            return;
        }

        if (_steamCmdDownloadInFlight)
        {
            SendToWeb("log", Ui("steamcmd.downloadBusy"));
            return;
        }

        if (_backupInProgress)
        {
            string busy = Ui("steamcmd.backupBusy");
            SendToWeb("server_action_result", new { success = false, message = busy });
            SendToWeb("log", busy);
            return;
        }

        bool startServer = false;
        _steamCmdUpdateInFlight = true;
        SteamCmdConsoleFilter.ResetProgressTracking();
        PushSteamCmdUpdateStatus(true, Ui("steamcmd.statusChecking"));

        try
        {
            string? steamCmdPath = await ResolveSteamCmdPathAsync();
            if (steamCmdPath is null)
            {
                SendToWeb("server_console", new { line = Ui("steamcmd.notInstalled") });
                SendToWeb("log", Ui("steamcmd.notInstalled"));
                return;
            }

            string serverPath = _config.ServerPath ?? string.Empty;

            if (string.IsNullOrWhiteSpace(serverPath))
            {
                SendToWeb("server_console", new { line = Ui("steamcmd.serverPathMissing") });
                SendToWeb("log", Ui("steamcmd.serverPathMissing"));
                return;
            }

            SendToWeb("server_console", new { line = Ui("steamcmd.checking") });

            SteamCmdUpdateCheckResult preCheck = await SteamCmdUpdateHelper.CheckUpdateNeededAsync(
                serverPath,
                steamCmdPath,
                _config.SteamUpdateBranch,
                _config.ZomboidDataPath,
                _config.UiLanguage);

            SendToWeb("server_console", new { line = preCheck.Message });

            if (!preCheck.NeedsUpdate && preCheck.CheckSucceeded)
            {
                SendToWeb("log", preCheck.Message);
                SendToWeb("toast_success", new { message = Ui("steamcmd.toastUpToDate") });
                return;
            }

            bool wasRunning = await Task.Run(_serverProcessManager.IsPzServerJavaRunning);
            if (warnPlayers && wasRunning)
                await WarnPlayersBeforeUpdateAsync();

            PushSteamCmdUpdateStatus(true, Ui("steamcmd.statusStopping"));
            SendToWeb("server_console", new { line = Ui("steamcmd.stoppingServer") });
            string? stopError = await EnsureServerStoppedAsync();
            if (stopError is not null)
            {
                SendToWeb("server_console", new { line = stopError });
                string stopped = Ui("steamcmd.stopFailed");
                PushSteamCmdUpdateStatus(false, stopped);
                SendToWeb("server_console", new { line = stopped });
                SendToWeb("log", stopped);
                return;
            }

            _ = NotifyDiscordEventAsync(DiscordEventCatalog.ServerUpdating);
            if (backupFirst)
            {
                PushSteamCmdUpdateStatus(true, Ui("steamcmd.statusBackup"));
                SendToWeb("server_console", new { line = Ui("steamcmd.statusBackup") });
                if (!await HandleCreateBackupAsync())
                {
                    string aborted = Ui("steamcmd.backupFailed");
                    SendToWeb("server_console", new { line = aborted });
                    SendToWeb("log", aborted);
                    // Nothing was updated, so the server can go back to how it was.
                    startServer = startAfter && wasRunning;
                    return;
                }
            }

            PushSteamCmdUpdateStatus(true, Ui("steamcmd.statusRunning"));
            SendToWeb("server_console", new { line = Ui("steamcmd.running") });
            SendToWeb("log", Ui("steamcmd.running"));

            string updateBranch = SteamCmdUpdateHelper.GetEffectiveBranch(_config.SteamUpdateBranch);
            string? steamDir = Path.GetDirectoryName(steamCmdPath);
            var startInfo = new ProcessStartInfo
            {
                FileName = steamCmdPath,
                Arguments = SteamCmdUpdateHelper.BuildUpdateArguments(serverPath, updateBranch),
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = System.Text.Encoding.UTF8,
                StandardErrorEncoding = System.Text.Encoding.UTF8
            };

            if (!string.IsNullOrWhiteSpace(steamDir) && Directory.Exists(steamDir))
                startInfo.WorkingDirectory = steamDir;

            using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };

            process.OutputDataReceived += (_, e) => ForwardSteamCmdLine(e.Data);
            process.ErrorDataReceived += (_, e) => ForwardSteamCmdLine(e.Data);

            if (!process.Start())
            {
                SendToWeb("server_console", new { line = Ui("steamcmd.couldNotStart") });
                SendToWeb("log", Ui("steamcmd.couldNotStart"));
                return;
            }

            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            await process.WaitForExitAsync();

            int exitCode = process.ExitCode;
            if (exitCode == 0)
            {
                string? updatedVersion = SteamCmdUpdateHelper.ReadInstalledGameVersion(
                    serverPath,
                    _config.ZomboidDataPath);
                string versionNote = string.IsNullOrWhiteSpace(updatedVersion)
                    ? Ui("steamcmd.finishedStartServer")
                    : Ui("steamcmd.finishedVersion", updatedVersion);
                SendToWeb("server_console", new { line = Ui("steamcmd.finished") + versionNote });
                SendToWeb("log", Ui("steamcmd.finished") + versionNote);
                SendToWeb("toast_success", new { message = Ui("steamcmd.toastSuccess") });
                startServer = startAfter;
            }
            else
            {
                SendToWeb("server_console", new { line = Ui("steamcmd.errorCode", exitCode) });
                SendToWeb("log", Ui("steamcmd.errorCode", exitCode));
            }
        }
        catch (Exception ex)
        {
            SendToWeb("server_console", new { line = Ui("steamcmd.failed", ex.Message) });
            SendToWeb("log", Ui("steamcmd.failed", ex.Message));
        }
        finally
        {
            _steamCmdUpdateInFlight = false;
            PushSteamCmdUpdateStatus(false);
            if (startServer)
                HandleStartServer();
        }
    }

    /// <summary>One minute of notice in the in-game chat; skipped when nobody is online.</summary>
    private async Task WarnPlayersBeforeUpdateAsync()
    {
        if (!IsRconConfigured() || await TryGetPlayerCountAsync() is not > 0)
            return;

        string command = BroadcastRconCommand.FormatOutgoingMessage(Ui("steamcmd.playerWarning"));
        SendToWeb("server_console", new { line = Ui("rcon.prefix", command) });
        string response = await _rconManager.SendCommandAsync(
            _config.RconHost,
            _config.RconPort,
            _config.RconPassword,
            command,
            TimeSpan.FromSeconds(5));
        if (!RconResponse.IsSuccess(response))
            return;

        string waiting = Ui("steamcmd.statusWarned");
        PushSteamCmdUpdateStatus(true, waiting);
        SendToWeb("server_console", new { line = waiting });
        await Task.Delay(TimeSpan.FromSeconds(60));
    }

    private void CancelServerStartedDiscordWatch()
    {
        try
        {
            _serverBootMonitor.CancelManagedLaunch();
        }
        catch
        {
            // ignore shutdown races
        }
    }

    private ServerBootOptions BuildServerBootOptions() => new(
        ServerPath: _config.ServerPath ?? string.Empty,
        StartBatPath: ResolveStartBatPath() ?? string.Empty,
        ZomboidDataPath: _config.ZomboidDataPath ?? string.Empty,
        ZomboidUserPath: _config.ZomboidUserPath ?? string.Empty,
        LastIniFilePath: _config.LastIniFilePath ?? string.Empty,
        RconHost: _config.RconHost ?? string.Empty,
        RconPort: _config.RconPort,
        RconPassword: _config.RconPassword ?? string.Empty);

    private async Task<RconProbeOutcome> ProbeServerReadinessAsync(
        ServerBootOptions options,
        CancellationToken cancellationToken)
    {
        if (!RconSettings.IsConfigured(options.RconHost, options.RconPort, options.RconPassword))
            return RconProbeOutcome.Disabled;

        string response = await _rconManager.SendCommandAsync(
            options.RconHost,
            options.RconPort,
            options.RconPassword,
            "players",
            TimeSpan.FromSeconds(3),
            cancellationToken);

        if (string.IsNullOrWhiteSpace(response))
            return RconProbeOutcome.Unavailable;

        if (response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase))
        {
            return response.Contains("auth", StringComparison.OrdinalIgnoreCase)
                || response.Contains("password", StringComparison.OrdinalIgnoreCase)
                ? RconProbeOutcome.AuthFailed
                : RconProbeOutcome.Unavailable;
        }

        return RconProbeOutcome.Success;
    }

    private void OnServerBootSnapshotChanged(ServerBootSnapshot snapshot)
    {
        try
        {
            if (IsDisposed)
                return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => OnServerBootSnapshotChanged(snapshot)));
                return;
            }

            ServerBootSnapshot current = _serverBootMonitor.Snapshot;
            if (current.LaunchId != snapshot.LaunchId
                || current.IsManagedLaunch != snapshot.IsManagedLaunch)
            {
                return;
            }

            _ = HandleGetServerStatusAsync(includePlayers: false);

            if (current.ProcessId is { } serverPid)
                _serverExitCodes.Watch(serverPid);

            ServerBootState previousState = _lastBootState;
            _lastBootState = current.State;

            TryCommitDeferredModUpdateCheck(current);

            if (current.State == ServerBootState.Unverified
                && previousState == ServerBootState.Starting
                && !_userStopInProgress
                && !_restartInProgress)
            {
                string paths = string.Join(", ", current.CheckedPaths);
                string line = string.IsNullOrWhiteSpace(paths)
                    ? Ui("server.readinessUnverifiedNoLogs")
                    : Ui("server.readinessUnverified", paths);
                SendToWeb("server_console", new { line });
                SendToWeb("log", line);
            }

            if (current.State == ServerBootState.Online
                && current.LaunchId == _pendingRestartReadyLaunchId
                && current.LaunchId != 0)
            {
                _pendingRestartReadyLaunchId = 0;
                string finished = Ui("restart.routineFinished");
                SendToWeb("log", finished);
                SendToWeb("server_console", new { line = finished });
            }

            if (current.State == ServerBootState.Online
                && current.IsManagedLaunch
                && current.LaunchId != _lastDiscordReadyLaunchId)
            {
                _lastDiscordReadyLaunchId = current.LaunchId;
                _ = NotifyDiscordEventAsync(DiscordEventCatalog.ServerRestarted);
                NotifyServerOnline();
            }
        }
        catch
        {
            // status pushes must never break the monitor
        }
    }

    private void OnServerBootProcessExited(int pid, long launchId)
    {
        try
        {
            if (IsDisposed)
                return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => OnServerBootProcessExited(pid, launchId)));
                return;
            }

            ServerBootSnapshot current = _serverBootMonitor.Snapshot;
            if (current.LaunchId != launchId)
                return;
            if (current.ProcessId.HasValue && current.ProcessId.Value != pid)
                return;

            if (!_restartInProgress
                && !_userStopInProgress
                && !_steamCmdUpdateInFlight
                && !_modUpdateRestartFlow.IsActive
                && pid != _expectedServerExitPid)
            {
                HandleUnexpectedServerExit(pid, launchId, current.IsManagedLaunch);
            }
            _ = HandleGetServerStatusAsync(includePlayers: false);
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>Runs once per ended server process, on the UI thread.</summary>
    private void HandleUnexpectedServerExit(int pid, long launchId, bool managedLaunch)
    {
        // A failed process lookup can look like an exit; the open handle knows better.
        if (_serverExitCodes.IsStillRunning(pid))
            return;

        int? exitCode = _serverExitCodes.TryGetExitCode(pid);
        if (CrashRestartPolicy.IsDeliberateExit(exitCode))
        {
            SendToWeb("log", Ui("crash.deliberate"));
            return;
        }

        if (managedLaunch)
        {
            NotifyUnexpectedExitOnce(launchId);
        }
        else if (exitCode is null)
        {
            // Not started here and no exit code: nothing proves that this was a crash.
            return;
        }
        else
        {
            _statsCollector.NotifyUnexpectedExit();
        }

        string detected = Ui("crash.detected", exitCode?.ToString() ?? "?");
        AppLog.Write($"Server process {pid} ended unexpectedly (exit code {exitCode?.ToString() ?? "unknown"}).");
        SendToWeb("log", detected);
        SendToWeb("server_console", new { line = detected });
        if (_config.RestartAfterCrash && !_crashRestartPending)
            _ = RestartAfterCrashAsync();
        else
            NotifyServerCrashed(detected);
    }

    private async Task RestartAfterCrashAsync()
    {
        void Mirror(string text)
        {
            SendToWeb("log", text);
            SendToWeb("server_console", new { line = text });
        }

        if (!_crashRestartPolicy.TryRegister(DateTime.UtcNow))
        {
            string limitReached = Ui(
                "crash.limitReached",
                CrashRestartPolicy.MaxRestarts,
                (int)CrashRestartPolicy.Window.TotalMinutes);
            Mirror(limitReached);
            NotifyServerCrashed(limitReached);
            _ = NotifyDiscordEventAsync(DiscordEventCatalog.ServerCrashLoop);
            return;
        }

        _crashRestartPending = true;
        try
        {
            string restarting = Ui("crash.restarting", 10);
            Mirror(restarting);
            NotifyServerCrashed(restarting);
            _ = NotifyDiscordEventAsync(DiscordEventCatalog.ServerCrashed);

            // Gives Windows time to release ports and files, and the user time to step in.
            await Task.Delay(TimeSpan.FromSeconds(10));
            if (IsDisposed || _allowClose)
                return;

            bool running = await Task.Run(_serverProcessManager.IsPzServerJavaRunning);
            if (!_config.RestartAfterCrash || IsServerMaintenanceActive || running)
            {
                Mirror(Ui("crash.restartSkipped"));
                return;
            }

            StartConfiguredServer();
        }
        catch (Exception ex)
        {
            Mirror(Ui("server.startFailed", ex.Message));
        }
        finally
        {
            _crashRestartPending = false;
        }
    }

    private void NotifyUnexpectedExitOnce(long launchId)
    {
        if (CrashRestartPolicy.IsDeliberateExit(_serverExitCodes.TryGetExitCode()))
            return;

        if (launchId > 0
            && Interlocked.Exchange(ref _lastUnexpectedExitLaunchId, launchId) == launchId)
        {
            return;
        }

        _statsCollector.NotifyUnexpectedExit();
    }

    /// <summary>Reports joining and leaving players to Discord; asks the server only when that is wanted.</summary>
    private async Task CheckPlayerPresenceAsync()
    {
        if (_playerPresenceInFlight)
            return;

        bool wanted = _config.DiscordNotifyEnabled
            && !string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl)
            && _config.DiscordEvents.Any(slot => slot.Enabled
                && slot.EventKey is DiscordEventCatalog.PlayerJoined or DiscordEventCatalog.PlayerLeft);
        if (!wanted || !IsRconConfigured() || _serverBootMonitor.Snapshot.State != ServerBootState.Online)
        {
            _playerPresence.Reset();
            return;
        }

        _playerPresenceInFlight = true;
        try
        {
            string response = await _rconManager.SendCommandAsync(
                _config.RconHost,
                _config.RconPort,
                _config.RconPassword,
                "players",
                TimeSpan.FromSeconds(5));

            // Anything else is an error or a cut-off answer and says nothing about who is online.
            if (response is null || !response.Contains("Players connected", StringComparison.OrdinalIgnoreCase))
                return;

            List<PlayerInfo> online = PlayerListParser.Parse(response);
            (IReadOnlyList<string> joined, IReadOnlyList<string> left) =
                _playerPresence.Update(online.Select(player => player.Name));
            await NotifyPlayersAsync(DiscordEventCatalog.PlayerJoined, joined, online.Count);
            await NotifyPlayersAsync(DiscordEventCatalog.PlayerLeft, left, online.Count);
        }
        catch (Exception ex)
        {
            AppLog.Write("Player check for Discord failed: " + ex.Message);
        }
        finally
        {
            _playerPresenceInFlight = false;
        }
    }

    private Task NotifyPlayersAsync(string eventKey, IReadOnlyList<string> players, int onlineCount) =>
        players.Count == 0
            ? Task.CompletedTask
            : NotifyDiscordEventAsync(eventKey, new Dictionary<string, string>
            {
                ["count"] = onlineCount.ToString(),
                ["player"] = string.Join(", ", players.Select(DiscordEventCatalog.EscapePlayerName))
            });

    private static string BootStateToStatus(ServerBootState state) => state switch
    {
        ServerBootState.Online => "online",
        ServerBootState.Starting => "starting",
        ServerBootState.Unverified => "unverified",
        _ => "offline"
    };

    private async Task HandleGetPlayerListAsync()
    {
        try
        {
            string response = await _rconManager.SendCommandAsync(
                _config.RconHost, _config.RconPort, _config.RconPassword, "players");

            if (string.IsNullOrWhiteSpace(response)
                || response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase))
            {
                SendToWeb("player_list", new
                {
                    success = false,
                    message = string.IsNullOrWhiteSpace(response) ? Ui("rcon.noRconResponse") : response,
                    raw = response ?? "",
                    players = Array.Empty<object>()
                });
                return;
            }

            List<PlayerInfo> players = PlayerListParser.Parse(response);
            SendToWeb("player_list", new
            {
                success = true,
                raw = response,
                players = players.Select(p => new
                {
                    name = p.Name,
                    steamId = p.SteamId,
                    status = "online",
                    raw = p.Raw
                })
            });
        }
        catch (Exception ex)
        {
            SendToWeb("player_list", new
            {
                success = false,
                message = ex.Message,
                players = Array.Empty<object>()
            });
        }
    }

    private async Task HandlePlayerActionAsync(JsonElement data)
    {
        try
        {
            string Field(string name)
            {
                if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty(name, out JsonElement value))
                    return "";
                return value.ValueKind switch
                {
                    JsonValueKind.String => value.GetString()?.Trim() ?? "",
                    JsonValueKind.Number => value.GetRawText(),
                    _ => ""
                };
            }

            var request = new PlayerActionRequest
            {
                Action = Field("action"),
                Player = Field("player"),
                Reason = Field("reason"),
                Level = Field("level"),
                Password = Field("password"),
                Message = Field("message"),
                SteamId = Field("steamId"),
                ItemId = Field("itemId"),
                Quantity = Field("quantity"),
                Skill = Field("skill"),
                XpAmount = Field("xpAmount"),
                TargetPlayer = Field("targetPlayer"),
                Flag = Field("flag")
            };

            string command = PlayerActionCommand.Build(request);
            if (string.IsNullOrWhiteSpace(command))
            {
                SendToWeb("player_action_result", new { success = false, message = Ui("player.invalidAction") });
                return;
            }

            string response = await _rconManager.SendCommandAsync(
                _config.RconHost, _config.RconPort, _config.RconPassword, command);

            bool ok = !string.IsNullOrWhiteSpace(response)
                && !response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase);

            // Never echo a whitelist password into the console or the result banner.
            string shownCommand = PlayerActionCommand.MaskSecrets(command);
            SendToWeb("player_action_result", new
            {
                success = ok,
                message = response,
                command = shownCommand
            });
            SendToWeb("server_console", new { line = $"> {shownCommand}" });
            SendToWeb("server_console", new { line = response });

            if (PlayerActionCommand.RefreshesPlayerData(request.Action))
            {
                await HandleGetPlayerListAsync();
                HandleGetWhitelist();
            }
        }
        catch (Exception ex)
        {
            SendToWeb("player_action_result", new { success = false, message = ex.Message });
        }
    }

    private void HandleGetWhitelist()
    {
        try
        {
            bool? openJoin = WhitelistStore.ReadOpenJoinAllowed(_config);
            (bool success, string message, List<WhitelistUser> users, string? dbPath) =
                WhitelistStore.ReadUsers(_config);

            SendToWeb("whitelist_data", new
            {
                success,
                message,
                dbPath = dbPath ?? "",
                worldName = WhitelistStore.ResolveWorldName(_config) ?? "",
                openJoin,
                users = users.Select(u => new
                {
                    username = u.Username,
                    accessLevel = u.AccessLevel,
                    steamId = u.SteamId,
                    banned = u.Banned,
                    extra = u.Extra
                })
            });
        }
        catch (Exception ex)
        {
            SendToWeb("whitelist_data", new
            {
                success = false,
                message = ex.Message,
                users = Array.Empty<object>(),
                openJoin = (bool?)null
            });
        }
    }

    private async Task HandleTestRconConnectionAsync()
    {
        try
        {
            string response = await _rconManager.SendCommandAsync(
                _config.RconHost,
                _config.RconPort,
                _config.RconPassword,
                "players");

            if (string.IsNullOrWhiteSpace(response)
                || response.StartsWith("RCON error:", StringComparison.OrdinalIgnoreCase))
            {
                string errorText = string.IsNullOrWhiteSpace(response)
                    ? Ui("rcon.noResponse")
                    : response["RCON error:".Length..].Trim();

                SendToWeb("rcon_test_result", new
                {
                    success = false,
                    message = errorText
                });
                return;
            }

            SendToWeb("rcon_test_result", new
            {
                success = true,
                message = Ui("rcon.connectionOk")
            });
        }
        catch (Exception ex)
        {
            SendToWeb("rcon_test_result", new
            {
                success = false,
                message = ex.Message
            });
        }
    }

    private async Task HandleSendRconCommandAsync(JsonElement data)
    {
        string command = string.Empty;
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("command", out JsonElement commandElement)
            && commandElement.ValueKind == JsonValueKind.String)
        {
            command = commandElement.GetString()?.Trim() ?? string.Empty;
        }

        if (string.IsNullOrWhiteSpace(command))
        {
            SendToWeb("rcon_response", new { success = false, response = Ui("rcon.noCommand") });
            return;
        }

        if (string.Equals(command.TrimStart('/'), "quit", StringComparison.OrdinalIgnoreCase))
            _expectedServerExitPid = _serverBootMonitor.Snapshot.ProcessId;

        string response = await _rconManager.SendCommandAsync(
            _config.RconHost,
            _config.RconPort,
            _config.RconPassword,
            command);

        bool success = !string.IsNullOrWhiteSpace(response)
            && !response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase);

        SendToWeb("rcon_response", new
        {
            success,
            response = string.IsNullOrWhiteSpace(response) ? Ui("rcon.emptyResponse") : response
        });
    }

    private bool IsJavaServerOnline() => _serverProcessManager.IsPzServerJavaRunning();

    private async Task HandleGetServerStatusAsync(bool includePlayers = true)
    {
        _serverBootMonitor.Start();
        ServerBootSnapshot boot = _serverBootMonitor.Snapshot;
        string status = BootStateToStatus(boot.State);

        string players = "–";
        int playerCount = 0;
        int maxPlayers = TryGetConfiguredMaxPlayers();
        // RCON only works reliably once the server has finished booting.
        if (includePlayers && status == "online" && !string.IsNullOrWhiteSpace(_config.RconPassword))
        {
            try
            {
                string response = await _rconManager.SendCommandAsync(
                    _config.RconHost,
                    _config.RconPort,
                    _config.RconPassword,
                    "players",
                    TimeSpan.FromSeconds(4));

                if (!string.IsNullOrWhiteSpace(response)
                    && !response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase))
                {
                    players = response.Trim();
                    playerCount = CountPlayersFromRcon(response);
                }
            }
            catch
            {
                players = "–";
            }
        }

        ServerBootSnapshot latestBoot = _serverBootMonitor.Snapshot;
        string latestStatus = BootStateToStatus(latestBoot.State);
        if (!string.Equals(latestStatus, status, StringComparison.Ordinal))
        {
            status = latestStatus;
            if (!string.Equals(status, "online", StringComparison.Ordinal))
            {
                players = "–";
                playerCount = 0;
            }
        }

        string lastRestart = _lastRestartTime.HasValue
            ? _lastRestartTime.Value.ToString("dd.MM.yyyy HH:mm:ss")
            : Ui("server.noRestartYet");

        string rconAddress = $"{_config.RconHost}:{_config.RconPort}";
        var payload = new
        {
            status,
            rconConfigured = IsRconConfigured(),
            address = TryGetConfiguredGameAddress() ?? string.Empty,
            rconAddress,
            players,
            playerCount,
            maxPlayers,
            lastRestart
        };

        SendToWeb("server_status", payload);
    }

    private string? TryGetConfiguredGameAddress()
    {
        try
        {
            string? path = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return null;

            Dictionary<string, string> ini = IniManager.ReadIni(path);
            return ServerGameAddressResolver.TryFormat(ini);
        }
        catch
        {
            return null;
        }
    }

    private static int CountPlayersFromRcon(string response)
    {
        var header = System.Text.RegularExpressions.Regex.Match(
            response,
            @"Players connected\s*\((\d+)\)",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);
        if (header.Success && int.TryParse(header.Groups[1].Value, out int fromHeader))
            return fromHeader;

        return PlayerListParser.Parse(response).Count;
    }

    private int TryGetConfiguredMaxPlayers()
    {
        try
        {
            string? path = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return 0;

            Dictionary<string, string> ini = IniManager.ReadIni(path);
            if (ini.TryGetValue("MaxPlayers", out string? raw)
                && int.TryParse(raw, out int max)
                && max > 0)
            {
                return max;
            }
        }
        catch
        {
            // ignore
        }

        return 0;
    }

    private async Task<int> GetOnlinePlayerCountAsync()
    {
        string response = await _rconManager.SendCommandAsync(
            _config.RconHost,
            _config.RconPort,
            _config.RconPassword,
            "players");

        if (string.IsNullOrWhiteSpace(response)
            || response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(response) ? "Empty RCON players response." : response);
        }

        return PlayerListParser.Parse(response).Count;
    }

    private async Task<int?> TryGetPlayerCountAsync()
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_config.RconPassword))
                return null;

            string response = await _rconManager.SendCommandAsync(
                _config.RconHost,
                _config.RconPort,
                _config.RconPassword,
                "players");

            if (string.IsNullOrWhiteSpace(response)
                || response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return PlayerListParser.Parse(response).Count;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Shared clean shutdown + start used by scheduled/manual restart and mod-update restart.
    /// </summary>
}
