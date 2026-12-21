using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private void WireBackupSchedulerEvents()
    {
        _backupScheduler.BackupDue += () =>
        {
            SendToWeb("log", Ui("backup.scheduledTriggered"));
            _ = HandleCreateBackupAsync(fromScheduler: true);
        };
        _backupScheduler.ScheduleDisabled += () =>
        {
            _config.BackupSchedule = _backupScheduler.Schedule;
            ConfigManager.Save(_config);
            SendToWeb("backup_schedule_status", _backupScheduler.BuildStatusPayload());
            SendToWeb("log", Ui("backup.oneTimeDisabled"));
        };
    }

    private void RestoreBackupScheduleFromConfig()
    {
        _config.BackupSchedule = BackupScheduler.Normalize(_config.BackupSchedule);
        _backupScheduler.UpdateSchedule(_config.BackupSchedule);
    }

    private void CancelBackupInProgress()
    {
        try
        {
            _backupCts?.Cancel();
            SendToWeb("log", Ui("backup.cancelRequested"));
        }
        catch
        {
            // ignore
        }
    }

    /// <returns>True when a complete backup was created.</returns>
    private async Task<bool> HandleCreateBackupAsync(bool fromScheduler = false)
    {
        if (_backupInProgress)
        {
            SendToWeb("backup_result", new
            {
                success = false,
                message = Ui(_worldResetInFlight ? "reset.inProgress" : "backup.alreadyRunning")
            });
            return false;
        }

        bool created = false;
        _backupInProgress = true;
        _backupCts?.Dispose();
        _backupCts = new CancellationTokenSource();
        CancellationToken token = _backupCts.Token;

        SendToWeb("backup_progress", new
        {
            active = true,
            done = 0,
            total = 0,
            percent = 0,
            file = "",
            cancellable = true
        });

        AppConfig snapshot = CloneConfigForBackup(_config);
        try
        {
            var progress = new Progress<BackupProgressUpdate>(p =>
            {
                if (token.IsCancellationRequested)
                    return;
                SendToWeb("backup_progress", new
                {
                    active = true,
                    done = p.Done,
                    total = p.Total,
                    percent = p.Percent,
                    file = p.CurrentFile,
                    cancellable = true
                });
            });

            BackupPreSaveResult preSave = await SaveWorldBeforeBackupAsync(token);

            BackupResult result = await Task.Run(
                () => BackupManager.CreateBackup(snapshot, progress, token),
                token).ConfigureAwait(true);

            SendToWeb("backup_progress", new
            {
                active = false,
                done = result.FileCount,
                total = result.FileCount,
                percent = result.Success ? 100 : 0,
                file = "",
                cancellable = false
            });
            string displayMessage = result.Cancelled
                ? Ui("backup.cancelledMessage")
                : result.Success
                    ? Ui("backup.resultCreated", result.FileCount, Path.GetFileName(result.Path ?? ""))
                    : result.Message;
            if (result.Success && preSave.MayBeOutdated)
            {
                displayMessage += " " + (preSave.Outcome == BackupPreSaveOutcome.RconNotConfigured
                    ? Ui("backup.notSavedNoRcon")
                    : Ui("backup.notSavedUnconfirmed", preSave.Response));
            }

            SendToWeb("backup_result", new
            {
                success = result.Success,
                cancelled = result.Cancelled,
                message = displayMessage,
                path = result.Path,
                fileCount = result.FileCount,
                mayBeOutdated = preSave.MayBeOutdated
            });
            created = result.Success;
            if (result.Success)
            {
                await PruneOldBackupsAsync(result.Path!);
                HandleListBackups();
                if (fromScheduler)
                {
                    SendToWeb("log", Ui("backup.completed", displayMessage));
                    _backupScheduler.MarkOneTimeDone();
                }
                else if (preSave.MayBeOutdated)
                {
                    SendToWeb("log", displayMessage);
                }
            }
            else if (fromScheduler)
            {
                SendToWeb("log", result.Cancelled
                    ? Ui("backup.cancelled")
                    : Ui("backup.failed", result.Message));
            }
        }
        catch (OperationCanceledException)
        {
            SendToWeb("backup_progress", new
            {
                active = false,
                done = 0,
                total = 0,
                percent = 0,
                file = "",
                cancellable = false
            });
            SendToWeb("backup_result", new
            {
                success = false,
                cancelled = true,
                message = Ui("backup.cancelledMessage")
            });
            if (fromScheduler)
                SendToWeb("log", Ui("backup.cancelled"));
        }
        catch (Exception ex)
        {
            SendToWeb("backup_progress", new
            {
                active = false,
                done = 0,
                total = 0,
                percent = 0,
                file = "",
                cancellable = false
            });
            SendToWeb("backup_result", new
            {
                success = false,
                cancelled = false,
                message = ex.Message
            });
            if (fromScheduler)
                SendToWeb("log", Ui("backup.failed", ex.Message));
        }
        finally
        {
            _backupInProgress = false;
            try { _backupCts?.Dispose(); } catch { /* ignore */ }
            _backupCts = null;
        }

        return created;
    }

    private async Task<BackupPreSaveResult> SaveWorldBeforeBackupAsync(CancellationToken token)
    {
        bool running = await Task.Run(_serverProcessManager.IsPzServerJavaRunning, token);
        bool rconConfigured = IsRconConfigured();
        if (running && rconConfigured)
        {
            SendToWeb("backup_progress", new
            {
                active = true,
                done = 0,
                total = 0,
                percent = 0,
                file = Ui("backup.savingWorld"),
                cancellable = true
            });
            SendToWeb("server_console", new { line = Ui("rcon.prefix", "save") });
        }

        BackupPreSaveResult result = await BackupPreSave.RunAsync(
            running,
            rconConfigured,
            ct => _rconManager.SendCommandAsync(
                _config.RconHost,
                _config.RconPort,
                _config.RconPassword,
                "save",
                TimeSpan.FromSeconds(15),
                ct,
                allowRetry: true),
            BackupPreSave.DefaultSettleDelay,
            token);
        if (result.Response.Length > 0)
            SendToWeb("server_console", new { line = Ui("rcon.response", result.Response) });
        return result;
    }

    private async Task HandleRestoreBackupAsync(string backupName, bool stopServer, bool startAfter)
    {
        void Reply(bool success, string message, bool cancelled = false)
        {
            SendToWeb("backup_result", new { operation = "restore", success, cancelled, message });
            SendToWeb("log", message);
        }

        void PushProgress(bool active, BackupProgressUpdate? update, bool cancellable) =>
            SendBackupProgress("restore", active, update, cancellable);

        if (_backupInProgress)
        {
            Reply(false, Ui(_worldResetInFlight ? "reset.inProgress" : (_backupRestoreInFlight ? "backup.restoreRunning" : "backup.alreadyRunning")));
            return;
        }

        if (IsServerMaintenanceActive)
        {
            Reply(false, ResolveMaintenanceBlockMessage("restart.inProgress"));
            return;
        }

        // Only names from our own list are accepted, never a path from the page.
        BackupInfo? backup = BackupManager.ListBackups().FirstOrDefault(b =>
            b.IsZip && string.Equals(b.Name, backupName, StringComparison.OrdinalIgnoreCase));
        if (backup is null)
        {
            Reply(false, Ui("backup.restoreNotFound", backupName));
            return;
        }

        _config.RestoreStartAfter = startAfter;
        ConfigManager.Save(_config);
        bool stoppedHere = false;
        bool startServer = false;
        _backupInProgress = true;
        _backupRestoreInFlight = true;
        var cts = new CancellationTokenSource();
        _backupCts = cts;
        CancellationToken token = cts.Token;
        bool finished = false;
        PushProgress(true, null, cancellable: true);

        try
        {
            await Task.Run(() => _serverBootMonitor.EvaluateAsync());
            bool javaRunning = await Task.Run(_serverProcessManager.IsPzServerJavaRunning);
            if (ServerStartGuard.ShouldBlockStart(_serverBootMonitor.Snapshot.State, javaRunning))
            {
                if (!IsRconConfigured())
                {
                    Reply(false, Ui("backup.restoreStopFailed", Ui("server.rconRequiredStop")));
                    return;
                }

                if (!stopServer)
                {
                    SendToWeb("confirm_restore_stop", new
                    {
                        name = backup.Name,
                        startAfter,
                        message = Ui("backup.restoreStopPrompt", backup.Name)
                    });
                    return;
                }

                PushProgress(
                    true,
                    new BackupProgressUpdate(0, 0, Ui("backup.restoreStoppingServer")),
                    cancellable: false);
                string? stopError;
                _userStopInProgress = true;
                try
                {
                    stopError = await EnsureServerStoppedAsync();
                }
                finally
                {
                    _userStopInProgress = false;
                }

                if (stopError is not null)
                {
                    Reply(false, Ui("backup.restoreStopFailed", stopError));
                    return;
                }

                stoppedHere = true;
                PushProgress(true, null, cancellable: true);
            }

            string? dataPath = ServerDataPathResolver.ResolveConfigured(_config).DataPath;
            bool swapping = false;
            var progress = new Progress<BackupProgressUpdate>(update =>
            {
                if (!finished && !swapping && !token.IsCancellationRequested)
                    PushProgress(true, update, cancellable: true);
            });
            IProgress<bool> swapStarted = new Progress<bool>(_ =>
            {
                swapping = true;
                if (!finished)
                    PushProgress(true, null, cancellable: false);
            });

            BackupRestoreResult result = await Task.Run(() => BackupRestorer.Restore(
                backup.Path,
                dataPath,
                BackupManager.GetBackupsRoot(),
                _serverProcessManager.IsPzServerJavaRunning,
                progress,
                () => swapStarted.Report(true),
                token));

            string safetyName = Path.GetFileName(result.SafetyBackupPath ?? "");
            string message = result.Status switch
            {
                BackupRestoreStatus.Success => safetyName.Length > 0
                    ? Ui("backup.restoreDone", result.Detail, result.FileCount, safetyName)
                    : Ui("backup.restoreDoneNoSafety", result.Detail, result.FileCount),
                BackupRestoreStatus.Cancelled => Ui("backup.restoreCancelled"),
                BackupRestoreStatus.InvalidBackup => Ui("backup.restoreInvalid", result.Detail),
                BackupRestoreStatus.DataFolderMissing => Ui("backup.restoreNoDataFolder"),
                BackupRestoreStatus.NotEnoughSpace => Ui("backup.restoreNoSpace", result.Detail),
                BackupRestoreStatus.SafetyBackupFailed => Ui("backup.restoreSafetyFailed", result.Detail),
                BackupRestoreStatus.ServerRunning => Ui("backup.restoreServerRunning"),
                BackupRestoreStatus.RollbackFailed => Ui("backup.restoreRollbackFailed", result.Detail, safetyName),
                _ => Ui("backup.restoreFailed", result.Detail)
            };
            if (result.Status is BackupRestoreStatus.Failed or BackupRestoreStatus.RollbackFailed)
                AppLog.Write($"Backup restore {result.Status}: {result.Detail}");

            Reply(result.Success, message, result.Status == BackupRestoreStatus.Cancelled);

            // Without a restore the world is unchanged, so a server stopped for it may run again.
            // After a failed rollback files are missing and it must stay off.
            startServer = startAfter
                && result.Status is not (BackupRestoreStatus.RollbackFailed or BackupRestoreStatus.ServerRunning)
                && (result.Success || stoppedHere);
        }
        catch (Exception ex)
        {
            Reply(false, Ui("backup.restoreFailed", ex.Message));
        }
        finally
        {
            finished = true;
            _backupInProgress = false;
            _backupRestoreInFlight = false;
            _backupCts = null;
            cts.Dispose();
            PushProgress(false, null, cancellable: false);
            HandleListBackups();
        }

        if (startServer)
            HandleStartServer();
    }

    private void SendBackupProgress(
        string? operation,
        bool active,
        BackupProgressUpdate? update,
        bool cancellable,
        string? phase = null)
    {
        if (string.IsNullOrEmpty(operation))
        {
            SendToWeb("backup_progress", new
            {
                active,
                done = update?.Done ?? 0,
                total = update?.Total ?? 0,
                percent = update?.Percent ?? 0,
                file = phase ?? update?.CurrentFile ?? "",
                cancellable
            });
            return;
        }

        SendToWeb("backup_progress", new
        {
            operation,
            active,
            done = update?.Done ?? 0,
            total = update?.Total ?? 0,
            percent = update?.Percent ?? 0,
            file = phase ?? update?.CurrentFile ?? "",
            cancellable
        });
    }

    private static AppConfig CloneConfigForBackup(AppConfig source) => new()
    {
        ServerPath = source.ServerPath,
        ZomboidDataPath = source.ZomboidDataPath,
        ZomboidUserPath = source.ZomboidUserPath,
        LastIniFilePath = source.LastIniFilePath
    };

    private async Task PruneOldBackupsAsync(string newBackupPath)
    {
        int keep = BackupRetention.ClampKeepCount(_config.BackupKeepCount);
        try
        {
            BackupRetentionResult pruned = await Task.Run(() => BackupRetention.Prune(newBackupPath, keep));
            if (pruned.Deleted.Count > 0)
                SendToWeb("log", Ui("backup.pruned", pruned.Deleted.Count, string.Join(", ", pruned.Deleted)));
            if (pruned.Failed.Count > 0)
                SendToWeb("log", Ui("backup.pruneFailed", string.Join(", ", pruned.Failed)));
        }
        catch (Exception ex)
        {
            // The new backup is fine; a cleanup problem must not report it as failed.
            SendToWeb("log", Ui("backup.pruneFailed", ex.Message));
        }
    }

    private void HandleSaveBackupRetention(JsonElement data)
    {
        _config.BackupKeepCount = BackupRetention.ClampKeepCount(
            ReadJsonInt(data, "keepCount", _config.BackupKeepCount));
        ConfigManager.Save(_config);
        HandleListBackups();
        SendToWeb("log", _config.BackupKeepCount > 0
            ? Ui("backup.keepSaved", _config.BackupKeepCount)
            : Ui("backup.keepAllSaved"));
    }

    private void HandleListBackups()
    {
        List<BackupInfo> backups = BackupManager.ListBackups();
        SendToWeb("backup_list", new
        {
            keepCount = BackupRetention.ClampKeepCount(_config.BackupKeepCount),
            restoreStartAfter = _config.RestoreStartAfter,
            backups = backups.Select(b => new
            {
                name = b.Name,
                path = b.Path,
                createdAt = b.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                isZip = b.IsZip,
                sizeLabel = b.IsZip && b.SizeBytes > 0 ? FormatSize(b.SizeBytes) : ""
            })
        });
    }

    private void HandleGetBackupSchedule()
    {
        SendToWeb("backup_schedule_status", _backupScheduler.BuildStatusPayload());
    }

    private void HandleSaveBackupSchedule(JsonElement data)
    {
        var schedule = new BackupScheduleConfig();
        JsonElement root = data;
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("backupSchedule", out JsonElement nested)
            && nested.ValueKind == JsonValueKind.Object)
        {
            root = nested;
        }

        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("enabled", out JsonElement en))
            {
                schedule.Enabled = en.ValueKind switch
                {
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.String => bool.TryParse(en.GetString(), out bool b) && b,
                    _ => false
                };
            }

            schedule.Mode = root.TryGetProperty("mode", out JsonElement modeEl)
                ? modeEl.GetString() ?? "recurring"
                : "recurring";
            schedule.Time = root.TryGetProperty("time", out JsonElement timeEl)
                ? timeEl.GetString() ?? "03:00"
                : "03:00";
            schedule.OneTimeDateTime = root.TryGetProperty("oneTimeDateTime", out JsonElement ot)
                ? ot.GetString() ?? ""
                : "";

            if (root.TryGetProperty("days", out JsonElement daysEl) && daysEl.ValueKind == JsonValueKind.Array)
            {
                var days = new List<int>();
                foreach (JsonElement d in daysEl.EnumerateArray())
                {
                    if (d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out int n) && n is >= 0 and <= 6)
                        days.Add(n);
                    else if (d.ValueKind == JsonValueKind.String && int.TryParse(d.GetString(), out int p) && p is >= 0 and <= 6)
                        days.Add(p);
                }
                schedule.Days = days;
            }
        }

        _backupScheduler.UpdateSchedule(schedule);
        _config.BackupSchedule = _backupScheduler.Schedule;
        ConfigManager.Save(_config);
        SendToWeb("backup_schedule_status", _backupScheduler.BuildStatusPayload());
        SendToWeb("log", Ui("backup.scheduleSaved"));
    }

}
