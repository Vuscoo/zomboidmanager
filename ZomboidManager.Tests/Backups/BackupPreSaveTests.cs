namespace ZomboidManager.Tests;

public class BackupPreSaveTests
{
    private int _saves;

    private Task<BackupPreSaveResult> Run(
        bool running = true,
        bool rcon = true,
        Func<string>? respond = null,
        CancellationToken token = default) =>
        BackupPreSave.RunAsync(
            running,
            rcon,
            _ =>
            {
                _saves++;
                return Task.FromResult((respond ?? (() => "World saved"))());
            },
            TimeSpan.Zero,
            token);

    [Fact]
    public async Task RunningServer_IsSavedFirst()
    {
        BackupPreSaveResult result = await Run();

        Assert.Equal(BackupPreSaveOutcome.Saved, result.Outcome);
        Assert.False(result.MayBeOutdated);
        Assert.Equal(1, _saves);
    }

    [Fact]
    public async Task OfflineServer_NeedsNoSaveAndNoWarning()
    {
        BackupPreSaveResult result = await Run(running: false, rcon: false);

        Assert.Equal(BackupPreSaveOutcome.ServerOffline, result.Outcome);
        Assert.False(result.MayBeOutdated);
        Assert.Equal(0, _saves);
    }

    [Fact]
    public async Task MissingRcon_WarnsWithoutSending()
    {
        BackupPreSaveResult result = await Run(rcon: false);

        Assert.Equal(BackupPreSaveOutcome.RconNotConfigured, result.Outcome);
        Assert.True(result.MayBeOutdated);
        Assert.Equal(0, _saves);
    }

    [Theory]
    [InlineData("RCON error: timeout")]
    [InlineData("")]
    public async Task UnconfirmedSave_WarnsButDoesNotThrow(string response)
    {
        BackupPreSaveResult result = await Run(respond: () => response);

        Assert.Equal(BackupPreSaveOutcome.NotConfirmed, result.Outcome);
        Assert.True(result.MayBeOutdated);
        Assert.Equal(response, result.Response);
    }

    [Fact]
    public async Task FailingSave_WarnsButDoesNotThrow()
    {
        BackupPreSaveResult result = await Run(respond: () => throw new IOException("connection lost"));

        Assert.Equal(BackupPreSaveOutcome.NotConfirmed, result.Outcome);
        Assert.Equal("connection lost", result.Response);
    }

    [Fact]
    public async Task CancelDuringSave_CancelsTheBackup()
    {
        using var cts = new CancellationTokenSource();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(
            respond: () =>
            {
                cts.Cancel();
                return "World saved";
            },
            token: cts.Token));
    }
}
