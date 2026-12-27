using System.Globalization;
using System.Text.Json;

namespace ZomboidManager;

public partial class MainForm
{
    private bool _mapReloadInFlight;

    private static bool IsMapReloadBackup(BackupInfo backup) =>
        backup.IsZip && backup.Name.Contains("_before-map-reload", StringComparison.OrdinalIgnoreCase);

    /// <summary>Also true while a server that was just launched has no Java process yet.</summary>
    private bool IsServerRunningOrStarting() =>
        ServerStartGuard.ShouldBlockStart(
            _serverBootMonitor.Snapshot.State,
            _serverProcessManager.IsPzServerJavaRunning());

    private void HandleGetMapReloadInfo()
    {
        _ = Task.Run(() =>
        {
            try
            {
                string? dataPath = ServerDataPathResolver.ResolveConfigured(_config).DataPath;
                MapReloadInfo info = MapReloadManager.GetInfo(_config, dataPath, _config.LastIniFilePath);
                bool running = IsServerRunningOrStarting();
                object payload = new
                {
                    success = info.Configured && info.WorldPath.Length > 0,
                    configured = info.Configured,
                    worldName = info.WorldName,
                    worldPath = info.WorldPath,
                    worldExists = info.WorldExists,
                    savedChunks = info.SavedChunks,
                    savedChunkData = info.SavedChunkData,
                    savedChunksByCell = info.SavedChunksByCell,
                    serverRunning = running,
                    rconConfigured = IsRconConfigured(),
                    minCellX = info.MinCellX,
                    maxCellX = info.MaxCellX,
                    minCellY = info.MinCellY,
                    maxCellY = info.MaxCellY,
                    chunksPerCell = MapReloadManager.ChunksPerCell,
                    backgroundUrl = info.BackgroundUrl,
                    baseImageMinCellX = info.BaseImageMinCellX,
                    baseImageMaxCellX = info.BaseImageMaxCellX,
                    baseImageMinCellY = info.BaseImageMinCellY,
                    baseImageMaxCellY = info.BaseImageMaxCellY,
                    sources = info.Sources.Select(source => new
                    {
                        id = source.Id,
                        name = source.Name,
                        mapFolder = source.MapFolder,
                        kind = source.Kind,
                        modName = source.ModName,
                        workshopId = source.WorkshopId,
                        zoneOnly = source.ZoneOnly,
                        cellCount = source.CellCount,
                        minCellX = source.MinCellX,
                        maxCellX = source.MaxCellX,
                        minCellY = source.MinCellY,
                        maxCellY = source.MaxCellY,
                        overlapWithBase = source.OverlapWithBase,
                        conflictsWith = source.ConflictsWith,
                        cells = source.Kind == "mod" && source.Cells.Count > 0
                            ? source.Cells.Select(c => new[] { c.X, c.Y }).ToArray()
                            : null
                    }).ToArray(),
                    conflicts = info.Conflicts,
                    backups = BackupManager.ListBackups().Where(IsMapReloadBackup).Select(b => new
                    {
                        name = b.Name,
                        createdAt = b.CreatedAt.ToString("yyyy-MM-dd HH:mm:ss"),
                        sizeLabel = b.SizeBytes > 0 ? FormatSize(b.SizeBytes) : ""
                    }).ToArray()
                };
                SendToWeb("map_reload_info", payload);
            }
            catch (Exception ex)
            {
                SendToWeb("map_reload_info", new { success = false, message = ex.Message });
            }
        });
    }

    private static bool ReadMapReloadRequest(
        JsonElement data,
        out MapReloadMode mode,
        out HashSet<(int X, int Y)> wholeCells,
        out HashSet<(int X, int Y)> partialChunks)
    {
        wholeCells = new HashSet<(int X, int Y)>();
        partialChunks = new HashSet<(int X, int Y)>();
        mode = MapReloadMode.Selected;
        if (data.ValueKind != JsonValueKind.Object)
            return false;

        string modeValue = ReadJsonString(data, "mode");
        if (string.Equals(modeValue, "except", StringComparison.OrdinalIgnoreCase))
            mode = MapReloadMode.ExceptSelected;
        else if (modeValue.Length > 0 && !string.Equals(modeValue, "selected", StringComparison.OrdinalIgnoreCase))
            return false;

        if (data.TryGetProperty("wholeCells", out JsonElement cells) && cells.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in cells.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String
                    && MapReloadManager.TryParseCellKey(item.GetString(), out (int X, int Y) cell))
                    wholeCells.Add(cell);
            }
        }

        if (data.TryGetProperty("partialChunks", out JsonElement chunks) && chunks.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in chunks.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String
                    && MapReloadManager.TryParseChunkKey(item.GetString(), out (int X, int Y) chunk))
                    partialChunks.Add(chunk);
            }
        }

        return true;
    }

    /// <summary>"Everything except" without an exclusion would wipe the whole map; Reset Map is the tool for that.</summary>
    private static bool IsEmptyExclusion(
        MapReloadMode mode,
        HashSet<(int X, int Y)> wholeCells,
        HashSet<(int X, int Y)> partialChunks) =>
        mode == MapReloadMode.ExceptSelected && wholeCells.Count == 0 && partialChunks.Count == 0;

    private void HandlePreviewMapReload(JsonElement data)
    {
        if (!ReadMapReloadRequest(data, out MapReloadMode mode, out HashSet<(int X, int Y)> wholeCells, out HashSet<(int X, int Y)> chunks))
        {
            SendToWeb("map_reload_preview", new { success = false, message = Ui("mapReload.badRequest") });
            return;
        }

        _ = Task.Run(() =>
        {
            try
            {
                string? dataPath = ServerDataPathResolver.ResolveConfigured(_config).DataPath;
                string worldName = WorldResetManager.TryGetWorldName(_config.LastIniFilePath) ?? "";
                string worldPath = WorldResetManager.ResolveWorldPath(dataPath, worldName) ?? "";
                MapReloadPlan plan = MapReloadManager.BuildPlan(worldPath, mode, wholeCells, chunks);
                bool running = IsServerRunningOrStarting();
                bool needsSelection = IsEmptyExclusion(mode, wholeCells, chunks);
                SendToWeb("map_reload_preview", new
                {
                    success = true,
                    needsSelection,
                    canApply = !needsSelection && plan.TotalFiles > 0 && !(running && !IsRconConfigured()),
                    files = plan.TotalFiles,
                    chunks = plan.ChunkFiles.Count,
                    isoregions = plan.IsoRegionFiles.Count,
                    cellFiles = plan.CellFiles.Count,
                    bytes = plan.TotalBytes,
                    sizeLabel = FormatSize(plan.TotalBytes),
                    wholeCells = plan.WholeCells,
                    partialChunks = plan.PartialChunks,
                    vehicles = plan.VehicleCount
                });
            }
            catch (Exception ex)
            {
                SendToWeb("map_reload_preview", new { success = false, message = ex.Message });
            }
        });
    }

    private async Task HandleApplyMapReloadAsync(JsonElement data)
    {
        void Reply(bool success, string message, bool cancelled = false, string? backupName = null)
        {
            SendToWeb("map_reload_result", new { success, cancelled, message, backupName });
            SendToWeb("log", message);
        }


        if (!ReadMapReloadRequest(data, out MapReloadMode mode, out HashSet<(int X, int Y)> wholeCells, out HashSet<(int X, int Y)> chunks)
            || IsEmptyExclusion(mode, wholeCells, chunks))
        {
            Reply(false, Ui("mapReload.badRequest"));
            return;
        }

        if (_backupInProgress)
        {
            Reply(false, Ui("mapReload.busy"));
            return;
        }

        if (IsServerMaintenanceActive)
        {
            Reply(false, ResolveMaintenanceBlockMessage("restart.inProgress"));
            return;
        }

        string? dataPath = ServerDataPathResolver.ResolveConfigured(_config).DataPath;
        string worldName = WorldResetManager.TryGetWorldName(_config.LastIniFilePath) ?? "";
        string worldPath = WorldResetManager.ResolveWorldPath(dataPath, worldName) ?? "";
        if (string.IsNullOrWhiteSpace(dataPath) || string.IsNullOrWhiteSpace(worldPath) || !Directory.Exists(worldPath))
        {
            Reply(false, Ui("mapReload.noWorld", string.IsNullOrWhiteSpace(worldName) ? "?" : worldName));
            return;
        }

        _backupInProgress = true;
        _mapReloadInFlight = true;
        var cts = new CancellationTokenSource();
        _backupCts = cts;
        CancellationToken token = cts.Token;
        bool finished = false;
        bool startServer = false;
        bool wasRunning = false;
        string trashPath = "";
        bool moved = false;
        int deletedVehicles = 0;
        SendBackupProgress("map-reload", true, null, cancellable: true, phase: Ui("mapReload.progressWait"));

        try
        {
            MapReloadPlan plan = await Task.Run(() => MapReloadManager.BuildPlan(worldPath, mode, wholeCells, chunks));
            if (plan.TotalFiles == 0)
            {
                Reply(false, Ui("mapReload.nothingToReset"));
                return;
            }

            await Task.Run(() => _serverBootMonitor.EvaluateAsync());
            bool javaRunning = await Task.Run(_serverProcessManager.IsPzServerJavaRunning);
            wasRunning = ServerStartGuard.ShouldBlockStart(_serverBootMonitor.Snapshot.State, javaRunning);
            if (wasRunning)
            {
                if (!IsRconConfigured())
                {
                    Reply(false, Ui("mapReload.stopFailed", Ui("server.rconRequiredStop")));
                    return;
                }

                SendBackupProgress("map-reload", true, null, cancellable: false, phase: Ui("mapReload.stoppingServer"));
                string? stopError = await StopServerForOperationAsync();
                if (stopError is not null)
                {
                    Reply(false, Ui("mapReload.stopFailed", stopError));
                    return;
                }
            }

            // Mandatory full save backup before any map file is moved.
            SendBackupProgress("map-reload", true, null, cancellable: true, phase: Ui("mapReload.creatingBackup"));
            var backupProgress = new Progress<BackupProgressUpdate>(update =>
            {
                if (!finished && !token.IsCancellationRequested)
                    SendBackupProgress("map-reload", true, update, cancellable: true);
            });
            AppConfig snapshot = CloneConfigForBackup(_config);
            BackupResult backup = await Task.Run(
                () => BackupManager.CreateBackup(snapshot, backupProgress, token, "_before-map-reload"),
                token);
            if (backup.Cancelled)
            {
                Reply(false, Ui("mapReload.cancelled"), cancelled: true);
                startServer = wasRunning;
                return;
            }
            if (!backup.Success)
            {
                Reply(false, Ui("mapReload.backupFailed", backup.Message));
                startServer = wasRunning;
                return;
            }

            if (token.IsCancellationRequested)
            {
                Reply(false, Ui("mapReload.cancelled"), cancelled: true);
                startServer = wasRunning;
                return;
            }

            SendBackupProgress("map-reload", true, null, cancellable: false, phase: Ui("mapReload.movingFiles"));
            if (await Task.Run(_serverProcessManager.IsPzServerJavaRunning))
            {
                Reply(false, Ui("mapReload.serverRunning"));
                return;
            }

            // The server saves more chunks and vehicles while it stops, so the first plan is outdated.
            plan = await Task.Run(() => MapReloadManager.BuildPlan(worldPath, mode, wholeCells, chunks));
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss", CultureInfo.InvariantCulture);
            trashPath = Path.Combine(dataPath, "Saves", "MapReloadTrash", stamp);
            MapReloadMoveResult move = await Task.Run(() => MapReloadManager.MoveToTrash(worldPath, plan.AllFiles, trashPath));
            if (!move.Success)
            {
                Reply(false, Ui("mapReload.failed", move.Error));
                startServer = wasRunning;
                return;
            }

            moved = true;
            if (plan.VehicleIds.Count > 0)
            {
                (bool Success, int Deleted, string Error) vehicleDelete =
                    await Task.Run(() => MapReloadManager.DeleteVehicles(worldPath, plan.VehicleIds));
                if (!vehicleDelete.Success)
                {
                    if (MapReloadManager.RestoreFromTrash(trashPath, worldPath, out _))
                        moved = false;
                    Reply(false, Ui("mapReload.vehicleDeleteFailed", vehicleDelete.Error));
                    startServer = wasRunning;
                    return;
                }
                deletedVehicles = vehicleDelete.Deleted;
            }

            MapReloadManager.DeleteTrash(move.TrashPath);
            moved = false;
            string backupName = Path.GetFileName(backup.Path ?? "");
            string message = Ui(
                "mapReload.done",
                plan.TotalFiles,
                plan.CellsAffected,
                plan.ChunkFiles.Count,
                deletedVehicles,
                backupName);
            Reply(true, message, backupName: backupName);
            startServer = wasRunning;
        }
        catch (OperationCanceledException)
        {
            Reply(false, Ui("mapReload.cancelled"), cancelled: true);
            startServer = wasRunning;
        }
        catch (Exception ex)
        {
            Reply(false, Ui("mapReload.failed", ex.Message));
            startServer = wasRunning;
        }
        finally
        {
            finished = true;
            if (moved && trashPath.Length > 0)
            {
                // Patch failed after moving files: put the previous chunks back before restarting.
                // Without them the server would generate those chunks again, so it stays stopped then.
                if (!MapReloadManager.RestoreFromTrash(trashPath, worldPath, out _))
                    startServer = false;
            }
            _backupInProgress = false;
            _mapReloadInFlight = false;
            _backupCts = null;
            cts.Dispose();
            SendBackupProgress("map-reload", false, null, cancellable: false);
            HandleListBackups();
            // Inside finally: the early returns above must bring a stopped server back, too.
            if (startServer)
                HandleStartServer();
            HandleGetMapReloadInfo();
        }
    }

    private void HandleReleaseMapReloadCache()
    {
        MapReloadManager.ClearBackgroundCache();
    }

    private void HandleDeleteMapReloadBackup(JsonElement data)
    {
        string name = ReadJsonString(data, "name");
        BackupInfo? backup = string.IsNullOrWhiteSpace(name) || Path.GetFileName(name) != name
            ? null
            : BackupManager.ListBackups().FirstOrDefault(b => IsMapReloadBackup(b) && string.Equals(b.Name, name, StringComparison.OrdinalIgnoreCase));
        if (backup is null)
        {
            SendToWeb("map_reload_backup_deleted", new { success = false, name, message = Ui("mapReload.backupNotFound") });
            return;
        }

        try
        {
            File.Delete(backup.Path);
            SendToWeb("map_reload_backup_deleted", new { success = true, name = backup.Name, message = Ui("mapReload.backupDeleted", backup.Name) });
            HandleListBackups();
        }
        catch (Exception ex)
        {
            SendToWeb("map_reload_backup_deleted", new { success = false, name = backup.Name, message = Ui("mapReload.backupDeleteFailed", ex.Message) });
        }
    }
}
