using System.Globalization;
using System.Text.RegularExpressions;

namespace ZomboidManager;

public sealed class ModHealthLink
{
    public string Label { get; init; } = "";
    public string Url { get; init; } = "";
}

public sealed class ModHealthIssue
{
    public string Category { get; init; } = "";
    public string Severity { get; init; } = "warning";
    public string Title { get; init; } = "";
    public string Detail { get; init; } = "";
    public string Suggestion { get; init; } = "";
    public IReadOnlyList<string> ModIds { get; init; } = Array.Empty<string>();
    public IReadOnlyDictionary<string, string> ModNames { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    public string MoveModId { get; init; } = "";
    public string MoveBeforeModId { get; init; } = "";
    public IReadOnlyList<string> WorkshopIds { get; init; } = Array.Empty<string>();
    public IReadOnlyList<ModHealthLink> Links { get; init; } = Array.Empty<ModHealthLink>();
}

public sealed class ModHealthReport
{
    public bool Success { get; init; } = true;
    public string Message { get; init; } = "";
    public string ServerBuild { get; init; } = "";
    public int CheckedMods { get; init; }
    public int CheckedWorkshopItems { get; init; }
    public int ErrorCount { get; init; }
    public int WarningCount { get; init; }
    public IReadOnlyDictionary<string, int> CategoryCounts { get; init; } =
        new Dictionary<string, int>();
    public IReadOnlyList<ModHealthIssue> Issues { get; init; } = Array.Empty<ModHealthIssue>();
}

/// <summary>
/// Read-only health check for enabled server mods. Uses the same local metadata scan as the
/// Mod Manager and reads the active mod.info for the server build, including require,
/// incompatible, loadModAfter/loadModBefore and versionMin/versionMax declarations.
/// </summary>
public static class ModHealthChecker
{
    public const string DefaultServerBuild = "42.23.0";

    private static readonly Regex ValidModIdRegex = new(
        @"^[A-Za-z0-9_.-]+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex VersionFolderRegex = new(
        @"^\d+(?:\.\d+)*$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly Regex ModStorageUsageRegex = new(
        @"\b(getModStorage|ModStorage|getFileReader|getFileWriter)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static ModHealthReport Check(
        IReadOnlyList<string>? configuredWorkshopIds,
        IReadOnlyList<string>? configuredModIds,
        ModWorkshopScanResult? scan,
        string? serverBuild = null,
        string? language = null)
    {
        string T(string key, params object[] values) => AppLocalizer.Format(language, key, values);

        scan ??= new ModWorkshopScanResult(Array.Empty<ModWorkshopCandidate>());
        Version build = ParseVersion(serverBuild) ?? ParseVersion(DefaultServerBuild)!;
        string buildText = serverBuild is not null && ParseVersion(serverBuild) is not null
            ? serverBuild.Trim()
            : DefaultServerBuild;

        List<string> workshopIds = (configuredWorkshopIds ?? Array.Empty<string>())
            .Select(id => (id ?? string.Empty).Trim())
            .Where(id => id.Length > 0)
            .ToList();
        List<string> modIds = (configuredModIds ?? Array.Empty<string>())
            .Select(id => (id ?? string.Empty).Trim())
            .Where(id => id.Length > 0)
            .ToList();

        var issues = new List<ModHealthIssue>();
        var issueKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var configuredWorkshopSet = new HashSet<string>(workshopIds, StringComparer.Ordinal);
        var enabledMods = new HashSet<string>(modIds, StringComparer.OrdinalIgnoreCase);
        var modOrder = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < modIds.Count; i++)
            modOrder.TryAdd(modIds[i], i);

        void AddIssue(ModHealthIssue issue)
        {
            string key = string.Join(
                "\u001f",
                issue.Category,
                issue.Title,
                string.Join("\u001e", issue.ModIds.OrderBy(id => id, StringComparer.OrdinalIgnoreCase)));
            if (issueKeys.Add(key))
                issues.Add(issue);
        }

        // Duplicate list entries are malformed configuration.
        foreach (IGrouping<string, string> group in modIds
                     .GroupBy(id => id, StringComparer.OrdinalIgnoreCase)
                     .Where(g => g.Count() > 1))
        {
            AddIssue(new ModHealthIssue
            {
                Category = "malformed",
                Severity = "warning",
                Title = T("modHealth.dupMod.title", group.Key),
                Detail = T("modHealth.dupMod.detail", group.Key, group.Count()),
                Suggestion = T("modHealth.dupMod.fix"),
                ModIds = new[] { group.Key }
            });
        }
        foreach (IGrouping<string, string> group in workshopIds
                     .GroupBy(id => id, StringComparer.Ordinal)
                     .Where(g => g.Count() > 1))
        {
            AddIssue(new ModHealthIssue
            {
                Category = "malformed",
                Severity = "warning",
                Title = T("modHealth.dupWorkshop.title", group.Key),
                Detail = T("modHealth.dupWorkshop.detail", group.Key, group.Count()),
                Suggestion = T("modHealth.dupWorkshop.fix"),
                WorkshopIds = new[] { group.Key },
                Links = LinksFor(new[] { group.Key })
            });
        }

        // Configured Workshop items that are not present in any scanned local Workshop folder.
        var checkedWorkshop = new HashSet<string>(StringComparer.Ordinal);
        foreach (string workshopId in workshopIds)
        {
            if (!checkedWorkshop.Add(workshopId))
                continue;
            if (scan.FindByWorkshopId(workshopId).Count > 0)
                continue;

            AddIssue(new ModHealthIssue
            {
                Category = "malformed",
                Severity = "warning",
                Title = T("modHealth.noWorkshop.title", workshopId),
                Detail = T("modHealth.noWorkshop.detail"),
                Suggestion = T("modHealth.noWorkshop.fix"),
                WorkshopIds = new[] { workshopId },
                Links = LinksFor(new[] { workshopId })
            });
        }

        // Group local metadata by Mod ID. Steam-description candidates are only used for suggestions.
        var localByMod = new Dictionary<string, List<ModWorkshopCandidate>>(StringComparer.OrdinalIgnoreCase);
        var steamByMod = new Dictionary<string, List<ModWorkshopCandidate>>(StringComparer.OrdinalIgnoreCase);
        foreach (ModWorkshopCandidate candidate in scan.All)
        {
            string id = (candidate.ModId ?? string.Empty).Trim();
            if (id.Length == 0)
                continue;
            Dictionary<string, List<ModWorkshopCandidate>> target =
                candidate.Source == ModMetadataSource.SteamDescription ? steamByMod : localByMod;
            if (!target.TryGetValue(id, out List<ModWorkshopCandidate>? list))
            {
                list = new List<ModWorkshopCandidate>();
                target[id] = list;
            }
            list.Add(candidate);
        }

        var infoCache = new Dictionary<string, ModInfoSelection>(StringComparer.OrdinalIgnoreCase);
        var selectedInfoByMod = new Dictionary<string, ModInfoSelection>(StringComparer.OrdinalIgnoreCase);
        var candidateByMod = new Dictionary<string, ModWorkshopCandidate>(StringComparer.OrdinalIgnoreCase);
        var workshopIdsByMod = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (string modId in modOrder.Keys)
        {
            // The Mods= entry itself can be malformed even when it loads.
            if (build.Major >= 42 && !ValidModIdRegex.IsMatch(modId))
            {
                List<ModWorkshopCandidate> badIdCandidates = localByMod.TryGetValue(modId, out List<ModWorkshopCandidate>? foundBadIdCandidates)
                    ? foundBadIdCandidates
                    : new List<ModWorkshopCandidate>();
                List<string> badIdWorkshops = badIdCandidates
                    .Select(candidate => candidate.WorkshopId)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => id!)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                ModWorkshopCandidate? storageCandidate = badIdCandidates
                    .OrderByDescending(candidate =>
                        !string.IsNullOrWhiteSpace(candidate.WorkshopId)
                        && configuredWorkshopSet.Contains(candidate.WorkshopId!))
                    .FirstOrDefault();
                string? storageRoot = storageCandidate is null
                    ? null
                    : ResolveModRoot(storageCandidate.SourcePath);
                bool? usesModStorage = !string.IsNullOrWhiteSpace(storageRoot) && Directory.Exists(storageRoot)
                    ? ModUsesModStorage(storageRoot!)
                    : null;

                string detail;
                string suggestion;
                if (usesModStorage == true)
                {
                    detail = T("modHealth.badId.detailUsed");
                    suggestion = T("modHealth.badId.fixUsed");
                }
                else if (usesModStorage == false)
                {
                    detail = T("modHealth.badId.detailUnused");
                    suggestion = T("modHealth.badId.fixUnused");
                }
                else
                {
                    detail = T("modHealth.badId.detailUnknown");
                    suggestion = T("modHealth.badId.fixUnknown");
                }

                AddIssue(new ModHealthIssue
                {
                    Category = "malformed",
                    Severity = "warning",
                    Title = T("modHealth.badId.title", modId),
                    Detail = detail,
                    Suggestion = suggestion,
                    ModIds = new[] { modId },
                    WorkshopIds = badIdWorkshops,
                    Links = LinksFor(badIdWorkshops)
                });
            }

            if (!localByMod.TryGetValue(modId, out List<ModWorkshopCandidate>? candidates)
                || candidates.Count == 0)
            {
                List<ModWorkshopCandidate> steamCandidates = steamByMod.TryGetValue(modId, out List<ModWorkshopCandidate>? steamList)
                    ? steamList
                    : new List<ModWorkshopCandidate>();
                List<string> suggestedWorkshops = steamCandidates
                    .Select(candidate => candidate.WorkshopId)
                    .Where(id => !string.IsNullOrWhiteSpace(id))
                    .Select(id => id!)
                    .Distinct(StringComparer.Ordinal)
                    .ToList();
                string suggestion = suggestedWorkshops.Count > 0
                    ? T("modHealth.notInstalled.fixKnown", string.Join(", ", suggestedWorkshops))
                    : T("modHealth.notInstalled.fix");
                AddIssue(new ModHealthIssue
                {
                    Category = "malformed",
                    Severity = "error",
                    Title = T("modHealth.notInstalled.title", modId),
                    Detail = T("modHealth.notInstalled.detail", modId),
                    Suggestion = suggestion,
                    ModIds = new[] { modId },
                    WorkshopIds = suggestedWorkshops,
                    Links = LinksFor(suggestedWorkshops)
                });
                continue;
            }

            // Prefer a copy whose Workshop item is configured; otherwise keep scan order.
            ModWorkshopCandidate chosen = candidates
                .OrderByDescending(candidate =>
                    !string.IsNullOrWhiteSpace(candidate.WorkshopId)
                    && configuredWorkshopSet.Contains(candidate.WorkshopId!))
                .First();
            candidateByMod[modId] = chosen;

            List<string> modWorkshops = candidates
                .Select(candidate => candidate.WorkshopId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            workshopIdsByMod[modId] = modWorkshops;

            string? modRoot = ResolveModRoot(chosen.SourcePath);
            if (string.IsNullOrWhiteSpace(modRoot) || !Directory.Exists(modRoot))
            {
                AddIssue(new ModHealthIssue
                {
                    Category = "malformed",
                    Severity = "warning",
                    Title = T("modHealth.noFiles.title", CandidateName(chosen, modId)),
                    Detail = T("modHealth.noFiles.detail", modId),
                    Suggestion = T("modHealth.noFiles.fix"),
                    ModIds = new[] { modId },
                    WorkshopIds = modWorkshops,
                    Links = LinksFor(modWorkshops)
                });
                continue;
            }

            if (!infoCache.TryGetValue(modRoot!, out ModInfoSelection? selection))
            {
                selection = ReadActiveModInfo(modRoot!, build);
                infoCache[modRoot!] = selection;
            }
            if (selection.Active is null)
            {
                AddIssue(new ModHealthIssue
                {
                    Category = "malformed",
                    Severity = "warning",
                    Title = T("modHealth.noInfo.title", CandidateName(chosen, modId)),
                    Detail = T("modHealth.noInfo.detail", modId, modRoot!),
                    Suggestion = T("modHealth.noInfo.fix"),
                    ModIds = new[] { modId },
                    WorkshopIds = modWorkshops,
                    Links = LinksFor(modWorkshops)
                });
                continue;
            }

            ModInfoData info = selection.Active;
            selectedInfoByMod[modId] = selection;

            if (!string.IsNullOrWhiteSpace(info.Id)
                && !string.Equals(info.Id, modId, StringComparison.OrdinalIgnoreCase))
            {
                AddIssue(new ModHealthIssue
                {
                    Category = "malformed",
                    Severity = "warning",
                    Title = T("modHealth.idMismatch.title", modId),
                    Detail = T("modHealth.idMismatch.detail", modId, info.Id),
                    Suggestion = T("modHealth.idMismatch.fix"),
                    ModIds = new[] { modId },
                    WorkshopIds = modWorkshops,
                    Links = LinksFor(modWorkshops)
                });
            }

            if (selection.IsLegacyRootOnly && build.Major >= 42)
            {
                AddIssue(new ModHealthIssue
                {
                    Category = "version",
                    Severity = "error",
                    Title = T("modHealth.legacy.title", CandidateName(chosen, modId)),
                    Detail = T("modHealth.legacy.detail", buildText),
                    Suggestion = T("modHealth.legacy.fix"),
                    ModIds = new[] { modId },
                    WorkshopIds = modWorkshops,
                    Links = LinksFor(modWorkshops)
                });
            }
            else
            {
                CheckVersionRange(modId, CandidateName(chosen, modId), info, build, buildText, modWorkshops, T, AddIssue);
            }

            if (!string.IsNullOrWhiteSpace(chosen.WorkshopId)
                && chosen.Source == ModMetadataSource.WorkshopContent
                && !configuredWorkshopSet.Contains(chosen.WorkshopId!))
            {
                AddIssue(new ModHealthIssue
                {
                    Category = "malformed",
                    Severity = "warning",
                    Title = T("modHealth.notListed.title", CandidateName(chosen, modId)),
                    Detail = T("modHealth.notListed.detail", modId, chosen.WorkshopId!),
                    Suggestion = T("modHealth.notListed.fix", chosen.WorkshopId!),
                    ModIds = new[] { modId },
                    WorkshopIds = new[] { chosen.WorkshopId! },
                    Links = LinksFor(new[] { chosen.WorkshopId! })
                });
            }
        }

        // Conflict metadata: incompatible= pairs among enabled mods.
        var conflictPairs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string modId in modOrder.Keys)
        {
            if (!selectedInfoByMod.TryGetValue(modId, out ModInfoSelection? selection)
                || selection.Active is null)
                continue;
            ModInfoData info = selection.Active;
            foreach (string other in info.Incompatible)
            {
                if (string.Equals(other, modId, StringComparison.OrdinalIgnoreCase)
                    || !enabledMods.Contains(other))
                    continue;
                string[] pair = new[] { modId, other }
                    .OrderBy(id => id, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
                string pairKey = pair[0] + "\u001f" + pair[1];
                if (!conflictPairs.Add(pairKey))
                    continue;
                string aName = NameOf(modId);
                string bName = NameOf(other);
                List<string> ws = WorkshopIdsFor(modId, other);
                AddIssue(new ModHealthIssue
                {
                    Category = "conflict",
                    Severity = "error",
                    Title = T("modHealth.conflict.title", aName, bName),
                    Detail = T("modHealth.conflict.detail", modId, other),
                    Suggestion = T("modHealth.conflict.fix"),
                    ModIds = pair,
                    WorkshopIds = ws,
                    Links = LinksFor(ws)
                });
            }
        }

        // Required libraries and declared load order.
        foreach (string modId in modOrder.Keys)
        {
            if (!selectedInfoByMod.TryGetValue(modId, out ModInfoSelection? selection)
                || selection.Active is null)
                continue;
            ModInfoData info = selection.Active;
            foreach (string required in info.Requires)
            {
                if (!enabledMods.Contains(required))
                {
                    List<string> depWorkshops = WorkshopIdsForInstalled(required, configuredWorkshopSet, out bool dependencyInstalled);
                    string suggestion;
                    if (dependencyInstalled)
                    {
                        string wsId = depWorkshops.FirstOrDefault() ?? "";
                        bool wsConfigured = wsId.Length > 0 && configuredWorkshopSet.Contains(wsId);
                        suggestion = wsId.Length > 0 && !wsConfigured
                            ? T("modHealth.missing.fixAdd", required, modId, wsId)
                            : T("modHealth.missing.fixEnable", required, modId);
                    }
                    else
                    {
                        suggestion = depWorkshops.Count > 0
                            ? T("modHealth.missing.fixInstallKnown", required, modId, string.Join(", ", depWorkshops))
                            : T("modHealth.missing.fixInstall", required, modId);
                    }
                    AddIssue(new ModHealthIssue
                    {
                        Category = "missing-library",
                        Severity = "error",
                        Title = T("modHealth.missing.title", NameOf(modId), required),
                        Detail = T("modHealth.missing.detail", modId, required),
                        Suggestion = suggestion,
                        ModIds = new[] { modId, required },
                        WorkshopIds = depWorkshops,
                        Links = LinksFor(depWorkshops)
                    });
                }
                else if (modOrder.TryGetValue(required, out int requiredIndex)
                         && modOrder.TryGetValue(modId, out int modIndex)
                         && requiredIndex > modIndex)
                {
                    AddIssue(new ModHealthIssue
                    {
                        Category = "load-order",
                        Severity = "warning",
                        Title = T("modHealth.order.title", required, NameOf(modId)),
                        Detail = T("modHealth.order.detailRequire", modId, required),
                        Suggestion = T("modHealth.order.fix", required, modId),
                        ModIds = new[] { modId, required },
                        MoveModId = required,
                        MoveBeforeModId = modId
                    });
                }
            }

            foreach (string after in info.LoadAfter)
            {
                if (enabledMods.Contains(after)
                    && modOrder.TryGetValue(after, out int afterIndex)
                    && modOrder.TryGetValue(modId, out int modIndex)
                    && afterIndex > modIndex)
                {
                    AddIssue(new ModHealthIssue
                    {
                        Category = "load-order",
                        Severity = "warning",
                        Title = T("modHealth.order.title", after, NameOf(modId)),
                        Detail = T("modHealth.order.detailAfter", modId, after),
                        Suggestion = T("modHealth.order.fix", after, modId),
                        ModIds = new[] { modId, after },
                        MoveModId = after,
                        MoveBeforeModId = modId
                    });
                }
            }

            foreach (string before in info.LoadBefore)
            {
                if (enabledMods.Contains(before)
                    && modOrder.TryGetValue(before, out int beforeIndex)
                    && modOrder.TryGetValue(modId, out int modIndex)
                    && beforeIndex < modIndex)
                {
                    AddIssue(new ModHealthIssue
                    {
                        Category = "load-order",
                        Severity = "warning",
                        Title = T("modHealth.order.title", NameOf(modId), before),
                        Detail = T("modHealth.order.detailBefore", modId, before),
                        Suggestion = T("modHealth.order.fix", modId, before),
                        ModIds = new[] { modId, before },
                        MoveModId = modId,
                        MoveBeforeModId = before
                    });
                }
            }
        }

        foreach (ModHealthIssue issue in issues)
        {
            if (issue.ModIds.Count == 0)
                continue;
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in issue.ModIds)
            {
                if (!names.ContainsKey(id))
                    names[id] = NameOf(id);
            }
            issue.ModNames = names;
        }

        List<ModHealthIssue> ordered = issues
            .OrderBy(issue => SeverityRank(issue.Severity))
            .ThenBy(issue => CategoryRank(issue.Category))
            .ThenBy(issue => issue.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var categoryCounts = ordered
            .GroupBy(issue => issue.Category, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.Count(), StringComparer.OrdinalIgnoreCase);

        return new ModHealthReport
        {
            Success = true,
            Message = "",
            ServerBuild = buildText,
            CheckedMods = modOrder.Count,
            CheckedWorkshopItems = workshopIds.Distinct(StringComparer.Ordinal).Count(),
            ErrorCount = ordered.Count(issue => issue.Severity == "error"),
            WarningCount = ordered.Count(issue => issue.Severity == "warning"),
            CategoryCounts = categoryCounts,
            Issues = ordered
        };

        string NameOf(string id)
        {
            if (candidateByMod.TryGetValue(id, out ModWorkshopCandidate? candidate))
                return CandidateName(candidate, id);
            if (localByMod.TryGetValue(id, out List<ModWorkshopCandidate>? list) && list.Count > 0)
                return CandidateName(list[0], id);
            return id;
        }

        List<string> WorkshopIdsFor(string first, string second)
        {
            var ids = new List<string>();
            if (workshopIdsByMod.TryGetValue(first, out List<string>? firstIds))
                ids.AddRange(firstIds);
            if (workshopIdsByMod.TryGetValue(second, out List<string>? secondIds))
                ids.AddRange(secondIds);
            return ids.Distinct(StringComparer.Ordinal).ToList();
        }

        List<string> WorkshopIdsForInstalled(string id, HashSet<string> configuredWorkshops, out bool installed)
        {
            installed = localByMod.TryGetValue(id, out List<ModWorkshopCandidate>? list) && list.Count > 0;
            if (!installed)
            {
                return steamByMod.TryGetValue(id, out List<ModWorkshopCandidate>? steam)
                    ? steam.Select(c => c.WorkshopId)
                        .Where(ws => !string.IsNullOrWhiteSpace(ws))
                        .Select(ws => ws!)
                        .Distinct(StringComparer.Ordinal)
                        .ToList()
                    : new List<string>();
            }

            List<string> ids = list!
                .Select(c => c.WorkshopId)
                .Where(ws => !string.IsNullOrWhiteSpace(ws))
                .Select(ws => ws!)
                .Distinct(StringComparer.Ordinal)
                .ToList();
            return ids
                .OrderByDescending(ws => configuredWorkshops.Contains(ws))
                .ToList();
        }
    }

    private static bool ModUsesModStorage(string modRoot)
    {
        try
        {
            foreach (string file in Directory.EnumerateFiles(modRoot, "*.lua", SearchOption.AllDirectories))
            {
                try
                {
                    foreach (string rawLine in File.ReadLines(file))
                    {
                        string line = rawLine.Trim();
                        if (line.Length == 0 || line.StartsWith("--", StringComparison.Ordinal))
                            continue;
                        int commentIndex = line.IndexOf("--", StringComparison.Ordinal);
                        string code = commentIndex >= 0 ? line[..commentIndex] : line;
                        if (ModStorageUsageRegex.IsMatch(code))
                            return true;
                    }
                }
                catch
                {
                    // Ignore unreadable Lua files and keep checking the rest.
                }
            }
        }
        catch
        {
            // Ignore unreadable mod folders.
        }
        return false;
    }

    private static void CheckVersionRange(
        string modId,
        string name,
        ModInfoData info,
        Version serverBuild,
        string serverBuildText,
        IReadOnlyList<string> workshopIds,
        Func<string, object[], string> translate,
        Action<ModHealthIssue> addIssue)
    {
        string T(string key, params object[] values) => translate(key, values);

        Version? min = ParseVersion(info.VersionMin);
        Version? max = ParseVersion(info.VersionMax);
        if (min is not null && CompareVersions(serverBuild, min) < 0)
        {
            addIssue(new ModHealthIssue
            {
                Category = "version",
                Severity = "error",
                Title = T("modHealth.min.title", name, info.VersionMin),
                Detail = T("modHealth.min.detail", info.VersionMin, serverBuildText),
                Suggestion = T("modHealth.min.fix"),
                ModIds = new[] { modId },
                WorkshopIds = workshopIds,
                Links = LinksFor(workshopIds)
            });
        }
        if (max is not null && CompareVersions(serverBuild, max) > 0)
        {
            bool build41Only = max.Major < 42;
            addIssue(new ModHealthIssue
            {
                Category = "version",
                Severity = build41Only ? "error" : "warning",
                Title = build41Only
                    ? T("modHealth.max41.title", name)
                    : T("modHealth.max.title", name, info.VersionMax),
                Detail = build41Only
                    ? T("modHealth.max41.detail", info.VersionMax, serverBuildText)
                    : T("modHealth.max.detail", info.VersionMax, serverBuildText),
                Suggestion = build41Only
                    ? T("modHealth.max41.fix", serverBuildText)
                    : T("modHealth.max.fix"),
                ModIds = new[] { modId },
                WorkshopIds = workshopIds,
                Links = LinksFor(workshopIds)
            });
        }
    }

    private static ModInfoSelection ReadActiveModInfo(string modRoot, Version serverBuild)
    {
        var variants = new List<ModInfoVariant>();
        string rootInfo = Path.Combine(modRoot, "mod.info");
        if (File.Exists(rootInfo))
            variants.Add(new ModInfoVariant(rootInfo, "", null));

        try
        {
            foreach (string directory in Directory.EnumerateDirectories(modRoot))
            {
                string leaf = Path.GetFileName(directory);
                string infoPath = Path.Combine(directory, "mod.info");
                if (!File.Exists(infoPath))
                    continue;
                if (string.Equals(leaf, "common", StringComparison.OrdinalIgnoreCase))
                    variants.Add(new ModInfoVariant(infoPath, leaf, null));
                else if (VersionFolderRegex.IsMatch(leaf))
                    variants.Add(new ModInfoVariant(infoPath, leaf, ParseVersion(leaf)));
            }
        }
        catch
        {
            // Ignore unreadable subfolders; parsed variants still work.
        }

        if (variants.Count == 0)
            return new ModInfoSelection(null, false);

        foreach (ModInfoVariant variant in variants)
            variant.Info = ParseModInfo(variant.Path);

        List<ModInfoVariant> numbered = variants
            .Where(v => v.Version is not null)
            .OrderBy(v => v.Version)
            .ToList();
        List<ModInfoVariant> eligible = numbered
            .Where(v => CompareVersions(v.Version!, serverBuild) <= 0)
            .ToList();
        ModInfoVariant? active = eligible.LastOrDefault();
        if (active is null)
        {
            ModInfoVariant? common = variants.FirstOrDefault(v =>
                string.Equals(v.Folder, "common", StringComparison.OrdinalIgnoreCase));
            if (common is not null)
                active = common;
        }
        if (active is null && numbered.Count > 0)
            active = numbered[0];
        ModInfoVariant? root = variants.FirstOrDefault(v => v.Folder.Length == 0);
        if (active is null)
            active = root;
        if (active is null)
            return new ModInfoSelection(null, false);

        bool hasB42Layout = active.Folder.Length > 0
            && (string.Equals(active.Folder, "common", StringComparison.OrdinalIgnoreCase)
                || (active.Version is not null && active.Version.Major >= 42));
        bool legacyRootOnly = root is not null
            && string.Equals(active.Folder, "", StringComparison.Ordinal)
            && !variants.Any(v => v.Folder.Length > 0 && (
                string.Equals(v.Folder, "common", StringComparison.OrdinalIgnoreCase)
                || (v.Version is not null && v.Version.Major >= 42)));
        return new ModInfoSelection(
            active.Info,
            legacyRootOnly,
            active.Path,
            hasB42Layout);
    }

    private static ModInfoData ParseModInfo(string path)
    {
        var info = new ModInfoData { FilePath = path };
        try
        {
            foreach (string rawLine in File.ReadLines(path))
            {
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
                    continue;
                int separator = line.IndexOf('=');
                if (separator <= 0)
                    continue;
                string key = line[..separator].Trim().ToLowerInvariant();
                string value = line[(separator + 1)..].Trim().Trim('"');
                switch (key)
                {
                    case "id":
                        info.Id = value;
                        break;
                    case "name":
                        info.Name = value;
                        break;
                    case "require":
                        AddModIdList(info.Requires, value);
                        break;
                    case "incompatible":
                        AddModIdList(info.Incompatible, value);
                        break;
                    case "loadmodafter":
                    case "loadafter":
                        AddModIdList(info.LoadAfter, value);
                        break;
                    case "loadmodbefore":
                    case "loadbefore":
                        AddModIdList(info.LoadBefore, value);
                        break;
                    case "versionmin":
                        info.VersionMin = value;
                        break;
                    case "versionmax":
                        info.VersionMax = value;
                        break;
                }
            }
        }
        catch
        {
            // Ignore unreadable mod.info and keep whatever was parsed.
        }
        return info;
    }

    private static void AddModIdList(ICollection<string> target, string value)
    {
        foreach (string raw in value.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            string id = raw.Trim().TrimStart('\\').Trim();
            if (id.Length > 0 && !target.Contains(id, StringComparer.OrdinalIgnoreCase))
                target.Add(id);
        }
    }

    private static string? ResolveModRoot(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            return null;
        string path = sourcePath.Trim().Trim('"');
        if (Directory.Exists(path))
            return Path.GetFullPath(path);
        string fileName = Path.GetFileName(path);
        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrWhiteSpace(directory))
            return null;
        if (!string.Equals(fileName, "mod.info", StringComparison.OrdinalIgnoreCase))
            return Path.GetFullPath(directory!);

        string leaf = Path.GetFileName(directory!);
        string? parent = Path.GetDirectoryName(directory!);
        if (parent is not null
            && (string.Equals(leaf, "common", StringComparison.OrdinalIgnoreCase)
                || VersionFolderRegex.IsMatch(leaf))
            && !string.Equals(Path.GetFileName(parent), "mods", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetFullPath(parent);
        }
        return Path.GetFullPath(directory!);
    }

    private static string CandidateName(ModWorkshopCandidate candidate, string fallbackId) =>
        string.IsNullOrWhiteSpace(candidate.DisplayName) ? fallbackId : candidate.DisplayName.Trim();

    private static IReadOnlyList<ModHealthLink> LinksFor(IEnumerable<string> workshopIds) =>
        workshopIds
            .Where(id => !string.IsNullOrWhiteSpace(id) && ModWorkshopScanner.IsNumericWorkshopId(id))
            .Distinct(StringComparer.Ordinal)
            .Select(id => new ModHealthLink
            {
                Label = $"Workshop {id}",
                Url = ManualModMappingHelper.SteamUrl(id)
            })
            .ToList();

    private static int SeverityRank(string severity) => severity switch
    {
        "error" => 0,
        _ => 1
    };

    private static int CategoryRank(string category) => category switch
    {
        "missing-library" => 0,
        "conflict" => 1,
        "load-order" => 2,
        "malformed" => 3,
        "version" => 4,
        _ => 5
    };

    internal static Version? ParseVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        string value = raw.Trim();
        if (value.StartsWith("v", StringComparison.OrdinalIgnoreCase))
            value = value[1..];
        string[] parts = value.Split('.');
        if (parts.Length == 0 || parts.Length > 4)
            return null;
        int[] numbers = new int[4];
        for (int i = 0; i < parts.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int number))
                return null;
            numbers[i] = number;
        }
        return new Version(numbers[0], numbers[1], numbers[2], numbers[3]);
    }

    private static int CompareVersions(Version left, Version right)
    {
        Version a = new(left.Major, Math.Max(0, left.Minor), Math.Max(0, left.Build), Math.Max(0, left.Revision));
        Version b = new(right.Major, Math.Max(0, right.Minor), Math.Max(0, right.Build), Math.Max(0, right.Revision));
        return a.CompareTo(b);
    }

    private sealed class ModInfoData
    {
        public string FilePath { get; init; } = "";
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public List<string> Requires { get; } = new();
        public List<string> Incompatible { get; } = new();
        public List<string> LoadAfter { get; } = new();
        public List<string> LoadBefore { get; } = new();
        public string VersionMin { get; set; } = "";
        public string VersionMax { get; set; } = "";
    }

    private sealed class ModInfoVariant
    {
        public ModInfoVariant(string path, string folder, Version? version)
        {
            Path = path;
            Folder = folder;
            Version = version;
        }

        public string Path { get; }
        public string Folder { get; }
        public Version? Version { get; }
        public ModInfoData? Info { get; set; }
    }

    private sealed class ModInfoSelection
    {
        public ModInfoSelection(ModInfoData? active, bool isLegacyRootOnly, string? activePath = null, bool hasB42Layout = false)
        {
            Active = active;
            IsLegacyRootOnly = isLegacyRootOnly;
            ActivePath = activePath;
            HasB42Layout = hasB42Layout;
        }

        public ModInfoData? Active { get; }
        public bool IsLegacyRootOnly { get; }
        public string? ActivePath { get; }
        public bool HasB42Layout { get; }
    }
}
