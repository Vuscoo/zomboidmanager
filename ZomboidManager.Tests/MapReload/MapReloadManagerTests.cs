using Microsoft.Data.Sqlite;

namespace ZomboidManager.Tests;

public sealed class MapReloadManagerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zm-map-reload-tests-" + Guid.NewGuid().ToString("N"));
    private string World => Path.Combine(_root, "Zomboid", "Saves", "Multiplayer", "servertest");
    private string Trash => Path.Combine(_root, "Zomboid", "Saves", "MapReloadTrash", "test");

    public MapReloadManagerTests() => Directory.CreateDirectory(World);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch { /* ignore temp cleanup */ }
    }

    private void Write(string relative, string content = "x")
    {
        string path = Path.Combine(World, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private void Seed()
    {
        // Chunk 100,200 and 101,200 are in cell (3,6); chunk 110,210 is also in cell (3,6).
        Write(@"map\100\200.bin", "a");
        Write(@"map\100\201.bin", "b");
        Write(@"map\101\200.bin", "c");
        Write(@"map\110\210.bin", "d");
        Write(@"map\64\64.bin", "other-cell");
        Write(@"isoregiondata\datachunk_100_200.bin", "i1");
        Write(@"isoregiondata\datachunk_101_200.bin", "i2");
        Write(@"isoregiondata\datachunk_64_64.bin", "i3");
        Write(@"chunkdata\chunkdata_3_6.bin", "cd");
        Write(@"zpop\zpop_3_6.bin", "zp");
        Write(@"zpop\zpop_virtual.bin", "virtual");
        Write(@"apop\apop_3_6.bin", "ap");
        Write(@"chunkdata\chunkdata_2_2.bin", "cd2");
        WriteVehicles();
    }

    private void WriteVehicles()
    {
        string db = Path.Combine(World, "vehicles.db");
        using var conn = new SqliteConnection($"Data Source={db}");
        conn.Open();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText =
                """
                CREATE TABLE vehicles (
                  id INTEGER PRIMARY KEY NOT NULL, wx INTEGER, wy INTEGER, x FLOAT, y FLOAT,
                  inMeta BOOLEAN NULL DEFAULT FALSE, worldversion INTEGER, data BLOB);
                INSERT INTO vehicles (id, wx, wy, x, y) VALUES
                  (1, 100, 200, 800, 1600),
                  (2, 101, 200, 808, 1600),
                  (3, 64, 64, 512, 512),
                  (4, 110, 210, 880, 1680);
                """;
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();
    }

    [Fact]
    public void GetInfo_ReportsSavedChunksByCellFromMapIsoAndVehicles()
    {
        Seed();
        using (var conn = new SqliteConnection($"Data Source={Path.Combine(World, "vehicles.db")}"))
        {
            conn.Open();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO vehicles (id, wx, wy, x, y) VALUES (5, 70, 71, 560, 568);";
            cmd.ExecuteNonQuery();
        }
        SqliteConnection.ClearAllPools();

        var config = new AppConfig { LastIniFilePath = Path.Combine(_root, "Zomboid", "Server", "servertest.ini") };
        MapReloadInfo info = MapReloadManager.GetInfo(config, Path.Combine(_root, "Zomboid"), config.LastIniFilePath);

        Assert.True(info.WorldExists);
        Assert.Equal(new[] { "2,2", "3,6" }, info.SavedChunksByCell.Keys.OrderBy(key => key, StringComparer.Ordinal).ToArray());
        // Cell (2,2): map chunk 64,64 -> index 0; vehicle-only chunk 70,71 -> index 199.
        Assert.Equal(new[] { 0, 199 }, info.SavedChunksByCell["2,2"]);
        // Cell (3,6): map/iso/vehicle chunks 100,200; 100,201; 101,200; 110,210.
        Assert.Equal(new[] { 136, 137, 168, 466 }, info.SavedChunksByCell["3,6"]);
    }

    [Fact]
    public void SelectedWholeCell_IncludesCellPopulationFiles()
    {
        Seed();
        var cells = new HashSet<(int, int)> { (3, 6) };

        MapReloadPlan plan = MapReloadManager.BuildPlan(
            World, MapReloadMode.Selected, cells, new HashSet<(int, int)>());

        Assert.Equal(4, plan.ChunkFiles.Count);
        Assert.Contains(@"map\100\200.bin", plan.ChunkFiles);
        Assert.Contains(@"map\110\210.bin", plan.ChunkFiles);
        Assert.DoesNotContain(@"map\64\64.bin", plan.ChunkFiles);
        Assert.Equal(2, plan.IsoRegionFiles.Count);
        Assert.Equal(3, plan.CellFiles.Count);
        Assert.Contains(@"chunkdata\chunkdata_3_6.bin", plan.CellFiles);
        Assert.Contains(@"zpop\zpop_3_6.bin", plan.CellFiles);
        Assert.Contains(@"apop\apop_3_6.bin", plan.CellFiles);
        Assert.DoesNotContain(@"zpop\zpop_virtual.bin", plan.CellFiles);
        Assert.DoesNotContain(@"chunkdata\chunkdata_2_2.bin", plan.CellFiles);
        Assert.Equal(new long[] { 1, 2, 4 }, plan.VehicleIds.OrderBy(id => id).ToArray());
    }

    [Fact]
    public void SelectedSingleChunk_ResetsOnlyThatChunkAndLeavesCellPopulation()
    {
        Seed();
        var chunks = new HashSet<(int, int)> { (100, 200) };

        MapReloadPlan plan = MapReloadManager.BuildPlan(
            World, MapReloadMode.Selected, new HashSet<(int, int)>(), chunks);

        Assert.Equal(new[] { @"map\100\200.bin" }, plan.ChunkFiles.ToArray());
        Assert.Equal(new[] { @"isoregiondata\datachunk_100_200.bin" }, plan.IsoRegionFiles.ToArray());
        Assert.Empty(plan.CellFiles);
        Assert.Equal(new long[] { 1 }, plan.VehicleIds.ToArray());
    }

    [Fact]
    public void ExceptSelected_ReloadsEverythingNotExcluded()
    {
        Seed();
        var excludedChunks = new HashSet<(int, int)> { (100, 200) };

        MapReloadPlan plan = MapReloadManager.BuildPlan(
            World, MapReloadMode.ExceptSelected, new HashSet<(int, int)>(), excludedChunks);

        Assert.DoesNotContain(@"map\100\200.bin", plan.ChunkFiles);
        Assert.Contains(@"map\100\201.bin", plan.ChunkFiles);
        Assert.Contains(@"map\64\64.bin", plan.ChunkFiles);
        Assert.DoesNotContain(@"isoregiondata\datachunk_100_200.bin", plan.IsoRegionFiles);
        Assert.Contains(@"isoregiondata\datachunk_64_64.bin", plan.IsoRegionFiles);
        // Cell (3,6) has an excluded chunk, so its cell-level files stay; cell (2,2) has none excluded.
        Assert.DoesNotContain(@"chunkdata\chunkdata_3_6.bin", plan.CellFiles);
        Assert.Contains(@"chunkdata\chunkdata_2_2.bin", plan.CellFiles);
        // The count describes what is reset, not what was selected to be kept.
        Assert.Equal(
            plan.ChunkFiles.Select(file => file.Split('\\'))
                .Select(parts => (int.Parse(parts[1]) / 32, int.Parse(Path.GetFileNameWithoutExtension(parts[2])) / 32))
                .Union([(2, 2)]).Distinct().Count(),
            plan.CellsAffected);
        Assert.Equal(new long[] { 2, 3, 4 }, plan.VehicleIds.OrderBy(id => id).ToArray());
    }

    [Fact]
    public void DeleteVehicles_RemovesOnlyThePlannedRows()
    {
        Seed();
        var chunks = new HashSet<(int, int)> { (100, 200) };
        MapReloadPlan plan = MapReloadManager.BuildPlan(
            World, MapReloadMode.Selected, new HashSet<(int, int)>(), chunks);

        (bool Success, int Deleted, string Error) result = MapReloadManager.DeleteVehicles(World, plan.VehicleIds);

        Assert.True(result.Success, result.Error);
        Assert.Equal(1, result.Deleted);
        using var conn = new SqliteConnection($"Data Source={Path.Combine(World, "vehicles.db")};Mode=ReadOnly");
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id FROM vehicles ORDER BY id";
        var ids = new List<long>();
        using SqliteDataReader reader = cmd.ExecuteReader();
        while (reader.Read()) ids.Add(reader.GetInt64(0));
        Assert.Equal(new long[] { 2, 3, 4 }, ids.ToArray());
    }

    [Fact]
    public void MoveToTrash_ThenRestore_PutsFilesBackAndDeletesQuarantine()
    {
        Seed();
        var cells = new HashSet<(int, int)> { (3, 6) };
        MapReloadPlan plan = MapReloadManager.BuildPlan(World, MapReloadMode.Selected, cells, new HashSet<(int, int)>());

        MapReloadMoveResult move = MapReloadManager.MoveToTrash(World, plan.AllFiles, Trash);

        Assert.True(move.Success);
        Assert.Equal(plan.TotalFiles, move.FilesMoved);
        Assert.False(File.Exists(Path.Combine(World, @"map\100\200.bin")));
        Assert.True(File.Exists(Path.Combine(World, @"map\64\64.bin")));
        Assert.True(File.Exists(Path.Combine(Trash, @"map\100\200.bin")));

        Assert.True(MapReloadManager.RestoreFromTrash(Trash, World, out string error));
        Assert.Equal("", error);
        Assert.Equal("a", File.ReadAllText(Path.Combine(World, @"map\100\200.bin")));
        Assert.Equal("cd", File.ReadAllText(Path.Combine(World, @"chunkdata\chunkdata_3_6.bin")));
        Assert.False(Directory.Exists(Trash));
        Assert.False(Directory.Exists(Path.GetDirectoryName(Trash)));
    }

    [Fact]
    public void DeleteTrash_KeepsTheParentWhileAnotherQuarantineIsLeft()
    {
        string other = Path.Combine(Path.GetDirectoryName(Trash)!, "other");
        Directory.CreateDirectory(Trash);
        Directory.CreateDirectory(other);

        MapReloadManager.DeleteTrash(Trash);

        Assert.False(Directory.Exists(Trash));
        Assert.True(Directory.Exists(other));
    }
}
