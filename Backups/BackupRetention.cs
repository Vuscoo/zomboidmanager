using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZomboidManager;

public sealed record BackupRetentionResult(IReadOnlyList<string> Deleted, IReadOnlyList<string> Failed);

/// <summary>
/// Deletes the oldest backups after a new one succeeded. Only zips the manager named itself
/// and that belong to the same server are counted or deleted: renamed zips, _before-restore
/// safety copies, legacy folders, and anything unreadable always stay.
/// </summary>
public static class BackupRetention
{
    public const int MaxKeepCount = 999;

    private static readonly Regex ManagedName = new(
        @"^(?<stamp>\d{4}-\d{2}-\d{2}_\d{2}-\d{2}-\d{2})(_(?<copy>\d+))?\.zip$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private sealed record ServerKey(string DataPath, string IniPath);

    public static int ClampKeepCount(int value) => Math.Clamp(value, 0, MaxKeepCount);

    /// <param name="keepCount">Backups to keep including the new one; 0 keeps everything.</param>
    public static BackupRetentionResult Prune(string newBackupPath, int keepCount)
    {
        var deleted = new List<string>();
        var failed = new List<string>();
        var result = new BackupRetentionResult(deleted, failed);

        string? root = Path.GetDirectoryName(Path.GetFullPath(newBackupPath));
        if (keepCount <= 0 || root is null || ReadServerKey(newBackupPath) is not { } server)
            return result;

        List<string> older = Directory.GetFiles(root, "*.zip")
            .Where(path => !string.Equals(
                Path.GetFileName(path), Path.GetFileName(newBackupPath), StringComparison.OrdinalIgnoreCase))
            .Select(path => (Path: path, Match: ManagedName.Match(Path.GetFileName(path))))
            .Where(item => item.Match.Success)
            .OrderByDescending(item => item.Match.Groups["stamp"].Value, StringComparer.Ordinal)
            .ThenByDescending(item => int.TryParse(item.Match.Groups["copy"].Value, out int copy) ? copy : 1)
            .Select(item => item.Path)
            .ToList();

        // The new backup always counts as one, whatever the clock says.
        if (older.Count < keepCount)
            return result;

        foreach (string path in older.Where(path => server.Equals(ReadServerKey(path))).Skip(keepCount - 1))
        {
            try
            {
                File.Delete(path);
                deleted.Add(Path.GetFileName(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failed.Add(Path.GetFileName(path));
            }
        }

        return result;
    }

    private static ServerKey? ReadServerKey(string zipPath)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zipPath);
            ZipArchiveEntry? entry = archive.GetEntry("backup_info.json");
            if (entry is null)
                return null;

            using Stream stream = entry.Open();
            using JsonDocument info = JsonDocument.Parse(stream);
            string dataPath = ReadString(info.RootElement, "zomboidDataPath");
            return dataPath.Length == 0
                ? null
                : new ServerKey(Normalize(dataPath), Normalize(ReadString(info.RootElement, "lastIniFilePath")));
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException
                                       or UnauthorizedAccessException or InvalidOperationException)
        {
            return null;
        }
    }

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";

    private static string Normalize(string path) =>
        path.Trim().Replace('/', '\\').TrimEnd('\\').ToUpperInvariant();
}
