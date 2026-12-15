using System.Diagnostics;
using System.Text;

namespace ZomboidManager;

public sealed class WorkshopDownloadResult
{
    public bool Success { get; init; }
    public bool Cancelled { get; init; }
    public bool ProcessStillRunning { get; init; }
    public int? ProcessId { get; init; }
    public DateTime? ProcessStartTimeUtc { get; init; }
    public string Message { get; init; } = "";
    public string? ContentPath { get; init; }
    public IReadOnlyList<string> ModInfoFiles { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> LogLines { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Downloads a single Project Zomboid Workshop item into the SteamCMD library so its
/// mod.info/workshop.txt metadata can be inspected before server.ini is changed.
/// </summary>
public static class WorkshopDownloader
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    public static string BuildArguments(string workshopId)
    {
        string id = NormalizeWorkshopId(workshopId);
        return $"+login anonymous +workshop_download_item " +
               $"{ModWorkshopScanner.ProjectZomboidWorkshopAppId} {id} +quit";
    }

    public static string? ResolveContentPath(string? steamCmdPath, string workshopId)
    {
        if (string.IsNullOrWhiteSpace(steamCmdPath))
            return null;

        string id = NormalizeWorkshopId(workshopId);
        string? directory;
        try
        {
            directory = Path.GetDirectoryName(Path.GetFullPath(steamCmdPath.Trim().Trim('"')));
        }
        catch
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(directory))
            return null;

        return Path.Combine(
            directory,
            "steamapps",
            "workshop",
            "content",
            ModWorkshopScanner.ProjectZomboidWorkshopAppId,
            id);
    }

    public static IReadOnlyList<string> FindInstalledModInfoFiles(string itemRoot)
    {
        if (string.IsNullOrWhiteSpace(itemRoot) || !Directory.Exists(itemRoot))
            return Array.Empty<string>();

        try
        {
            return Directory
                .EnumerateFiles(itemRoot, "mod.info", SearchOption.AllDirectories)
                .ToList();
        }
        catch
        {
            return Array.Empty<string>();
        }
    }

    public static async Task<WorkshopDownloadResult> DownloadAsync(
        string? steamCmdPath,
        string workshopId,
        TimeSpan? timeout = null,
        Action<string>? log = null,
        CancellationToken cancellationToken = default)
    {
        string id = NormalizeWorkshopId(workshopId);
        if (string.IsNullOrWhiteSpace(steamCmdPath) || !File.Exists(steamCmdPath))
        {
            return new WorkshopDownloadResult
            {
                Success = false,
                Message = "SteamCMD was not found. Configure its path in Settings first."
            };
        }

        string? contentPath = ResolveContentPath(steamCmdPath, id);
        var lines = new List<string>();
        void HandleLine(string? line)
        {
            if (string.IsNullOrWhiteSpace(line))
                return;

            lock (lines)
                lines.Add(line);
            log?.Invoke(line);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = steamCmdPath,
            Arguments = BuildArguments(id),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        string? steamCmdDirectory = Path.GetDirectoryName(steamCmdPath);
        if (!string.IsNullOrWhiteSpace(steamCmdDirectory) && Directory.Exists(steamCmdDirectory))
            startInfo.WorkingDirectory = steamCmdDirectory;

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, e) => HandleLine(e.Data);
        process.ErrorDataReceived += (_, e) => HandleLine(e.Data);

        try
        {
            if (!process.Start())
            {
                return new WorkshopDownloadResult
                {
                    Success = false,
                    Message = "SteamCMD could not be started."
                };
            }
        }
        catch (Exception ex)
        {
            return new WorkshopDownloadResult
            {
                Success = false,
                Message = "SteamCMD could not be started: " + ex.Message
            };
        }

        int processId = process.Id;
        DateTime? processStartTimeUtc;
        try
        {
            processStartTimeUtc = process.StartTime.ToUniversalTime();
        }
        catch
        {
            processStartTimeUtc = null;
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout ?? DefaultTimeout);

        bool cancelled;
        bool processStillRunning = false;
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            cancelled = false;
        }
        catch (OperationCanceledException)
        {
            cancelled = true;
            try
            {
                if (!process.HasExited)
                    process.Kill(entireProcessTree: true);
            }
            catch
            {
                // checked again below
            }

            try
            {
                await process.WaitForExitAsync(CancellationToken.None)
                    .WaitAsync(TimeSpan.FromSeconds(10))
                    .ConfigureAwait(false);
            }
            catch
            {
                // checked again below
            }

            processStillRunning = !process.HasExited;
        }

        // Give the async output readers a moment to drain after exit.
        await Task.Delay(200).ConfigureAwait(false);

        IReadOnlyList<string> modInfoFiles = contentPath is null
            ? Array.Empty<string>()
            : FindInstalledModInfoFiles(contentPath);
        string[] logLines;
        lock (lines)
            logLines = lines.ToArray();

        if (cancelled)
        {
            return new WorkshopDownloadResult
            {
                Success = false,
                Cancelled = cancellationToken.IsCancellationRequested,
                ProcessStillRunning = processStillRunning,
                ProcessId = processStillRunning ? processId : null,
                ProcessStartTimeUtc = processStillRunning ? processStartTimeUtc : null,
                Message = processStillRunning
                    ? "SteamCMD did not stop and may still be running."
                    : cancellationToken.IsCancellationRequested
                        ? "Workshop download cancelled."
                        : "Workshop download timed out.",
                ContentPath = contentPath,
                ModInfoFiles = modInfoFiles,
                LogLines = logLines
            };
        }

        bool successMarker = logLines.Any(line => line.Contains(
            "Success. Downloaded item",
            StringComparison.OrdinalIgnoreCase));
        if (process.ExitCode != 0 && !successMarker)
        {
            return new WorkshopDownloadResult
            {
                Success = false,
                Message = $"SteamCMD exited with code {process.ExitCode} and did not confirm the download.",
                ContentPath = contentPath,
                ModInfoFiles = modInfoFiles,
                LogLines = logLines
            };
        }

        if (modInfoFiles.Count == 0)
        {
            return new WorkshopDownloadResult
            {
                Success = false,
                Message = "SteamCMD finished but no mod.info was found in the downloaded item. " +
                          "It may be a collection or an incompatible item.",
                ContentPath = contentPath,
                ModInfoFiles = modInfoFiles,
                LogLines = logLines
            };
        }

        return new WorkshopDownloadResult
        {
            Success = true,
            Message = process.ExitCode == 0
                ? "Workshop item downloaded."
                : $"SteamCMD exited with code {process.ExitCode}, but mod metadata was found.",
            ContentPath = contentPath,
            ModInfoFiles = modInfoFiles,
            LogLines = logLines
        };
    }

    /// <summary>
    /// Returns true when a process started by an earlier download is still running.
    /// The start time guards against a recycled process id.
    /// </summary>
    public static bool IsProcessAlive(int? processId, DateTime? startTimeUtc)
    {
        if (processId is null)
            return false;

        try
        {
            using Process process = Process.GetProcessById(processId.Value);
            if (process.HasExited)
                return false;

            if (startTimeUtc is { } expected)
            {
                DateTime actual = process.StartTime.ToUniversalTime();
                if (Math.Abs((actual - expected).TotalSeconds) >= 1)
                    return false; // PID was reused by another process.
            }

            return true;
        }
        catch (ArgumentException)
        {
            return false; // No such process.
        }
        catch (InvalidOperationException)
        {
            return false; // Process exited while being inspected.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return true; // Cannot verify; stay conservative.
        }
    }

    private static string NormalizeWorkshopId(string? workshopId)
    {
        string id = (workshopId ?? string.Empty).Trim();
        if (!ModWorkshopScanner.IsNumericWorkshopId(id))
            throw new ArgumentException($"Invalid Workshop ID: '{workshopId}'.", nameof(workshopId));
        return id;
    }
}
