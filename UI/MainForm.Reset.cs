using System.Text.Json;

namespace ZomboidManager;

public partial class MainForm
{
    private void HandleGetResetMapInfo()
    {
        // Counting the files of a large save takes a while; keep the window responsive.
        _ = Task.Run(() =>
        {
            try
            {
                string? dataPath = ServerDataPathResolver.ResolveConfigured(_config).DataPath;
                bool running = _serverProcessManager.IsPzServerJavaRunning();
                WorldResetInfo info = WorldResetManager.GetInfo(dataPath, _config.LastIniFilePath);
                SendToWeb("reset_map_info", new
                {
                    success = info.Configured && info.WorldPath.Length > 0,
                    configured = info.Configured,
                    worldName = info.WorldName,
                    worldPath = info.WorldPath,
                    worldExists = info.WorldExists,
                    fileCount = info.FileCount,
                    sizeLabel = info.Bytes > 0 ? FormatSize(info.Bytes) : "",
                    hasPlayersDb = info.HasPlayersDb,
                    serverRunning = running,
                    rconConfigured = IsRconConfigured()
                });
            }
            catch (Exception ex)
            {
                SendToWeb("reset_map_info", new { success = false, message = ex.Message });
            }
        });
    }

    private async Task HandleResetMapAsync(string modeValue, bool backupFirst, bool startAfter)
    {
        void Reply(bool success, string message, bool cancelled = false)
        {
            SendToWeb("backup_result", new { operation = "reset", success, cancelled, message });
            SendToWeb("log", message);
        }


        WorldResetMode mode;
        switch (modeValue)
        {
            case "full":
                mode = WorldResetMode.Full;
                break;
            case "keepPlayers":
                mode = WorldResetMode.KeepPlayers;
                break;
            default:
                Reply(false, Ui("reset.badMode", modeValue));
                return;
        }

        if (_backupInProgress)
        {
            Reply(false, Ui("reset.busy"));
            return;
        }

        if (IsServerMaintenanceActive)
        {
            Reply(false, ResolveMaintenanceBlockMessage("restart.inProgress"));
            return;
        }

        string? dataPath = ServerDataPathResolver.ResolveConfigured(_config).DataPath;
        WorldResetInfo info = WorldResetManager.GetInfo(dataPath, _config.LastIniFilePath, countFiles: false);
        if (!info.Configured || info.WorldPath.Length == 0 || !info.WorldExists)
        {
            Reply(false, Ui("reset.notFound", string.IsNullOrWhiteSpace(info.WorldName) ? "?" : info.WorldName));
            return;
        }

        _backupInProgress = true;
        _worldResetInFlight = true;
        var cts = new CancellationTokenSource();
        _backupCts = cts;
        CancellationToken token = cts.Token;
        bool finished = false;
        bool startServer = false;
        bool backupCreated = false;
        string backupName = string.Empty;
        SendBackupProgress("reset", true, null, cancellable: true, phase: Ui("reset.progressWait"));

        try
        {
            await Task.Run(() => _serverBootMonitor.EvaluateAsync());
            bool javaRunning = await Task.Run(_serverProcessManager.IsPzServerJavaRunning);
            bool wasRunning = ServerStartGuard.ShouldBlockStart(_serverBootMonitor.Snapshot.State, javaRunning);
            string? errorMessage = null;
            bool cancelled = false;
            bool success = false;
            string finalMessage = string.Empty;

            if (wasRunning)
            {
                if (!IsRconConfigured())
                {
                    errorMessage = Ui("reset.stopFailed", Ui("server.rconRequiredStop"));
                }
                else
                {
                    SendBackupProgress("reset", true, null, cancellable: false, phase: Ui("reset.stoppingServer"));
                    string? stopError = await StopServerForOperationAsync();

                    if (stopError is not null)
                        errorMessage = Ui("reset.stopFailed", stopError);
                }
            }

            if (errorMessage is null && backupFirst)
            {
                if (token.IsCancellationRequested)
                {
                    cancelled = true;
                    errorMessage = Ui("reset.cancelled");
                    startServer = startAfter;
                }
                else
                {
                    SendBackupProgress("reset", true, null, cancellable: true, phase: Ui("reset.creatingBackup"));
                    var backupProgress = new Progress<BackupProgressUpdate>(update =>
                    {
                        if (!finished && !token.IsCancellationRequested)
                            SendBackupProgress("reset", true, update, cancellable: true);
                    });
                    AppConfig snapshot = CloneConfigForBackup(_config);
                    BackupResult backup = await Task.Run(
                        () => BackupManager.CreateBackup(snapshot, backupProgress, token),
                        token);
                    if (backup.Cancelled)
                    {
                        cancelled = true;
                        errorMessage = Ui("reset.cancelled");
                        startServer = startAfter;
                    }
                    else if (!backup.Success)
                    {
                        errorMessage = Ui("reset.backupFailed", backup.Message);
                        startServer = startAfter;
                    }
                    else
                    {
                        backupCreated = true;
                        backupName = Path.GetFileName(backup.Path ?? "");
                        SendToWeb("log", Ui("backup.resultCreated", backup.FileCount, backupName));
                    }
                }
            }

            if (errorMessage is null)
            {
                if (token.IsCancellationRequested)
                {
                    cancelled = true;
                    errorMessage = Ui("reset.cancelled");
                    startServer = startAfter;
                }
                else
                {
                    SendBackupProgress("reset", true, null, cancellable: false, phase: Ui("reset.deletingWorld"));
                    WorldResetResult result = await Task.Run(() => WorldResetManager.Reset(
                        dataPath,
                        _config.LastIniFilePath,
                        mode,
                        () => _serverProcessManager.IsPzServerJavaRunning()));

                    success = result.Success;
                    if (result.Success)
                    {
                        bool keepPlayers = mode == WorldResetMode.KeepPlayers;
                        finalMessage = (keepPlayers, backupCreated) switch
                        {
                            (true, true) => Ui("reset.doneKeepPlayersWithBackup", info.WorldName, result.FileCount, backupName),
                            (true, false) => Ui("reset.doneKeepPlayers", info.WorldName, result.FileCount),
                            (false, true) => Ui("reset.doneWithBackup", info.WorldName, result.FileCount, backupName),
                            _ => Ui("reset.done", info.WorldName, result.FileCount)
                        };
                        if (!string.IsNullOrWhiteSpace(result.LeftoverPath))
                            finalMessage += " " + Ui("reset.leftover", result.LeftoverPath);
                        startServer = startAfter;
                    }
                    else
                    {
                        finalMessage = result.Status switch
                        {
                            WorldResetStatus.ServerRunning => Ui("reset.serverRunning"),
                            WorldResetStatus.WorldNotFound or WorldResetStatus.InvalidWorldName =>
                                Ui("reset.notFound", info.WorldName),
                            WorldResetStatus.RollbackFailed =>
                                Ui("reset.rollbackFailed", result.LeftoverPath ?? result.Detail),
                            _ => Ui("reset.failed", result.Detail)
                        };
                        startServer = startAfter
                            && result.Status is not (WorldResetStatus.RollbackFailed or WorldResetStatus.ServerRunning);
                    }
                }
            }

            if (errorMessage is not null)
                Reply(false, errorMessage, cancelled);
            else
                Reply(success, finalMessage);
        }
        catch (OperationCanceledException)
        {
            Reply(false, Ui("reset.cancelled"), cancelled: true);
            startServer = startAfter;
        }
        catch (Exception ex)
        {
            Reply(false, Ui("reset.failed", ex.Message));
            startServer = startAfter;
        }
        finally
        {
            finished = true;
            _backupInProgress = false;
            _worldResetInFlight = false;
            _backupCts = null;
            cts.Dispose();
            SendBackupProgress("reset", false, null, cancellable: false);
            if (backupCreated)
                HandleListBackups();
            HandleGetResetMapInfo();
        }

        if (startServer)
            HandleStartServer();
    }
}
