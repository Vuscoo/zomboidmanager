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

    private async Task HandleCreateBackupAsync(bool fromScheduler = false)
    {
        if (_backupInProgress)
        {
            SendToWeb("backup_result", new
            {
                success = false,
                message = Ui("backup.alreadyRunning")
            });
            return;
        }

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

            SendToWeb("backup_result", new
            {
                success = result.Success,
                cancelled = result.Cancelled,
                message = displayMessage,
                path = result.Path,
                fileCount = result.FileCount
            });
            if (result.Success)
            {
                HandleListBackups();
                if (fromScheduler)
                {
                    SendToWeb("log", Ui("backup.completed", displayMessage));
                    _backupScheduler.MarkOneTimeDone();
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
    }

    private static AppConfig CloneConfigForBackup(AppConfig source) => new()
    {
        ServerPath = source.ServerPath,
        ZomboidDataPath = source.ZomboidDataPath,
        ZomboidUserPath = source.ZomboidUserPath,
        LastIniFilePath = source.LastIniFilePath
    };

    private void HandleListBackups()
    {
        List<BackupInfo> backups = BackupManager.ListBackups();
        SendToWeb("backup_list", new
        {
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
