using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm : Form
{
    public static readonly string CurrentVersion = ResolveAppVersion();

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private bool _updateInProgress;
    private bool _steamCmdUpdateInFlight;
    /// <summary>Normalized release tag the user dismissed in this session's startup prompt (no re-nag).</summary>
    private string? _startupUpdateDismissedVersion;

    private readonly ScheduleManager _scheduleManager = new();
    private readonly RconManager _rconManager = new();
    private readonly ServerProcessManager _serverProcessManager = new();
    private readonly BroadcastManager _broadcastManager = new();
    private readonly BackupScheduler _backupScheduler = new();
    private readonly SchedulerHeartbeat _schedulerHeartbeat = new();
    private readonly HardwareMonitor _hardwareMonitor = new();
    private readonly StatsHistoryStore _statsHistory = new();
    private readonly StatsCollector _statsCollector;
    private readonly ModUpdateRestartFlow _modUpdateRestartFlow = new();
    private readonly ModUpdateFailureNotifier _modUpdateFailureNotifier = new();
    private readonly System.Windows.Forms.Timer _hardwareTimer;
    private readonly System.Windows.Forms.Timer _modUpdatePollTimer;
    private readonly System.Windows.Forms.Timer _modUpdateStatusTimer;
    private readonly System.Windows.Forms.Timer _lowDiskTimer;
    private readonly System.Windows.Forms.Timer _playerPresenceTimer;
    private bool _hardwarePollingActive;
    private bool _deferredServicesStarted;
    private List<object> _cachedHardwarePorts = new();
    private bool _modUpdateCheckInFlight;
    private ModUpdateChecker.ModUpdateCheckResult? _deferredModUpdateCheck;
    private ModUpdateChecker.ModUpdateCheckResult? _activeModFlowDeferredCheck;
    private long _deferredModUpdateLaunchId;
    private bool _deferredModUpdateRequiresNewLaunch;
    private bool _userStopInProgress;
    private readonly Stopwatch _startupWatch = Stopwatch.StartNew();
    private ServerBootMonitor _serverBootMonitor = null!;
    private long _lastDiscordReadyLaunchId;
    private long _pendingRestartReadyLaunchId;
    private long _lastUnexpectedExitLaunchId;
    private int? _expectedServerExitPid;
    private bool _crashRestartPending;
    private readonly CrashRestartPolicy _crashRestartPolicy = new();
    private readonly ServerExitCodeReader _serverExitCodes = new();
    private ServerBootState _lastBootState = ServerBootState.Offline;

    private AppConfig _config;
    private string Ui(string key) => AppLocalizer.Get(_config.UiLanguage, key);
    private string Ui(string key, params object[] args) => AppLocalizer.Format(_config.UiLanguage, key, args);

    private string ResolveSchedulerLog(string raw)
    {
        if (raw.StartsWith("scheduler.preAnnounce|", StringComparison.Ordinal))
        {
            string[] parts = raw.Split('|');
            if (parts.Length >= 3)
                return Ui("scheduler.preAnnounce", parts[1], parts[2]);
        }

        if (raw.StartsWith("scheduler.restartHour|", StringComparison.Ordinal))
        {
            string[] parts = raw.Split('|');
            if (parts.Length >= 2)
                return Ui("scheduler.restartHour", parts[1]);
        }

        return Ui(raw);
    }

    private WebView2 _webView = null!;
    private DateTime? _lastRestartTime;
    private bool _restartInProgress;
    private readonly bool _isFirstStart;
    private int? _lastDiscordCustomHour;
    private bool _backupInProgress;
    private bool _backupRestoreInFlight;
    private bool _worldResetInFlight;
    private CancellationTokenSource? _backupCts;
    private readonly HashSet<int> _broadcastInFlight = new();
    private LogAnalyzeSession? _logSession;
    private CancellationTokenSource? _logAnalyzeCts;
    private readonly object _logAnalyzeLock = new();
    private readonly string? _configBrokenBackupPath;
    private readonly string? _configLoadErrorDetail;
    private bool _allowClose;
    private bool _configBrokenWarningShown;

    public MainForm()
    {
        var (loaded, brokenBackup, loadError) = ConfigManager.LoadWithStatus();
        _config = loaded;
        _configBrokenBackupPath = brokenBackup;
        _configLoadErrorDetail = loadError;
        _config.DiscordEvents = DiscordEventCatalog.Normalize(_config.DiscordEvents, _config.DiscordCustomMessage);
        _config.ModUpdateAutoRestart ??= new ModUpdateAutoRestartConfig();
        _config.StatsIntervalMinutes = StatsHistoryStore.ClampIntervalMinutes(
            _config.StatsIntervalMinutes <= 0 ? StatsHistoryStore.DefaultIntervalMinutes : _config.StatsIntervalMinutes);
        _config.StatsRetentionDays = StatsHistoryStore.ClampRetentionDays(
            _config.StatsRetentionDays <= 0 ? StatsHistoryStore.DefaultRetentionDays : _config.StatsRetentionDays);
        _isFirstStart = string.IsNullOrWhiteSpace(_config.ServerPath)
            || string.IsNullOrWhiteSpace(_config.UiLanguage);

        _statsCollector = new StatsCollector(
            _statsHistory,
            IsJavaServerOnline,
            () => _hardwareMonitor.GetCachedOrSample(_config.ServerPath),
            TryGetPlayerCountAsync,
            () => _config.StatsIntervalMinutes,
            () => _config.StatsRetentionDays);

        InitializeComponent();

        Text = "Zomboid Manager";
        Size = new Size(1100, 750);
        MinimumSize = new Size(900, 600);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = AppTheme.BackgroundDark;
        ApplyAppIcon();
        InitializeTray();
        _startHidden = WindowsAutostart.IsAutostartLaunch(Environment.GetCommandLineArgs());
        WindowsAutostart.RepairMovedExe();

        _serverProcessManager.SetServerContext(_config.ServerPath, _config.StartBat);
        _serverBootMonitor = new ServerBootMonitor(
            BuildServerBootOptions(),
            () => DateTime.UtcNow,
            launchedAfterUtc => _serverProcessManager.LookupOwnedServer(launchedAfterUtc),
            ProbeServerReadinessAsync);
        _serverBootMonitor.Changed += OnServerBootSnapshotChanged;
        _serverBootMonitor.ProcessExited += OnServerBootProcessExited;
        _webView = new WebView2
        {
            Dock = DockStyle.Fill
        };
        Controls.Add(_webView);

        WireScheduleEvents();
        WireServerProcessEvents();
        WireBroadcastEvents();
        WireBackupSchedulerEvents();
        WireModUpdateRestartEvents();
        RestoreSchedulerFromConfig();
        RestoreBroadcastFromConfig();
        RestoreScheduledCommandsFromConfig();
        RestoreBackupScheduleFromConfig();
        // SchedulerHeartbeat + StatsCollector start after WebView is interactive
        // (see StartDeferredBackgroundServices) so ctor stays light.

        _hardwareTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _hardwareTimer.Tick += (_, _) =>
        {
            if (_hardwarePollingActive && Visible)
                PushHardwareStats();
        };

        _modUpdatePollTimer = new System.Windows.Forms.Timer { Interval = 15 * 60 * 1000 };
        _modUpdatePollTimer.Tick += (_, _) => _ = RunScheduledModUpdateCheckAsync(fromManual: false);

        _modUpdateStatusTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _modUpdateStatusTimer.Tick += (_, _) =>
        {
            if (_modUpdateRestartFlow.IsActive)
                PushModUpdateRestartStatus();
            else
                _modUpdateStatusTimer.Stop();
        };

        _lowDiskTimer = new System.Windows.Forms.Timer { Interval = 5 * 60 * 1000 };
        _lowDiskTimer.Tick += (_, _) => _ = CheckLowDiskAsync();

        _playerPresenceTimer = new System.Windows.Forms.Timer { Interval = 30 * 1000 };
        _playerPresenceTimer.Tick += (_, _) => _ = CheckPlayersAsync();

        ApplyModUpdatePollTimer();

        _ = InitializeWebView();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DarkTitleBar.Apply(this);
    }

    private void ApplyAppIcon()
    {
        try
        {
            // Prefer the EXE icon (ApplicationIcon) so taskbar/title match the desktop shortcut.
            Icon? fromExe = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            if (fromExe is not null)
            {
                Icon = fromExe;
                return;
            }
        }
        catch
        {
            // fall through
        }

        try
        {
            string[] candidates =
            [
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Assets", "ZMIcon.ico"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ZMIcon.ico")
            ];
            foreach (string path in candidates)
            {
                if (!File.Exists(path))
                    continue;
                Icon = new Icon(path);
                return;
            }
        }
        catch
        {
            // keep default icon
        }
    }

    private void StartDeferredBackgroundServices()
    {
        if (_deferredServicesStarted)
            return;
        _deferredServicesStarted = true;

        StartSchedulerHeartbeat();
        _statsCollector.Start();
        _serverBootMonitor.Start();
        _lowDiskTimer.Start();
        _ = CheckLowDiskAsync();
        _playerPresenceTimer.Start();
        _ = StartServerAfterAutostartAsync();

        Debug.WriteLine(
            $"[startup] deferred services started at {_startupWatch.ElapsedMilliseconds} ms " +
            $"(heartbeat + StatsCollector)");
    }

    private async Task InitializeWebView()
    {
        string webViewDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZomboidManager",
            "WebView2");
        Directory.CreateDirectory(webViewDataDir);

        CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(
            browserExecutableFolder: null,
            userDataFolder: webViewDataDir);
        await _webView.EnsureCoreWebView2Async(env);

        string htmlPath = Path.Combine(ResolveContentRoot(), "wwwroot", "index.html");
        if (!File.Exists(htmlPath))
            throw new FileNotFoundException("UI files not found.", htmlPath);

        // Subscribe before Navigate so a fast first load cannot miss the event.
        _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
        _webView.CoreWebView2.NavigationCompleted += (_, args) =>
        {
            if (!args.IsSuccess)
                return;

            StartDeferredBackgroundServices();
            Debug.WriteLine(
                $"[startup] WebView NavigationCompleted at {_startupWatch.ElapsedMilliseconds} ms");

            // Non-blocking: GitHub check after UI is interactive; popup only if newer.
            _ = MaybePromptStartupUpdateAsync();
            MaybeWarnBrokenConfig();

            SendToWeb("app_info", new { version = CurrentVersion });
            if (Environment.GetCommandLineArgs().Any(a =>
                    string.Equals(a, "--selftest-admin-commands", StringComparison.OrdinalIgnoreCase)))
            {
                _ = RunAdminCommandsSelfTestAsync();
            }
        };
        _webView.CoreWebView2.Navigate(new Uri(htmlPath).AbsoluteUri);

        if (_isFirstStart)
        {
            await Task.Delay(1500);
            SendToWeb("first_start", new
            {
                needsLanguage = string.IsNullOrWhiteSpace(_config.UiLanguage),
                needsSettings = string.IsNullOrWhiteSpace(_config.ServerPath),
                language = _config.UiLanguage ?? string.Empty
            });
        }
    }

    /// <summary>
    /// UI is loaded from LocalAppData (extracted from the EXE). Debug builds may use sidecar wwwroot.
    /// </summary>
    private static string ResolveContentRoot() => UiHost.EnsureContentRoot(CurrentVersion);

    private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            string? raw = null;

            try
            {
                raw = e.TryGetWebMessageAsString();
            }
            catch (ArgumentException)
            {
                // Message was posted as JSON object instead of a raw string.
            }

            if (string.IsNullOrWhiteSpace(raw))
                raw = e.WebMessageAsJson;

            if (string.IsNullOrWhiteSpace(raw))
                return;

            if (raw.Length >= 2 && raw[0] == '"')
                raw = JsonSerializer.Deserialize<string>(raw) ?? raw;

            WebMessage? message = JsonSerializer.Deserialize<WebMessage>(raw, JsonOptions);
            if (message is null || string.IsNullOrWhiteSpace(message.Action))
                return;

            switch (message.Action)
            {
                case "get_server_status":
                    _ = HandleGetServerStatusAsync(ReadIncludePlayersFlag(message.Data));
                    break;

                case "manual_restart":
                    _ = ExecuteRestartRoutine(RestartReasons.Manual);
                    break;

                case "save_hours":
                    HandleSaveHours(message.Data);
                    break;

                case "toggle_scheduler":
                    HandleToggleScheduler();
                    break;

                case "save_crash_restart":
                    HandleSaveCrashRestart(message.Data);
                    break;

                case "save_app_option":
                    HandleSaveAppOption(message.Data);
                    break;

                case "save_restart_warnings":
                    HandleSaveRestartWarnings(message.Data);
                    break;

                case "save_mod_update_auto_restart":
                    HandleSaveModUpdateAutoRestart(message.Data);
                    break;

                case "save_manual_mod_mappings":
                    HandleSaveManualModMappings(message.Data);
                    break;

                case "mod_update_check_now":
                    _ = RunScheduledModUpdateCheckAsync(fromManual: true);
                    break;

                case "mod_update_restart_now":
                    _ = HandleModUpdateRestartNowAsync();
                    break;

                case "mod_update_schedule_restart":
                    _ = HandleModUpdateScheduleRestartAsync(message.Data);
                    break;

                case "mod_update_cancel_restart":
                    HandleModUpdateCancelRestart();
                    break;

                case "save_broadcast_messages":
                    HandleSaveBroadcastMessages(message.Data);
                    break;

                case "get_broadcast_messages":
                    HandleGetBroadcastMessages();
                    break;

                case "send_broadcast_now":
                    _ = HandleSendBroadcastNowAsync(message.Data);
                    break;

                case "get_scheduled_commands":
                    SendScheduledCommands();
                    break;

                case "save_scheduled_commands":
                    HandleSaveScheduledCommands(message.Data);
                    break;

                case "test_scheduled_command":
                    _ = HandleTestScheduledCommandAsync(message.Data);
                    break;

                case "get_crash_report":
                    HandleGetCrashReport();
                    break;

                case "dismiss_crash_report":
                    HandleDismissCrashReport();
                    break;

                case "send_rcon_command":
                    _ = HandleSendRconCommandAsync(message.Data);
                    break;

                case "save_settings":
                    HandleSaveSettings(message.Data);
                    break;

                case "get_settings":
                    HandleGetSettings();
                    break;

                case "test_rcon_connection":
                    _ = HandleTestRconConnectionAsync();
                    break;

                case "check_updates":
                    _ = CheckForUpdatesAsync();
                    break;

                case "browse_ini_file":
                    BrowseIniFile();
                    break;

                case "browse_server_folder":
                    BrowseServerFolder();
                    break;

                case "browse_start_bat":
                    BrowseStartBat();
                    break;

                case "browse_zomboid_data_folder":
                    BrowseZomboidDataFolder();
                    break;

                case "use_auto_zomboid_path":
                    HandleUseAutoZomboidDataPath();
                    break;

                case "load_ini_file":
                    HandleLoadIniFile(message.Data);
                    break;

                case "save_ini_file":
                    HandleSaveIniFile(message.Data);
                    break;

                case "list_config_profiles":
                    HandleListConfigProfiles();
                    break;

                case "save_config_profile":
                    HandleSaveConfigProfile(message.Data);
                    break;

                case "load_config_profile":
                    HandleLoadConfigProfile(message.Data);
                    break;

                case "rename_config_profile":
                    HandleRenameConfigProfile(message.Data);
                    break;

                case "delete_config_profile":
                    HandleDeleteConfigProfile(message.Data);
                    break;

                case "get_mod_list":
                    _ = HandleGetModListAsync();
                    break;

                case "check_mod_health":
                    _ = HandleCheckModHealthAsync();
                    break;

                case "select_workshop_folder":
                    HandleSelectWorkshopFolder();
                    break;

                case "save_mod_list":
                    HandleSaveModList(message.Data);
                    break;

                case "add_missing_mods":
                    HandleAddMissingMods(message.Data);
                    break;

                case "remove_duplicate_mods":
                    HandleRemoveDuplicateMods(message.Data);
                    break;

                case "preview_add_mod":
                    _ = HandlePreviewAddModAsync(message.Data);
                    break;

                case "apply_add_mod":
                    HandleApplyAddMod(message.Data);
                    break;

                case "cancel_add_mod":
                    HandleCancelAddMod();
                    break;

                case "open_discord":
                    OpenExternalUrl(DiscordInviteUrl);
                    break;

                case "open_donate":
                    OpenExternalUrl(DonateUrl);
                    break;

                case "open_url":
                    if (message.Data.ValueKind == JsonValueKind.Object
                        && message.Data.TryGetProperty("url", out JsonElement urlEl)
                        && urlEl.ValueKind == JsonValueKind.String)
                    {
                        string? url = urlEl.GetString();
                        if (!string.IsNullOrWhiteSpace(url))
                            OpenExternalUrl(url);
                    }
                    break;

                case "set_language":
                    HandleSetLanguage(message.Data);
                    break;

                case "start_server":
                    HandleStartServer();
                    break;

                case "stop_server":
                    _ = HandleStopServerAsync();
                    break;

                case "update_server":
                    _ = HandleUpdateServerAsync();
                    break;

                case "update_server_confirmed":
                    _ = HandleUpdateServerConfirmedAsync(message.Data);
                    break;

                case "download_steamcmd":
                    _ = HandleDownloadSteamCmdAsync(message.Data);
                    break;

                case "cancel_steamcmd_download":
                    HandleCancelSteamCmdDownload();
                    break;

                case "use_detected_steamcmd_path":
                    _ = HandleUseDetectedSteamCmdPathAsync();
                    break;

                case "create_backup":
                    _ = HandleCreateBackupAsync();
                    break;

                case "cancel_backup":
                    CancelBackupInProgress();
                    break;

                case "restore_backup":
                    _ = HandleRestoreBackupAsync(
                        ReadJsonString(message.Data, "name"),
                        stopServer: ReadSteamCmdFlag(message.Data, "stopServer"),
                        startAfter: ReadSteamCmdFlag(message.Data, "startAfter"));
                    break;

                case "list_backups":
                    HandleListBackups();
                    break;

                case "get_reset_map_info":
                    HandleGetResetMapInfo();
                    break;

                case "reset_map":
                    _ = HandleResetMapAsync(
                        ReadJsonString(message.Data, "mode"),
                        backupFirst: ReadSteamCmdFlag(message.Data, "backupFirst"),
                        startAfter: ReadSteamCmdFlag(message.Data, "startAfter"));
                    break;

                case "get_map_reload_info":
                    HandleGetMapReloadInfo();
                    break;

                case "preview_map_reload":
                    HandlePreviewMapReload(message.Data);
                    break;

                case "apply_map_reload":
                    _ = HandleApplyMapReloadAsync(message.Data);
                    break;

                case "delete_map_reload_backup":
                    HandleDeleteMapReloadBackup(message.Data);
                    break;

                case "release_map_reload_cache":
                    HandleReleaseMapReloadCache();
                    break;

                case "save_backup_retention":
                    HandleSaveBackupRetention(message.Data);
                    break;

                case "save_backup_schedule":
                    HandleSaveBackupSchedule(message.Data);
                    break;

                case "get_backup_schedule":
                    HandleGetBackupSchedule();
                    break;

                case "start_hardware_monitor":
                    StartHardwareMonitor();
                    break;

                case "stop_hardware_monitor":
                    StopHardwareMonitor();
                    break;

                case "get_hardware_stats":
                    PushHardwareStats();
                    break;

                case "get_stats_history":
                    HandleGetStatsHistory(message.Data);
                    break;

                case "save_stats_settings":
                    HandleSaveStatsSettings(message.Data);
                    break;

                case "list_logs":
                    HandleListLogs();
                    break;

                case "clear_log_session":
                    ClearLogAnalyzeSession();
                    break;

                case "read_log":
                    HandleReadLog(message.Data);
                    break;

                case "analyze_log":
                    HandleAnalyzeLog(message.Data);
                    break;

                case "query_log_entries":
                    HandleQueryLogEntries(message.Data);
                    break;

                case "get_log_context":
                    HandleGetLogContext(message.Data);
                    break;

                case "get_log_system_info":
                    HandleGetLogSystemInfo();
                    break;

                case "get_log_mod_info":
                    HandleGetLogModInfo();
                    break;

                case "browse_log_file":
                    BrowseLogFile();
                    break;

                case "get_admin_commands":
                    HandleGetAdminCommands();
                    break;

                case "load_sandbox":
                    HandleLoadSandbox(message.Data);
                    break;

                case "save_sandbox":
                    HandleSaveSandbox(message.Data);
                    break;

                case "browse_sandbox_file":
                    BrowseSandboxFile();
                    break;

                case "get_player_list":
                    _ = HandleGetPlayerListAsync();
                    break;

                case "get_player_history":
                    SendPlayerHistory();
                    break;

                case "get_player_sessions":
                    HandleGetPlayerSessions(message.Data);
                    break;

                case "save_player_note":
                    HandleSavePlayerNote(message.Data);
                    break;

                case "get_whitelist":
                    HandleGetWhitelist();
                    break;

                case "player_action":
                    _ = HandlePlayerActionAsync(message.Data);
                    break;

                case "save_discord_settings":
                    HandleSaveDiscordSettings(message.Data);
                    break;

                case "test_discord_webhook":
                    _ = HandleTestDiscordWebhookAsync(message.Data);
                    break;

                default:
                    Debug.WriteLine($"Unknown action received: {message.Action}");
                    break;
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to handle web message: {ex.Message}");
        }
    }

    private static string ResolveAppVersion()
    {
        Version? asm = Assembly.GetExecutingAssembly().GetName().Version;
        if (asm is null)
            return "1.2.2";
        return $"{asm.Major}.{asm.Minor}.{asm.Build}";
    }

    /// <summary>
    /// Background GitHub check after the UI is ready. Silent on failure; Yes/No popup only when newer.
    /// </summary>
    private static string ReadJsonString(JsonElement data, string name, string fallback = "")
    {
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty(name, out JsonElement el)
            && el.ValueKind == JsonValueKind.String)
        {
            return el.GetString() ?? fallback;
        }

        return fallback;
    }

    private static int ReadJsonInt(JsonElement data, string name, int fallback)
    {
        if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty(name, out JsonElement el))
            return fallback;
        if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out int n))
            return n;
        if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out n))
            return n;
        return fallback;
    }

    private static string FormatSize(long bytes)
    {
        if (bytes < 1024)
            return $"{bytes} B";
        if (bytes < 1024 * 1024)
            return $"{bytes / 1024.0:0.#} KB";
        return $"{bytes / (1024.0 * 1024.0):0.#} MB";
    }

    private void MaybeWarnBrokenConfig()
    {
        if (_configBrokenWarningShown)
            return;
        if (string.IsNullOrWhiteSpace(_configBrokenBackupPath) && string.IsNullOrWhiteSpace(_configLoadErrorDetail))
            return;

        _configBrokenWarningShown = true;
        try
        {
            string backup = string.IsNullOrWhiteSpace(_configBrokenBackupPath)
                ? Ui("config.brokenNoBackup")
                : _configBrokenBackupPath;
            string detail = string.IsNullOrWhiteSpace(_configLoadErrorDetail)
                ? ""
                : "\n\n" + Ui("config.brokenDetail", _configLoadErrorDetail);
            MessageBox.Show(
                this,
                Ui("config.brokenBody", backup) + detail,
                Ui("config.brokenTitle"),
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
            SendToWeb("log", Ui("config.brokenLog", backup));
        }
        catch
        {
            // never block startup on the warning dialog
        }
    }

    private static bool ReadIncludePlayersFlag(JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("includePlayers", out JsonElement flag))
        {
            // Refresh button / legacy callers: full status.
            return true;
        }

        return flag.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => !string.Equals(flag.GetString(), "false", StringComparison.OrdinalIgnoreCase),
            JsonValueKind.Number => flag.TryGetInt32(out int n) && n != 0,
            _ => true
        };
    }

    /// <param name="includePlayers">
    /// When true, opens RCON for the players list (Server-tab polling / manual refresh).
    /// When false, only checks for a Java process — used for background lifecycle pushes.
    /// </param>
    private void SendToWeb(string type, object payload)
    {
        // CoreWebView2 must only be touched on the UI thread — never probe it here.
        void Post()
        {
            try
            {
                if (IsDisposed || _webView?.CoreWebView2 is null)
                    return;

                var envelope = new { type, payload };
                string json = JsonSerializer.Serialize(envelope, JsonOptions);
                _webView.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch
            {
                // ignore UI teardown races
            }
        }

        try
        {
            if (IsDisposed)
                return;
            if (InvokeRequired)
                BeginInvoke(Post);
            else
                Post();
        }
        catch
        {
            // ignore if handle is gone
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        bool userClosing = e.CloseReason == CloseReason.UserClosing;
        bool exitRequested = _exitRequested;
        _exitRequested = false;
        if (userClosing && _config.CloseToTray && !exitRequested && !_allowClose)
        {
            e.Cancel = true;
            HideToTray();
            return;
        }

        bool maintenanceActive = IsServerMaintenanceActiveForClose;
        if (_steamCmdDownloadInFlight && userClosing && !_allowClose && !maintenanceActive)
        {
            e.Cancel = true;
            ShowFromTray();
            PromptCancelSteamCmdInstallAndClose();
            return;
        }

        bool serverRunning = !_allowClose
            && userClosing
            && !maintenanceActive
            && (IsJavaServerOnline() || _serverProcessManager.IsManagedProcessRunning);

        ServerCloseDecision closeDecision = ServerCloseGuard.Decide(
            allowClose: _allowClose,
            userClosing: userClosing,
            maintenanceActive: maintenanceActive,
            serverRunning: serverRunning);

        if (closeDecision == ServerCloseDecision.BlockMaintenance)
        {
            e.Cancel = true;
            ShowFromTray();
            ShowCloseBlockedByMaintenance();
            return;
        }

        if (closeDecision == ServerCloseDecision.PromptServerRunning)
        {
            e.Cancel = true;
            ShowFromTray();
            PromptCloseWhileServerRunning();
            return;
        }

        // First and on its own: a failure in the teardown below must not leave steamcmd.exe running.
        try { StopSteamCmdInstallForShutdown(); } catch { /* ignore */ }
        try { DisposeTray(); } catch { /* ignore */ }

        try
        {
            _hardwareTimer.Stop();
            _modUpdatePollTimer.Stop();
            _modUpdateStatusTimer.Stop();
            _hardwareTimer.Dispose();
            _modUpdatePollTimer.Dispose();
            _modUpdateStatusTimer.Dispose();
            _lowDiskTimer.Dispose();
            _playerPresenceTimer.Dispose();
            _schedulerHeartbeat.Dispose();
            try { _modUpdateRestartFlow.TryCancel(); } catch { /* ignore */ }
            try { CancelServerStartedDiscordWatch(); } catch { /* ignore */ }
            try { _serverBootMonitor.Dispose(); } catch { /* ignore */ }
            _serverExitCodes.Dispose();
            // Flush any coalesced config.json write before tearing down.
            ConfigManager.SaveImmediately(_config);
            ConfigManager.DisposeDebounceTimer();
            _statsCollector.Dispose();
            _statsHistory.Dispose();
            _playerHistory.Dispose();
            _hardwareMonitor.Dispose();
            ClearLogAnalyzeSession();
            _rconManager.Dispose();
            try { _backupCts?.Cancel(); } catch { /* ignore */ }
            try { _backupCts?.Dispose(); } catch { /* ignore */ }
        }
        catch
        {
            // ignore shutdown races
        }

        base.OnFormClosing(e);
    }

    private void ShowCloseBlockedByMaintenance()
    {
        string message = _steamCmdUpdateInFlight
            ? Ui("close.updateInProgress")
            : _steamCmdDownloadInFlight && !IsServerMaintenanceActive
                ? Ui("close.steamCmdInstallInProgress")
                : Ui("close.maintenanceInProgress");
        MessageBox.Show(
            this,
            message,
            Ui("close.title"),
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private void PromptCloseWhileServerRunning()
    {
        try
        {
            var stopAndClose = new TaskDialogButton(Ui("close.stopAndClose"));
            var leaveRunning = new TaskDialogButton(Ui("close.leaveRunning"));
            var cancel = TaskDialogButton.Cancel;

            var page = new TaskDialogPage
            {
                Caption = Ui("close.title"),
                Heading = Ui("close.heading"),
                Text = Ui("close.body"),
                Icon = TaskDialogIcon.Warning,
                Buttons = { stopAndClose, leaveRunning, cancel },
                DefaultButton = cancel
            };

            TaskDialogButton result = TaskDialog.ShowDialog(this, page);
            if (result == cancel)
                return;

            if (result == stopAndClose)
            {
                _ = StopServerThenCloseAsync();
                return;
            }

            // Leave server running in the background.
            _allowClose = true;
            BeginInvoke(Close);
        }
        catch (Exception ex)
        {
            // Fallback if TaskDialog is unavailable.
            DialogResult fallback = MessageBox.Show(
                this,
                Ui("close.body") + "\n\n" + ex.Message,
                Ui("close.title"),
                MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Warning);
            if (fallback == DialogResult.Cancel)
                return;
            if (fallback == DialogResult.Yes)
            {
                _ = StopServerThenCloseAsync();
                return;
            }

            _allowClose = true;
            BeginInvoke(Close);
        }
    }

    private async Task StopServerThenCloseAsync()
    {
        bool closeManager = false;
        try
        {
            if (IsServerMaintenanceActive || _steamCmdDownloadInFlight)
            {
                ShowCloseBlockedByMaintenance();
                return;
            }

            if (!_userStopInProgress)
            {
                if (!IsRconConfigured())
                {
                    MessageBox.Show(
                        this,
                        Ui("server.rconRequiredStop"),
                        Ui("close.title"),
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                _userStopInProgress = true;
                try
                {
                    string? error = await SaveAndStopServerAsync();
                    if (error is not null)
                    {
                        MessageBox.Show(
                            this,
                            error,
                            Ui("close.title"),
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Warning);
                        return;
                    }
                }
                finally
                {
                    _userStopInProgress = false;
                }
            }

            closeManager = true;
        }
        catch (Exception ex)
        {
            try
            {
                SendToWeb("log", Ui("close.stopFailed", ex.Message));
            }
            catch
            {
                // ignore
            }
        }
        finally
        {
            if (closeManager)
            {
                _allowClose = true;
                if (IsHandleCreated && !IsDisposed)
                    BeginInvoke(Close);
            }
        }
    }
}
