namespace ZomboidManager;

public enum WorldResetMode
{
    /// <summary>Delete the whole world save. Players start new characters, accounts stay.</summary>
    Full,
    /// <summary>Delete the map and world state but carry players.db into the fresh save.</summary>
    KeepPlayers
}

public enum WorldResetStatus
{
    Success,
    InvalidWorldName,
    WorldNotFound,
    ServerRunning,
    Failed,
    /// <summary>Reset failed and the previous save could not be put back automatically.</summary>
    RollbackFailed
}

public sealed record WorldResetResult(
    WorldResetStatus Status,
    string Detail = "",
    int FileCount = 0,
    long Bytes = 0,
    string? LeftoverPath = null)
{
    public bool Success => Status == WorldResetStatus.Success;
}

public sealed record WorldResetInfo(
    bool Configured,
    string DataPath,
    string WorldName,
    string WorldPath,
    bool WorldExists,
    int FileCount,
    long Bytes,
    bool HasPlayersDb);

/// <summary>
/// Deletes a multiplayer world save so Project Zomboid generates a fresh map at the next start.
/// The old save is moved aside first; the fresh save (with players.db for KeepPlayers) is only
/// kept after it exists, and the previous save is put back if creating the fresh one fails.
/// Server configs, account databases and other worlds are never touched.
/// </summary>
public static class WorldResetManager
{
    internal const string TempPrefix = ".zm-reset-";
    private static readonly string[] PlayerDatabaseFiles =
        ["players.db", "players.db-wal", "players.db-shm", "players.db-journal"];

    /// <summary>The server name is the base name of the loaded server INI, e.g. "servertest".</summary>
    public static string? TryGetWorldName(string? lastIniFilePath)
    {
        if (string.IsNullOrWhiteSpace(lastIniFilePath))
            return null;

        try
        {
            string name = Path.GetFileNameWithoutExtension(lastIniFilePath.Trim().Trim('"'));
            return IsSafeName(name) ? name : null;
        }
        catch
        {
            return null;
        }
    }

    public static string? ResolveWorldPath(string? dataPath, string? worldName)
    {
        if (string.IsNullOrWhiteSpace(dataPath) || string.IsNullOrWhiteSpace(worldName) || !IsSafeName(worldName))
            return null;

        try
        {
            string root = Path.GetFullPath(dataPath);
            return Path.Combine(root, "Saves", "Multiplayer", worldName);
        }
        catch
        {
            return null;
        }
    }

    /// <param name="countFiles">False skips the slow file count when only the paths are needed.</param>
    public static WorldResetInfo GetInfo(string? dataPath, string? lastIniFilePath, bool countFiles = true)
    {
        string worldName = TryGetWorldName(lastIniFilePath) ?? string.Empty;
        string worldPath = ResolveWorldPath(dataPath, worldName) ?? string.Empty;
        if (worldName.Length == 0 || worldPath.Length == 0)
            return new WorldResetInfo(false, dataPath ?? string.Empty, worldName, worldPath, false, 0, 0, false);

        bool exists = Directory.Exists(worldPath);
        (int files, long bytes) = exists && countFiles ? CountFiles(worldPath) : (0, 0);
        bool hasPlayersDb = exists && File.Exists(Path.Combine(worldPath, "players.db"));
        return new WorldResetInfo(true, dataPath ?? string.Empty, worldName, worldPath, exists, files, bytes, hasPlayersDb);
    }

    public static WorldResetResult Reset(
        string? dataPath,
        string? lastIniFilePath,
        WorldResetMode mode,
        Func<bool> isServerRunning)
    {
        string? worldName = TryGetWorldName(lastIniFilePath);
        string? worldPath = ResolveWorldPath(dataPath, worldName);
        if (worldName is null || worldPath is null)
            return new WorldResetResult(WorldResetStatus.InvalidWorldName);
        if (!Directory.Exists(worldPath))
            return new WorldResetResult(WorldResetStatus.WorldNotFound, worldName);
        if (isServerRunning())
            return new WorldResetResult(WorldResetStatus.ServerRunning, worldName);

        try
        {
            if ((File.GetAttributes(worldPath) & FileAttributes.ReparsePoint) != 0)
                return new WorldResetResult(
                    WorldResetStatus.Failed,
                    "The save folder is a link or junction; refusing to reset it.");
        }
        catch (Exception ex)
        {
            return new WorldResetResult(WorldResetStatus.Failed, ex.Message);
        }

        string parent = Path.GetDirectoryName(worldPath)!;
        string id = Guid.NewGuid().ToString("N");
        string trash = Path.Combine(parent, TempPrefix + id);
        string staging = Path.Combine(parent, TempPrefix + id + "-players");
        (int files, long bytes) = CountFiles(worldPath);

        if (mode == WorldResetMode.KeepPlayers)
        {
            try
            {
                Directory.CreateDirectory(staging);
                foreach (string name in PlayerDatabaseFiles)
                {
                    string source = Path.Combine(worldPath, name);
                    if (File.Exists(source))
                        File.Copy(source, Path.Combine(staging, name), overwrite: true);
                }
            }
            catch (Exception ex)
            {
                SafeDirectory.TryDelete(staging);
                return new WorldResetResult(WorldResetStatus.Failed, ex.Message, files, bytes);
            }
        }

        bool movedOld = false;
        try
        {
            if (isServerRunning())
                return new WorldResetResult(WorldResetStatus.ServerRunning, worldName, files, bytes);

            Directory.Move(worldPath, trash);
            movedOld = true;

            if (mode == WorldResetMode.KeepPlayers)
            {
                try
                {
                    Directory.CreateDirectory(worldPath);
                    foreach (string name in PlayerDatabaseFiles)
                    {
                        string staged = Path.Combine(staging, name);
                        if (File.Exists(staged))
                            File.Copy(staged, Path.Combine(worldPath, name), overwrite: true);
                    }
                }
                catch (Exception ex)
                {
                    // The old save is still complete in the trash folder; put it back untouched.
                    SafeDirectory.TryDelete(worldPath);
                    Directory.Move(trash, worldPath);
                    movedOld = false;
                    return new WorldResetResult(WorldResetStatus.Failed, ex.Message, files, bytes);
                }
            }

            if (isServerRunning())
            {
                // The server came back before the old save was removed: undo.
                SafeDirectory.TryDelete(worldPath);
                Directory.Move(trash, worldPath);
                movedOld = false;
                return new WorldResetResult(WorldResetStatus.ServerRunning, worldName, files, bytes);
            }

            bool cleaned = SafeDirectory.TryDelete(trash);
            movedOld = false;
            return cleaned
                ? new WorldResetResult(WorldResetStatus.Success, worldName, files, bytes)
                : new WorldResetResult(WorldResetStatus.Success, worldName, files, bytes, trash);
        }
        catch (Exception ex)
        {
            if (movedOld && Directory.Exists(trash))
            {
                try
                {
                    // Anything at worldPath now is only the fresh save; the old one is complete in trash.
                    SafeDirectory.TryDelete(worldPath);
                    Directory.Move(trash, worldPath);
                    return new WorldResetResult(WorldResetStatus.Failed, ex.Message, files, bytes);
                }
                catch (Exception rollbackEx)
                {
                    return new WorldResetResult(
                        WorldResetStatus.RollbackFailed,
                        ex.Message + " | " + rollbackEx.Message,
                        files,
                        bytes,
                        trash);
                }
            }

            return new WorldResetResult(WorldResetStatus.Failed, ex.Message, files, bytes);
        }
        finally
        {
            SafeDirectory.TryDelete(staging);
        }
    }

    private static bool IsSafeName(string name) =>
        name.Length > 0
        && name is not "." and not ".."
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !name.EndsWith('.')
        && !name.EndsWith(' ');

    private static (int Files, long Bytes) CountFiles(string directory)
    {
        int files = 0;
        long bytes = 0;
        try
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
            {
                files++;
                try { bytes += new FileInfo(file).Length; }
                catch { /* a file that vanished while counting still counts as a file */ }
            }
        }
        catch
        {
            // Best-effort size for the confirmation screen; deletion still reports failures.
        }

        return (files, bytes);
    }
}
