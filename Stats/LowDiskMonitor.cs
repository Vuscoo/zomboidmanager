namespace ZomboidManager;

public sealed record LowDiskDrive(string Root, long FreeBytes);

/// <summary>
/// Finds watched drives that are running out of space. A drive that was low only counts as
/// recovered 10 % above the limit, so a value around the limit does not warn over and over.
/// </summary>
public sealed class LowDiskMonitor
{
    private const long BytesPerGb = 1024L * 1024 * 1024;

    private readonly Func<string, long?> _readFreeBytes;
    private readonly HashSet<string> _low = new(StringComparer.OrdinalIgnoreCase);

    public LowDiskMonitor(Func<string, long?>? readFreeBytes = null) =>
        _readFreeBytes = readFreeBytes ?? ReadFreeBytes;

    /// <param name="limitGb">Warn below this many GB. 0 turns the check off.</param>
    /// <returns>All low drives, and those that were not low at the previous check.</returns>
    public (IReadOnlyList<LowDiskDrive> Low, IReadOnlyList<LowDiskDrive> NewlyLow) Check(
        IEnumerable<string?> paths,
        int limitGb)
    {
        var low = new List<LowDiskDrive>();
        var newlyLow = new List<LowDiskDrive>();
        if (limitGb > 0)
        {
            foreach (string root in paths
                         .Select(TryGetRoot)
                         .OfType<string>()
                         .Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (_readFreeBytes(root) is not { } free)
                    continue;

                bool wasLow = _low.Contains(root);
                double limit = limitGb * (double)BytesPerGb * (wasLow ? 1.1 : 1);
                if (free >= limit)
                    continue;

                var drive = new LowDiskDrive(root, free);
                low.Add(drive);
                if (!wasLow)
                    newlyLow.Add(drive);
            }
        }

        _low.Clear();
        _low.UnionWith(low.Select(drive => drive.Root));
        return (low, newlyLow);
    }

    private static string? TryGetRoot(string? path)
    {
        try
        {
            string? root = string.IsNullOrWhiteSpace(path) ? null : Path.GetPathRoot(Path.GetFullPath(path));
            return string.IsNullOrEmpty(root) ? null : root;
        }
        catch
        {
            return null;
        }
    }

    private static long? ReadFreeBytes(string root)
    {
        try
        {
            var drive = new DriveInfo(root);
            return drive.IsReady ? drive.AvailableFreeSpace : null;
        }
        catch
        {
            // Network shares and removed drives have no readable free space.
            return null;
        }
    }
}
