namespace ZomboidManager;

public partial class MainForm
{
    private readonly CrashReportStore _crashReports = new(CrashReportStore.DefaultPath);

    private async Task CreateCrashReportAsync(int pid, int? exitCode)
    {
        try
        {
            string? steamCmdPath = _lastResolvedSteamCmdPath;
            List<string> extraRoots = _discoveredWorkshopRoots.ToList();
            CrashReport report = await Task.Run(() =>
            {
                // Read the log first: the next server start overwrites server-console.txt.
                string logPath = FindServerLog() ?? "";
                string[] log = ReadLines(logPath.Length == 0 ? "" : LogViewer.ReadLogTail(logPath, _config).content);
                string javaCrashFile = Path.Combine(_config.ServerPath, $"hs_err_pid{pid}.log");
                string[] javaCrash = File.Exists(javaCrashFile) ? File.ReadLines(javaCrashFile).Take(60).ToArray() : [];
                ModWorkshopScanResult mods =
                    ModWorkshopScanner.ScanWithExtraWorkshopRoots(_config, extraRoots, steamCmdPath);
                CrashReport created = CrashReportBuilder.Build(
                    DateTime.UtcNow, exitCode, logPath, log, javaCrash, mods.All);
                _crashReports.Save(created);
                return created;
            });
            SendCrashReport(report);
        }
        catch (Exception ex)
        {
            AppLog.Write("Crash report failed: " + ex.Message);
        }
    }

    private static string[] ReadLines(string text) => text.Split('\n').Select(line => line.TrimEnd('\r')).ToArray();

    private string? FindServerLog() => LogViewer.ListImportantLogs(_config)
        .Where(log => log.Name.Equals("server-console.txt", StringComparison.OrdinalIgnoreCase)
            || log.Name.Contains("DebugLog-server", StringComparison.OrdinalIgnoreCase))
        .MaxBy(log => log.LastWriteTime)
        ?.Path;

    private void HandleGetCrashReport() => SendCrashReport(_crashReports.Load());

    private void HandleDismissCrashReport()
    {
        _crashReports.Delete();
        SendCrashReport(null);
    }

    private void SendCrashReport(CrashReport? report) => SendToWeb("crash_report", new
    {
        report = report is null
            ? null
            : new
            {
                time = report.TimeUtc,
                exitCode = report.ExitCode,
                cause = report.Cause,
                logPath = report.LogPath,
                errors = report.Errors,
                suspects = report.Suspects.Select(mod => new
                {
                    name = mod.Name,
                    errors = mod.Errors,
                    steamUrl = ManualModMappingHelper.SteamUrl(mod.WorkshopId)
                })
            }
    });
}
