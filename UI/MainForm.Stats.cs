using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private void StartHardwareMonitor()
    {
        _hardwareMonitor.EnsureCpuCounter();
        RefreshHardwareStaticCache();
        _hardwarePollingActive = true;
        if (!_hardwareTimer.Enabled)
            _hardwareTimer.Start();
        PushHardwareStats();
    }

    private void StopHardwareMonitor()
    {
        _hardwarePollingActive = false;
        _hardwareTimer.Stop();
    }

    /// <summary>
    /// Refresh rarely-changing hardware UI data (disk totals + INI ports).
    /// Called when the Server tab opens and when Config/Settings paths change — not per tick.
    /// </summary>
    private void RefreshHardwareStaticCache()
    {
        try
        {
            _hardwareMonitor.RefreshStatic(_config.ServerPath);
            _cachedHardwarePorts = BuildHardwarePortsCache();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"RefreshHardwareStaticCache failed: {ex.Message}");
            _cachedHardwarePorts = new List<object>
            {
                new { name = "RCON (settings)", value = _config.RconPort.ToString() }
            };
        }
    }

    private List<object> BuildHardwarePortsCache()
    {
        var ports = new List<object>();
        string iniPath = _config.LastIniFilePath;
        if (!string.IsNullOrWhiteSpace(iniPath) && File.Exists(iniPath))
        {
            Dictionary<string, string> ini = IniManager.ReadIni(iniPath);
            void AddPort(string key, string label)
            {
                if (ini.TryGetValue(key, out string? v) && !string.IsNullOrWhiteSpace(v))
                    ports.Add(new { name = label, value = v });
            }

            AddPort("DefaultPort", "DefaultPort");
            AddPort("UDPPort", "UDPPort");
            AddPort("SteamPort1", "SteamPort1");
            AddPort("SteamPort2", "SteamPort2");
            AddPort("RCONPort", "RCONPort (ini)");
        }

        ports.Add(new { name = "RCON (settings)", value = _config.RconPort.ToString() });
        return ports;
    }

    private void PushHardwareStats()
    {
        try
        {
            // Dynamic only — ports/static disk come from RefreshHardwareStaticCache.
            HardwareSnapshot snap = _hardwareMonitor.SampleDynamic(_config.ServerPath);
            object hardware = new
            {
                cpuName = snap.CpuName,
                cpuUsage = snap.CpuUsage,
                ramTotalBytes = snap.RamTotalBytes,
                ramUsedBytes = snap.RamUsedBytes,
                ramAvailableBytes = snap.RamAvailableBytes,
                ramTotalGb = snap.RamTotalGb,
                ramUsedGb = snap.RamUsedGb,
                diskRoot = snap.DiskRoot,
                diskTotalBytes = snap.DiskTotalBytes,
                diskUsedBytes = snap.DiskUsedBytes,
                diskFreeBytes = snap.DiskFreeBytes,
                diskTotalGb = snap.DiskTotalGb,
                diskUsedGb = snap.DiskUsedGb,
                diskFreeGb = snap.DiskFreeGb
            };

            if (_cachedHardwarePorts.Count == 0)
                _cachedHardwarePorts = BuildHardwarePortsCache();

            SendToWeb("hardware_stats", new
            {
                hardware,
                ports = _cachedHardwarePorts
            });
        }
        catch (Exception ex)
        {
            SendToWeb("log", Ui("stats.hardwareFailed", ex.Message));
        }
    }

    private void HandleGetStatsHistory(JsonElement data)
    {
        try
        {
            string range = "24h";
            if (data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty("range", out JsonElement rangeEl)
                && rangeEl.ValueKind == JsonValueKind.String)
            {
                range = rangeEl.GetString() ?? "24h";
            }

            StatsDashboard dash = _statsHistory.QueryDashboard(
                range,
                _config.StatsIntervalMinutes,
                _config.StatsRetentionDays);
            SendToWeb("stats_history", _statsHistory.ToPayload(dash));
        }
        catch (Exception ex)
        {
            SendToWeb("stats_history", new
            {
                range = "24h",
                sampleCount = 0,
                samples = Array.Empty<object>(),
                restarts = Array.Empty<object>(),
                uptime = new { hasData = false, percent = 0 },
                error = ex.Message
            });
        }
    }

    private void HandleSaveStatsSettings(JsonElement data)
    {
        int interval = ReadJsonInt(data, "intervalMinutes", _config.StatsIntervalMinutes);
        int retention = ReadJsonInt(data, "retentionDays", _config.StatsRetentionDays);
        _config.StatsIntervalMinutes = StatsHistoryStore.ClampIntervalMinutes(interval);
        _config.StatsRetentionDays = StatsHistoryStore.ClampRetentionDays(retention);
        ConfigManager.Save(_config);
        _statsCollector.ApplyInterval();
        SendToWeb("stats_settings_saved", new
        {
            success = true,
            intervalMinutes = _config.StatsIntervalMinutes,
            retentionDays = _config.StatsRetentionDays
        });
        HandleGetStatsHistory(data);
        HandleGetSettings();
    }

}
