using System.Globalization;
using System.Runtime.InteropServices;

namespace ZomboidManager;

static class Program
{
    [STAThread]
    static void Main()
    {
        // Remove any map background cache left behind by a previous run before the UI starts.
        MapReloadManager.ClearBackgroundCache();
        string[] args = Environment.GetCommandLineArgs();
        if (args.Any(a => string.Equals(a, "--selftest-mod-updates", StringComparison.OrdinalIgnoreCase)))
        {
            ModUpdateChecker.RunSelfTestAsync().GetAwaiter().GetResult();
            return;
        }

        if (args.Any(a => string.Equals(a, "--selftest-mod-restart-flow", StringComparison.OrdinalIgnoreCase)))
        {
            ModUpdateRestartFlow.RunSelfTestAsync().GetAwaiter().GetResult();
            return;
        }

        if (args.Any(a => string.Equals(a, "--selftest-log-analyzer", StringComparison.OrdinalIgnoreCase)))
        {
            PzLogParser.RunSelfTest();
            return;
        }

        if (args.Any(a => string.Equals(a, "--selftest-config-profiles", StringComparison.OrdinalIgnoreCase)))
        {
            ConfigProfileManagerSelfTest.Run();
            return;
        }

        if (args.Any(a => string.Equals(a, "--selftest-whitelist", StringComparison.OrdinalIgnoreCase)))
        {
            WhitelistStore.RunSelfTest();
            return;
        }

        if (args.Any(a => string.Equals(a, "--selftest-stats-history", StringComparison.OrdinalIgnoreCase)))
        {
            StatsHistoryStore.RunSelfTest();
            return;
        }

        if (args.Any(a => string.Equals(a, "--selftest-backup", StringComparison.OrdinalIgnoreCase)))
        {
            BackupManagerSelfTest.Run();
            return;
        }

        if (args.Any(a => string.Equals(a, "--selftest-mod-mappings", StringComparison.OrdinalIgnoreCase)))
        {
            ManualModMappingHelper.RunSelfTest();
            return;
        }

        if (args.Any(a => string.Equals(a, "--selftest-sandbox-tables", StringComparison.OrdinalIgnoreCase)))
        {
            string? sandboxArg = args.SkipWhile(a =>
                    !string.Equals(a, "--selftest-sandbox-tables", StringComparison.OrdinalIgnoreCase))
                .Skip(1)
                .FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
            SandboxManagerSelfTest.Run(sandboxArg);
            return;
        }

        // UI text is English; keep German culture for dates, times, and numbers.
        var de = CultureInfo.GetCultureInfo("de-DE");
        CultureInfo.DefaultThreadCurrentCulture = de;
        CultureInfo.CurrentCulture = de;

        // Must stay open when the embedded server console starts/stops.
        ConsoleGuard.Install();

        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) =>
        {
            DebugLog("UI thread exception: " + e.Exception);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            DebugLog("Unhandled exception: " + e.ExceptionObject);
        };
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            DebugLog("Unobserved task exception: " + e.Exception);
            e.SetObserved();
        };

        ApplicationConfiguration.Initialize();

        // Two windows share one configuration and would both run the schedules.
        using var instance = new Mutex(initiallyOwned: true, @"Local\ZomboidManager.Window", out bool isFirst);
        if (!isFirst)
        {
            if (WindowsAutostart.IsAutostartLaunch(args))
                return;

            if (EventWaitHandle.TryOpenExisting(MainForm.ShowWindowEventName, out EventWaitHandle? showWindow))
            {
                using (showWindow)
                {
                    // Windows only lets the open window come to the front when this process allows it.
                    AllowSetForegroundWindow(AnyProcess);
                    showWindow.Set();
                }

                return;
            }

            string language = ConfigManager.Load().UiLanguage;
            DialogResult answer = MessageBox.Show(
                AppLocalizer.Get(language, "app.alreadyOpen"),
                "Zomboid Manager",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes)
                return;
        }

        Application.Run(new MainForm());
    }

    private const int AnyProcess = -1;

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AllowSetForegroundWindow(int processId);

    private static void DebugLog(string message) => AppLog.Write(message);
}
