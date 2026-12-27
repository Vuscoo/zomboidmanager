using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace ZomboidManager;

public enum MapReloadMode
{
    Selected,
    ExceptSelected
}

public sealed class MapReloadSource
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public string MapFolder { get; init; } = "";
    public string Kind { get; init; } = "base";
    public string ModName { get; init; } = "";
    public string? WorkshopId { get; init; }
    public string FolderPath { get; init; } = "";
    public bool ZoneOnly { get; init; }
    public int CellCount { get; init; }
    public int MinCellX { get; init; }
    public int MaxCellX { get; init; }
    public int MinCellY { get; init; }
    public int MaxCellY { get; init; }
    public int OverlapWithBase { get; init; }
    public IReadOnlyList<(int X, int Y)> Cells { get; init; } = Array.Empty<(int, int)>();
    public IReadOnlyList<string> ConflictsWith { get; init; } = Array.Empty<string>();
}

public sealed class MapReloadPlan
{
    public List<string> ChunkFiles { get; } = new();
    public List<string> IsoRegionFiles { get; } = new();
    public List<string> CellFiles { get; } = new();
    public List<long> VehicleIds { get; } = new();
    public long ChunkBytes { get; set; }
    public long IsoRegionBytes { get; set; }
    public long CellBytes { get; set; }
    public int WholeCells { get; set; }
    public int PartialChunks { get; set; }
    public int CellsAffected { get; set; }
    public int VehicleCount => VehicleIds.Count;
    public int TotalFiles => ChunkFiles.Count + IsoRegionFiles.Count + CellFiles.Count;
    public long TotalBytes => ChunkBytes + IsoRegionBytes + CellBytes;
    public IEnumerable<string> AllFiles => ChunkFiles.Concat(IsoRegionFiles).Concat(CellFiles);
}

public sealed class MapReloadInfo
{
    public bool Configured { get; init; }
    public string WorldName { get; init; } = "";
    public string WorldPath { get; init; } = "";
    public bool WorldExists { get; init; }
    public int SavedChunks { get; init; }
    public int SavedChunkData { get; init; }
    public IReadOnlyDictionary<string, int[]> SavedChunksByCell { get; init; } = new Dictionary<string, int[]>();
    public IReadOnlyList<MapReloadSource> Sources { get; init; } = Array.Empty<MapReloadSource>();
    public IReadOnlyList<string> Conflicts { get; init; } = Array.Empty<string>();
    public int MinCellX { get; init; }
    public int MaxCellX { get; init; }
    public int MinCellY { get; init; }
    public int MaxCellY { get; init; }
    public string? BackgroundUrl { get; init; }
    public int? BaseImageMinCellX { get; init; }
    public int? BaseImageMaxCellX { get; init; }
    public int? BaseImageMinCellY { get; init; }
    public int? BaseImageMaxCellY { get; init; }
}

public sealed class MapReloadMoveResult
{
    public bool Success { get; init; }
    public string Error { get; init; } = "";
    public string TrashPath { get; init; } = "";
    public int FilesMoved { get; init; }
}

/// <summary>
/// Chunk-level selective map regeneration for Build 42 saves.
/// Saved chunks live at map/&lt;chunkX&gt;/&lt;chunkY&gt;.bin (8x8 tiles) with matching
/// isoregiondata/datachunk_&lt;chunkX&gt;_&lt;chunkY&gt;.bin. Cell-level population/metadata files
/// (chunkdata, zpop, apop) cover 256x256 tiles (32x32 chunks) and are reset only when a whole
/// cell is selected. Files are moved to a quarantine folder, never deleted in place.
/// </summary>
public static class MapReloadManager
{
    public const int ChunksPerCell = 32;
    private static readonly Regex ChunkDataName = new(@"^datachunk_(\d+)_(\d+)\.bin$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex CellFileName = new(@"^(?:chunkdata|zpop|apop)_(\d+)_(\d+)\.bin$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly object BackgroundGate = new();

    public static bool TryParseCellKey(string? value, out (int X, int Y) cell) =>
        TryParsePair(value, out cell, max: 100000);

    public static bool TryParseChunkKey(string? value, out (int X, int Y) chunk) =>
        TryParsePair(value, out chunk, max: 100000);

    private static bool TryParsePair(string? value, out (int X, int Y) pair, int max)
    {
        pair = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        string[] parts = value.Trim().Split(',');
        if (parts.Length != 2
            || !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out int x)
            || !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int y)
            || x < 0 || y < 0 || x > max || y > max)
            return false;
        pair = (x, y);
        return true;
    }

    public static string CellKey(int x, int y) => $"{x},{y}";
    public static string ChunkKey(int x, int y) => $"{x},{y}";

    public static MapReloadPlan BuildPlan(
        string worldPath,
        MapReloadMode mode,
        IReadOnlySet<(int X, int Y)> wholeCells,
        IReadOnlySet<(int X, int Y)> partialChunks)
    {
        var plan = new MapReloadPlan
        {
            WholeCells = wholeCells.Count,
            PartialChunks = partialChunks.Count
        };
        if (!Directory.Exists(worldPath))
            return plan;

        var partialCells = new HashSet<(int X, int Y)>();
        var affectedCells = new HashSet<(int X, int Y)>();
        foreach ((int cx, int cy) in partialChunks)
        {
            partialCells.Add((cx / ChunksPerCell, cy / ChunksPerCell));
        }

        bool TargetChunk(int cx, int cy)
        {
            bool selected = wholeCells.Contains((cx / ChunksPerCell, cy / ChunksPerCell))
                || partialChunks.Contains((cx, cy));
            return mode == MapReloadMode.Selected ? selected : !selected;
        }

        bool TargetCell((int X, int Y) cell)
        {
            if (mode == MapReloadMode.Selected)
                return wholeCells.Contains(cell);
            // In "everything except selected" mode, a cell-level population file is reset only
            // when no chunk of that cell is excluded.
            return !wholeCells.Contains(cell) && !partialCells.Contains(cell);
        }

        string mapDir = Path.Combine(worldPath, "map");
        if (Directory.Exists(mapDir))
        {
            foreach (string xDir in Directory.EnumerateDirectories(mapDir))
            {
                if (!int.TryParse(Path.GetFileName(xDir), NumberStyles.None, CultureInfo.InvariantCulture, out int cx))
                    continue;
                foreach (string file in Directory.EnumerateFiles(xDir, "*.bin"))
                {
                    if (!int.TryParse(Path.GetFileNameWithoutExtension(file), NumberStyles.None, CultureInfo.InvariantCulture, out int cy))
                        continue;
                    if (!TargetChunk(cx, cy))
                        continue;
                    string rel = Path.GetRelativePath(worldPath, file);
                    plan.ChunkFiles.Add(rel);
                    affectedCells.Add((cx / ChunksPerCell, cy / ChunksPerCell));
                    plan.ChunkBytes += SafeLength(file);
                }
            }
        }

        string isoDir = Path.Combine(worldPath, "isoregiondata");
        if (Directory.Exists(isoDir))
        {
            foreach (string file in Directory.EnumerateFiles(isoDir, "datachunk_*.bin"))
            {
                Match match = ChunkDataName.Match(Path.GetFileName(file));
                if (!match.Success)
                    continue;
                int cx = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                int cy = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                if (!TargetChunk(cx, cy))
                    continue;
                plan.IsoRegionFiles.Add(Path.GetRelativePath(worldPath, file));
                affectedCells.Add((cx / ChunksPerCell, cy / ChunksPerCell));
                plan.IsoRegionBytes += SafeLength(file);
            }
        }

        foreach (string folder in new[] { "chunkdata", "zpop", "apop" })
        {
            string dir = Path.Combine(worldPath, folder);
            if (!Directory.Exists(dir))
                continue;
            foreach (string file in Directory.EnumerateFiles(dir, "*.bin"))
            {
                Match match = CellFileName.Match(Path.GetFileName(file));
                if (!match.Success)
                    continue;
                var cell = (int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture),
                    int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture));
                if (string.Equals(folder, "zpop", StringComparison.OrdinalIgnoreCase)
                    && !Path.GetFileName(file).StartsWith("zpop_", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!TargetCell(cell))
                    continue;
                plan.CellFiles.Add(Path.GetRelativePath(worldPath, file));
                affectedCells.Add(cell);
                plan.CellBytes += SafeLength(file);
            }
        }

        plan.CellsAffected = affectedCells.Count;

        // Vehicles are stored in vehicles.db with wx/wy as chunk coordinates. Removing the matching
        // rows lets the regenerated chunks spawn fresh vehicles instead of leaving old cars behind.
        string vehiclesDb = Path.Combine(worldPath, "vehicles.db");
        if (File.Exists(vehiclesDb))
        {
            try
            {
                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = vehiclesDb,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ToString());
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT id, wx, wy FROM vehicles";
                using SqliteDataReader reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (reader.IsDBNull(1) || reader.IsDBNull(2))
                        continue;
                    int wx = Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture);
                    int wy = Convert.ToInt32(reader.GetValue(2), CultureInfo.InvariantCulture);
                    if (TargetChunk(wx, wy))
                        plan.VehicleIds.Add(reader.GetInt64(0));
                }
            }
            catch
            {
                // Missing/old schema: map files alone can still be regenerated.
            }
        }

        return plan;
    }

    /// <summary>Deletes the planned vehicle rows atomically. The caller holds a full backup.</summary>
    public static (bool Success, int Deleted, string Error) DeleteVehicles(string worldPath, IReadOnlyCollection<long> ids)
    {
        if (ids.Count == 0)
            return (true, 0, "");
        string vehiclesDb = Path.Combine(worldPath, "vehicles.db");
        if (!File.Exists(vehiclesDb))
            return (true, 0, "");
        try
        {
            using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = vehiclesDb,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false
            }.ToString());
            conn.Open();
            using SqliteTransaction tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "DELETE FROM vehicles WHERE id = $id";
            SqliteParameter p = cmd.Parameters.Add("$id", SqliteType.Integer);
            int deleted = 0;
            foreach (long id in ids)
            {
                p.Value = id;
                deleted += cmd.ExecuteNonQuery();
            }
            tx.Commit();
            return (true, deleted, "");
        }
        catch (Exception ex)
        {
            return (false, 0, ex.Message);
        }
    }

    public static MapReloadInfo GetInfo(AppConfig config, string? dataPath, string? iniPath)
    {
        string worldName = WorldResetManager.TryGetWorldName(iniPath) ?? string.Empty;
        string worldPath = WorldResetManager.ResolveWorldPath(dataPath, worldName) ?? string.Empty;
        bool exists = worldPath.Length > 0 && Directory.Exists(worldPath);
        if (!exists)
        {
            return new MapReloadInfo
            {
                Configured = worldName.Length > 0 && worldPath.Length > 0,
                WorldName = worldName,
                WorldPath = worldPath,
                WorldExists = false
            };
        }

        List<MapReloadSource> sources = ScanMapSources(config);
        var baseCellSet = new HashSet<(int X, int Y)>();
        foreach (MapReloadSource baseSource in sources.Where(s => s.Kind == "base"))
            foreach ((int X, int Y) cell in baseSource.Cells)
                baseCellSet.Add(cell);

        var claimed = new Dictionary<(int X, int Y), string>();
        var conflicts = new List<string>();
        var conflictNames = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var sourceInfos = new List<(MapReloadSource Source, int OverlapWithBase)>();

        void AddConflictName(string sourceName, string otherName)
        {
            if (!conflictNames.TryGetValue(sourceName, out HashSet<string>? names))
            {
                names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                conflictNames[sourceName] = names;
            }
            names.Add(otherName);
        }

        foreach (MapReloadSource source in sources)
        {
            int overlapWithBase = source.Kind == "mod" && source.Cells.Count > 0
                ? source.Cells.Count(c => baseCellSet.Contains(c))
                : 0;
            if (source.Kind == "mod" && source.Cells.Count > 0)
            {
                foreach ((int X, int Y) cell in source.Cells)
                {
                    if (claimed.TryGetValue(cell, out string? other) && !string.Equals(other, source.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        AddConflictName(source.Name, other);
                        AddConflictName(other, source.Name);
                        string cellKey = $"{cell.X}_{cell.Y}";
                        string msg = $"{source.Name} <> {other} at cell {cellKey}";
                        if (!conflicts.Contains(msg))
                            conflicts.Add(msg);
                    }
                    else
                    {
                        claimed[cell] = source.Name;
                    }
                }
            }

            sourceInfos.Add((source, overlapWithBase));
        }

        List<MapReloadSource> finalSources = sourceInfos.Select(item =>
        {
            MapReloadSource source = item.Source;
            return new MapReloadSource
            {
                Id = source.Id,
                Name = source.Name,
                MapFolder = source.MapFolder,
                Kind = source.Kind,
                ModName = source.ModName,
                WorkshopId = source.WorkshopId,
                FolderPath = source.FolderPath,
                ZoneOnly = source.ZoneOnly,
                CellCount = source.CellCount,
                MinCellX = source.MinCellX,
                MaxCellX = source.MaxCellX,
                MinCellY = source.MinCellY,
                MaxCellY = source.MaxCellY,
                OverlapWithBase = item.OverlapWithBase,
                Cells = source.Cells,
                ConflictsWith = conflictNames.TryGetValue(source.Name, out HashSet<string>? names)
                    ? names.ToList()
                    : Array.Empty<string>()
            };
        }).ToList();

        var terrain = finalSources.Where(s => s.CellCount > 0).ToList();
        int minX = terrain.Count > 0 ? terrain.Min(s => s.MinCellX) : 0;
        int maxX = terrain.Count > 0 ? terrain.Max(s => s.MaxCellX) : 0;
        int minY = terrain.Count > 0 ? terrain.Min(s => s.MinCellY) : 0;
        int maxY = terrain.Count > 0 ? terrain.Max(s => s.MaxCellY) : 0;

        int savedChunks = 0;
        string mapDir = Path.Combine(worldPath, "map");
        if (Directory.Exists(mapDir))
            savedChunks = Directory.EnumerateFiles(mapDir, "*.bin", SearchOption.AllDirectories).Count();
        int savedChunkData = 0;
        string chunkDataDir = Path.Combine(worldPath, "chunkdata");
        if (Directory.Exists(chunkDataDir))
            savedChunkData = Directory.EnumerateFiles(chunkDataDir, "*.bin").Count();
        Dictionary<string, int[]> savedChunksByCell = CollectSavedChunksByCell(worldPath);

        MapReloadSource? imageBase = terrain.FirstOrDefault(s =>
            s.Kind == "base" && string.Equals(s.MapFolder, "Muldraugh, KY", StringComparison.OrdinalIgnoreCase))
            ?? terrain.FirstOrDefault(s => s.Kind == "base");
        string? bg = imageBase is null ? null : GetBaseBackgroundUrl(imageBase.FolderPath);

        return new MapReloadInfo
        {
            Configured = true,
            WorldName = worldName,
            WorldPath = worldPath,
            WorldExists = true,
            SavedChunks = savedChunks,
            SavedChunkData = savedChunkData,
            SavedChunksByCell = savedChunksByCell,
            Sources = finalSources,
            Conflicts = conflicts,
            MinCellX = minX,
            MaxCellX = maxX,
            MinCellY = minY,
            MaxCellY = maxY,
            BackgroundUrl = bg,
            BaseImageMinCellX = imageBase?.MinCellX,
            BaseImageMaxCellX = imageBase?.MaxCellX,
            BaseImageMinCellY = imageBase?.MinCellY,
            BaseImageMaxCellY = imageBase?.MaxCellY
        };
    }

    /// <summary>
    /// Returns saved chunk positions grouped by cell, encoded as 32x32 local indexes
    /// (localX * 32 + localY). A chunk counts as saved when it has terrain data, isoregion
    /// data, or a row in vehicles.db.
    /// </summary>
    private static Dictionary<string, int[]> CollectSavedChunksByCell(string worldPath)
    {
        var coords = new HashSet<(int X, int Y)>();

        string mapDir = Path.Combine(worldPath, "map");
        if (Directory.Exists(mapDir))
        {
            try
            {
                foreach (string xDir in Directory.EnumerateDirectories(mapDir))
                {
                    if (!int.TryParse(Path.GetFileName(xDir), NumberStyles.None, CultureInfo.InvariantCulture, out int cx))
                        continue;
                    foreach (string file in Directory.EnumerateFiles(xDir, "*.bin"))
                    {
                        if (int.TryParse(Path.GetFileNameWithoutExtension(file), NumberStyles.None, CultureInfo.InvariantCulture, out int cy))
                            coords.Add((cx, cy));
                    }
                }
            }
            catch
            {
                // Best effort: a partially readable save still shows what can be scanned.
            }
        }

        string isoDir = Path.Combine(worldPath, "isoregiondata");
        if (Directory.Exists(isoDir))
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(isoDir, "datachunk_*.bin"))
                {
                    Match match = ChunkDataName.Match(Path.GetFileName(file));
                    if (match.Success
                        && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int cx)
                        && int.TryParse(match.Groups[2].Value, NumberStyles.None, CultureInfo.InvariantCulture, out int cy))
                        coords.Add((cx, cy));
                }
            }
            catch
            {
                // Best effort.
            }
        }

        string vehiclesDb = Path.Combine(worldPath, "vehicles.db");
        if (File.Exists(vehiclesDb))
        {
            try
            {
                using var conn = new SqliteConnection(new SqliteConnectionStringBuilder
                {
                    DataSource = vehiclesDb,
                    Mode = SqliteOpenMode.ReadOnly,
                    Pooling = false
                }.ToString());
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT wx, wy FROM vehicles";
                using SqliteDataReader reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    if (reader.IsDBNull(0) || reader.IsDBNull(1))
                        continue;
                    coords.Add((
                        Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture),
                        Convert.ToInt32(reader.GetValue(1), CultureInfo.InvariantCulture)));
                }
            }
            catch
            {
                // Missing/old schema or busy DB: terrain/isoregion files still mark saved chunks.
            }
        }

        var byCell = new Dictionary<string, SortedSet<int>>(StringComparer.Ordinal);
        foreach ((int cx, int cy) in coords)
        {
            int cellX = FloorDiv(cx, ChunksPerCell);
            int cellY = FloorDiv(cy, ChunksPerCell);
            int localX = cx - cellX * ChunksPerCell;
            int localY = cy - cellY * ChunksPerCell;
            string key = $"{cellX},{cellY}";
            if (!byCell.TryGetValue(key, out SortedSet<int>? indexes))
            {
                indexes = new SortedSet<int>();
                byCell[key] = indexes;
            }
            indexes.Add(localX * ChunksPerCell + localY);
        }

        return byCell.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray(), StringComparer.Ordinal);
    }

    private static int FloorDiv(int value, int divisor) =>
        value >= 0 ? value / divisor : (value - divisor + 1) / divisor;

    private static List<MapReloadSource> ScanMapSources(AppConfig config)
    {
        var sources = new List<MapReloadSource>();
        var seenMapDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        string install = config.ServerPath ?? string.Empty;
        string baseMaps = Path.Combine(install, "media", "maps");
        if (Directory.Exists(baseMaps))
        {
            foreach (string mapDir in Directory.EnumerateDirectories(baseMaps))
            {
                MapReloadSource? source = ReadMapFolder(mapDir, "base", "", null);
                if (source is not null && seenMapDirs.Add(Path.GetFullPath(mapDir)))
                    sources.Add(source);
            }
        }

        HashSet<string> enabledModIds = new(StringComparer.OrdinalIgnoreCase);
        try
        {
            string? ini = config.LastIniFilePath;
            if (!string.IsNullOrWhiteSpace(ini) && File.Exists(ini))
                enabledModIds = new HashSet<string>(
                    IniManager.ParseModLists(IniManager.ReadIni(ini)).ModIds,
                    StringComparer.OrdinalIgnoreCase);
        }
        catch
        {
            // No readable INI: still show base map placement.
        }

        if (enabledModIds.Count > 0)
        {
            ModWorkshopScanResult scan;
            try { scan = ModWorkshopScanner.Scan(config); }
            catch { scan = new ModWorkshopScanResult(Array.Empty<ModWorkshopCandidate>()); }

            foreach (ModWorkshopCandidate candidate in scan.All)
            {
                if (!enabledModIds.Contains(candidate.ModId))
                    continue;
                if (candidate.Source != ModMetadataSource.WorkshopContent
                    && candidate.Source != ModMetadataSource.LocalMod
                    && candidate.Source != ModMetadataSource.LocalWorkshopTxt)
                    continue;
                string sourcePath = candidate.SourcePath;
                if (string.IsNullOrWhiteSpace(sourcePath))
                    continue;
                string? modRoot = File.Exists(sourcePath)
                    ? Path.GetDirectoryName(sourcePath)
                    : (Directory.Exists(sourcePath) ? sourcePath : null);
                if (string.IsNullOrWhiteSpace(modRoot) || !Directory.Exists(modRoot))
                    continue;

                foreach (string mapsDir in FindMapsDirs(modRoot))
                {
                    foreach (string mapDir in Directory.EnumerateDirectories(mapsDir))
                    {
                        string full = Path.GetFullPath(mapDir);
                        if (!seenMapDirs.Add(full))
                            continue;
                        MapReloadSource? source = ReadMapFolder(
                            full,
                            "mod",
                            candidate.DisplayName,
                            candidate.WorkshopId);
                        if (source is not null)
                            sources.Add(source);
                    }
                }
            }
        }

        return sources;
    }

    private static List<string> FindMapsDirs(string modRoot)
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string dir in Directory.EnumerateDirectories(modRoot, "*", SearchOption.AllDirectories))
            {
                if (!string.Equals(Path.GetFileName(dir), "maps", StringComparison.OrdinalIgnoreCase))
                    continue;
                string? parent = Path.GetDirectoryName(dir);
                if (parent is null || !string.Equals(Path.GetFileName(parent), "media", StringComparison.OrdinalIgnoreCase))
                    continue;
                // Avoid descending into unrelated deep trees.
                string relative = Path.GetRelativePath(modRoot, dir);
                if (relative.Count(c => c == Path.DirectorySeparatorChar) > 4)
                    continue;
                found.Add(dir);
            }
        }
        catch
        {
            // Best effort; a permission error should not hide other maps.
        }

        return found.ToList();
    }

    private static MapReloadSource? ReadMapFolder(string mapDir, string kind, string modName, string? workshopId)
    {
        try
        {
            var cells = new List<(int X, int Y)>();
            foreach (string header in Directory.EnumerateFiles(mapDir, "*.lotheader"))
            {
                string baseName = Path.GetFileNameWithoutExtension(header);
                int idx = baseName.IndexOf('_');
                if (idx <= 0)
                    continue;
                if (int.TryParse(baseName[..idx], NumberStyles.None, CultureInfo.InvariantCulture, out int x)
                    && int.TryParse(baseName[(idx + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int y))
                    cells.Add((x, y));
            }

            string folder = Path.GetFileName(mapDir);
            string title = ReadMapTitle(mapDir);
            string display = string.IsNullOrWhiteSpace(title) || title.StartsWith("See media/", StringComparison.OrdinalIgnoreCase)
                ? folder
                : title.Trim();
            string name = kind == "base"
                ? $"Base: {display}"
                : (string.IsNullOrWhiteSpace(modName) ? display : $"{modName} — {display}");

            bool hasAnyFiles = Directory.EnumerateFiles(mapDir, "*", SearchOption.AllDirectories).Any();
            if (cells.Count == 0 && !hasAnyFiles)
                return null;
            if (cells.Count == 0 && kind == "base")
                return null;

            return new MapReloadSource
            {
                Id = $"{kind}:{folder}".ToLowerInvariant(),
                Name = name,
                MapFolder = folder,
                Kind = kind,
                ModName = modName,
                WorkshopId = workshopId,
                FolderPath = mapDir,
                ZoneOnly = cells.Count == 0,
                CellCount = cells.Count,
                MinCellX = cells.Count == 0 ? 0 : cells.Min(c => c.X),
                MaxCellX = cells.Count == 0 ? 0 : cells.Max(c => c.X),
                MinCellY = cells.Count == 0 ? 0 : cells.Min(c => c.Y),
                MaxCellY = cells.Count == 0 ? 0 : cells.Max(c => c.Y),
                Cells = cells
            };
        }
        catch
        {
            return null;
        }
    }

    private static string ReadMapTitle(string mapDir)
    {
        string info = Path.Combine(mapDir, "map.info");
        if (!File.Exists(info))
            return "";
        try
        {
            foreach (string line in File.ReadLines(info))
            {
                if (line.StartsWith("title=", StringComparison.OrdinalIgnoreCase))
                    return line["title=".Length..].Trim();
            }
        }
        catch
        {
            // ignore unreadable map.info
        }

        return "";
    }

    public static string BackgroundCacheDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZomboidManager",
        "mapcache");

    /// <summary>Deletes cached map background images that are no longer in use.</summary>
    public static void ClearBackgroundCache()
    {
        lock (BackgroundGate)
        {
            try
            {
                string dir = BackgroundCacheDirectory;
                if (!Directory.Exists(dir))
                    return;
                foreach (string file in Directory.EnumerateFiles(dir))
                {
                    try { File.Delete(file); } catch { /* ignore locked files */ }
                }
            }
            catch
            {
                // cache cleanup is best effort
            }
        }
    }

    public static string? GetBaseBackgroundUrl(string baseMapFolder)
    {
        try
        {
            string worldmap = Path.Combine(baseMapFolder, "worldmap.png");
            if (!File.Exists(worldmap))
                return null;
            string cacheDir = BackgroundCacheDirectory;
            Directory.CreateDirectory(cacheDir);
            var fi = new FileInfo(worldmap);
            string key = $"{fi.Length}_{fi.LastWriteTimeUtc.Ticks}";
            string keyHash = Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(key)))
                .ToLowerInvariant()[..12];
            string cachePath = Path.Combine(cacheDir, "base_" + keyHash + ".jpg");
            lock (BackgroundGate)
            {
                // Keep exactly one active cache image; remove stale/resolution/map variants.
                foreach (string old in Directory.EnumerateFiles(cacheDir))
                {
                    if (!string.Equals(Path.GetFullPath(old), Path.GetFullPath(cachePath), StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(old); } catch { /* ignore locked stale cache */ }
                    }
                }
                if (!File.Exists(cachePath))
                {
                    using Image source = Image.FromFile(worldmap);
                    int maxWidth = 8192;
                    double scale = Math.Min(1.0, (double)maxWidth / source.Width);
                    int width = Math.Max(1, (int)Math.Round(source.Width * scale));
                    int height = Math.Max(1, (int)Math.Round(source.Height * scale));
                    using var bmp = new Bitmap(width, height);
                    using (Graphics graphics = Graphics.FromImage(bmp))
                    {
                        graphics.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        graphics.CompositingQuality = System.Drawing.Drawing2D.CompositingQuality.HighQuality;
                        graphics.DrawImage(source, 0, 0, width, height);
                    }
                    string temp = cachePath + ".tmp";
                    bmp.Save(temp, ImageFormat.Jpeg);
                    File.Move(temp, cachePath, overwrite: true);
                }
                return new Uri(cachePath).AbsoluteUri;
            }
        }
        catch
        {
            return null;
        }
    }

    public static MapReloadMoveResult MoveToTrash(string worldPath, IEnumerable<string> relativeFiles, string trashRoot)
    {
        var files = relativeFiles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (files.Count == 0)
            return new MapReloadMoveResult { Success = true, TrashPath = trashRoot, FilesMoved = 0 };

        string root = Path.GetFullPath(worldPath);
        string trashFull = Path.GetFullPath(trashRoot);
        var moved = new List<(string Source, string Dest)>();
        try
        {
            Directory.CreateDirectory(trashFull);
            foreach (string relative in files)
            {
                string source = Path.GetFullPath(Path.Combine(root, relative));
                if (!source.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Refusing a path outside the save: " + relative);
                if (!File.Exists(source))
                    continue;
                string dest = Path.GetFullPath(Path.Combine(trashFull, relative));
                if (!dest.StartsWith(trashFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("Refusing a trash path outside the quarantine: " + relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Move(source, dest);
                moved.Add((source, dest));
            }
            return new MapReloadMoveResult { Success = true, TrashPath = trashFull, FilesMoved = moved.Count };
        }
        catch (Exception ex)
        {
            RestoreFromTrash(moved);
            return new MapReloadMoveResult { Success = false, Error = ex.Message, TrashPath = trashFull, FilesMoved = 0 };
        }
    }

    /// <summary>Deletes one quarantine folder and its parent once no other quarantine is left in it.</summary>
    public static void DeleteTrash(string trashRoot)
    {
        SafeDirectory.TryDelete(trashRoot);
        string? parent = Path.GetDirectoryName(Path.GetFullPath(trashRoot));
        try
        {
            if (parent is not null && Directory.Exists(parent) && !Directory.EnumerateFileSystemEntries(parent).Any())
                Directory.Delete(parent);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // An empty folder may stay behind.
        }
    }

    public static bool RestoreFromTrash(string trashRoot, string worldPath, out string error)
    {
        error = "";
        try
        {
            if (!Directory.Exists(trashRoot))
                return true;
            string root = Path.GetFullPath(worldPath);
            string trashFull = Path.GetFullPath(trashRoot);
            foreach (string file in Directory.EnumerateFiles(trashFull, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(trashFull, file);
                string dest = Path.GetFullPath(Path.Combine(root, rel));
                if (!dest.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    continue;
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                if (File.Exists(dest))
                    File.Delete(dest);
                File.Move(file, dest);
            }
            DeleteTrash(trashFull);
            return true;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            return false;
        }
    }

    private static void RestoreFromTrash(List<(string Source, string Dest)> moved)
    {
        for (int i = moved.Count - 1; i >= 0; i--)
        {
            try
            {
                if (!File.Exists(moved[i].Source) && File.Exists(moved[i].Dest))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(moved[i].Source)!);
                    File.Move(moved[i].Dest, moved[i].Source);
                }
            }
            catch
            {
                // best-effort rollback; the full backup remains available
            }
        }
    }

    private static long SafeLength(string path)
    {
        try { return new FileInfo(path).Length; }
        catch { return 0; }
    }
}
