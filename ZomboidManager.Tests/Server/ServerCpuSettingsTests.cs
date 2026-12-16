using System.Diagnostics;

namespace ZomboidManager.Tests;

public class ServerCpuSettingsTests
{
    [Theory]
    [InlineData("normal", ProcessPriorityClass.Normal)]
    [InlineData("aboveNormal", ProcessPriorityClass.AboveNormal)]
    [InlineData("high", ProcessPriorityClass.High)]
    [InlineData("realtime", ProcessPriorityClass.Normal)]
    public void Priority_NeverBecomesRealtime(string value, ProcessPriorityClass expected) =>
        Assert.Equal(expected, ServerCpuSettings.ToPriorityClass(value));

    [Fact]
    public void Cores_AreValidated_AndAllMeansNoLimit()
    {
        Assert.Equal([0, 3], ServerCpuSettings.NormalizeCores([3, 0, 3, -1, 4], 4));
        Assert.Empty(ServerCpuSettings.NormalizeCores([0, 1, 2, 3], 4));
        Assert.Empty(ServerCpuSettings.NormalizeCores(null, 4));
    }

    [Fact]
    public void AffinityMask_HasOneBitPerCore()
    {
        Assert.Equal(0b1001UL, ServerCpuSettings.ToAffinityMask([0, 3], 4));
        Assert.Equal(0b1111UL, ServerCpuSettings.ToAffinityMask([], 4));
        Assert.Equal(ulong.MaxValue, ServerCpuSettings.ToAffinityMask([], 64));
    }

    [Fact]
    public void Apply_ChangesARunningProcess_AndCanBeUndone()
    {
        using Process process = Process.Start(new ProcessStartInfo("ping.exe", "-n 30 127.0.0.1")
        {
            CreateNoWindow = true,
            UseShellExecute = false
        })!;
        try
        {
            ServerCpuSettings.Apply(process.Id, ServerCpuSettings.AboveNormal, [0]);
            process.Refresh();
            Assert.Equal(ProcessPriorityClass.AboveNormal, process.PriorityClass);
            Assert.Equal(1, process.ProcessorAffinity);

            ServerCpuSettings.Apply(process.Id, ServerCpuSettings.Normal, []);
            process.Refresh();
            Assert.Equal(ProcessPriorityClass.Normal, process.PriorityClass);
            Assert.Equal(
                ServerCpuSettings.ToAffinityMask([], ServerCpuSettings.CoreCount),
                unchecked((ulong)process.ProcessorAffinity));
        }
        finally
        {
            process.Kill();
        }
    }
}
