namespace ZomboidManager;

public enum ServerBootState
{
    Offline,
    Starting,
    Online,
    Unverified
}

public enum RconProbeOutcome
{
    Success,
    Unavailable,
    AuthFailed,
    Disabled
}

public sealed record ServerBootOptions(
    string ServerPath,
    string StartBatPath,
    string ZomboidDataPath,
    string ZomboidUserPath,
    string LastIniFilePath,
    string RconHost,
    int RconPort,
    string RconPassword);

public sealed record ServerBootSnapshot(
    ServerBootState State,
    long LaunchId,
    bool IsManagedLaunch,
    int? ProcessId,
    DateTime? ProcessStartedUtc,
    DateTime? LaunchStartedUtc,
    DateTime? DeadlineUtc,
    string? ReadinessSource,
    string? DataDirectory,
    IReadOnlyList<string> CheckedPaths,
    string? Detail);

/// <summary>
/// Owns the server lifecycle state. Readiness is confirmed independently by an
/// authenticated RCON response or by the current launch's SERVER STARTED log marker.
/// Process existence alone never means online.
/// </summary>
public sealed class ServerBootMonitor : IDisposable
{
    private static readonly TimeSpan DefaultStartupTimeout = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan DefaultProcessAppearTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DefaultRconInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan DefaultTickInterval = TimeSpan.FromSeconds(1);

    private readonly object _sync = new();
    private readonly SemaphoreSlim _evaluateGate = new(1, 1);
    private readonly ServerLogEvidenceReader _logReader = new();
    private readonly DateTime _watchStartedUtc;
    private readonly Func<DateTime> _nowUtc;
    private readonly Func<DateTime?, PzServerProcessLookupResult> _findProcess;
    private readonly Func<ServerBootOptions, CancellationToken, Task<RconProbeOutcome>> _probeRcon;
    private readonly TimeSpan _startupTimeout;
    private readonly TimeSpan _processAppearTimeout;
    private readonly TimeSpan _rconInterval;
    private readonly TimeSpan _tickInterval;

    private ServerBootOptions _options;
    private ServerBootOptions? _launchOptions;
    private ServerBootState _state = ServerBootState.Offline;
    private ServerBootSnapshot _snapshot;
    private long _nextLaunchId;
    private long _launchId;
    private long _rconRevision;
    private bool _managedLaunch;
    private DateTime? _launchStartedUtc;
    private DateTime? _deadlineUtc;
    private PzServerProcessInfo? _process;
    private bool _processUnknown;
    private string? _readinessSource;
    private string? _dataDirectory;
    private IReadOnlyList<string> _checkedPaths = Array.Empty<string>();
    private string? _detail;
    private DateTime _lastRconAttemptUtc = DateTime.MinValue;
    private bool _serverProcessSeen;
    private bool _managedLaunchFailed;
    private bool _rconDisabledForLaunch;
    private CancellationTokenSource? _loopCts;
    private bool _started;
    private bool _disposed;

    public ServerBootMonitor(
        ServerBootOptions options,
        Func<DateTime> nowUtc,
        Func<DateTime?, PzServerProcessLookupResult> findProcess,
        Func<ServerBootOptions, CancellationToken, Task<RconProbeOutcome>> probeRcon,
        TimeSpan? startupTimeout = null,
        TimeSpan? processAppearTimeout = null,
        TimeSpan? rconInterval = null,
        TimeSpan? tickInterval = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _nowUtc = nowUtc ?? throw new ArgumentNullException(nameof(nowUtc));
        _findProcess = findProcess ?? throw new ArgumentNullException(nameof(findProcess));
        _probeRcon = probeRcon ?? throw new ArgumentNullException(nameof(probeRcon));
        _startupTimeout = startupTimeout ?? DefaultStartupTimeout;
        _processAppearTimeout = processAppearTimeout ?? DefaultProcessAppearTimeout;
        _rconInterval = rconInterval ?? DefaultRconInterval;
        _tickInterval = tickInterval ?? DefaultTickInterval;
        _watchStartedUtc = _nowUtc();
        _snapshot = BuildSnapshotLocked();
    }

    public event Action<ServerBootSnapshot>? Changed;
    public event Action<int, long>? ProcessExited;

    public ServerBootSnapshot Snapshot
    {
        // Immutable and replaced as a whole, so no lock: the lock is held while server logs are
        // read, and waiting for that would freeze the window during a long server start.
        get => Volatile.Read(ref _snapshot);
    }

    public void UpdateOptions(ServerBootOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        bool changed;
        ServerBootSnapshot snapshot;
        lock (_sync)
        {
            bool rconChanged = !string.Equals(_options.RconHost, options.RconHost, StringComparison.OrdinalIgnoreCase)
                || _options.RconPort != options.RconPort
                || !string.Equals(_options.RconPassword, options.RconPassword, StringComparison.Ordinal);

            _options = options;

            if (rconChanged)
            {
                _rconRevision++;
                _rconDisabledForLaunch = false;
                _lastRconAttemptUtc = DateTime.MinValue;
                if (_managedLaunch && _launchOptions is not null)
                {
                    _launchOptions = _launchOptions with
                    {
                        RconHost = options.RconHost,
                        RconPort = options.RconPort,
                        RconPassword = options.RconPassword
                    };
                }
            }

            if (_managedLaunch)
                return;

            ServerBootSnapshot previous = _snapshot;
            _snapshot = BuildSnapshotLocked();
            changed = !SnapshotsEqual(previous, _snapshot);
            snapshot = _snapshot;
        }

        if (changed)
            RaiseChanged(snapshot);
    }

    public long BeginManagedLaunch(ServerBootOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        long launchId;
        ServerBootSnapshot snapshot;
        lock (_sync)
        {
            _options = options;
            _launchOptions = options;
            _managedLaunch = true;
            _launchId = ++_nextLaunchId;
            _rconRevision++;
            launchId = _launchId;
            _launchStartedUtc = _nowUtc();
            _deadlineUtc = _launchStartedUtc.Value + _startupTimeout;
            _process = null;
            _processUnknown = false;
            _readinessSource = null;
            _dataDirectory = null;
            _checkedPaths = Array.Empty<string>();
            _detail = null;
            _lastRconAttemptUtc = DateTime.MinValue;
            _rconDisabledForLaunch = false;
            _serverProcessSeen = false;
            _managedLaunchFailed = false;
            _state = ServerBootState.Starting;

            IReadOnlyList<string> roots = BuildRootsLocked(options, javaCommandLine: null, out _);
            _logReader.Reset(roots);
            _snapshot = BuildSnapshotLocked();
            snapshot = _snapshot;
        }

        RaiseChanged(snapshot);
        return launchId;
    }

    /// <summary>
    /// Called after the managed console exits. Gives a short grace for a detached Java
    /// process, then marks a launch that never produced a server process as failed.
    /// </summary>
    public bool NotifyManagedConsoleExited(long launchId)
    {
        ServerBootSnapshot snapshot;
        lock (_sync)
        {
            if (!_managedLaunch
                || _launchId != launchId
                || _managedLaunchFailed
                || _process is not null
                || _processUnknown
                || !string.IsNullOrWhiteSpace(_readinessSource))
            {
                return false;
            }

            _managedLaunchFailed = true;
            _state = ServerBootState.Offline;
            _detail = "The server process did not start.";
            _readinessSource = null;
            snapshot = BuildSnapshotLocked();
            _snapshot = snapshot;
        }

        RaiseChanged(snapshot);
        return true;
    }

    public void CancelManagedLaunch()
    {
        bool changed;
        ServerBootSnapshot snapshot;
        lock (_sync)
        {
            _managedLaunch = false;
            _managedLaunchFailed = false;
            _rconRevision++;
            _rconDisabledForLaunch = false;
            _lastRconAttemptUtc = DateTime.MinValue;
            _launchOptions = null;
            _launchStartedUtc = null;
            _deadlineUtc = null;
            if (_process is null)
            {
                _state = ServerBootState.Offline;
                _detail = null;
                _readinessSource = null;
            }
            else if (_readinessSource is null)
            {
                _state = ServerBootState.Unverified;
                _detail = "The server process is running, but readiness was not confirmed.";
            }

            ServerBootSnapshot previous = _snapshot;
            _snapshot = BuildSnapshotLocked();
            changed = !SnapshotsEqual(previous, _snapshot);
            snapshot = _snapshot;
        }

        if (changed)
            RaiseChanged(snapshot);
    }

    public void Start()
    {
        CancellationToken token;
        lock (_sync)
        {
            if (_started || _disposed)
                return;
            _started = true;
            _loopCts = new CancellationTokenSource();
            token = _loopCts.Token;
        }

        _ = Task.Run(() => LoopAsync(token));
    }

    public async Task EvaluateAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
            return;

        await _evaluateGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_disposed)
                return;

            DateTime now = _nowUtc();
            ServerBootOptions options;
            DateTime? launchedAfterUtc;
            long launchId;
            long rconRevision;
            bool managed;
            ServerBootSnapshot before;
            lock (_sync)
            {
                managed = _managedLaunch;
                options = managed ? _launchOptions! : _options;
                before = _snapshot;
                launchedAfterUtc = managed ? _launchStartedUtc : null;
                launchId = _launchId;
                rconRevision = _rconRevision;
            }

            PzServerProcessLookupResult lookup;
            try
            {
                lookup = _findProcess(launchedAfterUtc);
            }
            catch
            {
                lookup = PzServerProcessLookupResult.Indeterminate;
            }

            int? exitedPid = null;
            bool probeRcon;
            lock (_sync)
            {
                if (_managedLaunch != managed || _launchId != launchId)
                    return;

                if (_rconRevision != rconRevision)
                {
                    options = managed ? _launchOptions! : _options;
                    rconRevision = _rconRevision;
                }

                PzServerProcessInfo? previousProcess = _process;
                if (lookup.Status == PzServerProcessLookupStatus.Indeterminate)
                {
                    _processUnknown = true;
                }
                else if (lookup.Status == PzServerProcessLookupStatus.Found
                    && lookup.Process is not null)
                {
                    PzServerProcessInfo process = lookup.Process;
                    if (previousProcess is not null && previousProcess.Pid != process.Pid)
                    {
                        _readinessSource = null;
                    }

                    _process = process;
                    _processUnknown = false;
                    _serverProcessSeen = true;
                    _managedLaunchFailed = false;
                }
                else
                {
                    _processUnknown = false;
                    if (previousProcess is not null)
                    {
                        exitedPid = previousProcess.Pid;
                        _readinessSource = null;
                    }

                    _process = null;
                }

                DateTime sessionStartedUtc = managed
                    ? _launchStartedUtc ?? _watchStartedUtc
                    : _process is not null && _process.StartedUtc != DateTime.MinValue
                        ? _process.StartedUtc
                        : _watchStartedUtc;

                string? commandLine = _process?.CommandLine;
                IReadOnlyList<string> roots = BuildRootsLocked(options, commandLine, out ServerDataPathResolution resolution);
                _dataDirectory = resolution.DataPath;
                _checkedPaths = roots;

                bool resetExternalLogPositions = !managed
                    && previousProcess is null
                    && _process is not null
                    && _process.StartedUtc != DateTime.MinValue
                    && string.IsNullOrWhiteSpace(_readinessSource);
                if (resetExternalLogPositions && _process is not null)
                    _logReader.ResetForSession(roots, _process.StartedUtc);

                bool canObserveServer = _process is not null || _processUnknown;
                if (canObserveServer && _readinessSource is null)
                {
                    ServerLogScanResult scan = _logReader.Scan(roots, sessionStartedUtc);
                    _checkedPaths = roots
                        .Concat(scan.CheckedFiles)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray();

                    if (scan.Found)
                    {
                        _readinessSource = "log";
                    }
                }

                probeRcon = canObserveServer
                    && _readinessSource is null
                    && !_rconDisabledForLaunch
                    && CanProbeRcon(options)
                    && now - _lastRconAttemptUtc >= _rconInterval;
                if (probeRcon)
                    _lastRconAttemptUtc = now;

                UpdateStateLocked(now);
                _snapshot = BuildSnapshotLocked();
            }

            if (probeRcon)
            {
                RconProbeOutcome outcome;
                try
                {
                    outcome = await _probeRcon(options, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch
                {
                    outcome = RconProbeOutcome.Unavailable;
                }

                lock (_sync)
                {
                    if (_managedLaunch != managed || _launchId != launchId)
                        return;

                    if (_rconRevision == rconRevision)
                    {
                        switch (outcome)
                        {
                            case RconProbeOutcome.Success:
                                _readinessSource = "rcon";
                                break;
                            case RconProbeOutcome.AuthFailed:
                                _rconDisabledForLaunch = true;
                                break;
                            case RconProbeOutcome.Disabled:
                                _rconDisabledForLaunch = true;
                                break;
                            case RconProbeOutcome.Unavailable:
                                break;
                        }

                        UpdateStateLocked(now);
                        _snapshot = BuildSnapshotLocked();
                    }
                }
            }

            ServerBootSnapshot current;
            lock (_sync)
            {
                if (_managedLaunch != managed || _launchId != launchId)
                    return;
                current = _snapshot;
            }

            if (exitedPid.HasValue)
                RaiseProcessExited(exitedPid.Value, launchId);
            if (!SnapshotsEqual(before, current))
                RaiseChanged(current);
        }
        finally
        {
            _evaluateGate.Release();
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? cts;
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            cts = _loopCts;
            _loopCts = null;
        }

        try { cts?.Cancel(); } catch { /* ignore */ }
        cts?.Dispose();
    }

    private void UpdateStateLocked(DateTime now)
    {
        if (_managedLaunchFailed && _process is null && string.IsNullOrWhiteSpace(_readinessSource))
        {
            _state = ServerBootState.Offline;
            _detail = "The server process did not start.";
            return;
        }

        bool canObserveServer = _process is not null || _processUnknown;
        if (canObserveServer && !string.IsNullOrWhiteSpace(_readinessSource))
        {
            _state = ServerBootState.Online;
            _detail = null;
            return;
        }

        if (_process is null)
        {
            if (_processUnknown)
            {
                _state = _managedLaunch
                    && _deadlineUtc.HasValue
                    && now < _deadlineUtc.Value
                    ? ServerBootState.Starting
                    : ServerBootState.Unverified;
                _detail = "Could not inspect the server process.";
                return;
            }

            if (!_serverProcessSeen
                && _managedLaunch
                && _launchStartedUtc.HasValue
                && now < _launchStartedUtc.Value + _processAppearTimeout)
            {
                _state = ServerBootState.Starting;
                _detail = "Waiting for the server process.";
            }
            else
            {
                _state = ServerBootState.Offline;
                _detail = _serverProcessSeen
                    ? "The server process exited."
                    : (_managedLaunch ? "The server process did not start." : null);
            }

            _readinessSource = null;
            return;
        }

        if (_managedLaunch && _deadlineUtc.HasValue && now < _deadlineUtc.Value)
        {
            _state = ServerBootState.Starting;
            _detail = null;
            return;
        }

        _state = ServerBootState.Unverified;
        _detail = "The server process is running, but readiness was not confirmed.";
    }

    private IReadOnlyList<string> BuildRootsLocked(
        ServerBootOptions options,
        string? javaCommandLine,
        out ServerDataPathResolution resolution)
    {
        resolution = ResolveOptions(options, javaCommandLine);
        var roots = new List<string>();
        if (!string.IsNullOrWhiteSpace(resolution.DataPath))
            roots.Add(resolution.DataPath);

        // Candidates are validated server data roots, not arbitrary guesses. Keeping them as
        // fallback roots prevents a stale explicit/BAT path from hiding the real session log.
        roots.AddRange(resolution.Candidates);

        if (!string.IsNullOrWhiteSpace(options.ServerPath))
            roots.Add(options.ServerPath);
        return roots
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static ServerDataPathResolution ResolveOptions(ServerBootOptions options, string? javaCommandLine)
    {
        var config = new AppConfig
        {
            ServerPath = options.ServerPath,
            ZomboidDataPath = options.ZomboidDataPath,
            ZomboidUserPath = options.ZomboidUserPath,
            LastIniFilePath = options.LastIniFilePath
        };

        return ServerDataPathResolver.ResolveRuntime(
            config,
            options.StartBatPath,
            javaCommandLine);
    }

    private static bool CanProbeRcon(ServerBootOptions options) =>
        RconSettings.IsConfigured(options.RconHost, options.RconPort, options.RconPassword);

    private ServerBootSnapshot BuildSnapshotLocked() => new(
        _state,
        _launchId,
        _managedLaunch,
        _process?.Pid,
        _process?.StartedUtc,
        _launchStartedUtc,
        _deadlineUtc,
        _readinessSource,
        _dataDirectory,
        _checkedPaths,
        _detail);

    private static bool SnapshotsEqual(ServerBootSnapshot left, ServerBootSnapshot right) =>
        left.State == right.State
        && left.LaunchId == right.LaunchId
        && left.IsManagedLaunch == right.IsManagedLaunch
        && left.ProcessId == right.ProcessId
        && left.ReadinessSource == right.ReadinessSource
        && left.DataDirectory == right.DataDirectory
        && left.Detail == right.Detail
        && left.CheckedPaths.SequenceEqual(right.CheckedPaths, StringComparer.OrdinalIgnoreCase);

    private void RaiseChanged(ServerBootSnapshot snapshot)
    {
        Delegate[] handlers = Changed?.GetInvocationList() ?? Array.Empty<Delegate>();
        foreach (Delegate handler in handlers)
        {
            try
            {
                ((Action<ServerBootSnapshot>)handler)(snapshot);
            }
            catch
            {
                // a UI subscriber must not kill the monitor loop
            }
        }
    }

    private void RaiseProcessExited(int pid, long launchId)
    {
        Delegate[] handlers = ProcessExited?.GetInvocationList() ?? Array.Empty<Delegate>();
        foreach (Delegate handler in handlers)
        {
            try
            {
                ((Action<int, long>)handler)(pid, launchId);
            }
            catch
            {
                // ignore subscriber failures
            }
        }
    }

    private async Task LoopAsync(CancellationToken cancellationToken)
    {
        try
        {
            await EvaluateAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch
        {
            // keep the monitor alive; the next ticks retry
        }

        using var timer = new PeriodicTimer(_tickInterval);
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                try
                {
                    await EvaluateAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    return;
                }
                catch
                {
                    // keep the monitor alive; the next tick retries
                }
            }
        }
        catch (OperationCanceledException)
        {
            // normal shutdown
        }
    }
}
