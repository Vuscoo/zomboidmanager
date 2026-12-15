namespace ZomboidManager.Tests;

public class ModUpdateCheckerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _statePath;

    public ModUpdateCheckerTests()
    {
        _tempDir = Path.Combine(
            Path.GetTempPath(),
            "zm_mod_checker_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _statePath = Path.Combine(_tempDir, "mod_update_state.json");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // best-effort temp cleanup
        }
    }

    [Fact]
    public void SelfTestStatePath_IsSeparateFromProductionState()
    {
        Assert.NotEqual(ModUpdateChecker.StateFilePath, ModUpdateChecker.SelfTestStateFilePath);
        Assert.Contains("selftest", ModUpdateChecker.SelfTestStateFilePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CheckResult_CommitsOnlyToTheProvidedStore()
    {
        var store = new ModUpdateStateStore(_statePath);
        var result = new ModUpdateChecker.ModUpdateCheckResult(
            new[] { "1" },
            new[] { "1" },
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 200 },
            store);

        Assert.True(result.HasPendingUpdates());
        Assert.True(result.Commit());
        Assert.False(result.HasPendingUpdates());

        Assert.Equal(200, store.Load()["1"]);
        var freshStore = new ModUpdateStateStore(_statePath);
        Assert.Equal(200, freshStore.Load()["1"]);
    }
}
