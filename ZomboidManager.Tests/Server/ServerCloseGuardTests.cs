namespace ZomboidManager.Tests;

public class ServerCloseGuardTests
{
    [Theory]
    [InlineData(false, true, true, true, ServerCloseDecision.BlockMaintenance)]
    [InlineData(false, true, true, false, ServerCloseDecision.BlockMaintenance)]
    [InlineData(false, true, false, true, ServerCloseDecision.PromptServerRunning)]
    [InlineData(false, true, false, false, ServerCloseDecision.Close)]
    [InlineData(true, true, true, true, ServerCloseDecision.Close)]
    [InlineData(false, false, true, true, ServerCloseDecision.Close)]
    public void Decide_BlocksMaintenanceBeforeTheRunningServerPrompt(
        bool allowClose,
        bool userClosing,
        bool maintenanceActive,
        bool serverRunning,
        ServerCloseDecision expected)
    {
        Assert.Equal(
            expected,
            ServerCloseGuard.Decide(allowClose, userClosing, maintenanceActive, serverRunning));
    }
}
