using System.IO.Compression;

namespace ZomboidManager.Tests;

public class SteamCmdInstallerTests
{
    [Fact]
    public void TryExtractArchive_ExtractsSteamCmdExecutable()
    {
        string root = CreateTempRoot();
        try
        {
            string archive = Path.Combine(root, "steamcmd.zip");
            CreateArchive(archive, ("steamcmd.exe", "fake executable"), ("readme.txt", "text"));
            string target = Path.Combine(root, "target");

            bool extracted = SteamCmdInstaller.TryExtractArchive(
                archive,
                target,
                out string? executablePath,
                out string? error);

            Assert.True(extracted, error);
            Assert.Equal(Path.Combine(target, "steamcmd.exe"), executablePath);
            Assert.True(File.Exists(executablePath));
            Assert.True(File.Exists(Path.Combine(target, "readme.txt")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryExtractArchive_RejectsArchiveWithoutSteamCmdExecutable()
    {
        string root = CreateTempRoot();
        try
        {
            string archive = Path.Combine(root, "steamcmd.zip");
            CreateArchive(archive, ("other.exe", "not steamcmd"));
            string target = Path.Combine(root, "target");

            bool extracted = SteamCmdInstaller.TryExtractArchive(
                archive,
                target,
                out string? executablePath,
                out string? error);

            Assert.False(extracted);
            Assert.Null(executablePath);
            Assert.Contains("steamcmd.exe", error);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryExtractArchive_RejectsCorruptArchive()
    {
        string root = CreateTempRoot();
        try
        {
            string archive = Path.Combine(root, "steamcmd.zip");
            File.WriteAllText(archive, "this is not a zip archive");
            string target = Path.Combine(root, "target");

            bool extracted = SteamCmdInstaller.TryExtractArchive(
                archive,
                target,
                out string? executablePath,
                out string? error);

            Assert.False(extracted);
            Assert.Null(executablePath);
            Assert.False(string.IsNullOrWhiteSpace(error));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TryExtractArchive_RejectsArchiveWithoutSteamCmdExecutable_EvenWhenTargetHasStaleExe()
    {
        string root = CreateTempRoot();
        try
        {
            string archive = Path.Combine(root, "steamcmd.zip");
            CreateArchive(archive, ("other.exe", "not steamcmd"));
            string target = Path.Combine(root, "target");
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(target, "steamcmd.exe"), "stale");

            bool extracted = SteamCmdInstaller.TryExtractArchive(
                archive,
                target,
                out string? executablePath,
                out string? error);

            Assert.False(extracted);
            Assert.Null(executablePath);
            Assert.Contains("steamcmd.exe", error);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_RemovesFreshlyExtractedExecutable_WhenBootstrapFails()
    {
        string root = CreateTempRoot();
        try
        {
            var steps = new FakeSteps { BootstrapExitCodes = { 8 } };

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                root, null, steps.Build(), CancellationToken.None);

            Assert.False(result.Success);
            Assert.Equal(1, steps.Downloads);
            Assert.False(File.Exists(Path.Combine(root, "steamcmd.exe")));
            Assert.False(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_KeepsExistingExecutable_WhenRebootstrapAndDownloadFail()
    {
        string root = CreateTempRoot();
        try
        {
            string executable = Path.Combine(root, "steamcmd.exe");
            File.WriteAllText(executable, "existing install");
            var steps = new FakeSteps { BootstrapExitCodes = { 8 }, DownloadFails = true };

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                root, null, steps.Build(), CancellationToken.None);

            Assert.False(result.Success);
            Assert.Equal("existing install", File.ReadAllText(executable));
            Assert.False(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_KeepsExistingExecutable_WhenDownloadedArchiveIsCorrupt()
    {
        string root = CreateTempRoot();
        try
        {
            string executable = Path.Combine(root, "steamcmd.exe");
            File.WriteAllText(executable, "existing install");
            var steps = new FakeSteps { BootstrapExitCodes = { 8 }, ArchiveIsCorrupt = true };

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                root, null, steps.Build(), CancellationToken.None);

            Assert.False(result.Success);
            Assert.Equal(1, steps.Downloads);
            Assert.Equal(1, steps.Bootstraps);
            Assert.Equal("existing install", File.ReadAllText(executable));
            Assert.False(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_RedownloadsOverExistingExecutable_WhenItCannotBeBootstrapped()
    {
        string root = CreateTempRoot();
        try
        {
            string executable = Path.Combine(root, "steamcmd.exe");
            File.WriteAllText(executable, "corrupt");
            var steps = new FakeSteps { BootstrapExitCodes = { 8, 0 } };

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                root, null, steps.Build(), CancellationToken.None);

            Assert.True(result.Success, result.Message);
            Assert.Equal(1, steps.Downloads);
            Assert.Equal(FakeSteps.ArchiveExecutableContent, File.ReadAllText(executable));
            Assert.True(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_ResumesExistingExecutable_WithoutDownloading()
    {
        string root = CreateTempRoot();
        try
        {
            File.WriteAllText(Path.Combine(root, "steamcmd.exe"), "existing install");
            var steps = new FakeSteps { BootstrapExitCodes = { 0 } };

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                root, null, steps.Build(), CancellationToken.None);

            Assert.True(result.Success, result.Message);
            Assert.Equal(0, steps.Downloads);
            Assert.Equal(1, steps.Verifies);
            Assert.True(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_RedownloadsExistingExecutable_WhenItsSignatureIsRejected()
    {
        string root = CreateTempRoot();
        try
        {
            string executable = Path.Combine(root, "steamcmd.exe");
            File.WriteAllText(executable, "tampered");
            var steps = new FakeSteps { VerifyResults = { "not signed" } };

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                root, null, steps.Build(), CancellationToken.None);

            Assert.True(result.Success, result.Message);
            Assert.Equal(1, steps.Downloads);
            Assert.Equal(1, steps.Bootstraps);
            Assert.Equal(FakeSteps.ArchiveExecutableContent, File.ReadAllText(executable));
            Assert.True(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_DoesNotStartSteamCmd_WhenCancelledDuringExtraction()
    {
        string root = CreateTempRoot();
        try
        {
            using var cts = new CancellationTokenSource();
            var steps = new FakeSteps { OnVerify = cts.Cancel };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                SteamCmdInstaller.InstallAsync(root, null, steps.Build(), cts.Token));

            Assert.Equal(1, steps.Verifies);
            Assert.Equal(0, steps.Bootstraps);
            Assert.Equal(1, steps.ProcessStops);
            Assert.False(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_DeletesExtractedExecutable_WhenSignatureIsRejected()
    {
        string root = CreateTempRoot();
        try
        {
            var steps = new FakeSteps { VerifyError = "not signed" };

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                root, null, steps.Build(), CancellationToken.None);

            Assert.False(result.Success);
            Assert.Contains("not signed", result.Message);
            Assert.Equal(0, steps.Bootstraps);
            Assert.False(File.Exists(Path.Combine(root, "steamcmd.exe")));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_SkipsSelfUpdateWait_AfterLastSelfUpdateExit()
    {
        string root = CreateTempRoot();
        try
        {
            var steps = new FakeSteps { BootstrapExitCodes = { 7, 7, 7 } };

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                root, null, steps.Build(), CancellationToken.None);

            Assert.False(result.Success);
            Assert.Equal(7, result.ExitCode);
            Assert.Equal(3, steps.Bootstraps);
            Assert.Equal(2, steps.SelfUpdateWaits);
            Assert.True(File.Exists(Path.Combine(root, "steamcmd.exe")));
            Assert.False(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_RemovesStaleMarker_WhenExecutableIsMissing()
    {
        string root = CreateTempRoot();
        try
        {
            File.WriteAllText(MarkerPath(root), "stale");
            var steps = new FakeSteps { BootstrapExitCodes = { 8 } };

            await SteamCmdInstaller.InstallAsync(root, null, steps.Build(), CancellationToken.None);

            Assert.False(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task InstallAsync_ThrowsAndStopsProcesses_WhenCancelled()
    {
        string root = CreateTempRoot();
        try
        {
            using var cts = new CancellationTokenSource();
            var steps = new FakeSteps { BootstrapExitCodes = { 7 }, OnSelfUpdateWait = cts.Cancel };

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                SteamCmdInstaller.InstallAsync(root, null, steps.Build(), cts.Token));

            Assert.Equal(1, steps.ProcessStops);
            Assert.True(File.Exists(Path.Combine(root, "steamcmd.exe")));
            Assert.False(File.Exists(MarkerPath(root)));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData(7, true)]
    [InlineData(0, false)]
    [InlineData(8, false)]
    [InlineData(null, false)]
    public void ShouldRetryBootstrap_OnlyWhenSteamCmdIsHandingOffItsSelfUpdate(
        int? exitCode,
        bool expected)
    {
        Assert.Equal(expected, SteamCmdInstaller.ShouldRetryBootstrap(exitCode));
    }

    [Fact]
    public async Task InstallAsync_ReusesCompletedInstall_WithoutDownloading()
    {
        string root = CreateTempRoot();
        try
        {
            string executable = Path.Combine(root, "steamcmd.exe");
            File.WriteAllText(executable, "fake executable");
            File.WriteAllText(
                Path.Combine(root, SteamCmdInstaller.ReadyMarkerFileName),
                "ready");

            SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(root);

            Assert.True(result.Success, result.Message);
            Assert.Equal(executable, result.ExecutablePath);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string CreateTempRoot()
    {
        string path = Path.Combine(
            Path.GetTempPath(),
            "zm-steamcmd-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string MarkerPath(string root) =>
        Path.Combine(root, SteamCmdInstaller.ReadyMarkerFileName);

    /// <summary>
    /// Install steps without network or processes. Bootstraps past the listed exit codes succeed;
    /// signature checks past the listed results return <see cref="VerifyError"/>.
    /// </summary>
    private sealed class FakeSteps
    {
        public const string ArchiveExecutableContent = "downloaded executable";

        public List<int> BootstrapExitCodes { get; } = new();
        public List<string?> VerifyResults { get; } = new();
        public bool DownloadFails { get; init; }
        public bool ArchiveIsCorrupt { get; init; }
        public string? VerifyError { get; init; }
        public Action? OnVerify { get; init; }
        public Action? OnSelfUpdateWait { get; init; }

        public int Downloads { get; private set; }
        public int Verifies { get; private set; }
        public int Bootstraps { get; private set; }
        public int SelfUpdateWaits { get; private set; }
        public int ProcessStops { get; private set; }

        public SteamCmdInstallSteps Build() => new()
        {
            DownloadArchive = (path, _, _) =>
            {
                Downloads++;
                if (DownloadFails)
                    throw new InvalidOperationException("offline");

                // A captive portal or proxy answering with a page instead of the archive.
                if (ArchiveIsCorrupt)
                    File.WriteAllText(path, "<html>sign in to continue</html>");
                else
                    CreateArchive(path, ("steamcmd.exe", ArchiveExecutableContent));
                return Task.CompletedTask;
            },
            VerifyExecutable = _ =>
            {
                string? result = Verifies < VerifyResults.Count ? VerifyResults[Verifies] : VerifyError;
                Verifies++;
                OnVerify?.Invoke();
                return result;
            },
            Bootstrap = (executable, _, cancellationToken) =>
            {
                // Counted before the cancellation check: a call with a cancelled token is still a start attempt.
                int exitCode = Bootstraps < BootstrapExitCodes.Count ? BootstrapExitCodes[Bootstraps] : 0;
                Bootstraps++;
                cancellationToken.ThrowIfCancellationRequested();
                return Task.FromResult(exitCode == 0
                    ? new SteamCmdInstallResult(true, executable, "ready", 0)
                    : new SteamCmdInstallResult(false, executable, $"exit code {exitCode}", exitCode));
            },
            WaitForSelfUpdate = (_, cancellationToken) =>
            {
                SelfUpdateWaits++;
                OnSelfUpdateWait?.Invoke();
                cancellationToken.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            },
            StopProcessesIn = _ => ProcessStops++
        };
    }

    private static void CreateArchive(string path, params (string Name, string Content)[] entries)
    {
        using FileStream stream = File.Create(path);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach ((string name, string content) in entries)
        {
            ZipArchiveEntry entry = archive.CreateEntry(name);
            using var writer = new StreamWriter(entry.Open());
            writer.Write(content);
        }
    }
}
