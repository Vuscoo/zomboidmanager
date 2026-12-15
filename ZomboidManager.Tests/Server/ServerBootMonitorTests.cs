namespace ZomboidManager.Tests;

public class ServerBootMonitorTests
{
    private sealed class Harness
    {
        public DateTime UtcNow = DateTime.UtcNow;
        public PzServerProcessInfo? Process;
        public bool ProcessUnknown;
        public RconProbeOutcome Rcon = RconProbeOutcome.Disabled;
        public int RconCalls;
        public string? LastProbePassword;
        public TaskCompletionSource<bool>? ProbeStarted;
        public TaskCompletionSource<RconProbeOutcome>? ProbeGate;
        public string Root;
        public ServerBootOptions Options;
        public ServerBootMonitor Monitor;
        public List<ServerBootSnapshot> Changes = new();
        public List<(int Pid, long LaunchId)> Exited = new();

        public Harness(bool withProcess = true)
        {
            Root = Path.Combine(
                Path.GetTempPath(),
                "zomboidmanager-tests",
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(Root, "Logs"));

            Process = withProcess
                ? new PzServerProcessInfo(4242, UtcNow.AddSeconds(-2), null)
                : null;

            Options = new ServerBootOptions(
                ServerPath: Root,
                StartBatPath: Path.Combine(Root, "Start-Server.bat"),
                ZomboidDataPath: Root,
                ZomboidUserPath: string.Empty,
                LastIniFilePath: string.Empty,
                RconHost: "127.0.0.1",
                RconPort: 27015,
                RconPassword: new string('a', 1));

            Monitor = new ServerBootMonitor(
                Options,
                () => UtcNow,
                _ => Process is not null
                    ? PzServerProcessLookupResult.FromProcess(Process)
                    : ProcessUnknown
                        ? PzServerProcessLookupResult.Indeterminate
                        : PzServerProcessLookupResult.Missing,
                (probeOptions, _) =>
                {
                    RconCalls++;
                    ProbeStarted?.TrySetResult(true);
                    LastProbePassword = probeOptions.RconPassword;
                    return ProbeGate?.Task ?? Task.FromResult(Rcon);
                });

            Monitor.Changed += snapshot => Changes.Add(snapshot);
            Monitor.ProcessExited += (pid, launchId) => Exited.Add((pid, launchId));
        }

        public string WriteLog(string content, string name = "2026-12-02_16-52_DebugLog-server.txt")
        {
            string path = Path.Combine(Root, "Logs", name);
            File.WriteAllText(path, content);
            return path;
        }

        public void AppendLog(string content, string name = "2026-12-02_16-52_DebugLog-server.txt")
        {
            File.AppendAllText(Path.Combine(Root, "Logs", name), content);
        }

        public DateTime Advance(TimeSpan span)
        {
            UtcNow += span;
            return UtcNow;
        }
    }

    [Fact]
    public async Task PortableLaunch_WithEmptyConfiguredPaths_FindsMarkerUnderServerZomboid()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "zomboidmanager-tests",
            Guid.NewGuid().ToString("N"));
        string dataRoot = Path.Combine(root, "Zomboid");
        string logs = Path.Combine(dataRoot, "Logs");
        Directory.CreateDirectory(logs);
        string batPath = Path.Combine(root, "Start-Server.bat");
        File.WriteAllText(batPath, "\"%~dp0jre64\\bin\\java.exe\" -cachedir=\"%~dp0Zomboid\" -servername test\n");

        DateTime now = DateTime.UtcNow;
        var options = new ServerBootOptions(
            ServerPath: root,
            StartBatPath: batPath,
            ZomboidDataPath: string.Empty,
            ZomboidUserPath: string.Empty,
            LastIniFilePath: string.Empty,
            RconHost: "127.0.0.1",
            RconPort: 27015,
            RconPassword: string.Empty);
        var process = new PzServerProcessInfo(777, now.AddSeconds(-2), null);
        var monitor = new ServerBootMonitor(
            options,
            () => now,
            _ => PzServerProcessLookupResult.FromProcess(process),
            (_, _) => Task.FromResult(RconProbeOutcome.Disabled));

        monitor.BeginManagedLaunch(options);
        File.WriteAllText(
            Path.Combine(logs, "2026-12-02_16-52_DebugLog-server.txt"),
            "*** SERVER STARTED ****\n");

        await monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Online, monitor.Snapshot.State);
        Assert.Equal("log", monitor.Snapshot.ReadinessSource);
        Assert.Equal(dataRoot, monitor.Snapshot.DataDirectory);
    }

    [Fact]
    public async Task ExternalReattach_FindsMarkerInValidatedCandidateWhenExplicitIsMissing()
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "zomboidmanager-tests",
            Guid.NewGuid().ToString("N"));
        string dataRoot = Path.Combine(root, "Zomboid");
        string logs = Path.Combine(dataRoot, "Logs");
        Directory.CreateDirectory(Path.Combine(dataRoot, "Server"));
        Directory.CreateDirectory(logs);

        DateTime now = DateTime.UtcNow;
        var options = new ServerBootOptions(
            ServerPath: root,
            StartBatPath: string.Empty,
            ZomboidDataPath: Path.Combine(root, "MissingData"),
            ZomboidUserPath: string.Empty,
            LastIniFilePath: string.Empty,
            RconHost: "127.0.0.1",
            RconPort: 27015,
            RconPassword: "");
        var process = new PzServerProcessInfo(778, now.AddSeconds(-2), null);
        var monitor = new ServerBootMonitor(
            options,
            () => now,
            _ => PzServerProcessLookupResult.FromProcess(process),
            (_, _) => Task.FromResult(RconProbeOutcome.Disabled));

        File.WriteAllText(
            Path.Combine(logs, "2026-12-02_16-52_DebugLog-server.txt"),
            "*** SERVER STARTED ****\n");

        await monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Online, monitor.Snapshot.State);
        Assert.Equal("log", monitor.Snapshot.ReadinessSource);
        string dataPrefix = dataRoot.TrimEnd(Path.DirectorySeparatorChar)
                            + Path.DirectorySeparatorChar;
        Assert.Contains(
            monitor.Snapshot.CheckedPaths,
            path => path.StartsWith(dataPrefix, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ManagedLaunch_FindsMarkerInNewSessionLog()
    {
        var harness = new Harness();
        harness.Monitor.BeginManagedLaunch(harness.Options);

        harness.WriteLog("*** SERVER STARTED ****\n");
        await harness.Monitor.EvaluateAsync();

        ServerBootSnapshot snapshot = harness.Monitor.Snapshot;
        Assert.Equal(ServerBootState.Online, snapshot.State);
        Assert.Equal("log", snapshot.ReadinessSource);
        Assert.NotNull(snapshot.ProcessId);
    }

    [Fact]
    public async Task ManagedLaunch_IgnoresOldMarkerAndWaitsForNewOne()
    {
        var harness = new Harness();
        string log = harness.WriteLog("old run\n*** SERVER STARTED ****\n");
        File.SetCreationTimeUtc(log, harness.UtcNow.AddHours(-2));
        harness.Monitor.BeginManagedLaunch(harness.Options);

        await harness.Monitor.EvaluateAsync();
        Assert.Equal(ServerBootState.Starting, harness.Monitor.Snapshot.State);

        harness.AppendLog("new run\n*** SERVER STARTED ****\n");
        await harness.Monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Online, harness.Monitor.Snapshot.State);
        Assert.Equal("log", harness.Monitor.Snapshot.ReadinessSource);
    }

    [Fact]
    public async Task ManagedLaunch_ConfirmsOnlineByRconWithoutLogs()
    {
        var harness = new Harness();
        harness.Rcon = RconProbeOutcome.Success;
        harness.Monitor.BeginManagedLaunch(harness.Options);

        await harness.Monitor.EvaluateAsync();

        ServerBootSnapshot snapshot = harness.Monitor.Snapshot;
        Assert.Equal(ServerBootState.Online, snapshot.State);
        Assert.Equal("rcon", snapshot.ReadinessSource);
    }

    [Fact]
    public async Task ManagedLaunch_TimesOutToUnverifiedWhenReadinessIsUnknown()
    {
        var harness = new Harness();
        harness.Monitor.BeginManagedLaunch(harness.Options);
        harness.Advance(TimeSpan.FromMinutes(20) + TimeSpan.FromSeconds(1));

        await harness.Monitor.EvaluateAsync();

        ServerBootSnapshot snapshot = harness.Monitor.Snapshot;
        Assert.Equal(ServerBootState.Unverified, snapshot.State);
        Assert.NotEmpty(snapshot.CheckedPaths);
    }

    [Fact]
    public async Task ManagedLaunch_GoesOfflineWhenJavaNeverAppears()
    {
        var harness = new Harness(withProcess: false);
        harness.Monitor.BeginManagedLaunch(harness.Options);
        harness.Advance(TimeSpan.FromSeconds(61));

        await harness.Monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Offline, harness.Monitor.Snapshot.State);
    }

    [Fact]
    public async Task LateMarker_PromotesUnverifiedToOnline()
    {
        var harness = new Harness();
        harness.Monitor.BeginManagedLaunch(harness.Options);
        harness.Advance(TimeSpan.FromMinutes(20) + TimeSpan.FromSeconds(1));
        await harness.Monitor.EvaluateAsync();
        Assert.Equal(ServerBootState.Unverified, harness.Monitor.Snapshot.State);

        harness.WriteLog("*** SERVER STARTED ****\n");
        await harness.Monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Online, harness.Monitor.Snapshot.State);
    }

    [Fact]
    public async Task ProcessExit_AfterOnline_RaisesEventAndGoesOffline()
    {
        var harness = new Harness();
        harness.Rcon = RconProbeOutcome.Success;
        long launchId = harness.Monitor.BeginManagedLaunch(harness.Options);
        await harness.Monitor.EvaluateAsync();
        Assert.Equal(ServerBootState.Online, harness.Monitor.Snapshot.State);

        harness.Process = null;
        harness.Advance(TimeSpan.FromSeconds(2));
        await harness.Monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Offline, harness.Monitor.Snapshot.State);
        (int Pid, long LaunchId) exit = Assert.Single(harness.Exited);
        Assert.Equal(4242, exit.Pid);
        Assert.Equal(launchId, exit.LaunchId);
    }

    [Fact]
    public async Task ProcessInspectionFailure_PreservesOnlineState()
    {
        var harness = new Harness();
        harness.Rcon = RconProbeOutcome.Success;
        harness.Monitor.BeginManagedLaunch(harness.Options);
        await harness.Monitor.EvaluateAsync();
        Assert.Equal(ServerBootState.Online, harness.Monitor.Snapshot.State);

        harness.Process = null;
        harness.ProcessUnknown = true;
        harness.Advance(TimeSpan.FromSeconds(2));
        await harness.Monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Online, harness.Monitor.Snapshot.State);
        Assert.Empty(harness.Exited);
    }

    [Fact]
    public async Task ProcessInspectionFailure_AllowsRconReadinessWithoutProcess()
    {
        var harness = new Harness(withProcess: false);
        harness.ProcessUnknown = true;
        harness.Rcon = RconProbeOutcome.Success;
        harness.Monitor.BeginManagedLaunch(harness.Options);

        await harness.Monitor.EvaluateAsync();

        ServerBootSnapshot snapshot = harness.Monitor.Snapshot;
        Assert.Equal(ServerBootState.Online, snapshot.State);
        Assert.Equal("rcon", snapshot.ReadinessSource);
    }

    [Fact]
    public async Task ProcessInspectionFailure_DoesNotReportOffline()
    {
        var harness = new Harness(withProcess: false);
        harness.ProcessUnknown = true;
        harness.Monitor.BeginManagedLaunch(harness.Options);
        harness.Advance(TimeSpan.FromSeconds(61));

        await harness.Monitor.EvaluateAsync();

        Assert.NotEqual(ServerBootState.Offline, harness.Monitor.Snapshot.State);
    }

    [Fact]
    public async Task ExternalServer_Reattach_FindsMarkerFromCurrentProcessSession()
    {
        var harness = new Harness(withProcess: false);
        harness.Process = new PzServerProcessInfo(555, harness.UtcNow.AddMinutes(-10), null);
        string log = harness.WriteLog("*** SERVER STARTED ****\n");
        File.SetCreationTimeUtc(log, harness.Process.StartedUtc.AddSeconds(1));

        await harness.Monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Online, harness.Monitor.Snapshot.State);
        Assert.Equal("log", harness.Monitor.Snapshot.ReadinessSource);
    }

    [Fact]
    public async Task ExternalServer_Reattach_IgnoresMarkerFromBeforeProcessStart()
    {
        var harness = new Harness(withProcess: false);
        harness.Process = new PzServerProcessInfo(556, harness.UtcNow.AddMinutes(-10), null);
        string log = harness.WriteLog("old session\n*** SERVER STARTED ****\n");
        File.SetCreationTimeUtc(log, harness.Process.StartedUtc.AddHours(-1));

        await harness.Monitor.EvaluateAsync();

        Assert.Equal(ServerBootState.Unverified, harness.Monitor.Snapshot.State);
        Assert.Null(harness.Monitor.Snapshot.ReadinessSource);
    }

    [Fact]
    public void ManagedConsoleExitBeforeJava_IsReportedOnce()
    {
        var harness = new Harness(withProcess: false);
        long launchId = harness.Monitor.BeginManagedLaunch(harness.Options);

        Assert.True(harness.Monitor.NotifyManagedConsoleExited(launchId));
        Assert.Equal(ServerBootState.Offline, harness.Monitor.Snapshot.State);
        Assert.False(harness.Monitor.NotifyManagedConsoleExited(launchId));
    }

    [Fact]
    public async Task ManagedConsoleExitWithLiveJava_DoesNotFailLaunch()
    {
        var harness = new Harness();
        long launchId = harness.Monitor.BeginManagedLaunch(harness.Options);
        await harness.Monitor.EvaluateAsync();

        Assert.False(harness.Monitor.NotifyManagedConsoleExited(launchId));
        Assert.NotEqual(ServerBootState.Offline, harness.Monitor.Snapshot.State);
    }

    [Fact]
    public void ManagedConsoleExit_IgnoresOlderLaunch()
    {
        var harness = new Harness(withProcess: false);
        long oldLaunchId = harness.Monitor.BeginManagedLaunch(harness.Options);
        harness.Monitor.BeginManagedLaunch(harness.Options);

        Assert.False(harness.Monitor.NotifyManagedConsoleExited(oldLaunchId));
        Assert.Equal(ServerBootState.Starting, harness.Monitor.Snapshot.State);
    }

    [Fact]
    public async Task ExternalServer_WithRconConfirmation_BecomesOnline()
    {
        var harness = new Harness();
        harness.Rcon = RconProbeOutcome.Success;

        await harness.Monitor.EvaluateAsync();

        ServerBootSnapshot snapshot = harness.Monitor.Snapshot;
        Assert.Equal(ServerBootState.Online, snapshot.State);
        Assert.False(snapshot.IsManagedLaunch);
    }

    [Fact]
    public async Task UpdateOptions_ResetsRconLatchAndUsesNewPassword()
    {
        var harness = new Harness();
        harness.Rcon = RconProbeOutcome.AuthFailed;
        harness.Monitor.BeginManagedLaunch(harness.Options);
        await harness.Monitor.EvaluateAsync();
        Assert.Equal(1, harness.RconCalls);

        harness.Rcon = RconProbeOutcome.Success;
        harness.Monitor.UpdateOptions(harness.Options with { RconPassword = new string('b', 1) });
        await harness.Monitor.EvaluateAsync();

        Assert.Equal(2, harness.RconCalls);
        Assert.Equal(new string('b', 1), harness.LastProbePassword);
        Assert.Equal(ServerBootState.Online, harness.Monitor.Snapshot.State);
    }

    [Fact]
    public async Task UpdateOptions_DuringProbe_IgnoresStaleAuthFailure()
    {
        var harness = new Harness();
        harness.Rcon = RconProbeOutcome.AuthFailed;
        harness.ProbeStarted = new TaskCompletionSource<bool>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        harness.ProbeGate = new TaskCompletionSource<RconProbeOutcome>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Monitor.BeginManagedLaunch(harness.Options);

        Task evaluation = harness.Monitor.EvaluateAsync();
        await harness.ProbeStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        harness.Monitor.UpdateOptions(harness.Options with { RconPassword = new string('b', 1) });
        harness.ProbeGate.SetResult(RconProbeOutcome.AuthFailed);
        await evaluation;

        harness.Rcon = RconProbeOutcome.Success;
        harness.ProbeGate = null;
        harness.ProbeStarted = null;
        await harness.Monitor.EvaluateAsync();

        Assert.Equal(2, harness.RconCalls);
        Assert.Equal(new string('b', 1), harness.LastProbePassword);
        Assert.Equal(ServerBootState.Online, harness.Monitor.Snapshot.State);
    }

    [Fact]
    public async Task AuthFailure_IsNotRetriedOnEveryTick()
    {
        var harness = new Harness();
        harness.Rcon = RconProbeOutcome.AuthFailed;
        harness.Monitor.BeginManagedLaunch(harness.Options);

        await harness.Monitor.EvaluateAsync();
        harness.Advance(TimeSpan.FromSeconds(10));
        await harness.Monitor.EvaluateAsync();

        Assert.Equal(1, harness.RconCalls);
    }
}
