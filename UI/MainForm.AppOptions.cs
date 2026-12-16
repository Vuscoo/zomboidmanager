using System.Text.Json;

namespace ZomboidManager;

/// <summary>Settings for sounds, notifications, tray, autostart, and the disk space warning.</summary>
public partial class MainForm
{
    private readonly LowDiskMonitor _lowDiskMonitor = new();
    private bool _lowDiskCheckInFlight;
    private int? _cpuSettingsProcessId;

    private object BuildAppOptionsPayload() => new
    {
        soundOnline = _config.SoundOnServerOnline,
        soundCrash = _config.SoundOnServerCrash,
        windowsNotifications = _config.WindowsNotifications,
        closeToTray = _config.CloseToTray,
        startWithWindows = WindowsAutostart.IsEnabled(),
        startServerWithWindows = _config.StartServerOnAutostart,
        lowDiskWarnGb = _config.LowDiskWarnGb,
        cpuPriority = _config.ServerCpuPriority,
        cpuCores = _config.ServerCpuCores,
        cpuCoreCount = ServerCpuSettings.CoreCount
    };

    /// <summary>The page sends only the option that was changed; it applies at once.</summary>
    private void HandleSaveAppOption(JsonElement data)
    {
        string error = "";
        string name = ReadJsonString(data, "name");
        bool enabled = ReadSteamCmdFlag(data, "value");
        try
        {
            switch (name)
            {
                case "soundOnline":
                    _config.SoundOnServerOnline = enabled;
                    if (enabled)
                        NotificationSounds.PlayOnline();
                    break;
                case "soundCrash":
                    _config.SoundOnServerCrash = enabled;
                    if (enabled)
                        NotificationSounds.PlayCrash();
                    break;
                case "windowsNotifications":
                    _config.WindowsNotifications = enabled;
                    break;
                case "closeToTray":
                    _config.CloseToTray = enabled;
                    break;
                case "startWithWindows":
                    WindowsAutostart.SetEnabled(enabled);
                    break;
                case "startServerWithWindows":
                    _config.StartServerOnAutostart = enabled;
                    break;
                case "lowDiskWarnGb":
                    _config.LowDiskWarnGb = Math.Clamp(ReadJsonInt(data, "value", _config.LowDiskWarnGb), 0, 1000);
                    _ = CheckLowDiskAsync();
                    break;
                case "cpuPriority":
                    _config.ServerCpuPriority = ReadJsonString(data, "value", ServerCpuSettings.Normal);
                    break;
                case "cpuCores":
                    _config.ServerCpuCores = ServerCpuSettings.NormalizeCores(
                        data.GetProperty("value").Deserialize<int[]>(),
                        ServerCpuSettings.CoreCount);
                    break;
                default:
                    return;
            }

            ConfigManager.Save(_config);
            ApplyTrayIconVisibility();
            // Saved first: a server that Windows does not let us change gets the setting at its next start.
            if (name is "cpuPriority" or "cpuCores")
                ApplyServerCpuSettings(_serverBootMonitor.Snapshot.ProcessId);
        }
        catch (Exception ex)
        {
            error = Ui("settings.optionFailed", ex.Message);
            SendToWeb("log", error);
        }

        SendToWeb("app_options", new { options = BuildAppOptionsPayload(), error });
    }

    /// <summary>Default settings leave a newly found server process alone.</summary>
    private void ApplyServerCpuSettingsOnce(int processId)
    {
        if (_cpuSettingsProcessId == processId)
            return;

        _cpuSettingsProcessId = processId;
        if (ServerCpuSettings.IsDefault(_config.ServerCpuPriority, _config.ServerCpuCores))
            return;

        try
        {
            ApplyServerCpuSettings(processId);
            SendToWeb("log", Ui("cpu.applied"));
        }
        catch (Exception ex)
        {
            SendToWeb("log", Ui("cpu.failed", ex.Message));
        }
    }

    private void ApplyServerCpuSettings(int? processId)
    {
        if (processId is { } id)
            ServerCpuSettings.Apply(id, _config.ServerCpuPriority, _config.ServerCpuCores);
    }

    /// <summary>Warns in the app and in Windows only; low disk space is never sent to Discord.</summary>
    private async Task CheckLowDiskAsync()
    {
        if (_lowDiskCheckInFlight)
            return;

        _lowDiskCheckInFlight = true;
        try
        {
            int limitGb;
            IReadOnlyList<LowDiskDrive> low;
            IReadOnlyList<LowDiskDrive> newlyLow;
            do
            {
                limitGb = _config.LowDiskWarnGb;
                (low, newlyLow) = await Task.Run(() => _lowDiskMonitor.Check(
                    [
                        _config.ServerPath,
                        ServerDataPathResolver.ResolveConfigured(_config).DataPath,
                        BackupManager.GetBackupsRoot()
                    ],
                    limitGb));
            }
            // The limit was changed while the drives were being read.
            while (limitGb != _config.LowDiskWarnGb);

            if (IsDisposed)
                return;

            SendToWeb("low_disk", new { drives = low.Select(FormatLowDisk) });
            if (newlyLow.Count == 0)
                return;

            string text = Ui("disk.low", string.Join(", ", newlyLow.Select(FormatLowDisk)));
            SendToWeb("log", text);
            NotifyWindows(Ui("disk.lowTitle"), text, warning: true);
        }
        catch (Exception ex)
        {
            AppLog.Write("Disk space check failed: " + ex.Message);
        }
        finally
        {
            _lowDiskCheckInFlight = false;
        }
    }

    private static string FormatLowDisk(LowDiskDrive drive) =>
        $"{drive.Root} ({drive.FreeBytes / (1024.0 * 1024 * 1024):0.0} GB)";

    private async Task StartServerAfterAutostartAsync()
    {
        if (!_config.StartServerOnAutostart || !WindowsAutostart.IsAutostartLaunch(Environment.GetCommandLineArgs()))
            return;

        // Right after sign-in, drives and the network are often not ready yet.
        await Task.Delay(TimeSpan.FromSeconds(10));
        if (IsDisposed || await Task.Run(_serverProcessManager.IsPzServerJavaRunning))
            return;

        HandleStartServer();
    }
}
