using System.Diagnostics;

namespace ZomboidManager;

/// <summary>
/// Limits automatic restarts after a crash, so a server that keeps crashing is not started forever.
/// </summary>
public sealed class CrashRestartPolicy
{
    public const int MaxRestarts = 3;
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(60);

    private readonly Queue<DateTime> _restarts = new();

    /// <summary>Counts one restart and returns true, or returns false when the limit is reached.</summary>
    public bool TryRegister(DateTime nowUtc)
    {
        while (_restarts.Count > 0 && nowUtc - _restarts.Peek() >= Window)
            _restarts.Dequeue();

        if (_restarts.Count >= MaxRestarts)
            return false;

        _restarts.Enqueue(nowUtc);
        return true;
    }

    /// <summary>The user started the server on purpose: begin counting again.</summary>
    public void Reset() => _restarts.Clear();

    /// <summary>
    /// True when the exit code shows that somebody ended the server on purpose: a normal quit,
    /// Ctrl+C, or closing the console window.
    /// </summary>
    public static bool IsDeliberateExit(int? exitCode) =>
        exitCode is 0 or 130 or 143 or unchecked((int)0xC000013A);
}

/// <summary>
/// Keeps a handle to the running server process, so its exit code can still be read after it ended.
/// </summary>
internal sealed class ServerExitCodeReader : IDisposable
{
    private readonly object _sync = new();
    private Process? _process;
    private int _pid;

    public void Watch(int pid)
    {
        lock (_sync)
        {
            if (_process is not null && _pid == pid)
                return;

            ClearNoLock();
            try
            {
                Process process = Process.GetProcessById(pid);
                // Opening the handle now is what keeps the exit code available later.
                _ = process.SafeHandle;
                _process = process;
                _pid = pid;
            }
            catch
            {
                // Already gone, or started as administrator: the exit code stays unknown.
            }
        }
    }

    /// <summary>True only when this exact process is known and has not ended.</summary>
    public bool IsStillRunning(int pid)
    {
        lock (_sync)
        {
            try
            {
                return _process is not null && pid == _pid && !_process.HasExited;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>Exit code of the watched process, or null when it is unknown or still running.</summary>
    public int? TryGetExitCode(int? pid = null)
    {
        lock (_sync)
        {
            try
            {
                return _process is not null
                    && (pid is null || pid == _pid)
                    && _process.HasExited
                        ? _process.ExitCode
                        : null;
            }
            catch
            {
                return null;
            }
        }
    }

    public void Clear()
    {
        lock (_sync)
            ClearNoLock();
    }

    public void Dispose() => Clear();

    private void ClearNoLock()
    {
        _process?.Dispose();
        _process = null;
        _pid = 0;
    }
}
