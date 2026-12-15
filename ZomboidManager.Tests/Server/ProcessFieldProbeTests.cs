using System.Diagnostics;

namespace ZomboidManager.Tests;

public class ProcessFieldProbeTests
{
    [Fact]
    public void ProbeWmicField_ReadsNonAsciiCommandLine()
    {
        // cmd waits on its redirected stdin until the test kills it.
        using Process child = Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/d /k rem zm-probe Сервер",
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        })!;

        try
        {
            WmicFieldResult result = ServerProcessManager.ProbeWmicField(child.Id, "CommandLine");

            Assert.False(result.Failed);
            Assert.Contains("rem zm-probe Сервер", result.Value);
        }
        finally
        {
            child.Kill();
            child.WaitForExit();
        }
    }

    [Fact]
    public void ProbeWmicField_ReadsExecutablePath()
    {
        WmicFieldResult result = ServerProcessManager.ProbeWmicField(
            Environment.ProcessId,
            "ExecutablePath");

        Assert.False(result.Failed);
        Assert.Equal(Environment.ProcessPath, result.Value, ignoreCase: true);
    }

    [Fact]
    public void ProbeWmicField_MissingProcessIsNotAFailure()
    {
        WmicFieldResult result = ServerProcessManager.ProbeWmicField(int.MaxValue, "CommandLine");

        Assert.Equal(new WmicFieldResult(null, false), result);
    }
}
