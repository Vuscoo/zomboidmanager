using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private bool _modAddInFlight;
    private bool _modAddDownloadInFlight;
    private int? _modAddOrphanProcessId;
    private DateTime? _modAddOrphanStartTimeUtc;
    private CancellationTokenSource? _modAddCts;
    private ModAddPreviewSession? _modAddPreviewSession;
    private int _modListGeneration;
    private readonly Dictionary<string, WorkshopFileInfo?> _modWorkshopInfoCache =
        new(StringComparer.Ordinal);
    private readonly List<string> _discoveredWorkshopRoots = new();
    private string? _lastNotifiedAutoRestartMods;

    private bool IsModAddDownloadOrphanAlive()
    {
        if (_modAddOrphanProcessId is null)
            return false;

        if (WorkshopDownloader.IsProcessAlive(_modAddOrphanProcessId, _modAddOrphanStartTimeUtc))
            return true;

        _modAddOrphanProcessId = null;
        _modAddOrphanStartTimeUtc = null;
        return false;
    }

    private async Task HandleGetModListAsync()
    {
        int generation = ++_modListGeneration;
        try
        {
            string? path = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                SendToWeb("mod_list_data", new
                {
                    success = false,
                    message = Ui("config.noIniLoaded"),
                    mods = Array.Empty<object>()
                });
                return;
            }

            // Reading hundreds of Workshop folders takes a while and must not freeze the window.
            SendToWeb("mod_list_loading", new { active = true });
            var stamp = new FileInfo(path);
            long iniLength = stamp.Length;
            DateTime iniWriteTime = stamp.LastWriteTimeUtc;
            string? steamCmdPath = _lastResolvedSteamCmdPath;
            List<ManualModMapping> mappings = ManualModMappingHelper.Normalize(_config.ManualModMappings);
            (List<string> workshopIds, List<string> modIds, ModWorkshopScanResult scan) = await Task.Run(() =>
            {
                (List<string> workshop, List<string> mods) = IniManager.ParseModLists(IniManager.ReadIni(path));
                return (workshop, mods, ModWorkshopScanner.Scan(_config, steamCmdPath));
            });

            // A newer request is already loading and sends its own list.
            if (generation != _modListGeneration)
                return;

            SendModListPayload(path, workshopIds, modIds, mappings, scan);
            _ = EnrichAndCheckAsync();

            async Task EnrichAndCheckAsync()
            {
                ModWorkshopScanResult installed = await EnrichModListAsync(
                    path,
                    iniLength,
                    iniWriteTime,
                    workshopIds,
                    modIds,
                    mappings,
                    scan,
                    generation);
                await CheckModListAsync(
                    path,
                    iniLength,
                    iniWriteTime,
                    workshopIds,
                    modIds,
                    installed,
                    generation);
            }
        }
        catch (Exception ex)
        {
            if (generation == _modListGeneration)
            {
                SendToWeb("mod_list_data", new
                {
                    success = false,
                    message = ex.Message,
                    mods = Array.Empty<object>()
                });
            }
        }
        finally
        {
            if (generation == _modListGeneration)
                SendToWeb("mod_list_loading", new { active = false });
        }
    }

    private async Task HandleCheckModHealthAsync()
    {
        try
        {
            string? path = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                SendToWeb("mod_health_result", new
                {
                    success = false,
                    message = Ui("config.noIniLoaded")
                });
                return;
            }

            string? steamCmdPath = _lastResolvedSteamCmdPath;
            AppConfig configSnapshot = _config;
            ModHealthReport report = await Task.Run(() =>
            {
                (List<string> workshopIds, List<string> modIds) =
                    IniManager.ParseModLists(IniManager.ReadIni(path));
                ModWorkshopScanResult scan = ModWorkshopScanner.Scan(configSnapshot, steamCmdPath);
                string? serverBuild = SteamCmdUpdateHelper.ReadInstalledGameVersion(
                    configSnapshot.ServerPath,
                    ServerDataPathResolver.ResolveConfigured(configSnapshot).DataPath);
                return ModHealthChecker.Check(workshopIds, modIds, scan, serverBuild, configSnapshot.UiLanguage);
            });

            SendToWeb("mod_health_result", new
            {
                success = report.Success,
                message = report.Message,
                serverBuild = report.ServerBuild,
                checkedMods = report.CheckedMods,
                checkedWorkshopItems = report.CheckedWorkshopItems,
                errorCount = report.ErrorCount,
                warningCount = report.WarningCount,
                categoryCounts = report.CategoryCounts,
                issues = report.Issues.Select(issue => new
                {
                    category = issue.Category,
                    severity = issue.Severity,
                    title = issue.Title,
                    detail = issue.Detail,
                    suggestion = issue.Suggestion,
                    modIds = issue.ModIds,
                    modNames = issue.ModNames,
                    moveModId = issue.MoveModId,
                    moveBeforeModId = issue.MoveBeforeModId,
                    workshopIds = issue.WorkshopIds,
                    links = issue.Links.Select(link => new
                    {
                        label = link.Label,
                        url = link.Url
                    }).ToArray()
                }).ToArray()
            });
        }
        catch (Exception ex)
        {
            SendToWeb("mod_health_result", new
            {
                success = false,
                message = ex.Message
            });
        }
    }

    private void SendModListPayload(
        string path,
        IReadOnlyList<string> workshopIds,
        IReadOnlyList<string> modIds,
        IReadOnlyList<ManualModMapping> mappings,
        ModWorkshopScanResult scan)
    {
        ModListPresentation presentation = ModListPresenter.Build(
            workshopIds,
            modIds,
            scan,
            mappings);

        SendToWeb("mod_list_data", new
        {
            success = true,
            path,
            workshopCount = workshopIds.Count,
            modCount = modIds.Count,
            workshopIds,
            modIds,
            linkedCount = presentation.Rows.Count(row =>
                row.Status is "linked" or "manual"),
            localCount = presentation.Rows.Count(row => row.Status == "local"),
            unconfiguredCount = presentation.Rows.Count(row =>
                row.Status == "unconfigured"),
            unknownCount = presentation.Rows.Count(row =>
                row.Status is "unknown" or "ambiguous"),
            mappings = mappings.Select(ManualModMappingHelper.ToUiPayload),
            mods = presentation.Rows.Select(ModListPresenter.ToUiPayload),
            multiOptionGroups = presentation.MultiOptionGroups.Select(ModListPresenter.ToUiPayload),
            workshopOnly = presentation.WorkshopOnly.Select(ModListPresenter.ToUiPayload),
            scanRoots = scan.ScannedRoots,
            warningCount = presentation.Warnings.Count
        });
    }

    /// <returns>The installed mods, including those in an automatically found Workshop folder.</returns>
    private async Task<ModWorkshopScanResult> EnrichModListAsync(
        string path,
        long iniLength,
        DateTime iniWriteTimeUtc,
        IReadOnlyList<string> workshopIds,
        IReadOnlyList<string> modIds,
        IReadOnlyList<ManualModMapping> mappings,
        ModWorkshopScanResult scan,
        int generation)
    {
        try
        {
            bool hasWorkshopMetadata = scan.All.Any(candidate =>
                !string.IsNullOrWhiteSpace(candidate.WorkshopId));
            if (!hasWorkshopMetadata)
            {
                SendToWeb("mod_list_scan_status", new
                {
                    searching = true,
                    message = Ui("mod.searchingWorkshopFolder")
                });

                IReadOnlyList<string> discovered = _discoveredWorkshopRoots.Count > 0
                    ? _discoveredWorkshopRoots.ToList()
                    : await Task.Run(ModWorkshopScanner.FindWorkshopContentRootsOnFixedDrives)
                        .ConfigureAwait(true);

                foreach (string root in discovered)
                {
                    if (!_discoveredWorkshopRoots.Contains(
                            root,
                            StringComparer.OrdinalIgnoreCase))
                    {
                        _discoveredWorkshopRoots.Add(root);
                    }
                }

                if (_discoveredWorkshopRoots.Count > 0)
                {
                    List<string> extraRoots = _discoveredWorkshopRoots.ToList();
                    string? steamCmdPath = _lastResolvedSteamCmdPath;
                    ModWorkshopScanResult rescanned = await Task.Run(() =>
                        ModWorkshopScanner.ScanWithExtraWorkshopRoots(_config, extraRoots, steamCmdPath));
                    if (rescanned.All.Count > scan.All.Count)
                    {
                        scan = rescanned;
                        if (IsCurrentModListState(path, iniLength, iniWriteTimeUtc, generation))
                            SendModListPayload(path, workshopIds, modIds, mappings, scan);
                    }
                }

                SendToWeb("mod_list_scan_status", new
                {
                    searching = false,
                    message = _discoveredWorkshopRoots.Count > 0
                        ? ""
                        : Ui("mod.workshopFolderNotFound")
                });
            }

            List<string> unresolved = workshopIds
                .Where(id => scan.FindByWorkshopId(id).Count == 0)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            if (unresolved.Count == 0)
                return scan;

            var details = new List<WorkshopFileInfo>();
            var toFetch = new List<string>();
            foreach (string id in unresolved)
            {
                if (_modWorkshopInfoCache.TryGetValue(id, out WorkshopFileInfo? cached))
                {
                    if (cached is not null)
                        details.Add(cached);
                    continue;
                }

                toFetch.Add(id);
            }

            if (toFetch.Count > 0)
            {
                IReadOnlyList<WorkshopFileInfo> fetched =
                    await ModUpdateChecker.GetWorkshopFileInfosAsync(toFetch)
                        .ConfigureAwait(true);
                foreach (WorkshopFileInfo detail in fetched)
                    _modWorkshopInfoCache[detail.WorkshopId] = detail;
                details.AddRange(fetched);
            }

            if (details.Count == 0)
                return scan;

            ModWorkshopScanResult enriched =
                ModWorkshopScanner.MergeSteamDescriptionCandidates(scan, details, modIds);
            if (enriched.All.Count == scan.All.Count)
                return scan;
            if (!IsCurrentModListState(path, iniLength, iniWriteTimeUtc, generation))
                return scan;

            SendModListPayload(path, workshopIds, modIds, mappings, enriched);
        }
        catch
        {
            // Auto-discovery and Steam metadata are fallbacks; keep the local list.
        }

        return scan;
    }

    private bool IsCurrentModListState(
        string path,
        long iniLength,
        DateTime iniWriteTimeUtc,
        int generation)
    {
        if (generation != _modListGeneration)
            return false;
        if (!string.Equals(path, _config.LastIniFilePath, StringComparison.OrdinalIgnoreCase))
            return false;

        var current = new FileInfo(path);
        return current.Exists
               && current.Length == iniLength
               && current.LastWriteTimeUtc == iniWriteTimeUtc;
    }

    private void HandleSelectWorkshopFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = Ui("mods.selectWorkshopFolder"),
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false,
            SelectedPath = Directory.Exists(_config.WorkshopContentPath)
                ? _config.WorkshopContentPath
                : ""
        };

        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;

        string normalized = ModWorkshopScanner.NormalizeWorkshopContentPath(
            dialog.SelectedPath);
        if (string.IsNullOrWhiteSpace(normalized) || !Directory.Exists(normalized))
        {
            SendToWeb("log", Ui("mods.workshopFolderInvalid"));
            return;
        }

        _config.WorkshopContentPath = normalized;
        ConfigManager.SaveImmediately(_config);
        _ = HandleGetModListAsync();
    }

    private List<string> GetConfiguredWorkshopIds()
    {
        try
        {
            string? path = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return new List<string>();

            Dictionary<string, string> raw = IniManager.ReadIni(path);
            return IniManager.ParseModLists(raw).WorkshopIds;
        }
        catch (Exception ex)
        {
            SendToWeb("log", Ui("discord.workshopReadFailed", ex.Message));
            return new List<string>();
        }
    }

    private List<string> GetConfiguredModIds()
    {
        try
        {
            string? path = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return new List<string>();

            Dictionary<string, string> raw = IniManager.ReadIni(path);
            return IniManager.ParseModLists(raw).ModIds;
        }
        catch
        {
            return new List<string>();
        }
    }

    private string FormatUpdatedModLabel(string workshopId, string? steamTitle) =>
        ManualModMappingHelper.FormatUpdateLabel(workshopId, steamTitle, _config.ManualModMappings);

    private object BuildModUpdateAutoRestartPayload()
    {
        ModUpdateAutoRestartConfig cfg = _config.ModUpdateAutoRestart ?? new ModUpdateAutoRestartConfig();
        return new
        {
            enabled = cfg.Enabled,
            warningMessage = string.IsNullOrWhiteSpace(cfg.WarningMessage)
                ? Ui("modRestart.defaultWarning")
                : cfg.WarningMessage,
            warnMinutesBefore = Math.Max(0, cfg.WarnMinutesBefore),
            waitForEmpty = cfg.WaitForEmpty,
            maxWaitMinutes = Math.Max(1, cfg.MaxWaitMinutes)
        };
    }

    private void WireModUpdateRestartEvents()
    {
        _modUpdateRestartFlow.StatusChanged += () =>
        {
            try
            {
                if (InvokeRequired)
                    BeginInvoke(PushModUpdateRestartStatus);
                else
                    PushModUpdateRestartStatus();
            }
            catch
            {
                // ignore UI push failures
            }
        };

        _modUpdateRestartFlow.Completed += (success, message, mods) =>
        {
            ModUpdateChecker.ModUpdateCheckResult? activeCheck = _activeModFlowDeferredCheck;
            if (ReferenceEquals(_activeModFlowDeferredCheck, activeCheck))
                _activeModFlowDeferredCheck = null;

            try
            {
                void Finish()
                {
                    PushModUpdateRestartStatus();

                    if (!success && string.Equals(message, "Cancelled.", StringComparison.Ordinal))
                    {
                        if (activeCheck is not null)
                        {
                            activeCheck.Commit(msg => SendToWeb("log", msg));
                            if (ReferenceEquals(_deferredModUpdateCheck, activeCheck))
                                _deferredModUpdateCheck = null;
                        }
                        _modUpdateFailureNotifier.Reset();
                        _lastNotifiedAutoRestartMods = null;
                        return;
                    }

                    if (!success)
                    {
                        if (activeCheck is not null
                            && ReferenceEquals(_deferredModUpdateCheck, activeCheck))
                        {
                            _deferredModUpdateRequiresNewLaunch = true;
                        }

                        string signature = message + "\n" + string.Join(", ", mods);
                        if (_modUpdateFailureNotifier.ShouldNotify(signature))
                        {
                            SendToWeb("log", Ui("mods.autoRestartFailed", message));
                            _ = NotifyDiscordAsync(
                                Ui("mods.autoRestartFailedDiscord", message)
                                + (mods.Count > 0 ? "\nMods: " + string.Join(", ", mods) : ""));
                        }
                        return;
                    }

                    _modUpdateFailureNotifier.Reset();
                    _lastNotifiedAutoRestartMods = null;
                }

                if (InvokeRequired)
                    BeginInvoke(Finish);
                else
                    Finish();
            }
            catch
            {
                // ignore
            }
        };
    }

    private void ApplyModUpdatePollTimer()
    {
        bool enabled = _config.ModUpdateAutoRestart?.Enabled == true;
        if (enabled)
        {
            if (!_modUpdatePollTimer.Enabled)
                _modUpdatePollTimer.Start();
        }
        else
        {
            _modUpdatePollTimer.Stop();
        }
    }

    private void PushModUpdateRestartStatus()
    {
        SendToWeb("mod_update_restart_status", _modUpdateRestartFlow.BuildStatusPayload());
    }

    private void HandleSaveModUpdateAutoRestart(JsonElement data)
    {
        ModUpdateAutoRestartConfig cfg = _config.ModUpdateAutoRestart ?? new ModUpdateAutoRestartConfig();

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

        int GetInt(string name, int fallback)
        {
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty(name, out JsonElement value))
                return fallback;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n))
                return n;
            if (value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out int parsed))
                return parsed;
            return fallback;
        }

        string GetString(string name, string fallback)
        {
            if (data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty(name, out JsonElement value)
                && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() ?? fallback;
            }

            return fallback;
        }

        cfg.Enabled = GetBool("enabled", cfg.Enabled);
        cfg.WarningMessage = GetString("warningMessage", cfg.WarningMessage);
        string defaultWarning = Ui("modRestart.defaultWarning");
        if (string.IsNullOrWhiteSpace(cfg.WarningMessage)
            || string.Equals(cfg.WarningMessage, defaultWarning, StringComparison.Ordinal))
        {
            cfg.WarningMessage = string.Empty;
        }

        cfg.WarnMinutesBefore = Math.Clamp(GetInt("warnMinutesBefore", cfg.WarnMinutesBefore), 0, 240);
        cfg.WaitForEmpty = GetBool("waitForEmpty", cfg.WaitForEmpty);
        cfg.MaxWaitMinutes = Math.Clamp(GetInt("maxWaitMinutes", cfg.MaxWaitMinutes), 1, 1440);

        _config.ModUpdateAutoRestart = cfg;
        ConfigManager.Save(_config);
        ApplyModUpdatePollTimer();
        SendToWeb("mod_update_auto_restart_saved", new { success = true });
        SendToWeb("log", Ui("mods.autoRestartSaved"));
        HandleGetSettings();
    }

    private void HandleSaveManualModMappings(JsonElement data)
    {
        var parsed = new List<ManualModMapping>();
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("mappings", out JsonElement listEl)
            && listEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in listEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                string workshopId = "";
                string displayName = "";
                var modIds = new List<string>();

                if (item.TryGetProperty("workshopId", out JsonElement ws)
                    && ws.ValueKind == JsonValueKind.String)
                {
                    workshopId = ws.GetString() ?? "";
                }

                if (item.TryGetProperty("displayName", out JsonElement nameEl)
                    && nameEl.ValueKind == JsonValueKind.String)
                {
                    displayName = nameEl.GetString() ?? "";
                }

                if (item.TryGetProperty("modIds", out JsonElement modsEl))
                {
                    if (modsEl.ValueKind == JsonValueKind.Array)
                    {
                        foreach (JsonElement modEl in modsEl.EnumerateArray())
                        {
                            if (modEl.ValueKind == JsonValueKind.String)
                            {
                                string? id = modEl.GetString();
                                if (!string.IsNullOrWhiteSpace(id))
                                    modIds.Add(id);
                            }
                        }
                    }
                    else if (modsEl.ValueKind == JsonValueKind.String)
                    {
                        string raw = modsEl.GetString() ?? "";
                        modIds.AddRange(raw.Split(new[] { ';', ',', '\n' },
                            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                    }
                }

                parsed.Add(new ManualModMapping
                {
                    WorkshopId = workshopId,
                    DisplayName = displayName,
                    ModIds = modIds
                });
            }
        }

        List<ManualModMapping> normalized = ManualModMappingHelper.Normalize(parsed);
        _config.ManualModMappings = normalized;
        ConfigManager.SaveImmediately(_config);

        List<string> warnings = ManualModMappingHelper.FindModIdsNotInConfiguredList(
                normalized,
                GetConfiguredModIds())
            .Select(warning => Ui("modMapping.notInList", warning.ModId, warning.WorkshopId))
            .ToList();

        foreach (string warning in warnings)
            SendToWeb("log", warning);

        SendToWeb("manual_mod_mappings_saved", new
        {
            success = true,
            mappings = normalized.Select(ManualModMappingHelper.ToUiPayload),
            warnings
        });
        HandleGetSettings();
        _ = HandleGetModListAsync();
    }

    private void HandleModUpdateCancelRestart()
    {
        if (_modUpdateRestartFlow.TryCancel())
        {
            SendToWeb("log", Ui("mods.pendingRestartCancelled"));
            PushModUpdateRestartStatus();
            _ = NotifyDiscordAsync(":orange_circle: Skipped scheduled restart");
        }
        else
        {
            SendToWeb("log", Ui("mods.noPendingRestart"));
            PushModUpdateRestartStatus();
        }
    }

    private async Task HandleModUpdateRestartNowAsync()
    {
        if (IsServerMaintenanceActive)
        {
            SendToWeb("log", ResolveMaintenanceBlockMessage("restart.inProgress"));
            PushModUpdateRestartStatus();
            return;
        }

        await StartModUpdateRestartFlowAsync(
            updatedMods: Array.Empty<string>(),
            countdownOverride: TimeSpan.Zero,
            skipCountdown: true);
    }

    private async Task HandleModUpdateScheduleRestartAsync(JsonElement data)
    {
        int minutes = Math.Max(1, _config.ModUpdateAutoRestart?.WarnMinutesBefore ?? 5);
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("minutes", out JsonElement m)
            && m.ValueKind == JsonValueKind.Number
            && m.TryGetInt32(out int parsed))
        {
            minutes = parsed;
        }
        else if (data.ValueKind == JsonValueKind.Object
                 && data.TryGetProperty("minutes", out JsonElement ms)
                 && ms.ValueKind == JsonValueKind.String
                 && int.TryParse(ms.GetString(), out int fromString))
        {
            minutes = fromString;
        }

        minutes = Math.Clamp(minutes, 1, 240);
        if (IsServerMaintenanceActive)
        {
            SendToWeb("log", ResolveMaintenanceBlockMessage("restart.cannotSchedule"));
            PushModUpdateRestartStatus();
            return;
        }

        await StartModUpdateRestartFlowAsync(
            updatedMods: Array.Empty<string>(),
            countdownOverride: TimeSpan.FromMinutes(minutes),
            skipCountdown: false);
    }

    private async Task RunScheduledModUpdateCheckAsync(bool fromManual)
    {
        if (_modUpdateCheckInFlight)
            return;

        _modUpdateCheckInFlight = true;
        try
        {
            List<string> ids = GetConfiguredWorkshopIds();
            if (ids.Count == 0)
            {
                SendToWeb("mod_update_check_result", new
                {
                    success = true,
                    fromManual,
                    silent = !fromManual,
                    updated = false,
                    mods = Array.Empty<string>(),
                    message = Ui("mods.noWorkshopIds")
                });
                return;
            }

            SendToWeb("log", fromManual
                ? Ui("mods.manualCheck")
                : Ui("mods.scheduledCheck"));

            ModUpdateChecker.ModUpdateCheckResult check =
                await ModUpdateChecker.CheckForUpdatedModsWithoutCommitAsync(
                    ids,
                    msg => SendToWeb("log", msg),
                    FormatUpdatedModLabel);

            IReadOnlyList<string> updated = check.UpdatedNames;
            string joined = string.Join(", ", updated);
            if (check.HasState && updated.Count > 0 && !check.HasPendingUpdates())
            {
                _lastNotifiedAutoRestartMods = null;
                SendToWeb("mod_update_check_result", new
                {
                    success = true,
                    fromManual,
                    silent = !fromManual,
                    updated = false,
                    mods = Array.Empty<string>(),
                    message = Ui("mods.noUpdates")
                });
                return;
            }

            bool auto = _config.ModUpdateAutoRestart?.Enabled == true;
            if (auto
                && updated.Count > 0
                && _deferredModUpdateCheck is not null
                && _serverBootMonitor.Snapshot.State == ServerBootState.Starting)
            {
                string deferred = Ui("mods.restartDeferredMaintenance", joined);
                SendToWeb("log", deferred);
                if (fromManual)
                {
                    SendToWeb("mod_update_check_result", new
                    {
                        success = true,
                        fromManual,
                        updated = true,
                        mods = updated.ToList(),
                        message = deferred
                    });
                }
                return;
            }

            bool deferForMaintenance = ModUpdateCommitPolicy.ShouldDefer(
                hasUpdates: updated.Count > 0,
                autoRestartEnabled: auto,
                maintenanceActive: IsServerMaintenanceActive);

            if (deferForMaintenance)
            {
                string deferred = Ui("mods.restartDeferredMaintenance", joined);
                StoreDeferredModUpdateCheck(check);
                SendToWeb("log", deferred);
                if (fromManual)
                {
                    SendToWeb("mod_update_check_result", new
                    {
                        success = true,
                        fromManual,
                        updated = true,
                        mods = updated.ToList(),
                        message = deferred
                    });
                }
                return;
            }

            if (updated.Count == 0)
            {
                // A failed Steam query has no state: keep the pending notice deduplicated.
                if (check.HasState)
                {
                    _lastNotifiedAutoRestartMods = null;
                    check.Commit(msg => SendToWeb("log", msg));
                    _deferredModUpdateCheck = null;
                }
                SendToWeb("mod_update_check_result", new
                {
                    success = true,
                    fromManual,
                    silent = !fromManual,
                    updated = false,
                    mods = Array.Empty<string>(),
                    message = Ui("mods.noUpdates")
                });
                return;
            }

            ServerBootSnapshot boot = _serverBootMonitor.Snapshot;
            if (auto && !ModUpdateCommitPolicy.CanStartAutoRestart(boot.State, IsRconConfigured()))
            {
                bool offline = boot.State == ServerBootState.Offline;
                bool firstNotice = _deferredModUpdateCheck is null;
                StoreDeferredModUpdateCheck(
                    check,
                    requiresNewLaunchOverride: true);
                string message = Ui(
                    offline ? "mods.restartDeferredOffline" : "mods.restartDeferredRcon",
                    joined);
                if (firstNotice)
                    SendToWeb("log", message);
                if (fromManual)
                {
                    SendToWeb("mod_update_check_result", new
                    {
                        success = true,
                        fromManual,
                        updated = true,
                        mods = updated.ToList(),
                        message
                    });
                }
                return;
            }

            bool suppressPendingNotice = auto
                && !fromManual
                && _deferredModUpdateCheck is not null
                && !ModUpdateCommitPolicy.ShouldAnnouncePendingUpdate(_lastNotifiedAutoRestartMods, joined);

            if (!suppressPendingNotice)
            {
                SendToWeb("mod_update_check_result", new
                {
                    success = true,
                    fromManual,
                    updated = true,
                    mods = updated.ToList(),
                    message = Ui("mods.updated", joined)
                });
                SendToWeb("log", Ui("mods.workshopUpdatesDetected", joined));
            }

            if (auto)
            {
                StoreDeferredModUpdateCheck(check, requiresNewLaunchOverride: true);
                await StartModUpdateRestartFlowAsync(
                    updatedMods: updated,
                    countdownOverride: null,
                    skipCountdown: false,
                    pendingState: check,
                    updatedModDetails: check.UpdatedMods);
            }
            else
            {
                if (check.HasState)
                {
                    check.Commit(msg => SendToWeb("log", msg));
                    _deferredModUpdateCheck = null;
                }
                await NotifyDiscordEventAsync(
                    DiscordEventCatalog.ModsUpdated,
                    new Dictionary<string, string> { ["mods"] = joined });
            }
        }
        catch (Exception ex)
        {
            SendToWeb("mod_update_check_result", new
            {
                success = false,
                fromManual,
                updated = false,
                mods = Array.Empty<string>(),
                message = ex.Message
            });
            SendToWeb("log", Ui("mods.checkFailed", ex.Message));
        }
        finally
        {
            _modUpdateCheckInFlight = false;
        }
    }

    private void StoreDeferredModUpdateCheck(
        ModUpdateChecker.ModUpdateCheckResult check,
        bool? requiresNewLaunchOverride = null)
    {
        ServerBootSnapshot boot = _serverBootMonitor.Snapshot;
        _deferredModUpdateCheck = check;
        _deferredModUpdateLaunchId = boot.LaunchId;
        _deferredModUpdateRequiresNewLaunch =
            ModUpdateCommitPolicy.RequiresNewLaunch(requiresNewLaunchOverride);
        TryCommitDeferredModUpdateCheck(boot);
    }

    private void TryCommitDeferredModUpdateCheck(ServerBootSnapshot? snapshot = null)
    {
        if (_deferredModUpdateCheck is null)
            return;

        ServerBootSnapshot boot = snapshot ?? _serverBootMonitor.Snapshot;
        if (!ModUpdateCommitPolicy.ShouldCommitDeferred(
                boot.State,
                boot.LaunchId,
                _deferredModUpdateLaunchId,
                _deferredModUpdateRequiresNewLaunch,
                boot.IsManagedLaunch))
        {
            return;
        }

        CommitDeferredModUpdateCheck();
    }

    private void CommitDeferredModUpdateCheck()
    {
        ModUpdateChecker.ModUpdateCheckResult? check = _deferredModUpdateCheck;
        _deferredModUpdateCheck = null;
        _lastNotifiedAutoRestartMods = null;
        check?.Commit(msg => SendToWeb("log", msg));
    }

    private async Task HandlePreviewAddModAsync(JsonElement data)
    {
        long requestId = ReadModAddLong(data, "requestId");
        if (_modAddInFlight)
        {
            SendModAddBusy(requestId);
            return;
        }

        _modAddInFlight = true;
        _modAddPreviewSession = null;
        try
        {
            string input = ReadModAddString(data, "input");
            string? workshopId = ModWorkshopScanner.ParseWorkshopId(input);
            if (workshopId is null)
            {
                SendModAddError(Ui("modAdd.invalidId"), requestId: requestId);
                return;
            }

            string iniPath = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(iniPath) || !File.Exists(iniPath))
            {
                SendModAddError(Ui("modAdd.noIni"), workshopId, requestId);
                return;
            }

            SendToWeb("mod_add_status", new
            {
                phase = "checking",
                workshopId,
                requestId
            });

            // Resolve first so items already under an auto-detected SteamCMD are found by the scan.
            string? steamCmdPath = await ResolveSteamCmdPathAsync();
            ModWorkshopScanResult scan = await Task.Run(() => ModWorkshopScanner.Scan(_config, steamCmdPath));
            IReadOnlyList<ModWorkshopCandidate> found = scan.FindByWorkshopId(workshopId);
            var warnings = new List<string>();
            bool downloaded = false;
            bool steamCmdMissing = false;
            string? downloadMessage = null;

            if (found.Count == 0)
            {
                if (_steamCmdDownloadInFlight)
                {
                    warnings.Add(Ui("modAdd.blockedMaintenance"));
                }
                else if (steamCmdPath is null)
                {
                    warnings.Add(Ui("modAdd.steamCmdMissing"));
                    steamCmdMissing = true;
                }
                else if (!TryEnsureServerStopped(out _))
                {
                    warnings.Add(Ui("modAdd.stopForDownload"));
                }
                else
                {
                    _modAddCts = new CancellationTokenSource();
                    SendToWeb("mod_add_status", new
                    {
                        phase = "downloading",
                        workshopId,
                        requestId
                    });

                    _modAddDownloadInFlight = true;
                    WorkshopDownloadResult download;
                    try
                    {
                        download = await WorkshopDownloader.DownloadAsync(
                            steamCmdPath,
                            workshopId,
                            WorkshopDownloader.DefaultTimeout,
                            line => SendToWeb("log", line),
                            _modAddCts.Token).ConfigureAwait(true);
                    }
                    finally
                    {
                        _modAddDownloadInFlight = false;
                    }

                    if (download.ProcessStillRunning)
                    {
                        _modAddOrphanProcessId = download.ProcessId;
                        _modAddOrphanStartTimeUtc = download.ProcessStartTimeUtc;
                        warnings.Add(Ui("modAdd.downloadStillRunning"));
                    }
                    else
                    {
                        _modAddOrphanProcessId = null;
                        _modAddOrphanStartTimeUtc = null;
                    }
                    if (download.Cancelled)
                    {
                        SendModAddError(
                            Ui("modAdd.downloadCancelled"),
                            workshopId,
                            requestId);
                        return;
                    }

                    downloaded = download.Success;
                    downloadMessage = download.Success
                        ? Ui("modAdd.downloadDone")
                        : download.Cancelled
                            ? Ui("modAdd.downloadCancelled")
                            : Ui("modAdd.downloadFailed", download.Message);
                    if (!download.Success)
                        warnings.Add(downloadMessage);
                    else
                    {
                        scan = await Task.Run(() => ModWorkshopScanner.Scan(_config, steamCmdPath));
                        found = scan.FindByWorkshopId(workshopId);
                        if (found.Count == 0
                            && !string.IsNullOrWhiteSpace(download.ContentPath)
                            && Directory.Exists(download.ContentPath))
                        {
                            found = ModWorkshopScanner.ReadWorkshopItem(
                                download.ContentPath,
                                workshopId);
                        }
                    }
                }
            }

            WorkshopFileInfo? info = await ModUpdateChecker
                .GetWorkshopFileInfoAsync(workshopId)
                .ConfigureAwait(true);
            IReadOnlyList<string> suggestions =
                ModWorkshopScanner.ParseModIdSuggestions(info?.Description);
            ModAddPreview preview = ModAddPlanner.Build(
                workshopId,
                info?.Title,
                found,
                suggestions,
                GetConfiguredModIds(),
                GetConfiguredWorkshopIds());

            if (preview.UsesSteamSuggestions)
                warnings.Add(Ui("modAdd.steamSuggestionWarning"));
            if (preview.NeedsManualModIds)
                warnings.Add(Ui("modAdd.needsManualModIds"));
            foreach (string warning in scan.Warnings)
                SendToWeb("log", warning);
            if (scan.Warnings.Count > 0)
                warnings.Add(Ui("modAdd.scanWarnings"));

            var iniInfo = new FileInfo(iniPath);
            string previewId = Guid.NewGuid().ToString("N");
            _modAddPreviewSession = new ModAddPreviewSession(
                previewId,
                Path.GetFullPath(iniPath),
                iniInfo.Length,
                iniInfo.LastWriteTimeUtc,
                workshopId,
                preview.Title);

            SendToWeb("mod_add_result", new
            {
                phase = "preview",
                success = true,
                requestId,
                previewId,
                workshopId,
                title = preview.Title,
                mods = preview.Mods.Select(mod => new
                {
                    modId = mod.ModId,
                    name = mod.Name,
                    alreadyConfigured = mod.AlreadyConfigured
                }),
                workshopAlreadyConfigured = preview.WorkshopAlreadyConfigured,
                needsManualModIds = preview.NeedsManualModIds,
                usesSteamSuggestions = preview.UsesSteamSuggestions,
                downloaded,
                steamCmdMissing,
                downloadMessage,
                warnings = warnings.Distinct(StringComparer.Ordinal).ToList()
            });
        }
        catch (OperationCanceledException)
        {
            _modAddPreviewSession = null;
            SendModAddError(
                Ui("modAdd.downloadCancelled"),
                requestId: requestId);
        }
        catch (Exception ex)
        {
            _modAddPreviewSession = null;
            SendModAddError(
                Ui("modAdd.failed", ex.Message),
                requestId: requestId);
        }
        finally
        {
            _modAddInFlight = false;
            _modAddCts?.Dispose();
            _modAddCts = null;
        }
    }

    private void HandleCancelAddMod()
    {
        _modAddPreviewSession = null;
        try
        {
            _modAddCts?.Cancel();
        }
        catch
        {
            // ignore cancellation races
        }
    }

    private void HandleApplyAddMod(JsonElement data)
    {
        long requestId = ReadModAddLong(data, "requestId");
        if (_modAddInFlight)
        {
            SendModAddBusy(requestId);
            return;
        }

        try
        {
            string? workshopId = ModWorkshopScanner.ParseWorkshopId(
                ReadModAddString(data, "workshopId"));
            if (workshopId is null)
            {
                SendModAddError(
                    Ui("modAdd.invalidId"),
                    requestId: requestId);
                return;
            }

            string iniPath = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(iniPath) || !File.Exists(iniPath))
            {
                _modAddPreviewSession = null;
                SendModAddError(
                    Ui("modAdd.noIni"),
                    workshopId,
                    requestId,
                    invalidatePreview: true);
                return;
            }

            var iniInfo = new FileInfo(iniPath);
            if (!ModAddPreviewGuard.Matches(
                    _modAddPreviewSession,
                    ReadModAddString(data, "previewId"),
                    workshopId,
                    iniPath,
                    iniInfo.Length,
                    iniInfo.LastWriteTimeUtc))
            {
                _modAddPreviewSession = null;
                SendModAddError(
                    Ui("modAdd.previewExpired"),
                    workshopId,
                    requestId,
                    invalidatePreview: true);
                return;
            }

            List<string> modIds = ReadModAddModIds(data);
            string title = _modAddPreviewSession!.Title;
            if (!TryEnsureServerStopped(out string blockMessage))
            {
                SendModAddError(blockMessage, workshopId, requestId);
                return;
            }

            IniModListPatchResult patch = IniModListPatcher.AppendMissing(
                _modAddPreviewSession.IniPath,
                new[] { workshopId },
                modIds);

            _modAddPreviewSession = null;

            _config.ManualModMappings = ManualModMappingHelper.Upsert(
                _config.ManualModMappings,
                workshopId,
                modIds,
                title);
            ConfigManager.SaveImmediately(_config);

            SendToWeb("mod_add_result", new
            {
                phase = "applied",
                success = true,
                requestId,
                workshopId,
                modIds,
                addedWorkshopIds = patch.AddedWorkshopIds,
                addedModIds = patch.AddedModIds,
                changed = patch.Changed,
                backupPath = patch.BackupPath ?? "",
                message = patch.Changed
                    ? Ui("modAdd.saved")
                    : Ui("modAdd.alreadyConfigured")
            });
            _ = HandleGetModListAsync();
        }
        catch (Exception ex)
        {
            SendModAddError(
                Ui("modAdd.failed", ex.Message),
                requestId: requestId);
        }
    }

    private void HandleSaveModList(JsonElement data) => ChangeModList(data, iniPath =>
    {
        T Read<T>(string name) => data.GetProperty(name).Deserialize<T>()!;
        IniModListPatcher.Rearrange(
            iniPath,
            Read<string[]>("workshopIds"),
            Read<string[]>("modIds"),
            Read<int[]>("order"),
            Read<string[]>("removeWorkshopIds"),
            ReadModListOptionalStringArray(data, "addedModIds"),
            ReadModListOptionalStringArray(data, "addedWorkshopIds"));
    });

    private static string[] ReadModListOptionalStringArray(JsonElement data, string name)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty(name, out JsonElement value)
            || value.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        return value.EnumerateArray()
            .Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => (item.GetString() ?? "").Trim())
            .Where(item => item.Length > 0)
            .ToArray();
    }

    /// <summary>Runs a change of the server.ini mod lists that the page asked for and reloads the list.</summary>
    private void ChangeModList(JsonElement data, Action<string> change)
    {
        string message;
        bool success = false;
        try
        {
            string iniPath = ReadJsonString(data, "path");
            if (_modAddInFlight)
            {
                message = Ui("modAdd.busy");
            }
            else if (!File.Exists(iniPath)
                || !string.Equals(iniPath, _config.LastIniFilePath, StringComparison.OrdinalIgnoreCase))
            {
                message = Ui("modAdd.noIni");
            }
            else if (TryEnsureServerStopped(out message))
            {
                change(iniPath);
                success = true;
                message = Ui("modList.saved");
            }
        }
        catch (Exception ex)
        {
            message = Ui("modList.saveFailed", ex.Message);
        }

        SendToWeb("mod_list_saved", new { success, message });
        if (success)
            _ = HandleGetModListAsync();
    }

    private bool TryEnsureServerStopped(out string message)
    {
        if (IsServerMaintenanceActive)
        {
            message = Ui("modAdd.blockedMaintenance");
            return false;
        }

        PzServerProcessLookupResult lookup = _serverProcessManager.LookupOwnedServer();
        if (lookup.Status == PzServerProcessLookupStatus.Indeterminate)
        {
            message = Ui("modAdd.stopUnverified");
            return false;
        }

        if (_serverBootMonitor.Snapshot.State != ServerBootState.Offline
            || lookup.Status != PzServerProcessLookupStatus.Missing)
        {
            message = Ui("modAdd.blockedServerRunning");
            return false;
        }

        message = "";
        return true;
    }

    private void SendModAddError(
        string message,
        string? workshopId = null,
        long requestId = 0,
        bool invalidatePreview = false) =>
        SendToWeb("mod_add_result", new
        {
            phase = "error",
            success = false,
            requestId,
            workshopId = workshopId ?? "",
            invalidatePreview,
            message
        });

    private void SendModAddBusy(long requestId = 0) =>
        SendToWeb("mod_add_result", new
        {
            phase = "busy",
            success = false,
            requestId,
            downloading = _modAddDownloadInFlight,
            message = Ui("modAdd.busy")
        });

    private static string ReadModAddString(JsonElement data, string propertyName)
    {
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty(propertyName, out JsonElement value)
            && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() ?? "";
        }

        return "";
    }

    private static long ReadModAddLong(JsonElement data, string propertyName)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty(propertyName, out JsonElement value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long number))
            return number;
        if (value.ValueKind == JsonValueKind.String
            && long.TryParse(value.GetString(), out number))
        {
            return number;
        }

        return 0;
    }

    private static List<string> ReadModAddModIds(JsonElement data)
    {
        var modIds = new List<string>();
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("modIds", out JsonElement modsEl))
        {
            return modIds;
        }

        if (modsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in modsEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                    continue;
                string value = (item.GetString() ?? "").Trim();
                if (!string.IsNullOrWhiteSpace(value))
                    modIds.Add(value);
            }
        }
        else if (modsEl.ValueKind == JsonValueKind.String)
        {
            modIds.AddRange((modsEl.GetString() ?? "")
                .Split(new[] { ';', ',', '\n' },
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        return modIds
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private async Task StartModUpdateRestartFlowAsync(
        IReadOnlyList<string> updatedMods,
        TimeSpan? countdownOverride,
        bool skipCountdown,
        ModUpdateChecker.ModUpdateCheckResult? pendingState = null,
        IReadOnlyList<ModUpdateInfo>? updatedModDetails = null)
    {
        StatsRestartMod[] restartMods = (updatedModDetails ?? Array.Empty<ModUpdateInfo>())
            .Select(mod => new StatsRestartMod(mod.WorkshopId, mod.Name))
            .ToArray();
        string? batPath = ResolveStartBatPath();
        if (batPath is null)
        {
            if (_deferredModUpdateCheck is not null)
                _deferredModUpdateRequiresNewLaunch = true;

            SendToWeb("log", Ui("mods.restartAbortedNoBat"));
            SendToWeb("mod_update_check_result", new
            {
                success = false,
                message = Ui("server.startBatMissing")
            });
            return;
        }

        if (IsServerMaintenanceActive)
        {
            if (_deferredModUpdateCheck is not null)
                _deferredModUpdateRequiresNewLaunch = true;

            SendToWeb("log", ResolveMaintenanceBlockMessage("mods.restartAbortedInProgress"));
            return;
        }

        ModUpdateAutoRestartConfig storedSettings =
            _config.ModUpdateAutoRestart ?? new ModUpdateAutoRestartConfig();
        var settings = new ModUpdateAutoRestartConfig
        {
            Enabled = storedSettings.Enabled,
            WarningMessage = string.IsNullOrWhiteSpace(storedSettings.WarningMessage)
                ? Ui("modRestart.defaultWarning")
                : storedSettings.WarningMessage,
            WarnMinutesBefore = storedSettings.WarnMinutesBefore,
            WaitForEmpty = storedSettings.WaitForEmpty,
            MaxWaitMinutes = Math.Max(1, storedSettings.MaxWaitMinutes)
        };
        _modUpdateStatusTimer.Start();
        PushModUpdateRestartStatus();

        if (updatedMods.Count > 0)
        {
            string modsJoined = string.Join(", ", updatedMods);
            if (ModUpdateCommitPolicy.ShouldAnnouncePendingUpdate(_lastNotifiedAutoRestartMods, modsJoined))
            {
                _lastNotifiedAutoRestartMods = modsJoined;
                _ = NotifyDiscordEventAsync(
                    DiscordEventCatalog.ModsUpdated,
                    new Dictionary<string, string> { ["mods"] = modsJoined });
            }
        }

        _activeModFlowDeferredCheck = pendingState;
        try
        {
            await _modUpdateRestartFlow.RunAsync(
                settings,
                updatedMods,
                countdownOverride,
                skipCountdown,
                async command =>
                {
                    string response = await _rconManager.SendCommandAsync(
                        _config.RconHost,
                        _config.RconPort,
                        _config.RconPassword,
                        command);
                    SendToWeb("log", Ui("rcon.prefix", $"{command} → {response}"));
                    return response;
                },
                GetOnlinePlayerCountAsync,
                async ct =>
                {
                    _restartInProgress = true;
                    try
                    {
                        await RunCleanSaveQuitStartAsync(batPath, ct, RestartReasons.ModUpdate, restartMods);
                    }
                    finally
                    {
                        _restartInProgress = false;
                    }
                },
                msg =>
                {
                    SendToWeb("log", msg);
                    SendToWeb("server_console", new { line = msg });
                },
                emptyWaitWarning: Ui("modRestart.warningWaitingEmpty", settings.MaxWaitMinutes),
                restartingNow: Ui("modRestart.restartingNow"));
        }
        finally
        {
            if (ReferenceEquals(_activeModFlowDeferredCheck, pendingState))
                _activeModFlowDeferredCheck = null;
        }
    }

}
