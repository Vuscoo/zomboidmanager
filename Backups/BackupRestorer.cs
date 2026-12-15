using System.IO.Compression;

namespace ZomboidManager;

public enum BackupRestoreStatus
{
    Success,
    Cancelled,
    /// <summary>The zip is damaged, incomplete, or contains paths a backup never has.</summary>
    InvalidBackup,
    DataFolderMissing,
    NotEnoughSpace,
    /// <summary>The current state could not be saved first, so nothing was changed.</summary>
    SafetyBackupFailed,
    ServerRunning,
    /// <summary>Restore failed; the previous files are in place.</summary>
    Failed,
    /// <summary>Restore failed and some previous files could not be put back automatically.</summary>
    RollbackFailed
}

public sealed record BackupRestoreResult(
    BackupRestoreStatus Status,
    string Detail = "",
    string? SafetyBackupPath = null,
    int FileCount = 0)
{
    public bool Success => Status == BackupRestoreStatus.Success;
}

/// <summary>
/// Restores a zip created by <see cref="BackupManager"/>. The current files are zipped first,
/// the backup is unpacked completely into a staging folder on the same drive, and only then
/// swapped in by renaming. Any failure during the swap puts the previous files back.
/// </summary>
public static class BackupRestorer
{
    internal const string StagingPrefix = ".zm-restore-";
    /// <summary>SQLite side files; a stale one next to a restored database would corrupt it.</summary>
    private static readonly string[] DatabaseSuffixes = ["", "-wal", "-shm", "-journal"];
    private const string MetadataEntry = "backup_info.json";
    private const long FreeSpaceReserveBytes = 256L * 1024 * 1024;

    private sealed record Plan(
        List<(ZipArchiveEntry Entry, string RelativePath)> Files,
        List<string> Targets,
        long TotalBytes);

    /// <param name="isServerRunning">Checked again right before files are swapped.</param>
    /// <param name="swapStarting">Raised when the restore can no longer be cancelled.</param>
    public static BackupRestoreResult Restore(
        string zipPath,
        string? dataPath,
        string backupsRoot,
        Func<bool> isServerRunning,
        IProgress<BackupProgressUpdate>? progress = null,
        Action? swapStarting = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(dataPath) || !Directory.Exists(dataPath))
            return new(BackupRestoreStatus.DataFolderMissing);
        if (!File.Exists(zipPath))
            return new(BackupRestoreStatus.InvalidBackup, Path.GetFileName(zipPath));

        string root = Path.GetFullPath(dataPath);
        string staging = Path.Combine(root, StagingPrefix + Guid.NewGuid().ToString("N"));
        string? safetyPath = null;
        bool keepStaging = false;

        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            Plan plan = BuildPlan(archive);

            if (!HasEnoughSpace(root, plan.TotalBytes, out string spaceDetail))
                return new(BackupRestoreStatus.NotEnoughSpace, spaceDetail);
            if (isServerRunning())
                return new(BackupRestoreStatus.ServerRunning);

            List<BackupFileEntry> current = BackupManager.CollectExisting(root, plan.Targets);
            if (current.Count > 0)
            {
                BackupResult safety = BackupManager.WriteArchive(
                    current, backupsRoot, root, null, "_before-restore", progress, cancellationToken);
                if (safety.Cancelled)
                    return new(BackupRestoreStatus.Cancelled);
                if (!safety.Success)
                    return new(BackupRestoreStatus.SafetyBackupFailed, safety.Message);
                safetyPath = safety.Path;
            }

            string incoming = Path.Combine(staging, "new");
            Extract(plan, incoming, progress, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            if (isServerRunning())
                return new(BackupRestoreStatus.ServerRunning, SafetyBackupPath: safetyPath);

            swapStarting?.Invoke();
            Exception? swapError = Swap(root, incoming, Path.Combine(staging, "old"), plan.Targets, out bool restored);
            if (swapError is not null)
            {
                keepStaging = !restored;
                return restored
                    ? new(BackupRestoreStatus.Failed, swapError.Message, safetyPath)
                    : new(BackupRestoreStatus.RollbackFailed, staging, safetyPath);
            }

            return new(BackupRestoreStatus.Success, Path.GetFileName(zipPath), safetyPath, plan.Files.Count);
        }
        catch (OperationCanceledException)
        {
            return new(BackupRestoreStatus.Cancelled, SafetyBackupPath: safetyPath);
        }
        catch (InvalidDataException ex)
        {
            return new(BackupRestoreStatus.InvalidBackup, ex.Message, safetyPath);
        }
        catch (Exception ex)
        {
            return new(BackupRestoreStatus.Failed, ex.Message, safetyPath);
        }
        finally
        {
            if (!keepStaging)
                TryDeleteDirectory(staging);
        }
    }

    private static Plan BuildPlan(ZipArchive archive)
    {
        // Older backups list SandboxVars.lua twice because two patterns match it; the last one wins.
        var files = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (entry.FullName == MetadataEntry)
                continue;

            string name = entry.FullName.Replace('\\', '/');
            if (name.EndsWith('/'))
                continue;

            string[] parts = name.Split('/');
            if (parts.Any(part => !IsSafeName(part)))
                throw new InvalidDataException($"Unsafe path: {entry.FullName}");

            // Server/<file> is swapped per file, Saves/Multiplayer/<world> as a whole folder.
            if (parts.Length == 2 && IsName(parts[0], "Server"))
                targets.Add(Path.Combine("Server", parts[1]));
            else if (parts.Length == 2 && IsName(parts[0], "db") && GetDatabaseName(parts[1]) is { } database)
                targets.UnionWith(DatabaseSuffixes.Select(suffix => Path.Combine("db", database + suffix)));
            else if (parts.Length >= 4 && IsName(parts[0], "Saves") && IsName(parts[1], "Multiplayer"))
                targets.Add(Path.Combine("Saves", "Multiplayer", parts[2]));
            else
                throw new InvalidDataException($"Unexpected path: {entry.FullName}");

            files[Path.Combine(parts)] = entry;
        }

        if (files.Count == 0)
            throw new InvalidDataException("The backup contains no server files.");

        return new Plan(
            files.Select(pair => (pair.Value, pair.Key)).ToList(),
            targets.ToList(),
            files.Values.Sum(entry => entry.Length));
    }

    /// <summary>Returns "name.db" for a database or one of its side files, otherwise null.</summary>
    private static string? GetDatabaseName(string fileName)
    {
        foreach (string suffix in DatabaseSuffixes)
        {
            if (fileName.EndsWith(".db" + suffix, StringComparison.OrdinalIgnoreCase))
                return fileName[..^suffix.Length];
        }

        return null;
    }

    private static bool IsName(string value, string expected) =>
        string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);

    private static bool IsSafeName(string part) =>
        part.Length > 0
        && part.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !part.EndsWith('.')
        && !part.EndsWith(' ');

    private static bool HasEnoughSpace(string root, long needed, out string detail)
    {
        detail = string.Empty;
        long free;
        try
        {
            free = new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace;
        }
        catch
        {
            // Network shares have no DriveInfo; a full disk still fails before the swap.
            return true;
        }

        if (free >= needed + FreeSpaceReserveBytes)
            return true;

        detail = $"{(needed + FreeSpaceReserveBytes) / (1024 * 1024):N0} MB / {free / (1024 * 1024):N0} MB";
        return false;
    }

    private static void Extract(
        Plan plan,
        string incoming,
        IProgress<BackupProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(incoming);
        var throttle = new ProgressThrottle(BackupManager.ProgressMinInterval, BackupManager.ProgressFileBatch);
        int done = 0;

        foreach ((ZipArchiveEntry entry, string relativePath) in plan.Files)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string target = Path.Combine(incoming, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using (Stream source = entry.Open())
            using (FileStream destination = File.Create(target))
            {
                source.CopyTo(destination, 128 * 1024);
                if (destination.Length != entry.Length)
                    throw new InvalidDataException($"Incomplete file: {entry.FullName}");
            }

            done++;
            if (throttle.ShouldReport(done, force: done == plan.Files.Count))
            {
                progress?.Report(new BackupProgressUpdate(done, plan.Files.Count, entry.FullName));
                throttle.MarkReported(done);
            }
        }
    }

    /// <summary>Returns null on success. Otherwise <paramref name="restored"/> says whether the previous files are back.</summary>
    private static Exception? Swap(
        string root,
        string incoming,
        string outgoing,
        List<string> targets,
        out bool restored)
    {
        restored = true;
        var undo = new Stack<(string From, string To)>();
        try
        {
            foreach (string target in targets)
            {
                string live = Path.Combine(root, target);
                string old = Path.Combine(outgoing, target);
                if (Path.Exists(live))
                {
                    Move(live, old);
                    undo.Push((old, live));
                }

                string fresh = Path.Combine(incoming, target);
                if (!Path.Exists(fresh))
                    continue;
                Move(fresh, live);
                undo.Push((live, fresh));
            }

            return null;
        }
        catch (Exception ex)
        {
            while (undo.TryPop(out (string From, string To) step))
            {
                try
                {
                    Move(step.From, step.To);
                }
                catch
                {
                    restored = false;
                }
            }

            return ex;
        }
    }

    private static void Move(string from, string to)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(to)!);
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                if (Directory.Exists(from))
                    Directory.Move(from, to);
                else
                    File.Move(from, to);
                return;
            }
            catch (Exception ex) when (attempt < 5 && (ex is IOException or UnauthorizedAccessException))
            {
                // Virus scanners briefly hold files that were just written.
                Thread.Sleep(200 * attempt);
            }
        }
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch
        {
            // Leftover staging files are harmless and outside Server/Saves.
        }
    }
}
