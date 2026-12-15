using System.Text.RegularExpressions;

namespace ZomboidManager;

public enum ServerDataPathSource
{
    None,
    ActualCachedir,
    StartBat,
    ExplicitDataPath,
    ZomboidUserPath,
    LastIniFile,
    PortableServerPath,
    SiblingServerPath,
    UserProfile
}

public enum ServerDataPathConflict
{
    None,
    ExplicitPathMissing,
    ExplicitPathLooksLikeInstallFolder,
    AmbiguousAuto
}

public sealed record ServerDataPathResolution(
    string? DataPath,
    ServerDataPathSource Source,
    IReadOnlyList<string> Candidates,
    bool IsRuntimeAuthoritative)
{
    /// <summary>True when the path came from automatic detection rather than a manual override.</summary>
    public bool IsAuto { get; init; }

    /// <summary>True when <see cref="DataPath"/> currently exists as a directory.</summary>
    public bool DataPathExists { get; init; }

    /// <summary>A confident alternative when a saved explicit path looks wrong.</summary>
    public string? SuggestedDataPath { get; init; }

    public ServerDataPathSource SuggestedSource { get; init; }

    public ServerDataPathConflict Conflict { get; init; }

    /// <summary>True when the manual path is the same folder as the auto-detected candidate.</summary>
    public bool MatchesAuto { get; init; }
}

/// <summary>
/// Resolves the Zomboid data folder for a server. A configured Zomboid data path is the user's
/// manual override and is never silently replaced. When it is empty, the resolver follows the
/// current server's BAT -cachedir, portable layouts, INI, and finally known user folders.
/// </summary>
public static class ServerDataPathResolver
{
    private static readonly string[] KnownStartBatNames =
    [
        "Start-Server.bat",
        "StartServer64.bat",
        "StartServer32.bat"
    ];

    private static readonly Regex CachedirRegex = new(
        @"-cachedir\s*=\s*(?:""([^""]*)""|'([^']*)'|(\S+))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex CachedirArgRegex = new(
        @"(?:^|\s)-cachedir\s+(?:""([^""]*)""|'([^']*)'|(\S+))",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private readonly record struct PathCandidate(
        string Path,
        ServerDataPathSource Source,
        int Priority,
        bool AllowMissing);

    private readonly record struct CandidateChoice(PathCandidate? Best, bool IsAmbiguous);

    public static ServerDataPathResolution ResolveRuntime(
        AppConfig config,
        string? startBatPath,
        string? javaCommandLine,
        Func<string, bool>? directoryExists = null)
    {
        Func<string, bool> exists = directoryExists ?? Directory.Exists;

        string? actualCachedir = TryGetCachedirFromCommandLine(javaCommandLine);
        if (!string.IsNullOrWhiteSpace(actualCachedir))
        {
            string path = Path.GetFullPath(actualCachedir);
            return CreateResolution(
                path,
                ServerDataPathSource.ActualCachedir,
                new[] { path },
                isRuntimeAuthoritative: true,
                isAuto: false,
                exists);
        }

        List<PathCandidate> autoCandidates = BuildAutoCandidates(config, startBatPath, exists);
        string? explicitPath = NormalizeExplicit(config.ZomboidDataPath);

        // A cachedir that exists is a real launcher signal. A cachedir that does not exist yet
        // must not override a saved explicit path, or runtime status would watch the wrong root.
        CandidateChoice existingChoice = ChooseCandidate(autoCandidates, exists, requireExisting: true);
        if (existingChoice.Best is { } existingBat && existingBat.Priority == 0)
        {
            var paths = DistinctPaths(autoCandidates).ToList();
            if (explicitPath is not null
                && !paths.Contains(explicitPath, StringComparer.OrdinalIgnoreCase))
            {
                paths.Add(explicitPath);
            }

            return CreateResolution(
                existingBat.Path,
                existingBat.Source,
                paths,
                isRuntimeAuthoritative: false,
                isAuto: explicitPath is null,
                exists);
        }

        if (explicitPath is not null)
            return BuildExplicitResolution(explicitPath, autoCandidates, exists);

        CandidateChoice choice = ChooseCandidate(autoCandidates, exists);
        return BuildAutoResolution(autoCandidates, choice, exists);
    }

    public static ServerDataPathResolution ResolveConfigured(
        AppConfig config,
        Func<string, bool>? directoryExists = null)
    {
        Func<string, bool> exists = directoryExists ?? Directory.Exists;
        List<PathCandidate> autoCandidates = BuildAutoCandidates(config, runtimeStartBatPath: null, exists);
        string? explicitPath = NormalizeExplicit(config.ZomboidDataPath);

        if (explicitPath is not null)
            return BuildExplicitResolution(explicitPath, autoCandidates, exists);

        return BuildAutoResolution(
            autoCandidates,
            ChooseCandidate(autoCandidates, exists),
            exists);
    }

    private static List<PathCandidate> BuildAutoCandidates(
        AppConfig config,
        string? runtimeStartBatPath,
        Func<string, bool> directoryExists)
    {
        var candidates = new List<PathCandidate>();
        AddBatCandidates(candidates, config, runtimeStartBatPath);

        // The loaded INI is the most specific server clue. It must beat a stale portable
        // <ServerPath>\Zomboid, but an INI from outside ServerPath is only a last-resort
        // fallback so another installation cannot override local data.
        string? lastIniDataPath = TryGetFromLastIni(config.LastIniFilePath);
        AddAutoCandidate(
            candidates,
            lastIniDataPath,
            ServerDataPathSource.LastIniFile,
            priority: 1,
            requireStrongDataRoot: true,
            requireRelatedToServer: true,
            config,
            directoryExists);

        AddAutoCandidate(
            candidates,
            lastIniDataPath,
            ServerDataPathSource.LastIniFile,
            priority: 5,
            requireStrongDataRoot: true,
            requireRelatedToServer: false,
            config,
            directoryExists);

        AddAutoCandidate(
            candidates,
            Combine(config.ServerPath, "Zomboid"),
            ServerDataPathSource.PortableServerPath,
            priority: 2,
            requireStrongDataRoot: true,
            requireRelatedToServer: false,
            config,
            directoryExists);

        AddAutoCandidate(
            candidates,
            GetSiblingZomboid(config.ServerPath),
            ServerDataPathSource.SiblingServerPath,
            priority: 2,
            requireStrongDataRoot: true,
            requireRelatedToServer: false,
            config,
            directoryExists);

        AddAutoCandidate(
            candidates,
            config.ZomboidUserPath,
            ServerDataPathSource.ZomboidUserPath,
            priority: 3,
            requireStrongDataRoot: true,
            requireRelatedToServer: false,
            config,
            directoryExists);

        AddAutoCandidate(
            candidates,
            Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Zomboid"),
            ServerDataPathSource.UserProfile,
            priority: 4,
            requireStrongDataRoot: true,
            requireRelatedToServer: false,
            config,
            directoryExists);

        return candidates;
    }

    private static void AddBatCandidates(
        List<PathCandidate> candidates,
        AppConfig config,
        string? runtimeStartBatPath)
    {
        string? selectedBat = NormalizeFullPath(
            !string.IsNullOrWhiteSpace(runtimeStartBatPath)
                ? runtimeStartBatPath
                : ResolveStartBatPath(config));

        var cachedirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool selectedBatProvidedPath = false;

        if (selectedBat is not null)
        {
            string? selectedCachedir = NormalizeFullPath(TryGetCachedirFromBat(selectedBat));
            if (selectedCachedir is not null)
            {
                cachedirs.Add(selectedCachedir);
                selectedBatProvidedPath = true;
            }
        }

        // Only scan the well-known launcher names when the selected BAT is also a known launcher
        // (for example StartServer64 delegated by Start-Server). A custom launcher without a
        // cachedir must not inherit a stale path from another BAT in the folder.
        bool selectedBatIsKnown = selectedBat is not null && KnownStartBatNames.Any(
            name => string.Equals(Path.GetFileName(selectedBat), name, StringComparison.OrdinalIgnoreCase));

        if (!selectedBatProvidedPath
            && (selectedBat is null || selectedBatIsKnown)
            && !string.IsNullOrWhiteSpace(config.ServerPath))
        {
            foreach (string name in KnownStartBatNames)
            {
                string? batPath = NormalizeFullPath(Combine(config.ServerPath, name));
                if (batPath is null || string.Equals(batPath, selectedBat, StringComparison.OrdinalIgnoreCase))
                    continue;

                string? cachedir = NormalizeFullPath(TryGetCachedirFromBat(batPath));
                if (cachedir is not null)
                    cachedirs.Add(cachedir);
            }
        }

        foreach (string cachedir in cachedirs)
            AddOrMerge(candidates, cachedir, ServerDataPathSource.StartBat, priority: 0, allowMissing: true);
    }

    private static void AddAutoCandidate(
        List<PathCandidate> candidates,
        string? rawPath,
        ServerDataPathSource source,
        int priority,
        bool requireStrongDataRoot,
        bool requireRelatedToServer,
        AppConfig config,
        Func<string, bool> directoryExists)
    {
        string? path = NormalizeFullPath(rawPath);
        if (path is null)
            return;

        if (requireStrongDataRoot && !HasStrongDataRoot(path, directoryExists))
            return;

        if (requireRelatedToServer && !IsRelatedToServerPath(path, config.ServerPath))
            return;

        AddOrMerge(candidates, path, source, priority, allowMissing: false);
    }

    private static void AddOrMerge(
        List<PathCandidate> candidates,
        string path,
        ServerDataPathSource source,
        int priority,
        bool allowMissing)
    {
        int index = candidates.FindIndex(candidate =>
            string.Equals(candidate.Path, path, StringComparison.OrdinalIgnoreCase));

        if (index >= 0)
        {
            PathCandidate existing = candidates[index];
            int mergedPriority = Math.Min(existing.Priority, priority);
            bool mergedAllowMissing = existing.AllowMissing || allowMissing;
            if (mergedPriority != existing.Priority || mergedAllowMissing != existing.AllowMissing)
                candidates[index] = existing with { Priority = mergedPriority, AllowMissing = mergedAllowMissing };
            return;
        }

        candidates.Add(new PathCandidate(path, source, priority, allowMissing));
    }

    private static CandidateChoice ChooseCandidate(
        List<PathCandidate> candidates,
        Func<string, bool> directoryExists,
        bool requireExisting = false)
    {
        foreach (int priority in candidates.Select(candidate => candidate.Priority).Distinct().OrderBy(value => value))
        {
            List<PathCandidate> group = candidates
                .Where(candidate => candidate.Priority == priority)
                .Where(candidate => requireExisting
                    ? SafeDirectoryExists(candidate.Path, directoryExists)
                    : candidate.AllowMissing || SafeDirectoryExists(candidate.Path, directoryExists))
                .ToList();
            if (group.Count == 0)
                continue;

            int distinctPaths = group
                .Select(candidate => candidate.Path)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Count();

            if (distinctPaths == 1)
                return new CandidateChoice(group[0], IsAmbiguous: false);

            return new CandidateChoice(null, IsAmbiguous: true);
        }

        return new CandidateChoice(null, IsAmbiguous: false);
    }

    private static ServerDataPathResolution BuildExplicitResolution(
        string explicitPath,
        List<PathCandidate> autoCandidates,
        Func<string, bool> directoryExists)
    {
        bool explicitExists = SafeDirectoryExists(explicitPath, directoryExists);
        bool hasDataMarkers = HasStrongDataRoot(explicitPath, directoryExists);
        ServerDataPathConflict conflict = ServerDataPathConflict.None;

        if (!explicitExists)
            conflict = ServerDataPathConflict.ExplicitPathMissing;
        else if (!hasDataMarkers && IsInstallFolderName(explicitPath))
            conflict = ServerDataPathConflict.ExplicitPathLooksLikeInstallFolder;

        CandidateChoice autoChoice = ChooseCandidate(autoCandidates, directoryExists);
        PathCandidate? suggestion = conflict == ServerDataPathConflict.None ? null : autoChoice.Best;
        bool matchesAuto = autoChoice.Best is { } auto && PathsEqual(explicitPath, auto.Path);

        var paths = new List<string> { explicitPath };
        paths.AddRange(DistinctPaths(autoCandidates));

        return CreateResolution(
            explicitPath,
            ServerDataPathSource.ExplicitDataPath,
            paths,
            isRuntimeAuthoritative: false,
            isAuto: false,
            directoryExists,
            suggestion?.Path,
            suggestion?.Source ?? ServerDataPathSource.None,
            conflict,
            matchesAuto);
    }

    private static ServerDataPathResolution BuildAutoResolution(
        List<PathCandidate> autoCandidates,
        CandidateChoice choice,
        Func<string, bool> directoryExists)
    {
        IReadOnlyList<string> paths = DistinctPaths(autoCandidates);
        if (choice.Best is { } best)
        {
            return CreateResolution(
                best.Path,
                best.Source,
                paths,
                isRuntimeAuthoritative: false,
                isAuto: true,
                directoryExists);
        }

        return CreateResolution(
            null,
            ServerDataPathSource.None,
            paths,
            isRuntimeAuthoritative: false,
            isAuto: true,
            directoryExists,
            conflict: choice.IsAmbiguous
                ? ServerDataPathConflict.AmbiguousAuto
                : ServerDataPathConflict.None);
    }

    private static ServerDataPathResolution CreateResolution(
        string? dataPath,
        ServerDataPathSource source,
        IEnumerable<string> candidates,
        bool isRuntimeAuthoritative,
        bool isAuto,
        Func<string, bool> directoryExists,
        string? suggestedDataPath = null,
        ServerDataPathSource suggestedSource = ServerDataPathSource.None,
        ServerDataPathConflict conflict = ServerDataPathConflict.None,
        bool matchesAuto = false)
    {
        string[] distinctCandidates = candidates
            .Where(candidate => !string.IsNullOrWhiteSpace(candidate))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new ServerDataPathResolution(dataPath, source, distinctCandidates, isRuntimeAuthoritative)
        {
            IsAuto = isAuto,
            DataPathExists = !string.IsNullOrWhiteSpace(dataPath) && SafeDirectoryExists(dataPath, directoryExists),
            SuggestedDataPath = suggestedDataPath,
            SuggestedSource = suggestedSource,
            Conflict = conflict,
            MatchesAuto = matchesAuto
        };
    }

    private static bool HasStrongDataRoot(string path, Func<string, bool> directoryExists) =>
        SafeDirectoryExists(Path.Combine(path, "Server"), directoryExists)
        || SafeDirectoryExists(Path.Combine(path, "db"), directoryExists)
        || SafeDirectoryExists(Path.Combine(path, "Saves", "Multiplayer"), directoryExists);

    private static bool IsRelatedToServerPath(string root, string? serverPath)
    {
        if (string.IsNullOrWhiteSpace(serverPath))
            return true;

        string? server = NormalizeFullPath(serverPath);
        if (server is null)
            return true;

        if (string.Equals(root, server, StringComparison.OrdinalIgnoreCase))
            return true;

        if (IsUnder(root, server))
            return true;

        string? parent = Path.GetDirectoryName(server);
        if (parent is not null)
        {
            string? sibling = NormalizeFullPath(Path.Combine(parent, "Zomboid"));
            if (string.Equals(root, sibling, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool IsUnder(string path, string root)
    {
        string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                        + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetSiblingZomboid(string? serverPath)
    {
        string? server = NormalizeFullPath(serverPath);
        if (server is null || !IsInstallFolderName(server))
            return null;

        string? parent = Path.GetDirectoryName(server);
        return string.IsNullOrWhiteSpace(parent) ? null : Path.Combine(parent, "Zomboid");
    }

    private static bool IsInstallFolderName(string path) =>
        string.Equals(
            Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            "server",
            StringComparison.OrdinalIgnoreCase);

    private static string? ResolveStartBatPath(AppConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.StartBat))
            return null;

        if (Path.IsPathRooted(config.StartBat))
            return NormalizeFullPath(config.StartBat);

        if (string.IsNullOrWhiteSpace(config.ServerPath))
            return null;

        return NormalizeFullPath(Combine(config.ServerPath, config.StartBat));
    }

    private static string? NormalizeExplicit(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string path = value.Trim().Trim('"');
        return string.IsNullOrWhiteSpace(path) ? null : path;
    }

    private static bool PathsEqual(string left, string right)
    {
        string? normalizedLeft = NormalizeFullPath(left);
        string? normalizedRight = NormalizeFullPath(right);
        return normalizedLeft is not null
               && normalizedRight is not null
               && string.Equals(normalizedLeft, normalizedRight, StringComparison.OrdinalIgnoreCase);
    }

    private static string? NormalizeFullPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string path = value.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(path) || path.Contains('%', StringComparison.Ordinal))
            return null;

        try
        {
            return TrimTrailingSeparators(Path.GetFullPath(path));
        }
        catch
        {
            return null;
        }
    }

    private static string TrimTrailingSeparators(string path)
    {
        string root = Path.GetPathRoot(path) ?? string.Empty;
        if (path.Length <= root.Length)
            return path;

        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static bool SafeDirectoryExists(string path, Func<string, bool> directoryExists)
    {
        try
        {
            return directoryExists(path);
        }
        catch
        {
            return false;
        }
    }

    private static IReadOnlyList<string> DistinctPaths(IEnumerable<PathCandidate> candidates) =>
        candidates
            .Select(candidate => candidate.Path)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    public static string? TryGetCachedirFromCommandLine(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
            return null;

        Match match = CachedirRegex.Match(commandLine);
        if (!match.Success)
            match = CachedirArgRegex.Match(commandLine);
        if (!match.Success)
            return null;

        string value = FirstGroupValue(match);
        return NormalizePath(value, baseDirectory: null);
    }

    public static string? TryGetCachedirFromBat(string? batPath)
    {
        if (string.IsNullOrWhiteSpace(batPath) || !File.Exists(batPath))
            return null;

        try
        {
            return TryGetCachedirFromBatText(File.ReadAllText(batPath), batPath);
        }
        catch
        {
            return null;
        }
    }

    public static string? TryGetCachedirFromBatText(string batText, string batPath)
    {
        if (string.IsNullOrWhiteSpace(batText) || string.IsNullOrWhiteSpace(batPath))
            return null;

        string? batDirectory = Path.GetDirectoryName(Path.GetFullPath(batPath));
        if (string.IsNullOrWhiteSpace(batDirectory))
            return null;

        var results = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in batText.Split('\n'))
        {
            if (IsBatchComment(line))
                continue;

            foreach (Match match in CachedirRegex.Matches(line))
                AddCachedirResult(FirstGroupValue(match), batDirectory, results);

            foreach (Match match in CachedirArgRegex.Matches(line))
                AddCachedirResult(FirstGroupValue(match), batDirectory, results);
        }

        return results.Count == 1 ? results.First() : null;
    }

    private static void AddCachedirResult(string raw, string batDirectory, HashSet<string> results)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return;

        // The space-separated regex can capture "=" from "-cachedir = \"path\"".
        // The equals form is handled by CachedirRegex, so ignore this fragment.
        if (raw.TrimStart().StartsWith('='))
            return;

        if (raw.Contains('~', StringComparison.Ordinal))
        {
            string? expanded = ExpandBatchFolder(raw, batDirectory);
            if (string.IsNullOrWhiteSpace(expanded))
                return;
            raw = expanded;
        }
        else if (raw.Contains('%'))
        {
            // Unresolved %VARIABLE% — do not guess.
            return;
        }

        string? normalized = NormalizePath(raw, batDirectory);
        if (!string.IsNullOrWhiteSpace(normalized))
            results.Add(normalized);
    }

    private static bool IsBatchComment(string line)
    {
        string trimmed = line.TrimStart();
        if (trimmed.StartsWith("::", StringComparison.Ordinal))
            return true;

        string directive = trimmed.TrimStart('@');
        return directive.StartsWith("rem", StringComparison.OrdinalIgnoreCase)
               && (directive.Length == 3 || char.IsWhiteSpace(directive[3]));
    }

    private static string? ExpandBatchFolder(string raw, string batDirectory)
    {
        string value = Regex.Replace(
            raw,
            @"%~dp0\\?",
            _ => batDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                 + Path.DirectorySeparatorChar,
            RegexOptions.IgnoreCase);

        return value.Contains('%', StringComparison.Ordinal) ? null : value;
    }

    private static string? NormalizePath(string? value, string? baseDirectory)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        string path = value.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(path) || path.Contains('%', StringComparison.Ordinal))
            return null;

        try
        {
            if (!Path.IsPathRooted(path))
            {
                if (string.IsNullOrWhiteSpace(baseDirectory))
                    return null;
                path = Path.Combine(baseDirectory, path);
            }

            return TrimTrailingSeparators(Path.GetFullPath(path));
        }
        catch
        {
            return null;
        }
    }

    private static string? TryGetFromLastIni(string? lastIniPath)
    {
        if (string.IsNullOrWhiteSpace(lastIniPath))
            return null;

        try
        {
            string fullPath = Path.GetFullPath(lastIniPath.Trim().Trim('"'));
            string? serverDirectory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrWhiteSpace(serverDirectory)
                || !string.Equals(Path.GetFileName(serverDirectory), "Server", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return Path.GetDirectoryName(serverDirectory);
        }
        catch
        {
            return null;
        }
    }

    private static string? Combine(string? basePath, string child)
    {
        if (string.IsNullOrWhiteSpace(basePath))
            return null;

        try
        {
            return TrimTrailingSeparators(Path.GetFullPath(Path.Combine(basePath.Trim().Trim('"'), child)));
        }
        catch
        {
            return null;
        }
    }

    private static string FirstGroupValue(Match match)
    {
        for (int i = 1; i < match.Groups.Count; i++)
        {
            if (match.Groups[i].Success)
                return match.Groups[i].Value;
        }

        return string.Empty;
    }
}
