namespace ZomboidManager.Tests;

public sealed class WorldResetManagerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zm-world-reset-tests-" + Guid.NewGuid().ToString("N"));
    private string Data => Path.Combine(_root, "Zomboid");
    private string World => Path.Combine(Data, "Saves", "Multiplayer", "servertest");
    private string OtherWorld => Path.Combine(Data, "Saves", "Multiplayer", "servertest2");
    private string Ini => Path.Combine(Data, "Server", "servertest.ini");

    public WorldResetManagerTests()
    {
        Directory.CreateDirectory(Data);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch { /* best effort for temp test data */ }
    }

    private void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private static string Read(string path) => File.ReadAllText(path);

    private void Seed()
    {
        Write(Ini, "[Server]");
        Write(Path.Combine(World, "map", "chunk.bin"), "old-map");
        Write(Path.Combine(World, "chunkdata", "c.bin"), "old-chunks");
        Write(Path.Combine(World, "players.db"), "old-players");
        Write(Path.Combine(World, "players.db-wal"), "old-wal");
        Write(Path.Combine(World, "map_meta.bin"), "old-meta");
        Write(Path.Combine(Data, "Server", "servertest_SandboxVars.lua"), "sandbox");
        Write(Path.Combine(Data, "db", "servertest.db"), "account-db");
        Write(Path.Combine(OtherWorld, "map", "chunk.bin"), "other-map");
    }

    private WorldResetResult Reset(WorldResetMode mode = WorldResetMode.Full, bool running = false) =>
        WorldResetManager.Reset(Data, Ini, mode, () => running);

    private void AssertNoTempDirectories()
    {
        string multiplayer = Path.Combine(Data, "Saves", "Multiplayer");
        Assert.Empty(Directory.GetDirectories(multiplayer, ".zm-reset-*"));
        Assert.Empty(Directory.GetFiles(multiplayer, ".zm-reset-*"));
    }

    [Fact]
    public void FullReset_RemovesTheSelectedWorldAndKeepsConfigAccountsAndOtherWorlds()
    {
        Seed();

        WorldResetResult result = Reset();

        Assert.Equal(WorldResetStatus.Success, result.Status);
        Assert.True(result.Success);
        Assert.Equal(5, result.FileCount);
        Assert.False(Directory.Exists(World));
        Assert.Equal("[Server]", Read(Ini));
        Assert.Equal("sandbox", Read(Path.Combine(Data, "Server", "servertest_SandboxVars.lua")));
        Assert.Equal("account-db", Read(Path.Combine(Data, "db", "servertest.db")));
        Assert.Equal("other-map", Read(Path.Combine(OtherWorld, "map", "chunk.bin")));
        AssertNoTempDirectories();
    }

    [Fact]
    public void KeepPlayers_RemovesWorldStateButCarriesThePlayerDatabaseIntoTheFreshSave()
    {
        Seed();

        WorldResetResult result = Reset(WorldResetMode.KeepPlayers);

        Assert.Equal(WorldResetStatus.Success, result.Status);
        Assert.True(Directory.Exists(World));
        Assert.Equal("old-players", Read(Path.Combine(World, "players.db")));
        Assert.Equal("old-wal", Read(Path.Combine(World, "players.db-wal")));
        Assert.False(File.Exists(Path.Combine(World, "map", "chunk.bin")));
        Assert.False(File.Exists(Path.Combine(World, "chunkdata", "c.bin")));
        Assert.False(File.Exists(Path.Combine(World, "map_meta.bin")));
        Assert.Equal("other-map", Read(Path.Combine(OtherWorld, "map", "chunk.bin")));
        Assert.Equal("account-db", Read(Path.Combine(Data, "db", "servertest.db")));
        AssertNoTempDirectories();
    }

    [Fact]
    public void KeepPlayers_WithoutAPlayerDatabase_CreatesAnEmptyFreshWorld()
    {
        Seed();
        File.Delete(Path.Combine(World, "players.db"));
        File.Delete(Path.Combine(World, "players.db-wal"));

        WorldResetResult result = Reset(WorldResetMode.KeepPlayers);

        Assert.Equal(WorldResetStatus.Success, result.Status);
        Assert.True(Directory.Exists(World));
        Assert.Empty(Directory.GetFiles(World, "*", SearchOption.AllDirectories));
        AssertNoTempDirectories();
    }

    [Fact]
    public void Reset_RefusesWhileTheServerIsRunningAndChangesNothing()
    {
        Seed();

        WorldResetResult result = Reset(WorldResetMode.Full, running: true);

        Assert.Equal(WorldResetStatus.ServerRunning, result.Status);
        Assert.False(result.Success);
        Assert.Equal("old-map", Read(Path.Combine(World, "map", "chunk.bin")));
        Assert.Equal("old-players", Read(Path.Combine(World, "players.db")));
        AssertNoTempDirectories();
    }

    [Theory]
    [InlineData(WorldResetMode.Full)]
    [InlineData(WorldResetMode.KeepPlayers)]
    public void Reset_WhenTheOldSaveCannotBePutBack_ReportsWhereItIs(WorldResetMode mode)
    {
        Seed();
        FileStream? locked = null;
        int checks = 0;
        try
        {
            WorldResetResult result = WorldResetManager.Reset(Data, Ini, mode, () =>
            {
                if (++checks < 3)
                    return false;
                // The server came back and holds files in a new save at the same place.
                Directory.CreateDirectory(World);
                locked = new FileStream(Path.Combine(World, "locked.bin"), FileMode.Create, FileAccess.Write, FileShare.None);
                return true;
            });

            Assert.Equal(WorldResetStatus.RollbackFailed, result.Status);
            Assert.Equal("old-map", Read(Path.Combine(result.LeftoverPath!, "map", "chunk.bin")));
            Assert.Equal("old-players", Read(Path.Combine(result.LeftoverPath!, "players.db")));
        }
        finally
        {
            locked?.Dispose();
        }
    }

    [Fact]
    public void Reset_MissingWorld_ReturnsNotFoundAndCreatesNothing()
    {
        Seed();
        Directory.Delete(World, recursive: true);

        WorldResetResult result = Reset();

        Assert.Equal(WorldResetStatus.WorldNotFound, result.Status);
        Assert.False(Directory.Exists(World));
        Assert.Equal("other-map", Read(Path.Combine(OtherWorld, "map", "chunk.bin")));
        AssertNoTempDirectories();
    }

    [Fact]
    public void Reset_WithoutALoadedIni_ReturnsInvalidWorldNameAndChangesNothing()
    {
        Seed();

        WorldResetResult result = WorldResetManager.Reset(Data, null, WorldResetMode.Full, () => false);

        Assert.Equal(WorldResetStatus.InvalidWorldName, result.Status);
        Assert.Equal("old-map", Read(Path.Combine(World, "map", "chunk.bin")));
        AssertNoTempDirectories();
    }

    [Fact]
    public void GetInfo_ReportsTheWorldFolderAndPlayerDatabase()
    {
        Seed();

        WorldResetInfo info = WorldResetManager.GetInfo(Data, Ini);

        Assert.True(info.Configured);
        Assert.True(info.WorldExists);
        Assert.Equal("servertest", info.WorldName);
        Assert.Equal(Path.GetFullPath(World), info.WorldPath);
        Assert.Equal(5, info.FileCount);
        Assert.True(info.HasPlayersDb);
        Assert.True(info.Bytes > 0);

        WorldResetInfo missing = WorldResetManager.GetInfo(Path.Combine(_root, "missing"), Ini);
        Assert.False(missing.WorldExists);
    }

    [Theory]
    [InlineData(@"C:\Zomboid\Server\servertest.ini", "servertest")]
    [InlineData(@"C:\Zomboid\Server\My World.ini", "My World")]
    public void TryGetWorldName_UsesTheIniBaseName(string iniPath, string expected)
    {
        Assert.Equal(expected, WorldResetManager.TryGetWorldName(iniPath));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(@"C:\Zomboid\Server\.ini")]
    public void TryGetWorldName_RejectsMissingNames(string? iniPath)
    {
        Assert.Null(WorldResetManager.TryGetWorldName(iniPath));
    }
}
