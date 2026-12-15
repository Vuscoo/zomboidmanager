namespace ZomboidManager;

/// <summary>
/// Finds an existing SteamCMD installation and defines the app-managed install location.
/// </summary>
public static class SteamCmdLocator
{
    public static string ManagedDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZomboidManager",
        "SteamCMD");

    public static string ManagedExecutablePath => Path.Combine(ManagedDirectory, "steamcmd.exe");

    /// <summary>Configured path first, then the server folder, managed install, common location, and PATH.</summary>
    public static string? Resolve(string? configuredPath, string? serverPath = null) =>
        Resolve(configuredPath, DefaultCandidates(serverPath), ManagedDirectory);

    /// <summary>
    /// Returns the first usable executable. An executable inside <paramref name="managedDirectory"/>
    /// counts only after the installer wrote its ready marker there.
    /// </summary>
    public static string? Resolve(
        string? configuredPath,
        IEnumerable<string?> candidates,
        string? managedDirectory = null)
    {
        if (IsUsable(configuredPath, managedDirectory))
            return configuredPath;

        foreach (string? candidate in candidates)
        {
            if (IsUsable(candidate, managedDirectory))
                return candidate;
        }

        return null;
    }

    public static IReadOnlyList<string> DefaultCandidates(string? serverPath = null)
    {
        var candidates = new List<string>();
        AddServerCandidates(candidates, serverPath);
        candidates.Add(ManagedExecutablePath);

        string? systemRoot = Path.GetPathRoot(Environment.SystemDirectory);
        if (!string.IsNullOrWhiteSpace(systemRoot))
            candidates.Add(Path.Combine(systemRoot, "steamcmd", "steamcmd.exe"));

        candidates.AddRange(PathCandidates(Environment.GetEnvironmentVariable("PATH")));
        return candidates;
    }

    private static void AddServerCandidates(List<string> candidates, string? serverPath)
    {
        if (string.IsNullOrWhiteSpace(serverPath))
            return;

        candidates.Add(Path.Combine(serverPath, "steamcmd.exe"));
        candidates.Add(Path.Combine(serverPath, "_steamcmd", "steamcmd.exe"));
        candidates.Add(Path.Combine(serverPath, "steamcmd", "steamcmd.exe"));
    }

    public static IEnumerable<string> PathCandidates(string? pathVariable)
    {
        if (string.IsNullOrWhiteSpace(pathVariable))
            yield break;

        foreach (string raw in pathVariable.Split(
            Path.PathSeparator,
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string directory = raw.Trim().Trim('"');
            if (directory.Length == 0)
                continue;

            yield return Path.Combine(directory, "steamcmd.exe");
        }
    }

    private static bool IsUsable(string? path, string? managedDirectory)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;

        if (string.IsNullOrWhiteSpace(managedDirectory) || !IsInsideDirectory(path, managedDirectory))
            return true;

        return File.Exists(Path.Combine(managedDirectory, SteamCmdInstaller.ReadyMarkerFileName));
    }

    private static bool IsInsideDirectory(string path, string directory)
    {
        try
        {
            string? parent = Path.GetDirectoryName(Path.GetFullPath(path));
            return parent is not null
                && string.Equals(
                    Path.TrimEndingDirectorySeparator(parent),
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)),
                    StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
