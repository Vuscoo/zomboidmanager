using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ZomboidManager;

public enum ModMetadataSource
{
    WorkshopContent,
    LocalWorkshopTxt,
    LocalMod,
    SteamDescription
}

public sealed record ModWorkshopCandidate(
    string ModId,
    string? WorkshopId,
    string DisplayName,
    ModMetadataSource Source,
    string SourcePath)
{
    /// <summary>IDs of the mods this one needs, without the Build 42 backslash.</summary>
    public IReadOnlyList<string> Requires { get; init; } = [];
}

/// <summary>
/// Mod metadata read from installed Workshop items and local mod folders.
/// The configured Mods=/WorkshopItems= lists remain the source of truth for what is enabled.
/// </summary>
public sealed class ModWorkshopScanResult
{
    private readonly Dictionary<string, List<ModWorkshopCandidate>> _byModId;

    public ModWorkshopScanResult(
        IEnumerable<ModWorkshopCandidate> candidates,
        IEnumerable<string>? warnings = null,
        IEnumerable<string>? scannedRoots = null)
    {
        All = (candidates ?? Array.Empty<ModWorkshopCandidate>())
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate.ModId))
            .ToList();
        Warnings = (warnings ?? Array.Empty<string>()).ToList();
        ScannedRoots = (scannedRoots ?? Array.Empty<string>()).ToList();
        _byModId = new Dictionary<string, List<ModWorkshopCandidate>>(StringComparer.OrdinalIgnoreCase);
        foreach (ModWorkshopCandidate candidate in All)
        {
            if (!_byModId.TryGetValue(candidate.ModId, out List<ModWorkshopCandidate>? list))
            {
                list = new List<ModWorkshopCandidate>();
                _byModId[candidate.ModId] = list;
            }

            list.Add(candidate);
        }
    }

    public IReadOnlyList<ModWorkshopCandidate> All { get; }

    public IReadOnlyList<string> Warnings { get; }

    public IReadOnlyList<string> ScannedRoots { get; }

    public IReadOnlyList<ModWorkshopCandidate> Find(string? modId)
    {
        string id = (modId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(id))
            return Array.Empty<ModWorkshopCandidate>();

        return _byModId.TryGetValue(id, out List<ModWorkshopCandidate>? list)
            ? list
            : Array.Empty<ModWorkshopCandidate>();
    }

    public IReadOnlyList<ModWorkshopCandidate> FindByWorkshopId(string? workshopId)
    {
        string id = (workshopId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(id))
            return Array.Empty<ModWorkshopCandidate>();

        return All
            .Where(candidate => string.Equals(candidate.WorkshopId, id, StringComparison.Ordinal))
            .ToList();
    }
}

public static class ModWorkshopScanner
{
    public const string ProjectZomboidWorkshopAppId = "108600";

    private static readonly Regex SteamBbCodeTagRegex = new(
        @"\[/?[A-Za-z0-9*]+(?:=[^\]]*)?\]",
        RegexOptions.Compiled);

    private static readonly Regex ModIdHeaderRegex = new(
        @"^[\W_]*Mod\s*IDs?\s*[:=]\s*(.*)$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ModIdBulletRegex = new(
        @"^[-*•]\s*(\S+)",
        RegexOptions.Compiled);

    private static readonly Regex ModIdTokenRegex = new(
        @"^[A-Za-z0-9_][A-Za-z0-9_.+\-]*$",
        RegexOptions.Compiled);

    private static readonly Regex WorkshopTxtWorkshopIdRegex = new(
        @"^\s*Workshop\s*ID\s*:\s*(\d+)\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex WorkshopTxtModIdRegex = new(
        @"^\s*Mod\s*ID\s*:\s*(\S+)\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly object DriveScanLock = new();
    private static List<string>? _driveScanCache;

    /// <param name="config">App configuration with the configured paths.</param>
    /// <param name="resolvedSteamCmdPath">
    /// SteamCMD found by <see cref="SteamCmdLocator"/>; it can differ from the configured path.
    /// </param>
    public static ModWorkshopScanResult Scan(AppConfig config, string? resolvedSteamCmdPath = null) =>
        ScanWithExtraWorkshopRoots(config, null, resolvedSteamCmdPath);

    public static ModWorkshopScanResult ScanWithExtraWorkshopRoots(
        AppConfig config,
        IEnumerable<string>? extraWorkshopRoots,
        string? resolvedSteamCmdPath = null)
    {
        (List<string> workshopRoots, List<string> modRoots) =
            BuildConfiguredRoots(config, resolvedSteamCmdPath);
        foreach (string root in extraWorkshopRoots ?? Array.Empty<string>())
            AddDirectRoot(workshopRoots, root);
        return ScanRoots(workshopRoots, modRoots);
    }

    /// <summary>
    /// Finds steamapps/workshop/content/108600 below a folder with a bounded breadth-first search.
    /// Used as a no-configuration fallback for custom Steam library locations.
    /// </summary>
    public static IReadOnlyList<string> FindWorkshopContentRootsUnder(
        string? root,
        int maxDepth = 4,
        int maxDirectories = 8000)
    {
        var results = new List<string>();
        if (string.IsNullOrWhiteSpace(root))
            return results;

        string start;
        try
        {
            start = Path.GetFullPath(root.Trim().Trim('"'));
        }
        catch
        {
            return results;
        }

        if (!Directory.Exists(start))
            return results;

        var skippedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "$Recycle.Bin",
            "System Volume Information",
            "Windows",
            "WinSxS",
            "node_modules",
            ".git",
            "Temp",
            "Cache"
        };
        var queue = new Queue<(string Path, int Depth)>();
        queue.Enqueue((start, 0));
        int visited = 0;

        while (queue.Count > 0 && visited < maxDirectories)
        {
            (string current, int depth) = queue.Dequeue();
            visited++;

            string directoryName = Path.GetFileName(current);
            if (string.Equals(directoryName, "steamapps", StringComparison.OrdinalIgnoreCase))
            {
                string content = Path.Combine(
                    current, "workshop", "content", ProjectZomboidWorkshopAppId);
                AddWorkshopContentRoot(results, content);
                if (results.Count >= 5)
                    return results;

                continue;
            }

            if (string.Equals(directoryName, "workshop", StringComparison.OrdinalIgnoreCase))
            {
                string content = Path.Combine(
                    current, "content", ProjectZomboidWorkshopAppId);
                AddWorkshopContentRoot(results, content);
                if (results.Count >= 5)
                    return results;
            }

            if (depth >= maxDepth)
                continue;

            IEnumerable<string> children;
            try
            {
                children = Directory.EnumerateDirectories(
                    current,
                    "*",
                    new EnumerationOptions
                    {
                        IgnoreInaccessible = true,
                        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
                    });
            }
            catch
            {
                continue;
            }

            foreach (string child in children)
            {
                if (skippedNames.Contains(Path.GetFileName(child)))
                    continue;
                queue.Enqueue((child, depth + 1));
            }
        }

        return results;
    }

    private static void AddWorkshopContentRoot(List<string> results, string content)
    {
        if (!Directory.Exists(content))
            return;
        if (!results.Contains(content, StringComparer.OrdinalIgnoreCase))
            results.Add(content);
    }

    /// <summary>
    /// One bounded scan of fixed drives per process. Results are cached because
    /// Steam libraries do not move while the manager is open.
    /// </summary>
    public static IReadOnlyList<string> FindWorkshopContentRootsOnFixedDrives()
    {
        lock (DriveScanLock)
        {
            if (_driveScanCache is not null)
                return _driveScanCache.ToList();

            var results = new List<string>();
            foreach (DriveInfo drive in DriveInfo.GetDrives())
            {
                try
                {
                    if (!drive.IsReady || drive.DriveType != DriveType.Fixed)
                        continue;

                    foreach (string root in FindWorkshopContentRootsUnder(
                        drive.RootDirectory.FullName))
                    {
                        if (!results.Contains(root, StringComparer.OrdinalIgnoreCase))
                            results.Add(root);
                    }
                }
                catch
                {
                    // unreadable drive
                }
            }

            _driveScanCache = results;
            return results.ToList();
        }
    }

    public static (List<string> WorkshopRoots, List<string> ModRoots) BuildConfiguredRoots(
        AppConfig config,
        string? resolvedSteamCmdPath = null)
    {
        ArgumentNullException.ThrowIfNull(config);

        var workshopRoots = new List<string>();
        AddDirectRoot(workshopRoots, config.WorkshopContentPath);
        AddServerDerivedWorkshopRoots(workshopRoots, config.ServerPath);

        string? startBatPath = TryResolveStartBatPath(config);
        string? startBatDirectory = TryGetDirectory(startBatPath);
        AddServerDerivedWorkshopRoots(workshopRoots, startBatDirectory);
        AddServerDerivedWorkshopRoots(workshopRoots, config.LastIniFilePath);
        AddServerDerivedWorkshopRoots(workshopRoots, config.ZomboidDataPath);
        AddRoot(workshopRoots, Path.Combine(
            "workshop", "content", ProjectZomboidWorkshopAppId), config.ServerPath);
        AddRoot(workshopRoots, Path.Combine(
            "workshop", "content", ProjectZomboidWorkshopAppId), startBatDirectory);

        foreach (string? steamCmdPath in new[] { config.SteamCmdPath, resolvedSteamCmdPath })
        {
            string? steamCmdDirectory = TryGetDirectory(steamCmdPath);
            AddRoot(workshopRoots, Path.Combine(
                "steamapps", "workshop", "content", ProjectZomboidWorkshopAppId), steamCmdDirectory);
            AddServerDerivedWorkshopRoots(workshopRoots, steamCmdDirectory);
        }

        foreach (string steamRoot in FindSteamRoots())
            AddSteamLibraryRoots(workshopRoots, steamRoot);

        var modRoots = new List<string>();
        foreach (string dataRoot in ServerDataPathResolver.ResolveConfigured(config).Candidates)
            AddRoot(modRoots, "mods", dataRoot);
        AddRoot(modRoots, "mods", config.ZomboidUserPath);
        AddRoot(modRoots, Path.Combine("Zomboid", "mods"), config.ServerPath);
        AddRoot(modRoots, "mods", config.ServerPath);
        AddRoot(modRoots, "mods", startBatDirectory);

        return (workshopRoots, modRoots);
    }

    public static ModWorkshopScanResult ScanRoots(
        IEnumerable<string>? workshopContentRoots,
        IEnumerable<string>? localModRoots)
    {
        var candidates = new List<ModWorkshopCandidate>();
        var warnings = new List<string>();
        var scannedRoots = new List<string>();

        foreach (string root in NormalizeRoots(workshopContentRoots))
        {
            scannedRoots.Add(root);
            IEnumerable<string> itemDirectories;
            try
            {
                itemDirectories = Directory.EnumerateDirectories(root);
            }
            catch (Exception ex)
            {
                warnings.Add($"Could not read Workshop folder '{root}': {ex.Message}");
                continue;
            }

            foreach (string itemDirectory in itemDirectories)
            {
                string workshopId = Path.GetFileName(itemDirectory);
                if (!IsNumericWorkshopId(workshopId))
                    continue;

                candidates.AddRange(ReadWorkshopItem(itemDirectory, workshopId, warnings));
            }
        }

        foreach (string root in NormalizeRoots(localModRoots))
        {
            scannedRoots.Add(root);
            IEnumerable<string> modDirectories;
            try
            {
                modDirectories = Directory.EnumerateDirectories(root);
            }
            catch (Exception ex)
            {
                warnings.Add($"Could not read mods folder '{root}': {ex.Message}");
                continue;
            }

            foreach (string modDirectory in modDirectories)
                candidates.AddRange(ReadLocalModBundle(modDirectory, warnings));
        }

        return new ModWorkshopScanResult(
            Deduplicate(candidates),
            warnings,
            scannedRoots);
    }

    public static IReadOnlyList<ModWorkshopCandidate> ReadWorkshopItem(
        string itemRoot,
        string workshopId,
        ICollection<string>? warnings = null)
    {
        var candidates = new List<ModWorkshopCandidate>();

        string modsRoot = Path.Combine(itemRoot, "mods");
        if (!Directory.Exists(modsRoot))
        {
            string contentsMods = Path.Combine(itemRoot, "contents", "mods");
            if (Directory.Exists(contentsMods))
                modsRoot = contentsMods;
        }

        if (Directory.Exists(modsRoot))
        {
            foreach (string modDirectory in SafeEnumerateDirectories(modsRoot, warnings))
                candidates.AddRange(ReadModInfos(modDirectory, workshopId, ModMetadataSource.WorkshopContent, warnings));
        }
        else if (File.Exists(Path.Combine(itemRoot, "mod.info")))
        {
            candidates.AddRange(ReadModInfos(itemRoot, workshopId, ModMetadataSource.WorkshopContent, warnings));
        }

        return candidates;
    }

    public static IReadOnlyList<ModWorkshopCandidate> ReadLocalModBundle(
        string bundleRoot,
        ICollection<string>? warnings = null)
    {
        var candidates = new List<ModWorkshopCandidate>();
        List<ModInfoFile> parsedMods = ReadModInfoFiles(bundleRoot, warnings);

        if (parsedMods.Count == 0)
        {
            // workshop.txt without mod.info: only link when the file names a single Workshop item.
            foreach (string workshopTxtPath in SafeEnumerateWorkshopTxtFiles(bundleRoot, warnings))
            {
                (HashSet<string> workshopIds, HashSet<string> modIds) =
                    ParseWorkshopTxt(workshopTxtPath);
                foreach (string modId in modIds)
                {
                    string? workshopId = workshopIds.Count == 1
                        ? workshopIds.First()
                        : null;
                    candidates.Add(new ModWorkshopCandidate(
                        modId,
                        workshopId,
                        modId,
                        workshopId is null
                            ? ModMetadataSource.LocalMod
                            : ModMetadataSource.LocalWorkshopTxt,
                        workshopTxtPath));
                }
            }

            return candidates;
        }

        foreach ((string id, string name, _, string modInfoPath) in parsedMods)
        {
            (HashSet<string> workshopIds, HashSet<string> declaredModIds) =
                ReadNearestWorkshopTxt(modInfoPath, bundleRoot, warnings);

            bool declared = declaredModIds.Count == 0
                || declaredModIds.Contains(id);
            string? workshopId = declared && workshopIds.Count == 1
                ? workshopIds.First()
                : null;
            candidates.Add(new ModWorkshopCandidate(
                id,
                workshopId,
                name,
                workshopId is null
                    ? ModMetadataSource.LocalMod
                    : ModMetadataSource.LocalWorkshopTxt,
                modInfoPath)
            {
                Requires = NewestRequires(parsedMods, id)
            });
        }

        return candidates;
    }

    public static string? ParseWorkshopId(string? input)
    {
        string value = (input ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(value))
            return null;

        if (IsNumericWorkshopId(value))
            return value;

        if (Uri.TryCreate(value, UriKind.Absolute, out Uri? uri))
        {
            if (string.Equals(uri.Scheme, "steam", StringComparison.OrdinalIgnoreCase))
            {
                string[] parts = uri.AbsolutePath
                    .Trim('/')
                    .Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (string.Equals(uri.Host, "url", StringComparison.OrdinalIgnoreCase)
                    && parts.Length == 2
                    && string.Equals(parts[0], "CommunityFilePage", StringComparison.OrdinalIgnoreCase)
                    && IsNumericWorkshopId(parts[1]))
                {
                    return parts[1];
                }

                return null;
            }

            string host = uri.Host;
            bool steamHost = string.Equals(host, "steamcommunity.com", StringComparison.OrdinalIgnoreCase)
                || string.Equals(host, "www.steamcommunity.com", StringComparison.OrdinalIgnoreCase);
            if (!steamHost)
                return null;

            bool detailsPath = uri.AbsolutePath.StartsWith(
                    "/sharedfiles/filedetails",
                    StringComparison.OrdinalIgnoreCase)
                || uri.AbsolutePath.StartsWith(
                    "/workshop/filedetails",
                    StringComparison.OrdinalIgnoreCase);
            if (!detailsPath)
                return null;

            foreach (string pair in uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = pair.Split('=', 2);
                if (parts.Length == 2
                    && string.Equals(parts[0], "id", StringComparison.OrdinalIgnoreCase)
                    && IsNumericWorkshopId(parts[1]))
                {
                    return parts[1];
                }
            }
        }

        return null;
    }

    public static IReadOnlyList<string> ParseModIdSuggestions(string? steamDescription)
    {
        if (string.IsNullOrWhiteSpace(steamDescription))
            return Array.Empty<string>();

        // Work line by line so "Mod IDs:" never captures a value from the next line.
        string[] lines = steamDescription
            .Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None)
            .Select(line => SteamBbCodeTagRegex.Replace(line, string.Empty).Trim())
            .ToArray();

        var ids = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void AddCandidate(string candidate)
        {
            string id = candidate.TrimEnd('.', ',', ';', ':');
            if (id.Length == 0 || id.Length > 128 || !ModIdTokenRegex.IsMatch(id))
                return;
            if (seen.Add(id))
                ids.Add(id);
        }

        for (int i = 0; i < lines.Length; i++)
        {
            Match header = ModIdHeaderRegex.Match(lines[i]);
            if (!header.Success)
                continue;

            string value = header.Groups[1].Value.Trim();
            if (value.Length > 0)
            {
                foreach (string part in value.Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string first = part
                        .Trim()
                        .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
                        .FirstOrDefault() ?? string.Empty;
                    AddCandidate(first);
                }
                continue;
            }

            // Empty "Mod IDs:" header: the IDs are the bullet lines that follow it.
            while (i + 1 < lines.Length)
            {
                Match bullet = ModIdBulletRegex.Match(lines[i + 1]);
                if (!bullet.Success)
                    break;

                AddCandidate(bullet.Groups[1].Value);
                i++;
            }
        }

        return ids;
    }

    public static bool IsNumericWorkshopId(string? value)
    {
        string id = (value ?? string.Empty).Trim();
        return id.Length is >= 1 and <= 20 && id.All(char.IsAsciiDigit);
    }

    /// <summary>
    /// Fills gaps for Workshop items that are not installed locally by reading
    /// "Mod ID:" lines from their Steam descriptions. Locally read metadata always wins.
    /// </summary>
    public static ModWorkshopScanResult MergeSteamDescriptionCandidates(
        ModWorkshopScanResult scan,
        IEnumerable<WorkshopFileInfo>? steamDetails,
        IEnumerable<string>? configuredModIds)
    {
        ArgumentNullException.ThrowIfNull(scan);

        var configuredMods = new HashSet<string>(
            (configuredModIds ?? Array.Empty<string>())
                .Select(id => (id ?? string.Empty).Trim())
                .Where(id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.OrdinalIgnoreCase);
        if (configuredMods.Count == 0)
            return scan;

        var alreadyScannedWorkshops = new HashSet<string>(
            scan.All
                .Select(candidate => candidate.WorkshopId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!),
            StringComparer.Ordinal);
        var knownKeys = new HashSet<string>(
            scan.All.Select(CandidateKey),
            StringComparer.OrdinalIgnoreCase);

        var merged = new List<ModWorkshopCandidate>(scan.All);
        foreach (WorkshopFileInfo detail in steamDetails ?? Array.Empty<WorkshopFileInfo>())
        {
            string workshopId = (detail.WorkshopId ?? string.Empty).Trim();
            if (!IsNumericWorkshopId(workshopId)
                || alreadyScannedWorkshops.Contains(workshopId))
            {
                continue;
            }

            foreach (string modId in ParseModIdSuggestions(detail.Description))
            {
                if (!configuredMods.Contains(modId))
                    continue;

                var candidate = new ModWorkshopCandidate(
                    modId,
                    workshopId,
                    string.IsNullOrWhiteSpace(detail.Title) ? modId : detail.Title,
                    ModMetadataSource.SteamDescription,
                    $"https://steamcommunity.com/sharedfiles/filedetails/?id={workshopId}");
                if (knownKeys.Add(CandidateKey(candidate)))
                    merged.Add(candidate);
            }
        }

        if (merged.Count == scan.All.Count)
            return scan;

        return new ModWorkshopScanResult(
            merged,
            scan.Warnings,
            scan.ScannedRoots);
    }

    private static string CandidateKey(ModWorkshopCandidate candidate) =>
        string.Join(
            '\u001f',
            candidate.ModId,
            candidate.WorkshopId ?? "",
            candidate.SourcePath ?? "");

    private static IEnumerable<ModWorkshopCandidate> ReadModInfos(
        string modDirectory,
        string workshopId,
        ModMetadataSource source,
        ICollection<string>? warnings)
    {
        List<ModInfoFile> files = ReadModInfoFiles(modDirectory, warnings);
        foreach (ModInfoFile file in files.DistinctBy(file => file.Id, StringComparer.OrdinalIgnoreCase))
        {
            yield return new ModWorkshopCandidate(
                file.Id,
                workshopId,
                file.Name,
                source,
                file.Path)
            {
                Requires = NewestRequires(files, file.Id)
            };
        }
    }

    private sealed record ModInfoFile(string Id, string Name, IReadOnlyList<string> Requires, string Path);

    private static List<ModInfoFile> ReadModInfoFiles(string root, ICollection<string>? warnings)
    {
        var files = new List<ModInfoFile>();
        foreach (string path in SafeEnumerateModInfoFiles(root, warnings))
        {
            (string? id, string? name, IReadOnlyList<string> requires) = ParseModInfo(path);
            if (!string.IsNullOrWhiteSpace(id))
                files.Add(new ModInfoFile(id, string.IsNullOrWhiteSpace(name) ? id : name, requires, path));
        }

        return files;
    }

    /// <summary>Build 42 mods have one mod.info per game version ("42", "42.13"); the newest one counts.</summary>
    private static IReadOnlyList<string> NewestRequires(IEnumerable<ModInfoFile> files, string id)
    {
        static Version FolderVersion(string path)
        {
            string folder = Path.GetFileName(Path.GetDirectoryName(path)) ?? "";
            return Version.TryParse(folder.Contains('.') ? folder : folder + ".0", out Version? version)
                ? version
                : new Version(0, 0);
        }

        return files
            .Where(file => string.Equals(file.Id, id, StringComparison.OrdinalIgnoreCase))
            .MaxBy(file => FolderVersion(file.Path))!
            .Requires;
    }

    private static (string? Id, string? Name, IReadOnlyList<string> Requires) ParseModInfo(string path)
    {
        string? id = null;
        string? name = null;
        IReadOnlyList<string> requires = [];
        try
        {
            foreach (string rawLine in File.ReadLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
                    continue;

                int separatorIndex = line.IndexOf('=');
                if (separatorIndex <= 0)
                    continue;

                string key = line[..separatorIndex].Trim();
                string value = line[(separatorIndex + 1)..].Trim().Trim('"');
                if (string.Equals(key, "id", StringComparison.OrdinalIgnoreCase))
                    id = value;
                else if (string.Equals(key, "name", StringComparison.OrdinalIgnoreCase))
                    name = value;
                else if (string.Equals(key, "require", StringComparison.OrdinalIgnoreCase))
                {
                    requires = value
                        .Split([',', ';'], StringSplitOptions.TrimEntries)
                        .Select(ModListChecker.PlainId)
                        .Where(required => required.Length > 0)
                        .ToList();
                }
            }
        }
        catch
        {
            return (null, null, []);
        }

        return (
            string.IsNullOrWhiteSpace(id) ? null : id,
            string.IsNullOrWhiteSpace(name) ? null : name,
            requires);
    }

    private static (HashSet<string> WorkshopIds, HashSet<string> ModIds) ParseWorkshopTxt(string path)
    {
        var workshopIds = new HashSet<string>(StringComparer.Ordinal);
        var modIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (string rawLine in File.ReadLines(path))
            {
                Match workshopMatch = WorkshopTxtWorkshopIdRegex.Match(rawLine);
                if (workshopMatch.Success)
                {
                    workshopIds.Add(workshopMatch.Groups[1].Value);
                    continue;
                }

                Match modMatch = WorkshopTxtModIdRegex.Match(rawLine);
                if (modMatch.Success && modMatch.Groups[1].Value.Length <= 128)
                    modIds.Add(modMatch.Groups[1].Value);
            }
        }
        catch
        {
            return (workshopIds, modIds);
        }

        return (workshopIds, modIds);
    }

    private static (HashSet<string> WorkshopIds, HashSet<string> ModIds) ReadNearestWorkshopTxt(
        string modInfoPath,
        string bundleRoot,
        ICollection<string>? warnings)
    {
        string? directory = Path.GetDirectoryName(modInfoPath);
        string bundleFull = Path.GetFullPath(bundleRoot);
        while (!string.IsNullOrWhiteSpace(directory))
        {
            string workshopTxt = Path.Combine(directory, "workshop.txt");
            if (File.Exists(workshopTxt))
                return ParseWorkshopTxt(workshopTxt);

            string fullDirectory = Path.GetFullPath(directory);
            if (string.Equals(fullDirectory, bundleFull, StringComparison.OrdinalIgnoreCase))
                break;

            directory = Path.GetDirectoryName(directory);
        }

        return (
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> SafeEnumerateDirectories(
        string root,
        ICollection<string>? warnings)
    {
        try
        {
            return Directory.EnumerateDirectories(root).ToList();
        }
        catch (Exception ex)
        {
            warnings?.Add($"Could not read folder '{root}': {ex.Message}");
            return Array.Empty<string>();
        }
    }

    private static IEnumerable<string> SafeEnumerateModInfoFiles(
        string root,
        ICollection<string>? warnings)
    {
        try
        {
            return Directory
                .EnumerateFiles(root, "mod.info", SearchOption.AllDirectories)
                .ToList();
        }
        catch (Exception ex)
        {
            warnings?.Add($"Could not read mod metadata under '{root}': {ex.Message}");
            return Array.Empty<string>();
        }
    }

    private static IEnumerable<string> SafeEnumerateWorkshopTxtFiles(
        string root,
        ICollection<string>? warnings)
    {
        try
        {
            return Directory
                .EnumerateFiles(root, "workshop.txt", SearchOption.AllDirectories)
                .ToList();
        }
        catch (Exception ex)
        {
            warnings?.Add($"Could not read workshop.txt under '{root}': {ex.Message}");
            return Array.Empty<string>();
        }
    }

    private static IEnumerable<ModWorkshopCandidate> Deduplicate(
        IEnumerable<ModWorkshopCandidate> candidates)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ModWorkshopCandidate candidate in candidates)
        {
            string key = string.Join(
                "\u001f",
                candidate.ModId,
                candidate.WorkshopId ?? "",
                candidate.SourcePath ?? "");
            if (seen.Add(key))
                yield return candidate;
        }
    }

    private static IEnumerable<string> NormalizeRoots(IEnumerable<string>? roots)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string root in roots ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(root))
                continue;

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(root.Trim().Trim('"'));
            }
            catch
            {
                continue;
            }

            if (Directory.Exists(fullPath) && seen.Add(fullPath))
                yield return fullPath;
        }
    }

    private static void AddRoot(ICollection<string> roots, string child, string? basePath)
    {
        if (string.IsNullOrWhiteSpace(basePath))
            return;

        try
        {
            string root = Path.GetFullPath(Path.Combine(basePath.Trim().Trim('"'), child));
            if (!roots.Contains(root, StringComparer.OrdinalIgnoreCase))
                roots.Add(root);
        }
        catch
        {
            // ignore invalid configured paths
        }
    }

    private static void AddDirectRoot(ICollection<string> roots, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            string root = Path.GetFullPath(path.Trim().Trim('"'));
            if (!roots.Contains(root, StringComparer.OrdinalIgnoreCase))
                roots.Add(root);
        }
        catch
        {
            // ignore invalid configured paths
        }
    }

    /// <summary>
    /// Accepts a Steam library root, a steamapps folder, a workshop folder or the
    /// final content/108600 folder and returns the folder that directly contains Workshop items.
    /// </summary>
    public static string NormalizeWorkshopContentPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "";

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch
        {
            return "";
        }

        if (LooksLikeWorkshopContentRoot(fullPath))
            return fullPath;

        string[] candidates =
        {
            Path.Combine(fullPath, "steamapps", "workshop", "content", ProjectZomboidWorkshopAppId),
            Path.Combine(fullPath, "workshop", "content", ProjectZomboidWorkshopAppId),
            Path.Combine(fullPath, "content", ProjectZomboidWorkshopAppId),
            Path.Combine(fullPath, ProjectZomboidWorkshopAppId)
        };
        foreach (string candidate in candidates)
        {
            if (Directory.Exists(candidate) && LooksLikeWorkshopContentRoot(candidate))
                return candidate;
        }

        return fullPath;
    }

    private static bool LooksLikeWorkshopContentRoot(string path)
    {
        string trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (!string.Equals(
                Path.GetFileName(trimmed),
                ProjectZomboidWorkshopAppId,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string normalized = trimmed
            .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
        return normalized.Contains(
            Path.DirectorySeparatorChar + Path.Combine("workshop", "content") + Path.DirectorySeparatorChar,
            StringComparison.OrdinalIgnoreCase);
    }

    private static string? TryGetDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;

        try
        {
            return Path.GetDirectoryName(Path.GetFullPath(path.Trim().Trim('"')));
        }
        catch
        {
            return null;
        }
    }

    private static string? TryResolveStartBatPath(AppConfig config)
    {
        string startBat = (config.StartBat ?? string.Empty).Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(startBat))
            return null;

        try
        {
            if (Path.IsPathRooted(startBat))
                return Path.GetFullPath(startBat);

            if (string.IsNullOrWhiteSpace(config.ServerPath))
                return null;

            return Path.GetFullPath(Path.Combine(
                config.ServerPath.Trim().Trim('"'),
                startBat));
        }
        catch
        {
            return null;
        }
    }

    private static void AddServerDerivedWorkshopRoots(
        ICollection<string> roots,
        string? serverPath)
    {
        if (string.IsNullOrWhiteSpace(serverPath))
            return;

        string? current;
        try
        {
            current = Path.GetFullPath(serverPath.Trim().Trim('"'));
        }
        catch
        {
            return;
        }

        // Covers both a normal server install and the portable layout where the
        // game files live under <portable>\server\steamapps\...
        for (int depth = 0; depth < 8 && !string.IsNullOrWhiteSpace(current); depth++)
        {
            AddRoot(roots, Path.Combine(
                "steamapps", "workshop", "content", ProjectZomboidWorkshopAppId), current);
            AddRoot(roots, Path.Combine(
                "server", "steamapps", "workshop", "content", ProjectZomboidWorkshopAppId), current);
            AddRoot(roots, Path.Combine(
                "workshop", "content", ProjectZomboidWorkshopAppId), current);
            AddRoot(roots, Path.Combine(
                "server", "workshop", "content", ProjectZomboidWorkshopAppId), current);
            current = Path.GetDirectoryName(current);
        }
    }

    private static List<string> FindSteamRoots()
    {
        var roots = new List<string>();
        void Add(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            try
            {
                string fullPath = Path.GetFullPath(path.Trim().Trim('"'));
                if (!roots.Contains(fullPath, StringComparer.OrdinalIgnoreCase))
                    roots.Add(fullPath);
            }
            catch
            {
                // ignore malformed registry/environment values
            }
        }

        string? programFilesX86 = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
        if (!string.IsNullOrWhiteSpace(programFilesX86))
            Add(Path.Combine(programFilesX86, "Steam"));

        string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
            Add(Path.Combine(programFiles, "Steam"));

        Add(ReadRegistryValue(
            RegistryHive.CurrentUser,
            RegistryView.Default,
            @"Software\Valve\Steam",
            "SteamPath"));
        Add(ReadRegistryValue(
            RegistryHive.LocalMachine,
            RegistryView.Registry64,
            @"SOFTWARE\WOW6432Node\Valve\Steam",
            "InstallPath"));
        Add(ReadRegistryValue(
            RegistryHive.LocalMachine,
            RegistryView.Registry64,
            @"SOFTWARE\Valve\Steam",
            "InstallPath"));

        return roots;
    }

    private static void AddSteamLibraryRoots(
        ICollection<string> workshopRoots,
        string steamRoot)
    {
        AddRoot(workshopRoots, Path.Combine(
            "steamapps", "workshop", "content", ProjectZomboidWorkshopAppId), steamRoot);

        string libraryFolders = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (!File.Exists(libraryFolders))
            return;

        string text;
        try
        {
            text = File.ReadAllText(libraryFolders);
        }
        catch
        {
            return;
        }

        foreach (string library in ParseSteamLibraryPaths(text))
        {
            AddRoot(workshopRoots, Path.Combine(
                "steamapps", "workshop", "content", ProjectZomboidWorkshopAppId), library);
        }
    }

    public static IReadOnlyList<string> ParseSteamLibraryPaths(string? vdfText)
    {
        if (string.IsNullOrWhiteSpace(vdfText))
            return Array.Empty<string>();

        var paths = new List<string>();
        foreach (Match match in Regex.Matches(vdfText, "\"path\"\\s+\"([^\"]+)\""))
        {
            string library = match.Groups[1].Value.Replace("\\\\", "\\").Trim();
            if (string.IsNullOrWhiteSpace(library))
                continue;
            if (!paths.Contains(library, StringComparer.OrdinalIgnoreCase))
                paths.Add(library);
        }

        return paths;
    }

    private static string? ReadRegistryValue(
        RegistryHive hive,
        RegistryView view,
        string subKey,
        string valueName)
    {
        try
        {
            using RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, view);
            using RegistryKey? key = baseKey.OpenSubKey(subKey);
            return key?.GetValue(valueName) as string;
        }
        catch
        {
            return null;
        }
    }
}
