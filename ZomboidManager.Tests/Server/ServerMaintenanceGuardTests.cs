namespace ZomboidManager.Tests;

public class ServerMaintenanceGuardTests
{
    [Theory]
    [InlineData(true, false, false, false)]
    [InlineData(false, true, false, false)]
    [InlineData(false, false, true, false)]
    [InlineData(false, false, false, true)]
    public void IsActive_ReportsEveryMaintenanceOperation(
        bool steamCmdUpdateInFlight,
        bool restartInProgress,
        bool userStopInProgress,
        bool modUpdateRestartActive)
    {
        Assert.True(ServerMaintenanceGuard.IsActive(
            steamCmdUpdateInFlight,
            restartInProgress,
            userStopInProgress,
            modUpdateRestartActive));
    }

    [Fact]
    public void IsActive_ReportsAWorkshopDownloadInFlight()
    {
        Assert.True(ServerMaintenanceGuard.IsActive(
            false,
            false,
            false,
            false,
            modWorkshopDownloadInFlight: true));
    }

    [Fact]
    public void IsActive_ReportsABackupRestoreInFlight()
    {
        Assert.True(ServerMaintenanceGuard.IsActive(
            false,
            false,
            false,
            false,
            backupRestoreInFlight: true));
    }

    [Fact]
    public void IsActive_IsFalseWhenNoOperationRuns()
    {
        Assert.False(ServerMaintenanceGuard.IsActive(false, false, false, false));
    }
}
