using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private void HandleSetLanguage(JsonElement data)
    {
        string lang = "en";
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("language", out JsonElement langEl)
            && langEl.ValueKind == JsonValueKind.String)
        {
            lang = langEl.GetString() ?? "en";
        }

        _config.UiLanguage = lang;
        ConfigManager.Save(_config);
        SendToWeb("language_saved", new { language = lang });
        HandleGetSettings();
    }

    private static string? ReadRequestId(JsonElement data)
    {
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("requestId", out JsonElement requestElement)
            && requestElement.ValueKind == JsonValueKind.String)
        {
            return requestElement.GetString();
        }

        return null;
    }

    private void HandleLoadSandbox(JsonElement data)
    {
        string? requestId = ReadRequestId(data);
        try
        {
            string? requestedPath = null;
            if (data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("path", out JsonElement pathElement)
                && pathElement.ValueKind == JsonValueKind.String)
            {
                requestedPath = pathElement.GetString()?.Trim();
            }

            string? path = string.IsNullOrWhiteSpace(requestedPath)
                ? SandboxManager.ResolveSandboxPath(_config)
                : requestedPath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                SendToWeb("sandbox_loaded", new
                {
                    success = false,
                    message = Ui("config.sandboxNotFound"),
                    requestId,
                    language = AppLocalizer.NormalizeLanguage(_config.UiLanguage)
                });
                return;
            }

            Dictionary<string, string> raw = SandboxManager.ReadSandbox(path);
            List<IniEntry> entries = SandboxManager.ParseToEntries(raw, _config.UiLanguage);
            SendToWeb("sandbox_loaded", new
            {
                success = true,
                path,
                entries,
                requestId,
                language = AppLocalizer.NormalizeLanguage(_config.UiLanguage)
            });
        }
        catch (Exception ex)
        {
            SendToWeb("sandbox_loaded", new
            {
                success = false,
                message = Ui("config.error", ex.Message),
                requestId,
                language = AppLocalizer.NormalizeLanguage(_config.UiLanguage)
            });
        }
    }

    private void HandleSaveSandbox(JsonElement data)
    {
        string? requestId = ReadRequestId(data);
        try
        {
            string path = data.GetProperty("path").GetString()
                ?? throw new ArgumentException("Missing sandbox path.");

            Dictionary<string, string>? values = JsonSerializer.Deserialize<Dictionary<string, string>>(
                data.GetProperty("values").GetRawText(),
                JsonOptions);

            if (values is null)
                throw new ArgumentException("Could not deserialize sandbox values.");

            SandboxManager.WriteSandbox(path, values);
            SendToWeb("sandbox_saved", new
            {
                success = true,
                message = Ui("config.sandboxSaved"),
                requestId
            });
        }
        catch (Exception ex)
        {
            SendToWeb("sandbox_saved", new
            {
                success = false,
                message = Ui("config.error", ex.Message),
                requestId
            });
        }
    }

    private void BrowseSandboxFile()
    {
        this.BeginInvoke(new Action(() =>
        {
            try
            {
                Activate();
                BringToFront();

                using var dialog = new OpenFileDialog
                {
                    Title = Ui("dialog.sandboxVars"),
                    Filter = $"{Ui("dialog.luaFiles")} (*.lua)|*.lua|{Ui("dialog.allFiles")} (*.*)|*.*",
                    CheckFileExists = true,
                    Multiselect = false
                };

                string? dataPath = ResolutionDataPath();
                string initial = !string.IsNullOrWhiteSpace(dataPath)
                    ? Path.Combine(dataPath, "Server")
                    : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

                if (Directory.Exists(initial))
                    dialog.InitialDirectory = initial;

                // The web UI confirms discarding unsaved edits, then loads the
                // file through load_sandbox with a request id.
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    SendToWeb("sandbox_file_selected", new { path = dialog.FileName });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"BrowseSandboxFile failed: {ex}");
                SendToWeb("file_dialog_error", new { success = false, message = Ui("config.dialogError", ex.Message) });
            }
        }));
    }

    private void BrowseIniFile()
    {
        this.BeginInvoke(new Action(() =>
        {
            try
            {
                Activate();
                BringToFront();

                using var dialog = new OpenFileDialog
                {
                    Title = Ui("dialog.serverIni"),
                    Filter = $"{Ui("dialog.iniFiles")} (*.ini)|*.ini|{Ui("dialog.allFiles")} (*.*)|*.*",
                    CheckFileExists = true,
                    Multiselect = false
                };

                string? dataPath = ResolutionDataPath();
                string zomboidServer = !string.IsNullOrWhiteSpace(dataPath)
                    ? Path.Combine(dataPath, "Server")
                    : Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                        "Zomboid",
                        "Server");

                dialog.InitialDirectory = Directory.Exists(zomboidServer)
                    ? zomboidServer
                    : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

                if (dialog.ShowDialog(this) == DialogResult.OK)
                    SendToWeb("ini_file_selected", new { path = dialog.FileName });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"BrowseIniFile failed: {ex}");
                SendToWeb("file_dialog_error", new { success = false, message = Ui("config.dialogError", ex.Message) });
            }
        }));
    }

    private void BrowseServerFolder()
    {
        this.BeginInvoke(new Action(() =>
        {
            try
            {
                Activate();
                BringToFront();

                using var dialog = new FolderBrowserDialog
                {
                    Description = Ui("dialog.serverFolder"),
                    UseDescriptionForTitle = true,
                    ShowNewFolderButton = false
                };

                if (Directory.Exists(@"C:\"))
                    dialog.InitialDirectory = @"C:\";

                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                string selectedPath = dialog.SelectedPath;
                bool serverChanged = !string.Equals(
                    _config.ServerPath,
                    selectedPath,
                    StringComparison.OrdinalIgnoreCase);
                _config.ServerPath = selectedPath;

                var (startBat, notice) = DetectStartBat(selectedPath);
                if (!string.IsNullOrEmpty(startBat))
                {
                    _config.StartBat = startBat;
                }
                else if (serverChanged)
                {
                    // Never keep a launcher from the previous installation as proof for the new one.
                    _config.StartBat = string.Empty;
                }

                ConfigManager.Save(_config);
                _serverProcessManager.SetServerContext(_config.ServerPath, _config.StartBat);
                _serverBootMonitor.UpdateOptions(BuildServerBootOptions());
                RefreshHardwareStaticCache();

                SendToWeb("server_folder_selected", new
                {
                    path = selectedPath,
                    startBat = _config.StartBat,
                    notice,
                    zomboidDataPath = _config.ZomboidDataPath ?? string.Empty,
                    zomboidPathInfo = BuildZomboidPathInfo()
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"BrowseServerFolder failed: {ex}");
                SendToWeb("file_dialog_error", new { success = false, message = Ui("config.dialogError", ex.Message) });
            }
        }));
    }

    /// <summary>
    /// Finds a likely PZ dedicated server launcher .bat.
    /// Auto-fills only when exactly one likely match exists.
    /// </summary>
    private (string startBat, string notice) DetectStartBat(string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return (string.Empty, string.Empty);

        string[] allBats = Directory.GetFiles(folderPath, "*.bat");
        if (allBats.Length == 0)
            return (string.Empty, Ui("config.noBatFound"));

        static bool IsLikely(string path)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            return name.Contains("StartServer", StringComparison.OrdinalIgnoreCase)
                   || name.Contains("startserver", StringComparison.OrdinalIgnoreCase)
                   || name.Equals("StartServer64", StringComparison.OrdinalIgnoreCase)
                   || name.Equals("StartServer32", StringComparison.OrdinalIgnoreCase)
                   || (name.Contains("Start", StringComparison.OrdinalIgnoreCase)
                       && name.Contains("Server", StringComparison.OrdinalIgnoreCase))
                   || name.Contains("start", StringComparison.OrdinalIgnoreCase);
        }

        string[] likely = allBats.Where(IsLikely).ToArray();

        // Prefer StartServer* names over generic "start"
        string[] preferred = likely
            .Where(p => Path.GetFileName(p).Contains("StartServer", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        string[] candidates = preferred.Length > 0 ? preferred : likely;

        if (candidates.Length == 1)
        {
            string name = Path.GetFileName(candidates[0]);
            return (name, Ui("config.startBatAuto", name));
        }

        if (allBats.Length == 1)
        {
            string name = Path.GetFileName(allBats[0]);
            return (name, Ui("config.startBatAuto", name));
        }

        return (string.Empty, Ui("config.multipleBat"));
    }

    private void BrowseStartBat()
    {
        this.BeginInvoke(new Action(() =>
        {
            try
            {
                Activate();
                BringToFront();

                using var dialog = new OpenFileDialog
                {
                    Title = Ui("dialog.startBat"),
                    Filter = $"{Ui("dialog.batFiles")} (*.bat)|*.bat|{Ui("dialog.allFiles")} (*.*)|*.*",
                    CheckFileExists = true,
                    Multiselect = false
                };

                string initial = _config.ServerPath;
                if (!string.IsNullOrWhiteSpace(initial) && Directory.Exists(initial))
                    dialog.InitialDirectory = initial;

                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                string fullPath = dialog.FileName;
                string fileName = Path.GetFileName(fullPath);
                string? dir = Path.GetDirectoryName(fullPath);

                // If user picked a bat outside the configured server folder, keep filename and optionally update folder.
                if (!string.IsNullOrWhiteSpace(dir)
                    && (string.IsNullOrWhiteSpace(_config.ServerPath)
                        || !string.Equals(Path.GetFullPath(dir), Path.GetFullPath(_config.ServerPath), StringComparison.OrdinalIgnoreCase)))
                {
                    // Prefer storing relative to ServerPath when same folder; otherwise store filename and set folder.
                    if (string.IsNullOrWhiteSpace(_config.ServerPath))
                        _config.ServerPath = dir;
                }

                // ResolveStartBatPath combines ServerPath + StartBat filename
                if (!string.IsNullOrWhiteSpace(_config.ServerPath)
                    && string.Equals(Path.GetFullPath(dir ?? ""), Path.GetFullPath(_config.ServerPath), StringComparison.OrdinalIgnoreCase))
                {
                    _config.StartBat = fileName;
                }
                else
                {
                    _config.StartBat = fileName;
                    if (!string.IsNullOrWhiteSpace(dir))
                        _config.ServerPath = dir;
                }

                ConfigManager.Save(_config);
                _serverProcessManager.SetServerContext(_config.ServerPath, _config.StartBat);
                _serverBootMonitor.UpdateOptions(BuildServerBootOptions());
                RefreshHardwareStaticCache();
                SendToWeb("start_bat_selected", new
                {
                    startBat = _config.StartBat,
                    serverPath = _config.ServerPath,
                    zomboidDataPath = _config.ZomboidDataPath ?? string.Empty,
                    zomboidPathInfo = BuildZomboidPathInfo()
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"BrowseStartBat failed: {ex}");
                SendToWeb("file_dialog_error", new { success = false, message = Ui("config.dialogError", ex.Message) });
            }
        }));
    }

    private void BrowseZomboidDataFolder()
    {
        this.BeginInvoke(new Action(() =>
        {
            try
            {
                Activate();
                BringToFront();

                string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                string? dataPath = ResolutionDataPath();
                string initial = !string.IsNullOrWhiteSpace(dataPath) && Directory.Exists(dataPath)
                    ? dataPath
                    : !string.IsNullOrWhiteSpace(_config.ServerPath) && Directory.Exists(_config.ServerPath)
                        ? _config.ServerPath
                        : userProfile;

                using var dialog = new FolderBrowserDialog
                {
                    Description = Ui("dialog.zomboidData"),
                    UseDescriptionForTitle = true,
                    ShowNewFolderButton = false,
                    InitialDirectory = initial
                };

                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    string selectedPath = dialog.SelectedPath;
                    SendToWeb("zomboid_folder_selected", new { path = selectedPath });
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"BrowseZomboidDataFolder failed: {ex}");
                SendToWeb("file_dialog_error", new { success = false, message = Ui("config.dialogError", ex.Message) });
            }
        }));
    }

    private void HandleLoadIniFile(JsonElement data)
    {
        string? requestId = ReadRequestId(data);
        try
        {
            string? path = data.GetProperty("path").GetString();
            if (string.IsNullOrWhiteSpace(path))
            {
                SendToWeb("ini_loaded", new
                {
                    success = false,
                    message = Ui("config.noIniLoaded"),
                    requestId,
                    language = AppLocalizer.NormalizeLanguage(_config.UiLanguage)
                });
                return;
            }

            // Stamp before reading so a concurrent write makes the stamp older, never newer.
            string stamp = IniManager.GetFileStamp(path);
            Dictionary<string, string> raw = IniManager.ReadIni(path);
            List<IniEntry> entries = IniManager.ParseToEntries(raw, _config.UiLanguage);
            SendToWeb("ini_loaded", new
            {
                success = true,
                path,
                entries,
                stamp,
                requestId,
                language = AppLocalizer.NormalizeLanguage(_config.UiLanguage)
            });

            _config.LastIniFilePath = path;
            ConfigManager.Save(_config);
            RefreshHardwareStaticCache();
            SendZomboidPathInfo();
        }
        catch (Exception ex)
        {
            SendToWeb("ini_loaded", new
            {
                success = false,
                message = Ui("config.error", ex.Message),
                requestId,
                language = AppLocalizer.NormalizeLanguage(_config.UiLanguage)
            });
        }
    }

    private void HandleListConfigProfiles()
    {
        try
        {
            List<ConfigProfileInfo> profiles = ConfigProfileManager.ListProfiles();
            SendToWeb("config_profiles", new
            {
                success = true,
                profiles = profiles.Select(ToProfileDto)
            });
        }
        catch (Exception ex)
        {
            SendToWeb("config_profiles", new { success = false, message = ex.Message, profiles = Array.Empty<object>() });
        }
    }

    private void HandleSaveConfigProfile(JsonElement data)
    {
        try
        {
            string name = ReadJsonString(data, "name");
            ConfigProfileInfo info = ConfigProfileManager.SaveCurrentAsProfile(name, _config);
            SendToWeb("config_profile_saved", new
            {
                success = true,
                message = Ui("config.profileSaved", info.Name),
                profile = ToProfileDto(info)
            });
            HandleListConfigProfiles();
        }
        catch (Exception ex)
        {
            SendToWeb("config_profile_saved", new { success = false, message = ex.Message });
        }
    }

    private void HandleLoadConfigProfile(JsonElement data)
    {
        try
        {
            string id = ReadJsonString(data, "id");
            (ConfigProfileInfo info, string iniPath, string sandboxPath) =
                ConfigProfileManager.ApplyProfile(id, _config);

            _config.LastIniFilePath = iniPath;
            ConfigManager.Save(_config);
            RefreshHardwareStaticCache();

            // Refresh editors with the newly applied files
            try
            {
                string iniStamp = IniManager.GetFileStamp(iniPath);
                Dictionary<string, string> rawIni = IniManager.ReadIni(iniPath);
                SendToWeb("ini_loaded", new { path = iniPath, entries = IniManager.ParseToEntries(rawIni, _config.UiLanguage), stamp = iniStamp, language = AppLocalizer.NormalizeLanguage(_config.UiLanguage) });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Reload INI after profile apply failed: {ex.Message}");
            }

            try
            {
                Dictionary<string, string> rawSandbox = SandboxManager.ReadSandbox(sandboxPath);
                SendToWeb("sandbox_loaded", new
                {
                    success = true,
                    path = sandboxPath,
                    entries = SandboxManager.ParseToEntries(rawSandbox, _config.UiLanguage),
                    language = AppLocalizer.NormalizeLanguage(_config.UiLanguage)
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Reload Sandbox after profile apply failed: {ex.Message}");
            }

            SendToWeb("config_profile_loaded", new
            {
                success = true,
                message = Ui("config.profileApplied", info.Name),
                profileName = info.Name,
                iniPath,
                sandboxPath,
                profile = ToProfileDto(info)
            });
            HandleListConfigProfiles();
        }
        catch (Exception ex)
        {
            SendToWeb("config_profile_loaded", new { success = false, message = ex.Message });
        }
    }

    private void HandleRenameConfigProfile(JsonElement data)
    {
        try
        {
            string id = ReadJsonString(data, "id");
            string name = ReadJsonString(data, "name");
            ConfigProfileInfo info = ConfigProfileManager.RenameProfile(id, name);
            SendToWeb("config_profile_renamed", new
            {
                success = true,
                message = Ui("config.profileRenamed", info.Name),
                profile = ToProfileDto(info)
            });
            HandleListConfigProfiles();
        }
        catch (Exception ex)
        {
            SendToWeb("config_profile_renamed", new { success = false, message = ex.Message });
        }
    }

    private void HandleDeleteConfigProfile(JsonElement data)
    {
        try
        {
            string id = ReadJsonString(data, "id");
            ConfigProfileManager.DeleteProfile(id);
            SendToWeb("config_profile_deleted", new { success = true, message = Ui("config.profileDeleted"), id });
            HandleListConfigProfiles();
        }
        catch (Exception ex)
        {
            SendToWeb("config_profile_deleted", new { success = false, message = ex.Message });
        }
    }

    private static object ToProfileDto(ConfigProfileInfo p) => new
    {
        id = p.Id,
        name = p.Name,
        created = p.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm"),
        lastApplied = p.LastAppliedUtc?.ToLocalTime().ToString("yyyy-MM-dd HH:mm") ?? "",
        iniFileName = p.IniFileName,
        sandboxFileName = p.SandboxFileName,
        hasIni = p.HasIni,
        hasSandbox = p.HasSandbox
    };

    private void HandleSaveIniFile(JsonElement data)
    {
        string? requestId = ReadRequestId(data);
        try
        {
            string path = data.GetProperty("path").GetString()
                ?? throw new ArgumentException("Missing INI path.");

            Dictionary<string, string>? values = JsonSerializer.Deserialize<Dictionary<string, string>>(
                data.GetProperty("values").GetRawText(),
                JsonOptions);

            if (values is null)
                throw new ArgumentException("Could not deserialize INI values.");

            // Refuse to overwrite edits made on disk since the editor loaded the file
            // (for example Mods=/WorkshopItems= written by the Mod Manager).
            string expectedStamp = ReadJsonString(data, "expectedStamp");
            if (expectedStamp.Length > 0
                && File.Exists(path)
                && IniManager.GetFileStamp(path) != expectedStamp)
            {
                SendToWeb("ini_saved", new
                {
                    success = false,
                    conflict = true,
                    message = Ui("config.iniChangedOnDisk"),
                    requestId
                });
                return;
            }

            IniManager.WriteIni(path, values);
            if (!string.IsNullOrWhiteSpace(path))
                _config.LastIniFilePath = path;
            RefreshHardwareStaticCache();
            SendToWeb("ini_saved", new
            {
                success = true,
                message = Ui("config.iniSaved"),
                stamp = IniManager.GetFileStamp(path),
                requestId
            });
        }
        catch (Exception ex)
        {
            SendToWeb("ini_saved", new
            {
                success = false,
                message = Ui("config.error", ex.Message),
                requestId
            });
        }
    }

    private void HandleSaveSettings(JsonElement data)
    {
        string GetString(string name, string fallback = "")
        {
            if (data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty(name, out JsonElement value)
                && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() ?? fallback;
            }

            return fallback;
        }

        int GetInt(string name, int fallback)
        {
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty(name, out JsonElement value))
                return fallback;

            if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int number))
                return number;

            if (value.ValueKind == JsonValueKind.String
                && int.TryParse(value.GetString(), out int parsed))
            {
                return parsed;
            }

            return fallback;
        }

        _config.RconHost = GetString("rconHost", _config.RconHost);
        _config.RconPort = GetInt("rconPort", _config.RconPort);
        _config.RconPassword = GetString("rconPassword", _config.RconPassword);
        _config.ServerPath = GetString("serverPath", _config.ServerPath);
        _config.SteamCmdPath = GetString("steamCmdPath", _config.SteamCmdPath);
        _config.SteamUpdateBranch = GetString("steamUpdateBranch", _config.SteamUpdateBranch);
        _config.StartBat = GetString("startBat", _config.StartBat);
        _config.ZomboidDataPath = GetString("zomboidDataPath", _config.ZomboidDataPath);
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("statsIntervalMinutes", out JsonElement intervalEl))
        {
            int interval = intervalEl.ValueKind == JsonValueKind.Number && intervalEl.TryGetInt32(out int n)
                ? n
                : GetInt("statsIntervalMinutes", _config.StatsIntervalMinutes);
            _config.StatsIntervalMinutes = StatsHistoryStore.ClampIntervalMinutes(interval);
        }

        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("statsRetentionDays", out JsonElement retentionEl))
        {
            int days = retentionEl.ValueKind == JsonValueKind.Number && retentionEl.TryGetInt32(out int d)
                ? d
                : GetInt("statsRetentionDays", _config.StatsRetentionDays);
            _config.StatsRetentionDays = StatsHistoryStore.ClampRetentionDays(days);
        }
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("uiLanguage", out JsonElement langEl)
            && langEl.ValueKind == JsonValueKind.String)
        {
            string? lang = langEl.GetString();
            if (!string.IsNullOrWhiteSpace(lang))
                _config.UiLanguage = lang;
        }

        ConfigManager.SaveImmediately(_config);
        _serverProcessManager.SetServerContext(_config.ServerPath, _config.StartBat);
        _serverBootMonitor.UpdateOptions(BuildServerBootOptions());
        _statsCollector.ApplyInterval();
        RefreshHardwareStaticCache();
        SendToWeb("settings_saved", new { success = true });
        SendToWeb("log", Ui("settings.saved"));
        HandleGetSettings();
    }

    private string? ResolutionDataPath()
    {
        ServerDataPathResolution resolution = ServerDataPathResolver.ResolveConfigured(_config);
        return string.IsNullOrWhiteSpace(resolution.SuggestedDataPath)
            ? resolution.DataPath
            : resolution.SuggestedDataPath;
    }

    private void SendZomboidPathInfo()
    {
        SendToWeb("zomboid_path_info", new
        {
            zomboidDataPath = _config.ZomboidDataPath ?? string.Empty,
            zomboidPathInfo = BuildZomboidPathInfo()
        });
    }

    private void HandleUseAutoZomboidDataPath()
    {
        if (string.IsNullOrWhiteSpace(_config.ZomboidDataPath))
        {
            SendZomboidPathInfo();
            return;
        }

        _config.ZomboidDataPath = string.Empty;
        ConfigManager.SaveImmediately(_config);
        _serverBootMonitor.UpdateOptions(BuildServerBootOptions());
        RefreshHardwareStaticCache();
        SendZomboidPathInfo();
        SendToWeb("toast_success", new { message = Ui("settings.zomboidAutoEnabled") });
        SendToWeb("log", Ui("settings.zomboidAutoEnabled"));
    }

    private object BuildZomboidPathInfo()
    {
        ServerDataPathInfo info = ServerDataPathInfoBuilder.Build(
            _config,
            (key, args) => Ui(key, args),
            ZomboidPathSourceLabel);

        return new
        {
            effectivePath = info.EffectivePath,
            source = info.Source,
            isAuto = info.IsAuto,
            hint = info.Hint,
            warning = info.Warning,
            suggestedPath = info.SuggestedPath,
            suggestedSource = info.SuggestedSource,
            showUseAuto = info.ShowUseAuto
        };
    }

    private string ZomboidPathSourceLabel(ServerDataPathSource source) => source switch
    {
        ServerDataPathSource.ActualCachedir => Ui("settings.zomboidSource.actualCachedir"),
        ServerDataPathSource.StartBat => Ui("settings.zomboidSource.startBat"),
        ServerDataPathSource.ExplicitDataPath => Ui("settings.zomboidSource.explicit"),
        ServerDataPathSource.ZomboidUserPath => Ui("settings.zomboidSource.userPath"),
        ServerDataPathSource.LastIniFile => Ui("settings.zomboidSource.ini"),
        ServerDataPathSource.PortableServerPath => Ui("settings.zomboidSource.portable"),
        ServerDataPathSource.SiblingServerPath => Ui("settings.zomboidSource.sibling"),
        ServerDataPathSource.UserProfile => Ui("settings.zomboidSource.userProfile"),
        _ => Ui("settings.zomboidSource.none")
    };

    private void HandleGetSettings()
    {
        var payload = new
        {
            selectedHours = _config.SelectedHours ?? new List<int>(),
            restartTimes = BuildRestartTimesPayload(),
            schedulerActive = _config.SchedulerActive,
            nextRestart = BuildNextRestartPayload(),
            restartAfterCrash = _config.RestartAfterCrash,
            appOptions = BuildAppOptionsPayload(),
            announce10MinBeforeRestart = _config.Announce10MinBeforeRestart,
            announce5MinBeforeRestart = _config.Announce5MinBeforeRestart,
            serverPath = _config.ServerPath ?? string.Empty,
            // Only the configured value: showing a detected fallback here would let Save persist it.
            steamCmdPath = _config.SteamCmdPath ?? string.Empty,
            steamUpdateBranch = _config.SteamUpdateBranch ?? string.Empty,
            startBat = _config.StartBat ?? string.Empty,
            rconHost = _config.RconHost ?? string.Empty,
            rconPort = _config.RconPort,
            rconPassword = _config.RconPassword ?? string.Empty,
            zomboidDataPath = _config.ZomboidDataPath ?? string.Empty,
            zomboidPathInfo = BuildZomboidPathInfo(),
            lastIniFilePath = _config.LastIniFilePath ?? string.Empty,
            uiLanguage = _config.UiLanguage ?? string.Empty,
            discordWebhookUrl = _config.DiscordWebhookUrl ?? string.Empty,
            discordNotifyEnabled = _config.DiscordNotifyEnabled,
            discordStatusEnabled = _config.DiscordStatusEnabled,
            discordCustomMessage = _config.DiscordCustomMessage ?? string.Empty,
            discordCustomHours = _config.DiscordCustomHours ?? new List<int>(),
            discordEvents = DiscordEventCatalog.BuildUiPayload(_config.DiscordEvents, _config.DiscordCustomMessage),
            broadcastMessages = BuildBroadcastMessagesPayload(),
            backupSchedule = _backupScheduler.BuildScheduleDto(),
            modUpdateAutoRestart = BuildModUpdateAutoRestartPayload(),
            statsIntervalMinutes = _config.StatsIntervalMinutes,
            statsRetentionDays = _config.StatsRetentionDays,
            manualModMappings = ManualModMappingHelper.Normalize(_config.ManualModMappings)
                .Select(ManualModMappingHelper.ToUiPayload),
            version = CurrentVersion
        };

        SendToWeb("settings_data", payload);
        SendToWeb("app_info", new { version = CurrentVersion });
        PushModUpdateRestartStatus();
        _ = PushSteamCmdInfoAsync();
    }

    private List<ConfiguredModRef> GetConfiguredModRefs()
    {
        var list = new List<ConfiguredModRef>();
        try
        {
            string? path = _config.LastIniFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return list;

            Dictionary<string, string> raw = IniManager.ReadIni(path);
            (List<string> workshopIds, List<string> modIds) = IniManager.ParseModLists(raw);
            int count = Math.Max(workshopIds.Count, modIds.Count);
            for (int i = 0; i < count; i++)
            {
                list.Add(new ConfiguredModRef
                {
                    WorkshopId = i < workshopIds.Count ? workshopIds[i] : "",
                    ModId = i < modIds.Count ? modIds[i] : ""
                });
            }
        }
        catch
        {
            // INI optional for log analysis
        }

        return list;
    }

}
