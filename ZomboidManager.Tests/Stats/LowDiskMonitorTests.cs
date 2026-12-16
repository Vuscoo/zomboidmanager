namespace ZomboidManager.Tests;

public class LowDiskMonitorTests
{
    private const long Gb = 1024L * 1024 * 1024;
    private readonly Dictionary<string, long?> _free = new(StringComparer.OrdinalIgnoreCase);

    private LowDiskMonitor Create() => new(root => _free.GetValueOrDefault(root));

    [Fact]
    public void Check_ReportsEachLowDriveOnce_AndSkipsUnreadablePaths()
    {
        _free[@"C:\"] = 5 * Gb;
        _free[@"D:\"] = 50 * Gb;

        var (low, newlyLow) = Create().Check([@"C:\Server", @"c:\Zomboid", @"D:\Backups", @"E:\gone", "", null], 10);

        Assert.Equal(@"C:\", Assert.Single(low).Root);
        Assert.Single(newlyLow);
    }

    [Fact]
    public void Check_WarnsAgainOnlyAfterRealRecovery()
    {
        LowDiskMonitor monitor = Create();
        int NewWarnings(double freeGb)
        {
            _free[@"C:\"] = (long)(freeGb * Gb);
            return monitor.Check([@"C:\Server"], 10).NewlyLow.Count;
        }

        Assert.Equal(1, NewWarnings(9.9));
        Assert.Equal(0, NewWarnings(10.5));
        Assert.Equal(0, NewWarnings(9.9));
        Assert.Equal(0, NewWarnings(12));
        Assert.Equal(1, NewWarnings(9.9));
    }

    [Fact]
    public void Check_LimitZeroTurnsItOff()
    {
        _free[@"C:\"] = 0;
        Assert.Empty(Create().Check([@"C:\Server"], 0).Low);
    }
}
