using System.Diagnostics;

namespace ZomboidManager.Tests;

public class CrashRestartPolicyTests
{
    private static readonly DateTime Start = new(2026, 12, 15, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void StopsAfterThreeRestartsWithinAnHour_AndAllowsAgainLater()
    {
        var policy = new CrashRestartPolicy();

        Assert.True(policy.TryRegister(Start));
        Assert.True(policy.TryRegister(Start.AddMinutes(10)));
        Assert.True(policy.TryRegister(Start.AddMinutes(20)));
        Assert.False(policy.TryRegister(Start.AddMinutes(30)));
        Assert.False(policy.TryRegister(Start.AddMinutes(59)));
        Assert.True(policy.TryRegister(Start.AddMinutes(60)));
    }

    [Fact]
    public void Reset_StartsCountingAgain()
    {
        var policy = new CrashRestartPolicy();
        for (int i = 0; i < CrashRestartPolicy.MaxRestarts; i++)
            policy.TryRegister(Start);

        policy.Reset();

        Assert.True(policy.TryRegister(Start));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(130, true)]
    [InlineData(143, true)]
    [InlineData(-1073741510, true)]
    [InlineData(1, false)]
    [InlineData(-1073741819, false)]
    [InlineData(null, false)]
    public void IsDeliberateExit_SeparatesQuitFromCrash(int? exitCode, bool expected) =>
        Assert.Equal(expected, CrashRestartPolicy.IsDeliberateExit(exitCode));

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public void ExitCodeReader_ReadsTheCodeOfAForeignProcess(int exitCode)
    {
        using Process process = Process.Start(new ProcessStartInfo("cmd.exe", $"/c pause & exit {exitCode}")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true
        })!;
        using var reader = new ServerExitCodeReader();
        reader.Watch(process.Id);
        Assert.Null(reader.TryGetExitCode());
        Assert.True(reader.IsStillRunning(process.Id));

        process.StandardInput.WriteLine();
        process.WaitForExit();

        Assert.Equal(exitCode, reader.TryGetExitCode(process.Id));
        Assert.False(reader.IsStillRunning(process.Id));
        Assert.Null(reader.TryGetExitCode(process.Id + 1));
        reader.Clear();
        Assert.Null(reader.TryGetExitCode());
    }
}
