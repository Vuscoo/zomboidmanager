using System.Diagnostics;
using System.Management;
using System.Text;

namespace ZomboidManager;

public class ServerProcessManager
{
    private Process? _managedProcess;
    private string? _configuredServerDirectory;
    private string? _serverWorkingDirectory;
    private string? _lastStartBatPath;
    private readonly HashSet<int> _launchedConsolePids = new();
    private readonly object _sync = new();
    private readonly WmicFieldCache _wmicCache = new();
    private static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(2);

    public event Action<string>? LogReceived;
    public event Action<int, long>? ProcessExited;

    public bool IsManagedProcessRunning
    {
        get
        {
            lock (_sync)
            {
                return _managedProcess is { HasExited: false };
            }
        }
    }

    public int? ManagedProcessId
    {
        get
        {
            lock (_sync)
            {
                return _managedProcess is { HasExited: false } ? _managedProcess.Id : null;
            }
        }
    }

    /// <summary>True when the configured server's Java process is running.</summary>
    public bool IsPzServerJavaRunning() => LookupOwnedServer().Process is not null;

    /// <summary>
    /// Returns the target PZ Java process without treating the launcher cmd.exe as the server.
    /// When launchedAfterUtc is supplied, older processes are ignored so a stale PID cannot
    /// keep a new launch in the wrong state. An inspection failure is reported as
    /// Indeterminate, not as a confirmed absence.
    /// </summary>
    public PzServerProcessLookupResult LookupRunningServer(DateTime? launchedAfterUtc = null) =>
        LookupServer(launchedAfterUtc, requireOwnership: false);

    /// <summary>
    /// Like <see cref="LookupRunningServer"/>, but ignores PZ servers outside this manager's
    /// configured server folder or start script. With no configured context, the unscoped
    /// lookup is used.
    /// </summary>
    public PzServerProcessLookupResult LookupOwnedServer(DateTime? launchedAfterUtc = null)
    {
        string? serverDir;
        string? batPath;
        lock (_sync)
        {
            (serverDir, batPath) = GetServerContextNoLock();
        }

        return string.IsNullOrWhiteSpace(serverDir) && string.IsNullOrWhiteSpace(batPath)
            ? LookupServer(launchedAfterUtc, requireOwnership: false)
            : LookupServer(launchedAfterUtc, requireOwnership: true);
    }

    /// <summary>
    /// True when the given process has ended, false while it runs, null when unknown.
    /// A reused PID is recognized by its different start time.
    /// </summary>
    internal static bool? HasProcessExited(PzServerProcessInfo? info)
    {
        if (info is null)
            return null;

        try
        {
            using Process process = Process.GetProcessById(info.Pid);
            if (process.WaitForExit(0))
                return true;
            DateTime startedUtc = TryGetStartTimeUtc(process);
            if (startedUtc == DateTime.MinValue || info.StartedUtc == DateTime.MinValue)
                return null;
            return startedUtc != info.StartedUtc;
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsFullyExited(Process process)
    {
        try
        {
            return process.WaitForExit(0);
        }
        catch
        {
            return false;
        }
    }

    private PzServerProcessLookupResult LookupServer(DateTime? launchedAfterUtc, bool requireOwnership)
    {
        string? serverDir;
        string? batPath;
        lock (_sync)
        {
            (serverDir, batPath) = GetServerContextNoLock();
        }

        PzServerProcessInfo? newest = null;
        bool inspectionFailed = false;

        foreach (string processName in new[] { "java", "javaw" })
        {
            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(processName);
            }
            catch
            {
                inspectionFailed = true;
                continue;
            }

            foreach (Process javaProcess in processes)
            {
                try
                {
                    if (IsFullyExited(javaProcess))
                        continue;

                    DateTime startedUtc = TryGetStartTimeUtc(javaProcess);
                    bool isPzServer = TryClassifyPzServerJavaProcess(
                        javaProcess,
                        startedUtc,
                        serverDir,
                        batPath,
                        out bool processInspectionFailed);
                    if (processInspectionFailed)
                        inspectionFailed = true;
                    if (!isPzServer)
                        continue;

                    if (requireOwnership
                        && !IsOwnedByThisServer(javaProcess, startedUtc, serverDir, batPath))
                    {
                        continue;
                    }

                    if (launchedAfterUtc.HasValue)
                    {
                        if (startedUtc == DateTime.MinValue)
                        {
                            inspectionFailed = true;
                            continue;
                        }

                        if (startedUtc < launchedAfterUtc.Value.AddSeconds(-10))
                            continue;
                    }

                    string? commandLine = ReadWmicField(javaProcess.Id, startedUtc, "CommandLine").Value;
                    var candidate = new PzServerProcessInfo(javaProcess.Id, startedUtc, commandLine);
                    if (newest is null
                        || newest.StartedUtc == DateTime.MinValue
                        || (candidate.StartedUtc != DateTime.MinValue
                            && candidate.StartedUtc > newest.StartedUtc))
                    {
                        newest = candidate;
                    }
                }
                catch
                {
                    inspectionFailed = true;
                }
                finally
                {
                    javaProcess.Dispose();
                }
            }
        }

        if (newest is not null)
            return PzServerProcessLookupResult.FromProcess(newest);

        return inspectionFailed
            ? PzServerProcessLookupResult.Indeterminate
            : PzServerProcessLookupResult.Missing;
    }

    private static DateTime TryGetStartTimeUtc(Process process)
    {
        try
        {
            return process.StartTime.ToUniversalTime();
        }
        catch
        {
            return DateTime.MinValue;
        }
    }

    public Process StartServer(string batFilePath, bool embedConsole = true, long launchId = 0)
    {
        if (!File.Exists(batFilePath))
            throw new FileNotFoundException($"Start file not found: {batFilePath}", batFilePath);

        StopManagedProcess();

        string workingDir = Path.GetDirectoryName(batFilePath) ?? string.Empty;

        // Visible console: PZ/Java barely flush logs to redirected pipes, so users saw an empty
        // live console and thought Start did nothing. ConsoleGuard keeps the manager open.
        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/s /c \"\"{batFilePath}\"\"",
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            CreateNoWindow = false
        };

        Process? process = Process.Start(startInfo);
        if (process is null)
            throw new InvalidOperationException($"Failed to start process: {batFilePath}");

        ConsoleGuard.DetachFromConsole();

        lock (_sync)
        {
            _managedProcess = process;
            _launchedConsolePids.Add(process.Id);
            SetLaunchContext(workingDir, batFilePath);
        }

        process.EnableRaisingEvents = true;
        process.Exited += (_, _) =>
        {
            try
            {
                bool isCurrent;
                lock (_sync)
                {
                    // Ignore exits from a process we already replaced/stopped so a late
                    // Exited callback cannot clear boot/Discord state for a newer launch.
                    isCurrent = ReferenceEquals(_managedProcess, process);
                    if (isCurrent)
                        _managedProcess = null;
                    _launchedConsolePids.Remove(process.Id);
                }

                if (!isCurrent)
                    return;

                int? exitCode = null;
                try
                {
                    exitCode = process.ExitCode;
                }
                catch
                {
                    // exit code is not always available; keep it unknown
                }

                string exitCodeText = exitCode.HasValue
                    ? exitCode.Value < 0
                        ? $"{exitCode.Value} (0x{exitCode.Value:X8})"
                        : exitCode.Value.ToString()
                    : "unknown";

                if (exitCode is not 0)
                {
                    AppLog.Write(
                        $"Server console exited with code {exitCodeText} "
                        + $"(launch {launchId}, pid {process.Id}, bat {batFilePath}).");
                }

                LogReceived?.Invoke(exitCode is 0
                    ? "[server console process exited]"
                    : $"[server console process exited with code {exitCodeText}]");

                ProcessExited?.Invoke(process.Id, launchId);
            }
            catch (Exception ex)
            {
                try { LogReceived?.Invoke("ProcessExited handler error: " + ex.Message); }
                catch { /* ignore */ }
            }
        };

        _ = embedConsole;
        LogReceived?.Invoke("Server .bat launched in a separate console window.");
        LogReceived?.Invoke($"File: {batFilePath}");

        return process;
    }

    public void StopManagedProcess()
    {
        Process? process;
        lock (_sync)
        {
            process = _managedProcess;
            _managedProcess = null;
            if (process is not null)
                _launchedConsolePids.Remove(process.Id);
        }

        if (process is null)
            return;

        try
        {
            if (!process.HasExited)
            {
                RunTaskKill(process.Id);
                process.WaitForExit(3000);
            }
        }
        catch (Exception ex)
        {
            try { LogReceived?.Invoke("StopManagedProcess failed: " + ex.Message); }
            catch { /* ignore */ }
        }
        finally
        {
            try
            {
                process.Dispose();
            }
            catch
            {
                // ignore
            }

            ConsoleGuard.DetachFromConsole();
        }
    }

    public List<string> KillServerTree()
    {
        var messages = new List<string>();
        string? serverDir;
        string? batPath;
        lock (_sync)
        {
            (serverDir, batPath) = GetServerContextNoLock();
        }

        StopManagedProcess();

        List<Process> pzJava = EnumeratePzServerJavaProcesses(serverDir, batPath).ToList();
        if (pzJava.Count == 0)
        {
            messages.Add("No running Project Zomboid Java processes found.");
        }
        else
        {
            foreach (Process javaProcess in pzJava)
            {
                try
                {
                    int pid = javaProcess.Id;
                    bool terminated = RunTaskKill(pid) || IsFullyExited(javaProcess);
                    messages.Add(terminated
                        ? $"Terminated Project Zomboid Java process (PID {pid})."
                        : $"Windows did not confirm terminating the Project Zomboid Java process (PID {pid}). "
                          + "If the server was started as administrator, start the manager as administrator too.");
                }
                catch (Exception ex)
                {
                    messages.Add($"Could not terminate PZ Java process (PID {javaProcess.Id}): {ex.Message}");
                }
                finally
                {
                    javaProcess.Dispose();
                }
            }
        }

        messages.AddRange(CloseOrphanServerConsoles());
        ConsoleGuard.DetachFromConsole();
        return messages;
    }

    /// <summary>
    /// Closes leftover manager-launched cmd consoles, or cmd processes whose command line
    /// clearly references this server's StartServer .bat. Title-only matching is not used.
    /// </summary>
    public List<string> CloseOrphanServerConsoles()
    {
        var messages = new List<string>();
        HashSet<int> launched;
        string? batPath;
        string? serverDir;
        lock (_sync)
        {
            launched = new HashSet<int>(_launchedConsolePids);
            (serverDir, batPath) = GetServerContextNoLock();
        }

        try
        {
            foreach (Process cmd in Process.GetProcessesByName("cmd"))
            {
                try
                {
                    int pid = cmd.Id;
                    bool ours = launched.Contains(pid);
                    if (!ours)
                    {
                        string? commandLine = ProbeWmicField(pid, "CommandLine").Value;
                        if (!IsOurServerConsoleCommandLine(commandLine, batPath, serverDir))
                            continue;
                    }

                    string title = cmd.MainWindowTitle ?? string.Empty;
                    RunTaskKill(pid);
                    lock (_sync)
                        _launchedConsolePids.Remove(pid);
                    messages.Add(
                        string.IsNullOrWhiteSpace(title)
                            ? $"Closed leftover server console (PID {pid})."
                            : $"Closed leftover server console (PID {pid}, title=\"{title}\").");
                }
                catch (Exception ex)
                {
                    messages.Add($"Could not close cmd PID {cmd.Id}: {ex.Message}");
                }
                finally
                {
                    cmd.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            messages.Add($"CloseOrphanServerConsoles failed: {ex.Message}");
        }

        return messages;
    }

    /// <summary>
    /// Remember the configured server folder even before the first Start from this session,
    /// so Stop can still identify PZ Java started earlier / outside the manager.
    /// </summary>
    public void SetServerContext(string? serverPath, string? startBatNameOrPath)
    {
        lock (_sync)
        {
            _configuredServerDirectory = string.IsNullOrWhiteSpace(serverPath)
                ? null
                : serverPath.Trim();
            _serverWorkingDirectory = _configuredServerDirectory;
            _lastStartBatPath = null;

            if (string.IsNullOrWhiteSpace(startBatNameOrPath))
                return;

            string bat = startBatNameOrPath.Trim();
            if (Path.IsPathRooted(bat))
                _lastStartBatPath = bat;
            else if (_configuredServerDirectory is not null)
                _lastStartBatPath = Path.Combine(_configuredServerDirectory, bat);
        }
    }

    /// <summary>
    /// Records the directory and start script used for a launch. A configured
    /// server directory, when present, stays the ownership source of truth even
    /// if the BAT lives outside it.
    /// </summary>
    internal void SetLaunchContext(string workingDirectory, string batFilePath)
    {
        lock (_sync)
        {
            _serverWorkingDirectory = workingDirectory;
            _lastStartBatPath = batFilePath;
        }
    }

    private (string? ServerDirectory, string? StartBatPath) GetServerContextNoLock() =>
        (_configuredServerDirectory ?? _serverWorkingDirectory, _lastStartBatPath);

    internal (string? ServerDirectory, string? StartBatPath) ConfiguredContext
    {
        get
        {
            lock (_sync)
                return GetServerContextNoLock();
        }
    }

    private IEnumerable<Process> EnumeratePzServerJavaProcesses(
        string? serverDir = null,
        string? batPath = null)
    {
        lock (_sync)
        {
            if (serverDir is null && batPath is null)
                (serverDir, batPath) = GetServerContextNoLock();
        }

        Process[] javaProcesses = Process.GetProcessesByName("java")
            .Concat(Process.GetProcessesByName("javaw"))
            .ToArray();
        foreach (Process javaProcess in javaProcesses)
        {
            bool keep = false;
            try
            {
                DateTime startedUtc = TryGetStartTimeUtc(javaProcess);
                keep = TryClassifyPzServerJavaProcess(
                    javaProcess,
                    startedUtc,
                    serverDir,
                    batPath,
                    out _)
                    && IsOwnedByThisServer(javaProcess, startedUtc, serverDir, batPath);
            }
            catch
            {
                keep = false;
            }

            if (keep)
                yield return javaProcess;
            else
                javaProcess.Dispose();
        }
    }

    private bool TryClassifyPzServerJavaProcess(
        Process process,
        DateTime startedUtc,
        string? serverDir,
        string? batPath,
        out bool inspectionFailed)
    {
        inspectionFailed = false;
        string? imagePath = null;
        try
        {
            imagePath = process.MainModule?.FileName;
        }
        catch
        {
            // Access denied for some system processes — fall through to WMI.
        }

        if (LooksLikePzServerPath(imagePath, serverDir))
            return true;

        WmicFieldResult commandLineResult = ReadWmicField(process.Id, startedUtc, "CommandLine");
        string? commandLine = commandLineResult.Value;
        if (LooksLikePzServerCommandLine(commandLine, serverDir, batPath))
            return true;

        string? executablePath = ReadWmicField(process.Id, startedUtc, "ExecutablePath").Value;
        if (LooksLikePzServerPath(executablePath, serverDir))
            return true;

        // A successful command-line query is enough to rule this process out.
        // Only when that query itself failed do we have to admit uncertainty.
        inspectionFailed = commandLineResult.Failed;
        return false;
    }

    private static bool LooksLikePzServerPath(string? path, string? serverDir)
    {
        if (string.IsNullOrWhiteSpace(path))
            return false;

        if (ContainsPzFingerprint(path))
            return true;

        return IsServerExecutable(path, serverDir);
    }

    private static readonly string[] BundledJavaPaths =
    {
        @"jre64\bin\java.exe",
        @"jre64\bin\javaw.exe",
        @"jre\bin\java.exe",
        @"jre\bin\javaw.exe"
    };

    /// <summary>
    /// True for an executable under the server directory. A server at a volume root cannot own
    /// the whole volume, so there only its bundled Java identifies it.
    /// </summary>
    private static bool IsServerExecutable(string? path, string? directory)
    {
        if (IsUnderDirectory(path, directory))
            return true;

        if (!TryGetNormalizedPath(directory, out string normalizedDirectory)
            || !TryGetNormalizedPath(path, out string normalizedPath))
        {
            return false;
        }

        return BundledJavaPaths.Any(relative => string.Equals(
            normalizedPath,
            Path.Combine(normalizedDirectory, relative),
            StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryGetNormalizedPath(string? path, out string normalizedPath)
    {
        normalizedPath = string.Empty;
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
            return false;

        try
        {
            normalizedPath = Path.GetFullPath(path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// A drive root or UNC share root is never a usable ownership directory:
    /// owning it would claim every process on the volume.
    /// </summary>
    private static bool IsUsableOwnershipDirectory(string? directory)
    {
        if (!TryGetNormalizedPath(directory, out string normalizedDirectory))
            return false;

        normalizedDirectory = normalizedDirectory.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (normalizedDirectory.Length == 0)
            return false;

        try
        {
            string? root = Path.GetPathRoot(normalizedDirectory);
            return !string.IsNullOrEmpty(root)
                && !string.Equals(
                    normalizedDirectory,
                    root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsUnderDirectory(string? path, string? directory)
    {
        if (!IsUsableOwnershipDirectory(directory)
            || !TryGetNormalizedPath(directory, out string normalizedDirectory)
            || !TryGetNormalizedPath(path, out string normalizedPath))
        {
            return false;
        }

        normalizedDirectory = normalizedDirectory.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return normalizedPath.StartsWith(
            normalizedDirectory + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSameOrUnderDirectory(string? path, string? directory)
    {
        if (!IsUsableOwnershipDirectory(directory)
            || !TryGetNormalizedPath(directory, out string normalizedDirectory)
            || !TryGetNormalizedPath(path, out string normalizedPath))
        {
            return false;
        }

        normalizedDirectory = normalizedDirectory.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        normalizedPath = normalizedPath.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        return string.Equals(normalizedPath, normalizedDirectory, StringComparison.OrdinalIgnoreCase)
            || normalizedPath.StartsWith(
                normalizedDirectory + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase);
    }

    private bool IsOwnedByThisServer(
        Process process,
        DateTime startedUtc,
        string? serverDir,
        string? batPath)
    {
        string? imagePath = null;
        try
        {
            imagePath = process.MainModule?.FileName;
        }
        catch
        {
            // Access denied — fall through to WMI.
        }

        string? commandLine = ReadWmicField(process.Id, startedUtc, "CommandLine").Value;
        string? executablePath = ReadWmicField(process.Id, startedUtc, "ExecutablePath").Value;
        return IsOwnedByThisServer(imagePath, commandLine, executablePath, serverDir, batPath);
    }

    internal static bool IsOwnedByThisServer(
        string? imagePath,
        string? commandLine,
        string? executablePath,
        string? serverDir,
        string? batPath)
    {
        bool ownsServerDirectory = IsServerExecutable(imagePath, serverDir)
            || IsServerExecutable(executablePath, serverDir)
            || CommandLineReferencesDirectory(commandLine, serverDir);
        if (ownsServerDirectory)
            return true;

        string? batDirectory = GetRootedDirectory(batPath);
        bool ownsBatContext = string.IsNullOrWhiteSpace(serverDir)
            && (IsServerExecutable(imagePath, batDirectory)
                || IsServerExecutable(executablePath, batDirectory)
                || CommandLineReferencesDirectory(commandLine, batDirectory));

        return ownsBatContext || CommandLineReferencesFile(commandLine, batPath);
    }

    private static string? GetRootedDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path))
            return null;

        return Path.GetDirectoryName(path);
    }

    private static bool CommandLineReferencesFile(string? commandLine, string? filePath)
    {
        if (string.IsNullOrWhiteSpace(commandLine)
            || !TryGetNormalizedPath(filePath, out string normalizedFile))
        {
            return false;
        }

        foreach (string token in SplitCommandLineTokens(commandLine))
        {
            string? candidate = GetCommandLinePathCandidate(token);
            if (candidate is null || candidate.Contains('*'))
                continue;

            if (TryGetNormalizedPath(candidate, out string normalizedCandidate)
                && string.Equals(normalizedCandidate, normalizedFile, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool CommandLineReferencesDirectory(string? commandLine, string? directory)
    {
        if (string.IsNullOrWhiteSpace(commandLine) || !IsUsableOwnershipDirectory(directory))
            return false;

        foreach (string token in SplitCommandLineTokens(commandLine))
        {
            string? value = GetCommandLinePathCandidate(token);
            if (value is null)
                continue;

            // A quoted classpath keeps its ';'-separated entries in one token.
            foreach (string entry in value.Split(
                ';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                string candidate = entry;
                int wildcardIndex = candidate.IndexOf('*');
                if (wildcardIndex >= 0)
                {
                    candidate = candidate[..wildcardIndex].TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                }

                if (IsSameOrUnderDirectory(candidate, directory))
                    return true;
            }
        }

        return false;
    }

    private static List<string> SplitCommandLineTokens(string commandLine)
    {
        var tokens = new List<string>();
        var token = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < commandLine.Length; i++)
        {
            char ch = commandLine[i];
            if (ch == '"')
            {
                // cmd wraps a script path as ""path"": a doubled quote before text opens one quoted span.
                if (!inQuotes
                    && i + 2 < commandLine.Length
                    && commandLine[i + 1] == '"'
                    && commandLine[i + 2] is not (' ' or '\t' or ';' or '"'))
                {
                    i++;
                }

                inQuotes = !inQuotes;
                continue;
            }

            if (!inQuotes && ch is ' ' or '\t' or ';')
            {
                if (token.Length > 0)
                {
                    tokens.Add(token.ToString());
                    token.Clear();
                }
                continue;
            }

            token.Append(ch);
        }

        if (token.Length > 0)
            tokens.Add(token.ToString());

        return tokens;
    }

    private static string? GetCommandLinePathCandidate(string token)
    {
        string candidate = token.Trim();
        if (candidate.Length == 0)
            return null;

        if (candidate[0] == '-')
        {
            int equalsIndex = candidate.IndexOf('=');
            if (equalsIndex < 0 || equalsIndex + 1 >= candidate.Length)
                return null;

            candidate = candidate[(equalsIndex + 1)..].Trim();
        }

        return candidate.Length == 0 ? null : candidate;
    }

    private static bool LooksLikePzServerCommandLine(string? commandLine, string? serverDir, string? batPath)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
            return false;

        if (ContainsPzFingerprint(commandLine))
            return true;

        if (!string.IsNullOrWhiteSpace(batPath)
            && commandLine.Contains(Path.GetFileName(batPath), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(serverDir)
            && commandLine.Contains(serverDir.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return false;
    }

    internal static bool IsOurServerConsoleCommandLine(string? commandLine, string? batPath, string? serverDir)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
            return false;

        if (CommandLineReferencesFile(commandLine, batPath))
            return true;

        return CommandLineReferencesDirectory(commandLine, serverDir)
            && (commandLine.Contains("StartServer", StringComparison.OrdinalIgnoreCase)
                || commandLine.Contains("ProjectZomboid", StringComparison.OrdinalIgnoreCase));
    }

    private static bool ContainsPzFingerprint(string value) =>
        value.Contains("zombie.network.GameServer", StringComparison.OrdinalIgnoreCase)
        || value.Contains("ProjectZomboid", StringComparison.OrdinalIgnoreCase)
        || value.Contains("Project Zomboid", StringComparison.OrdinalIgnoreCase)
        || value.Contains("ZomboidDedicatedServer", StringComparison.OrdinalIgnoreCase);

    private WmicFieldResult ReadWmicField(int pid, DateTime startedUtc, string field) =>
        _wmicCache.GetOrProbe(
            pid,
            field,
            startedUtc,
            DateTime.UtcNow,
            () => ProbeWmicField(pid, field));

    internal static WmicFieldResult ProbeWmicField(int pid, string fieldName)
    {
        try
        {
            // A hung WMI service must not block Start, Stop or close, and connecting has no
            // reliable time-out of its own, so the whole query is bounded from outside.
            Task<WmicFieldResult> query = Task.Factory.StartNew(
                () => QueryProcessField(pid, fieldName),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);

            return query.Wait(ProbeTimeout)
                ? query.Result
                : new WmicFieldResult(null, true);
        }
        catch
        {
            return new WmicFieldResult(null, true);
        }
    }

    private static WmicFieldResult QueryProcessField(int pid, string fieldName)
    {
        // WMI is queried directly: the wmic.exe front end is no longer part of Windows 11.
        using var searcher = new ManagementObjectSearcher(
            $"SELECT {fieldName} FROM Win32_Process WHERE ProcessId = {pid}");
        searcher.Options.Timeout = ProbeTimeout;
        using ManagementObjectCollection matches = searcher.Get();

        foreach (ManagementBaseObject match in matches)
        {
            using (match)
            {
                string? value = (match[fieldName] as string)?.Trim();
                return new WmicFieldResult(string.IsNullOrEmpty(value) ? null : value, false);
            }
        }

        return new WmicFieldResult(null, false);
    }

    private static bool RunTaskKill(int pid)
    {
        var killInfo = new ProcessStartInfo
        {
            FileName = "taskkill",
            Arguments = $"/F /T /PID {pid}",
            CreateNoWindow = true,
            UseShellExecute = false
        };

        using Process? killProcess = Process.Start(killInfo);
        return killProcess is not null && killProcess.WaitForExit(5000) && killProcess.ExitCode == 0;
    }
}
