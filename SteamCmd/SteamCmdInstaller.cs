using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;

namespace ZomboidManager;

public sealed record SteamCmdInstallProgress(string Phase, int? Percent);

public sealed record SteamCmdInstallResult(
    bool Success,
    string? ExecutablePath,
    string Message,
    int? ExitCode = null);

/// <summary>
/// The side-effecting steps of an install. Tests replace them to avoid the network and real processes.
/// </summary>
internal sealed class SteamCmdInstallSteps
{
    public required Func<string, Action<int>?, CancellationToken, Task> DownloadArchive { get; init; }

    /// <summary>Returns null when the extracted executable is trusted, otherwise the rejection reason.</summary>
    public required Func<string, string?> VerifyExecutable { get; init; }

    public required Func<string, string, CancellationToken, Task<SteamCmdInstallResult>> Bootstrap { get; init; }
    public required Func<string, CancellationToken, Task> WaitForSelfUpdate { get; init; }
    public required Action<string> StopProcessesIn { get; init; }
}

/// <summary>
/// Downloads the official SteamCMD archive and runs its first-launch bootstrap.
/// </summary>
public static class SteamCmdInstaller
{
    public const string DownloadUrl = "https://steamcdn-a.akamaihd.net/client/installer/steamcmd.zip";

    /// <summary>
    /// Written only after a successful bootstrap. Without it the install is incomplete:
    /// the locator ignores the managed executable and the next install resumes the bootstrap.
    /// </summary>
    public const string ReadyMarkerFileName = "steamcmd-ready.txt";

    private const int BootstrapMaxAttempts = 3;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };
    private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan BootstrapTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SelfUpdateTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan SelfUpdateStartGrace = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan SelfUpdateSettleGap = TimeSpan.FromSeconds(3);

    private static readonly SteamCmdInstallSteps DefaultSteps = new()
    {
        DownloadArchive = DownloadArchiveAsync,
        VerifyExecutable = SteamCmdSignature.Verify,
        Bootstrap = BootstrapAsync,
        WaitForSelfUpdate = WaitForSelfUpdateAsync,
        StopProcessesIn = StopSteamCmdProcessesIn
    };

    /// <summary>
    /// SteamCMD's first run hands off to its own updater and exits with code 7.
    /// That is not an installation failure; the client must be checked again after the update.
    /// </summary>
    public static bool ShouldRetryBootstrap(int? exitCode) => exitCode == 7;

    /// <summary>
    /// Installs SteamCMD into <paramref name="targetDirectory"/>.
    /// Throws <see cref="OperationCanceledException"/> when <paramref name="cancellationToken"/> is cancelled.
    /// </summary>
    public static Task<SteamCmdInstallResult> InstallAsync(
        string targetDirectory,
        Action<SteamCmdInstallProgress>? progress = null,
        CancellationToken cancellationToken = default) =>
        InstallAsync(targetDirectory, progress, DefaultSteps, cancellationToken);

    internal static async Task<SteamCmdInstallResult> InstallAsync(
        string targetDirectory,
        Action<SteamCmdInstallProgress>? progress,
        SteamCmdInstallSteps steps,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetDirectory);
        ArgumentNullException.ThrowIfNull(steps);
        Directory.CreateDirectory(targetDirectory);

        string executablePath = Path.Combine(targetDirectory, "steamcmd.exe");
        string markerPath = Path.Combine(targetDirectory, ReadyMarkerFileName);
        if (File.Exists(executablePath) && File.Exists(markerPath))
            return new SteamCmdInstallResult(true, executablePath, "SteamCMD is already installed.");

        // A marker without its executable is stale; it must not mark a half-extracted install as ready.
        TryDeleteFile(markerPath);

        try
        {
            // An earlier install stopped before the marker was written. Finish it with the files on disk
            // and download again if they fail the signature check or cannot be bootstrapped. The check
            // also catches an executable that an earlier signature check rejected but could not delete.
            if (File.Exists(executablePath)
                && await Task.Run(() => steps.VerifyExecutable(executablePath), cancellationToken) is null)
            {
                SteamCmdInstallResult resumed = await BootstrapWithRetriesAsync(
                    executablePath,
                    targetDirectory,
                    progress,
                    steps,
                    cancellationToken);
                if (resumed.Success || ShouldRetryBootstrap(resumed.ExitCode))
                    return MarkReady(resumed, markerPath);
            }

            SteamCmdInstallResult? downloadFailure = await DownloadAndExtractAsync(
                executablePath,
                targetDirectory,
                progress,
                steps,
                cancellationToken);
            if (downloadFailure is not null)
                return downloadFailure;

            SteamCmdInstallResult bootstrap = await BootstrapWithRetriesAsync(
                executablePath,
                targetDirectory,
                progress,
                steps,
                cancellationToken);

            // The executable was extracted by this call, so a hard failure leaves nothing worth resuming.
            if (!bootstrap.Success && !ShouldRetryBootstrap(bootstrap.ExitCode))
                TryDeleteFile(executablePath);

            return MarkReady(bootstrap, markerPath);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The stub may already have handed off to its updater, which the bootstrap kill cannot reach.
            steps.StopProcessesIn(targetDirectory);
            throw;
        }
    }

    private static async Task<SteamCmdInstallResult> BootstrapWithRetriesAsync(
        string executablePath,
        string targetDirectory,
        Action<SteamCmdInstallProgress>? progress,
        SteamCmdInstallSteps steps,
        CancellationToken cancellationToken)
    {
        SteamCmdInstallResult bootstrap = new(false, executablePath, "SteamCMD could not be started.");
        for (int attempt = 1; attempt <= BootstrapMaxAttempts; attempt++)
        {
            // An uncancellable step, such as extraction, may have finished after a cancel; do not start a process then.
            cancellationToken.ThrowIfCancellationRequested();
            progress?.Invoke(new SteamCmdInstallProgress("bootstrap", null));
            bootstrap = await steps.Bootstrap(executablePath, targetDirectory, cancellationToken);
            if (bootstrap.Success || !ShouldRetryBootstrap(bootstrap.ExitCode))
                return bootstrap;

            if (attempt == BootstrapMaxAttempts)
                break;

            progress?.Invoke(new SteamCmdInstallProgress("selfupdate", null));
            await steps.WaitForSelfUpdate(targetDirectory, cancellationToken);
        }

        return bootstrap with
        {
            Message = "SteamCMD's first self-update did not finish. Try again in a moment."
        };
    }

    private static SteamCmdInstallResult MarkReady(SteamCmdInstallResult bootstrap, string markerPath)
    {
        if (!bootstrap.Success)
            return bootstrap;

        try
        {
            File.WriteAllText(markerPath, DateTime.UtcNow.ToString("o"));
            return bootstrap;
        }
        catch (Exception ex)
        {
            return new SteamCmdInstallResult(
                false,
                bootstrap.ExecutablePath,
                "SteamCMD started, but its install marker could not be written: " + ex.Message);
        }
    }

    /// <summary>
    /// Returns null on success, otherwise the failure. Only a rejected signature deletes steamcmd.exe, which is
    /// then the rejected new copy. A failed download or extraction leaves an existing executable in place; one
    /// that an interrupted extraction left half-written fails the signature check on the next resume.
    /// </summary>
    private static async Task<SteamCmdInstallResult?> DownloadAndExtractAsync(
        string executablePath,
        string targetDirectory,
        Action<SteamCmdInstallProgress>? progress,
        SteamCmdInstallSteps steps,
        CancellationToken cancellationToken)
    {
        string archivePath = Path.Combine(
            Path.GetTempPath(),
            $"zomboidmanager-steamcmd-{Guid.NewGuid():N}.zip");
        try
        {
            progress?.Invoke(new SteamCmdInstallProgress("download", 0));
            await steps.DownloadArchive(
                archivePath,
                percent => progress?.Invoke(new SteamCmdInstallProgress("download", percent)),
                cancellationToken);

            progress?.Invoke(new SteamCmdInstallProgress("extract", null));
            (bool extracted, string? error) = await Task.Run(
                () => ExtractAndVerify(archivePath, targetDirectory, steps.VerifyExecutable),
                cancellationToken);
            if (error is null)
                return null;

            if (extracted)
                TryDeleteFile(executablePath);
            return new SteamCmdInstallResult(false, null, error);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return new SteamCmdInstallResult(
                false,
                null,
                "SteamCMD could not be downloaded: " + ex.Message);
        }
        finally
        {
            TryDeleteFile(archivePath);
        }
    }

    /// <summary>Extracted is true once steamcmd.exe on disk is the copy from this archive.</summary>
    private static (bool Extracted, string? Error) ExtractAndVerify(
        string archivePath,
        string targetDirectory,
        Func<string, string?> verifyExecutable)
    {
        if (!TryExtractArchive(archivePath, targetDirectory, out string? executablePath, out string? error))
            return (false, error ?? "SteamCMD archive could not be extracted.");

        return (true, verifyExecutable(executablePath!));
    }

    public static bool TryExtractArchive(
        string archivePath,
        string targetDirectory,
        out string? executablePath,
        out string? error)
    {
        executablePath = null;
        error = null;
        try
        {
            using (ZipArchive archive = ZipFile.OpenRead(archivePath))
            {
                bool hasExecutable = archive.Entries.Any(entry =>
                    string.Equals(entry.FullName, "steamcmd.exe", StringComparison.OrdinalIgnoreCase));
                if (!hasExecutable)
                {
                    error = "SteamCMD archive does not contain steamcmd.exe.";
                    return false;
                }
            }

            Directory.CreateDirectory(targetDirectory);
            ZipFile.ExtractToDirectory(archivePath, targetDirectory, overwriteFiles: true);

            string candidate = Path.Combine(targetDirectory, "steamcmd.exe");
            if (!File.Exists(candidate))
            {
                error = "SteamCMD archive does not contain steamcmd.exe.";
                return false;
            }

            executablePath = candidate;
            return true;
        }
        catch (Exception ex)
        {
            error = "SteamCMD archive could not be extracted: " + ex.Message;
            return false;
        }
    }

    private static async Task DownloadArchiveAsync(
        string destinationPath,
        Action<int>? reportPercent,
        CancellationToken cancellationToken)
    {
        // HttpClient.Timeout stops at the response headers, so the body read needs its own deadline.
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(DownloadTimeout);
        try
        {
            await DownloadArchiveCoreAsync(destinationPath, reportPercent, timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException("the download did not finish in time.");
        }
    }

    private static async Task DownloadArchiveCoreAsync(
        string destinationPath,
        Action<int>? reportPercent,
        CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await Http.GetAsync(
            DownloadUrl,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        response.EnsureSuccessStatusCode();

        long? total = response.Content.Headers.ContentLength;
        await using Stream input = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using FileStream output = new(
            destinationPath,
            FileMode.Create,
            FileAccess.Write,
            FileShare.None,
            81920,
            useAsync: true);

        byte[] buffer = new byte[81920];
        long readTotal = 0;
        int lastPercent = -1;
        int read;
        while ((read = await input.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await output.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            readTotal += read;

            if (total is > 0)
            {
                int percent = (int)Math.Clamp(readTotal * 100 / total.Value, 0, 100);
                if (percent != lastPercent)
                {
                    lastPercent = percent;
                    reportPercent?.Invoke(percent);
                }
            }
        }

        reportPercent?.Invoke(100);
    }

    private static async Task<SteamCmdInstallResult> BootstrapAsync(
        string executablePath,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            Arguments = "+login anonymous +quit",
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory
        };

        cancellationToken.ThrowIfCancellationRequested();
        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                return new SteamCmdInstallResult(
                    false,
                    executablePath,
                    "SteamCMD could not be started.");
            }
        }
        catch (Exception ex)
        {
            return new SteamCmdInstallResult(
                false,
                executablePath,
                "SteamCMD could not be started: " + ex.Message);
        }

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(BootstrapTimeout);
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException)
        {
            bool stillRunning = await KillAndWaitAsync(process);
            cancellationToken.ThrowIfCancellationRequested();

            return new SteamCmdInstallResult(
                false,
                executablePath,
                stillRunning
                    ? "SteamCMD initialization timed out and may still be running."
                    : "SteamCMD initialization did not finish in time.");
        }

        if (process.ExitCode != 0)
        {
            return new SteamCmdInstallResult(
                false,
                executablePath,
                $"SteamCMD initialization failed (exit code {process.ExitCode}).",
                process.ExitCode);
        }

        return new SteamCmdInstallResult(true, executablePath, "SteamCMD is ready.", 0);
    }

    /// <summary>Kills the process tree and returns true if it is still running afterwards.</summary>
    private static async Task<bool> KillAndWaitAsync(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
            // The state is checked below.
        }

        try
        {
            await process.WaitForExitAsync(CancellationToken.None)
                .WaitAsync(TimeSpan.FromSeconds(10));
        }
        catch
        {
            // The state is checked below.
        }

        try
        {
            return !process.HasExited;
        }
        catch
        {
            return true;
        }
    }

    private static async Task WaitForSelfUpdateAsync(
        string targetDirectory,
        CancellationToken cancellationToken)
    {
        string normalizedDirectory = Path.GetFullPath(targetDirectory);
        DateTime deadline = DateTime.UtcNow + SelfUpdateTimeout;

        // The stub can exit before the updater process becomes visible.
        await Task.Delay(SelfUpdateStartGrace, cancellationToken);

        while (DateTime.UtcNow < deadline)
        {
            if (!IsSteamCmdRunningFrom(normalizedDirectory))
            {
                await Task.Delay(SelfUpdateSettleGap, cancellationToken);
                if (!IsSteamCmdRunningFrom(normalizedDirectory))
                    return;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
    }

    private static bool IsSteamCmdRunningFrom(string normalizedDirectory) =>
        VisitSteamCmdProcessesIn(normalizedDirectory, _ => true);

    /// <summary>Kills every steamcmd process started from the directory, synchronously.</summary>
    public static void StopSteamCmdProcessesIn(string targetDirectory)
    {
        string normalizedDirectory;
        try
        {
            normalizedDirectory = Path.GetFullPath(targetDirectory);
        }
        catch
        {
            return;
        }

        VisitSteamCmdProcessesIn(normalizedDirectory, process =>
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch
            {
                // A process that cannot be stopped is left to finish on its own.
            }

            return false;
        });
    }

    /// <summary>
    /// Calls <paramref name="visit"/> for each steamcmd process started from the directory.
    /// Stops and returns true as soon as <paramref name="visit"/> returns true.
    /// </summary>
    private static bool VisitSteamCmdProcessesIn(string normalizedDirectory, Func<Process, bool> visit)
    {
        bool stopped = false;
        foreach (Process process in Process.GetProcessesByName("steamcmd"))
        {
            try
            {
                if (stopped)
                    continue;

                string? processPath = process.MainModule?.FileName;
                if (string.IsNullOrWhiteSpace(processPath))
                    continue;

                string? processDirectory = Path.GetDirectoryName(processPath);
                if (processDirectory is not null
                    && string.Equals(
                        Path.GetFullPath(processDirectory),
                        normalizedDirectory,
                        StringComparison.OrdinalIgnoreCase)
                    && visit(process))
                {
                    stopped = true;
                }
            }
            catch
            {
                // A process that cannot be inspected is not attributed to this install.
            }
            finally
            {
                process.Dispose();
            }
        }

        return stopped;
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // A failed cleanup is reported through the install result.
        }
    }
}
