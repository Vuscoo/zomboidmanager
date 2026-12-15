namespace ZomboidManager.Tests;

public class ModUpdateStateStoreTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _statePath;

    public ModUpdateStateStoreTests()
    {
        _tempDir = Path.Combine(
            Path.GetTempPath(),
            "zm_mod_state_tests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _statePath = Path.Combine(_tempDir, "mod_update_state.json");
    }

    public void Dispose()
    {
        try
        {
            if (File.Exists(_statePath))
                File.SetAttributes(_statePath, FileAttributes.Normal);
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // best-effort temp cleanup
        }
    }

    [Fact]
    public void Commit_WhenWriteFails_KeepsExistingFileAndPreventsRepeatLoop()
    {
        var seedStore = new ModUpdateStateStore(_statePath);
        seedStore.Save(new Dictionary<string, long> { ["1"] = 100 });
        string originalJson = File.ReadAllText(_statePath);

        var failingStore = new ModUpdateStateStore(
            _statePath,
            writeAtomicOverride: (_, _) => throw new IOException("Disk full"));

        var logs = new List<string>();
        bool committed = failingStore.Commit(
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 200 },
            logs.Add);

        Assert.False(committed);
        Assert.Single(logs);
        Assert.Equal(originalJson, File.ReadAllText(_statePath));
        Assert.Equal(200, failingStore.Load()["1"]);
        Assert.False(failingStore.HasPending(
            new Dictionary<string, long> { ["1"] = 200 },
            new[] { "1" }));
        Assert.True(failingStore.HasPending(
            new Dictionary<string, long> { ["1"] = 300 },
            new[] { "1" }));
    }

    [Fact]
    public void Commit_WhenSameSaveErrorRepeats_LogsOnceAndRecoversWhenWritable()
    {
        bool failWrites = true;
        var store = new ModUpdateStateStore(
            _statePath,
            writeAtomicOverride: (path, json) =>
            {
                if (failWrites)
                    throw new IOException("Disk full");
                File.WriteAllText(path, json);
            });

        var logs = new List<string>();
        var next = new Dictionary<string, long> { ["1"] = 200 };

        Assert.False(store.Commit(new[] { "1" }, next, logs.Add));
        Assert.False(store.Commit(new[] { "1" }, next, logs.Add));
        Assert.Single(logs);

        failWrites = false;
        Assert.True(store.Commit(new[] { "1" }, next, logs.Add));

        var reloadedStore = new ModUpdateStateStore(_statePath);
        Assert.Equal(200, reloadedStore.Load()["1"]);
    }

    [Fact]
    public void Commit_WhenTargetFileIsReadOnly_UpdatesInMemoryFloorAndRecoversAfterUnlock()
    {
        var store = new ModUpdateStateStore(_statePath);
        store.Save(new Dictionary<string, long> { ["1"] = 100 });
        File.SetAttributes(_statePath, FileAttributes.ReadOnly);

        var logs = new List<string>();
        bool failed = store.Commit(
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 200 },
            logs.Add);

        Assert.False(failed);
        Assert.Single(logs);
        Assert.Equal(200, store.Load()["1"]);
        Assert.False(store.HasPending(
            new Dictionary<string, long> { ["1"] = 200 },
            new[] { "1" }));
        Assert.Empty(Directory.GetFiles(_tempDir, "*.tmp"));

        File.SetAttributes(_statePath, FileAttributes.Normal);
        bool recovered = store.Commit(
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 200 },
            logs.Add);

        Assert.True(recovered);
        var freshReader = new ModUpdateStateStore(_statePath);
        Assert.Equal(200, freshReader.Load()["1"]);
    }

    [Fact]
    public void Save_WhenWriteFails_KeepsInMemoryFloor()
    {
        var store = new ModUpdateStateStore(
            _statePath,
            writeAtomicOverride: (_, _) => throw new IOException("Disk full"));

        Assert.False(store.Commit(
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 200 }));
        Assert.Equal(200, store.Load()["1"]);

        Assert.Throws<IOException>(() =>
            store.Save(new Dictionary<string, long> { ["1"] = 150 }));

        Assert.Equal(200, store.Load()["1"]);
    }

    [Fact]
    public void Save_ReplacesDiskAndClearsInMemoryFloor()
    {
        bool failWrites = true;
        var store = new ModUpdateStateStore(
            _statePath,
            writeAtomicOverride: (path, json) =>
            {
                if (failWrites)
                    throw new IOException("Disk full");
                File.WriteAllText(path, json);
            });

        Assert.False(store.Commit(
            new[] { "1" },
            new Dictionary<string, long> { ["1"] = 200 }));
        Assert.Equal(200, store.Load()["1"]);

        failWrites = false;
        store.Save(new Dictionary<string, long> { ["1"] = 150 });
        Assert.Equal(150, store.Load()["1"]);
    }
}
