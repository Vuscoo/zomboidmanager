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
    public void CheckResult_ExposesStructuredUpdatedModsInOrder()
    {
        var store = new ModUpdateStateStore(_statePath);
        var result = new ModUpdateChecker.ModUpdateCheckResult(
            new[] { "Some Mod", "RV Military" },
            new[] { "111", "222" },
            new[] { "111", "222" },
            new Dictionary<string, long> { ["111"] = 200, ["222"] = 300 },
            store);

        Assert.Collection(result.UpdatedMods,
            mod =>
            {
                Assert.Equal("111", mod.WorkshopId);
                Assert.Equal("Some Mod", mod.Name);
            },
            mod =>
            {
                Assert.Equal("222", mod.WorkshopId);
                Assert.Equal("RV Military", mod.Name);
            });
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

    [Fact]
    public void RequiredItems_AreReadFromTheWorkshopPage()
    {
        const string html = """
            <a href="https://steamcommunity.com/sharedfiles/filedetails/?id=999">Other</a>
            <div class="requiredItemsContainer" id="RequiredItems">
              <a href="https://steamcommunity.com/workshop/filedetails/?id=111" target="_blank">
                <div class="requiredItem">One</div></a>
              <a href="https://steamcommunity.com/workshop/filedetails/?id=222" target="_blank">
                <div class="requiredItem">Two</div></a>
            </div>
            """;

        Assert.Equal(["111", "222"], ModUpdateChecker.ParseRequiredItems(html));
        Assert.Empty(ModUpdateChecker.ParseRequiredItems("<html></html>"));
    }
}
