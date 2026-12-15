using System.Diagnostics;

namespace ZomboidManager.Tests;

public class ServerExitWaiterTests
{
    private static readonly PzServerProcessLookupResult Found =
        PzServerProcessLookupResult.FromProcess(new PzServerProcessInfo(1, DateTime.UtcNow, null));

    private static Task<ServerExitOutcome> Wait(
        Func<PzServerProcessLookupResult> lookup, Action kill, int graceMs = 40) =>
        ServerExitWaiter.WaitAsync(
            lookup,
            () => null,
            kill,
            TimeSpan.FromMilliseconds(graceMs),
            TimeSpan.FromSeconds(10),
            TimeSpan.FromMilliseconds(5));

    [Fact]
    public async Task SlowCleanShutdown_IsNotKilled()
    {
        int polls = 0;
        bool killed = false;

        ServerExitOutcome outcome = await Wait(
            () => ++polls < 5 ? Found : PzServerProcessLookupResult.Missing,
            () => killed = true,
            graceMs: 10_000);

        Assert.Equal(ServerExitOutcome.Clean, outcome);
        Assert.False(killed);
    }

    [Fact]
    public async Task ProcessThatLingersAfterTheKill_IsStillConfirmedAsStopped()
    {
        int pollsAfterKill = -1;

        ServerExitOutcome outcome = await Wait(
            () => pollsAfterKill >= 0 && ++pollsAfterKill > 5 ? PzServerProcessLookupResult.Missing : Found,
            () => pollsAfterKill = 0);

        Assert.Equal(ServerExitOutcome.Forced, outcome);
    }

    [Fact]
    public async Task ServerThatNeverExits_IsUnverified()
    {
        ServerExitOutcome outcome = await ServerExitWaiter.WaitAsync(
            () => Found,
            () => false,
            () => { },
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(20),
            TimeSpan.FromMilliseconds(5));

        Assert.Equal(ServerExitOutcome.Unverified, outcome);
    }

    [Theory]
    [InlineData(PzServerProcessLookupStatus.Missing, null, true)]
    [InlineData(PzServerProcessLookupStatus.Missing, true, true)]
    [InlineData(PzServerProcessLookupStatus.Missing, false, false)]
    [InlineData(PzServerProcessLookupStatus.Indeterminate, null, false)]
    [InlineData(PzServerProcessLookupStatus.Indeterminate, false, false)]
    [InlineData(PzServerProcessLookupStatus.Indeterminate, true, true)]
    [InlineData(PzServerProcessLookupStatus.Found, true, false)]
    public void IsGone_NeedsAConfirmedExit(PzServerProcessLookupStatus status, bool? trackedExited, bool expected) =>
        Assert.Equal(expected, ServerExitWaiter.IsGone(status, trackedExited));

    [Fact]
    public async Task RealServerProcess_IsFoundTerminatedAndConfirmedGone()
    {
        string serverDir = Path.Combine(Path.GetTempPath(), "zm-exit-" + Guid.NewGuid().ToString("N"));
        string java = Path.Combine(serverDir, "jre64", "bin", "java.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(java)!);
        // Any long-running program named java.exe in the server folder stands in for the server.
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), java);
        using Process server = Process.Start(new ProcessStartInfo(java, "-n 120 127.0.0.1")
        {
            UseShellExecute = false,
            CreateNoWindow = true
        })!;
        try
        {
            var manager = new ServerProcessManager();
            manager.SetServerContext(serverDir, "StartServer64.bat");
            PzServerProcessInfo? tracked = manager.LookupOwnedServer().Process;
            Assert.Equal(server.Id, tracked?.Pid);

            var messages = new List<string>();
            ServerExitOutcome outcome = await ServerExitWaiter.WaitAsync(
                () => manager.LookupOwnedServer(),
                () => ServerProcessManager.HasProcessExited(tracked),
                () => messages.AddRange(manager.KillServerTree()),
                TimeSpan.FromMilliseconds(100),
                TimeSpan.FromSeconds(20),
                TimeSpan.FromMilliseconds(50));

            Assert.Equal(ServerExitOutcome.Forced, outcome);
            Assert.True(server.HasExited);
            Assert.Contains(messages, message => message.StartsWith("Terminated", StringComparison.Ordinal));
        }
        finally
        {
            if (!server.HasExited)
                server.Kill();
            server.WaitForExit();
            Directory.Delete(serverDir, recursive: true);
        }
    }

    [Fact]
    public void HasProcessExited_FollowsTheRealProcess()
    {
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe", "/c pause")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true
        })!;
        var info = new PzServerProcessInfo(process.Id, process.StartTime.ToUniversalTime(), null);
        try
        {
            Assert.False(ServerProcessManager.HasProcessExited(info));
            // Same PID, other start time: Windows reused the number for another program.
            Assert.True(ServerProcessManager.HasProcessExited(
                info with { StartedUtc = info.StartedUtc.AddMinutes(-5) }));
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }

        Assert.True(ServerProcessManager.HasProcessExited(info));
        Assert.Null(ServerProcessManager.HasProcessExited(null));
    }
}
