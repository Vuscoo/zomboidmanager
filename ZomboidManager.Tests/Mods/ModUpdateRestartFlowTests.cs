namespace ZomboidManager.Tests;

public class ModUpdateRestartFlowTests
{
    [Fact]
    public async Task IsActive_IsTrueWhileTheFirstWarningRconCallIsPending()
    {
        var flow = new ModUpdateRestartFlow();
        var gate = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        Task run = flow.RunAsync(
            new ModUpdateAutoRestartConfig
            {
                Enabled = true,
                WarnMinutesBefore = 0,
                WarningMessage = "Restart in {minutes} minutes."
            },
            Array.Empty<string>(),
            countdownOverride: null,
            skipCountdown: true,
            sendRconAsync: _ => gate.Task,
            getPlayerCountAsync: () => Task.FromResult(0),
            runCleanSaveQuitStartAsync: _ => Task.CompletedTask,
            log: _ => { });

        Assert.False(run.IsCompleted);
        Assert.True(flow.IsActive);

        gate.SetException(new InvalidOperationException("test abort"));
        await run;
        Assert.False(flow.IsActive);
    }

    [Fact]
    public async Task CancelDuringPlayerCount_DoesNotStartTheServer()
    {
        var flow = new ModUpdateRestartFlow();
        bool startCalled = false;
        bool? completedSuccess = null;
        string? completedMessage = null;
        flow.Completed += (success, message, _) =>
        {
            completedSuccess = success;
            completedMessage = message;
        };

        await flow.RunAsync(
            new ModUpdateAutoRestartConfig
            {
                Enabled = true,
                WarnMinutesBefore = 0,
                WaitForEmpty = true,
                MaxWaitMinutes = 1,
                WarningMessage = "Restart in {minutes} minutes."
            },
            Array.Empty<string>(),
            countdownOverride: null,
            skipCountdown: false,
            sendRconAsync: _ => Task.FromResult("OK"),
            getPlayerCountAsync: () =>
            {
                flow.TryCancel();
                return Task.FromResult(0);
            },
            runCleanSaveQuitStartAsync: _ =>
            {
                startCalled = true;
                return Task.CompletedTask;
            },
            log: _ => { });

        Assert.False(startCalled);
        Assert.False(completedSuccess);
        Assert.Equal("Cancelled.", completedMessage);
    }

    [Fact]
    public async Task CancelDuringPlayerCountFailure_IsTreatedAsCancelled()
    {
        var flow = new ModUpdateRestartFlow();
        bool startCalled = false;
        bool? completedSuccess = null;
        string? completedMessage = null;
        flow.Completed += (success, message, _) =>
        {
            completedSuccess = success;
            completedMessage = message;
        };

        await flow.RunAsync(
            new ModUpdateAutoRestartConfig
            {
                Enabled = true,
                WarnMinutesBefore = 0,
                WaitForEmpty = true,
                MaxWaitMinutes = 1,
                WarningMessage = "Restart in {minutes} minutes."
            },
            Array.Empty<string>(),
            countdownOverride: null,
            skipCountdown: false,
            sendRconAsync: _ => Task.FromResult("OK"),
            getPlayerCountAsync: () =>
            {
                flow.TryCancel();
                return Task.FromException<int>(new InvalidOperationException("RCON error"));
            },
            runCleanSaveQuitStartAsync: _ =>
            {
                startCalled = true;
                return Task.CompletedTask;
            },
            log: _ => { });

        Assert.False(startCalled);
        Assert.False(completedSuccess);
        Assert.Equal("Cancelled.", completedMessage);
    }

    [Fact]
    public async Task CancelDuringFinalWarning_IsRejectedBeforeShutdown()
    {
        var flow = new ModUpdateRestartFlow();
        bool cancelAccepted = true;
        bool startCalled = false;
        bool? completedSuccess = null;
        flow.Completed += (success, _, _) => completedSuccess = success;

        await flow.RunAsync(
            new ModUpdateAutoRestartConfig
            {
                Enabled = true,
                WarnMinutesBefore = 0,
                WaitForEmpty = false,
                WarningMessage = "Restart in {minutes} minutes."
            },
            Array.Empty<string>(),
            countdownOverride: TimeSpan.FromMilliseconds(20),
            skipCountdown: false,
            sendRconAsync: command =>
            {
                if (command.Contains("Restarting now", StringComparison.Ordinal))
                    cancelAccepted = flow.TryCancel();
                return Task.FromResult("OK");
            },
            getPlayerCountAsync: () => Task.FromResult(0),
            runCleanSaveQuitStartAsync: ct =>
            {
                ct.ThrowIfCancellationRequested();
                startCalled = true;
                return Task.CompletedTask;
            },
            log: _ => { });

        Assert.False(cancelAccepted);
        Assert.True(startCalled);
        Assert.True(completedSuccess);
    }

    [Fact]
    public async Task LocalizedEmptyWaitAndFinalMessages_AreSentToRcon()
    {
        var flow = new ModUpdateRestartFlow();
        var commands = new List<string>();

        await flow.RunAsync(
            new ModUpdateAutoRestartConfig
            {
                Enabled = true,
                WarnMinutesBefore = 0,
                WaitForEmpty = true,
                MaxWaitMinutes = 1,
                WarningMessage = "Restart in {minutes} minutes."
            },
            Array.Empty<string>(),
            countdownOverride: null,
            skipCountdown: false,
            sendRconAsync: command =>
            {
                commands.Add(command);
                return Task.FromResult("OK");
            },
            getPlayerCountAsync: () => Task.FromResult(0),
            runCleanSaveQuitStartAsync: _ => Task.CompletedTask,
            log: _ => { },
            emptyWaitWarning: "Сервер перезапуститься, коли спорожніє.",
            restartingNow: "Перезапускаю зараз.");

        Assert.Contains(commands, command => command.Contains("коли спорожніє", StringComparison.Ordinal));
        Assert.Contains(commands, command => command.Contains("Перезапускаю зараз.", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EmptyWarning_FailsWithoutSendingRcon()
    {
        var flow = new ModUpdateRestartFlow();
        bool sent = false;
        bool startCalled = false;
        bool? completedSuccess = null;
        string? completedMessage = null;
        flow.Completed += (success, message, _) =>
        {
            completedSuccess = success;
            completedMessage = message;
        };

        await flow.RunAsync(
            new ModUpdateAutoRestartConfig
            {
                Enabled = true,
                WarnMinutesBefore = 0,
                WarningMessage = string.Empty
            },
            Array.Empty<string>(),
            countdownOverride: null,
            skipCountdown: true,
            sendRconAsync: _ =>
            {
                sent = true;
                return Task.FromResult("OK");
            },
            getPlayerCountAsync: () => Task.FromResult(0),
            runCleanSaveQuitStartAsync: _ =>
            {
                startCalled = true;
                return Task.CompletedTask;
            },
            log: _ => { });

        Assert.False(sent);
        Assert.False(startCalled);
        Assert.False(completedSuccess);
        Assert.Equal("Mod-update warning message is empty.", completedMessage);
    }
}
