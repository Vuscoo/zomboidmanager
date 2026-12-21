namespace ZomboidManager;

public sealed class ModListRow
{
    public int Index { get; init; }
    public string ModId { get; init; } = "";
    public string Name { get; init; } = "";
    public string? WorkshopId { get; init; }
    public bool ManualMapping { get; init; }
    /// <summary>linked, manual, local, unknown or ambiguous.</summary>
    public string Status { get; init; } = "unknown";
    public string SteamUrl { get; init; } = "";
    public int OptionCount { get; set; }
    public int EnabledOptionCount { get; set; }
}

public sealed class ModListOption
{
    public string ModId { get; init; } = "";
    public string Name { get; init; } = "";
    public bool Enabled { get; init; }
    /// <summary>1-based position in Mods= when enabled, otherwise 0.</summary>
    public int Index { get; init; }
}

public sealed class ModListMultiOptionGroup
{
    public string WorkshopId { get; init; } = "";
    public string Name { get; init; } = "";
    public string SteamUrl { get; init; } = "";
    public IReadOnlyList<ModListOption> Options { get; init; } = Array.Empty<ModListOption>();
}

public sealed class ModWorkshopOnlyItem
{
    public string WorkshopId { get; init; } = "";
    public string Name { get; init; } = "";
    public string SteamUrl { get; init; } = "";
}

public sealed class ModListPresentation
{
    public IReadOnlyList<ModListRow> Rows { get; init; } = Array.Empty<ModListRow>();
    public IReadOnlyList<ModWorkshopOnlyItem> WorkshopOnly { get; init; } = Array.Empty<ModWorkshopOnlyItem>();
    public IReadOnlyList<ModListMultiOptionGroup> MultiOptionGroups { get; init; } = Array.Empty<ModListMultiOptionGroup>();
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}



/// <summary>
/// Builds the Mod Manager view from the configured Mods= order and installed mod metadata.
/// There is no positional pairing between WorkshopItems= and Mods=.
/// </summary>
public static class ModListPresenter
{
    public static ModListPresentation Build(
        IReadOnlyList<string>? workshopIds,
        IReadOnlyList<string>? modIds,
        ModWorkshopScanResult? scan,
        IEnumerable<ManualModMapping>? mappings)
    {
        scan ??= new ModWorkshopScanResult(Array.Empty<ModWorkshopCandidate>());
        List<ManualModMapping> normalizedMappings = ManualModMappingHelper.Normalize(mappings);
        List<string> configuredWorkshops = (workshopIds ?? Array.Empty<string>())
            .Select(id => (id ?? string.Empty).Trim())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToList();
        List<string> configuredMods = (modIds ?? Array.Empty<string>())
            .Select(id => (id ?? string.Empty).Trim())
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .ToList();

        var configuredWorkshopSet = new HashSet<string>(
            configuredWorkshops,
            StringComparer.Ordinal);
        var rows = new List<ModListRow>();
        int index = 1;
        foreach (string modId in configuredMods)
        {
            ModListRow row = ResolveRow(
                index++,
                modId,
                scan,
                normalizedMappings,
                configuredWorkshopSet);
            rows.Add(row);
        }

        var attachedWorkshops = new HashSet<string>(
            rows
                .Select(row => row.WorkshopId)
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Select(id => id!),
            StringComparer.Ordinal);

        var workshopOnly = new List<ModWorkshopOnlyItem>();
        foreach (string workshopId in configuredWorkshops.Distinct(StringComparer.Ordinal))
        {
            if (attachedWorkshops.Contains(workshopId))
                continue;

            ModWorkshopCandidate? candidate = scan
                .FindByWorkshopId(workshopId)
                .FirstOrDefault();
            workshopOnly.Add(new ModWorkshopOnlyItem
            {
                WorkshopId = workshopId,
                Name = string.IsNullOrWhiteSpace(candidate?.DisplayName)
                    ? workshopId
                    : candidate!.DisplayName,
                SteamUrl = ManualModMappingHelper.SteamUrl(workshopId)
            });
        }

        var enabledPositions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < configuredMods.Count; i++)
            enabledPositions.TryAdd(configuredMods[i], i + 1);

        List<ModListMultiOptionGroup> multiOptionGroups = BuildMultiOptionGroups(
            rows,
            enabledPositions,
            scan,
            normalizedMappings);
        var groupByWorkshop = multiOptionGroups.ToDictionary(
            group => group.WorkshopId,
            StringComparer.Ordinal);
        foreach (ModListRow row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.WorkshopId)
                || !groupByWorkshop.TryGetValue(row.WorkshopId!, out ModListMultiOptionGroup? group))
            {
                continue;
            }
            row.OptionCount = group.Options.Count;
            row.EnabledOptionCount = group.Options.Count(option => option.Enabled);
        }

        return new ModListPresentation
        {
            Rows = rows,
            WorkshopOnly = workshopOnly,
            MultiOptionGroups = multiOptionGroups,
            Warnings = scan.Warnings
        };
    }

    private static List<ModListMultiOptionGroup> BuildMultiOptionGroups(
        IReadOnlyList<ModListRow> rows,
        IReadOnlyDictionary<string, int> enabledPositions,
        ModWorkshopScanResult scan,
        IReadOnlyList<ManualModMapping> mappings)
    {
        var orderedWorkshops = new List<string>();
        var seenWorkshops = new HashSet<string>(StringComparer.Ordinal);
        var rowsByWorkshop = new Dictionary<string, List<ModListRow>>(StringComparer.Ordinal);
        foreach (ModListRow row in rows)
        {
            if (string.IsNullOrWhiteSpace(row.WorkshopId))
                continue;
            if (seenWorkshops.Add(row.WorkshopId!))
            {
                orderedWorkshops.Add(row.WorkshopId!);
                rowsByWorkshop[row.WorkshopId!] = new List<ModListRow>();
            }
            rowsByWorkshop[row.WorkshopId!].Add(row);
        }

        var groups = new List<ModListMultiOptionGroup>();
        foreach (string workshopId in orderedWorkshops)
        {
            var optionsById = new Dictionary<string, ModListOption>(StringComparer.OrdinalIgnoreCase);
            void AddOption(string? modId, string? name)
            {
                string id = (modId ?? string.Empty).Trim();
                if (id.Length == 0)
                    return;
                bool enabled = enabledPositions.TryGetValue(id, out int position);
                int index = enabled ? position : 0;
                string resolvedName = FirstName(name, id);
                optionsById[id] = new ModListOption
                {
                    ModId = id,
                    Name = resolvedName,
                    Enabled = enabled,
                    Index = index
                };
            }

            // Enabled rows carry the active names; installed candidates add options that are not enabled.
            foreach (ModListRow row in rowsByWorkshop[workshopId])
                AddOption(row.ModId, row.Name);
            foreach (ModWorkshopCandidate candidate in scan.FindByWorkshopId(workshopId))
                AddOption(candidate.ModId, candidate.DisplayName);

            if (optionsById.Count < 2)
                continue;

            List<ModListOption> options = optionsById.Values
                .OrderByDescending(option => option.Enabled)
                .ThenBy(option => option.Enabled ? option.Index : int.MaxValue)
                .ThenBy(option => option.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(option => option.ModId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            string mappingName = mappings
                .Where(mapping => string.Equals(mapping.WorkshopId, workshopId, StringComparison.Ordinal)
                    && !string.IsNullOrWhiteSpace(mapping.DisplayName))
                .Select(mapping => mapping.DisplayName.Trim())
                .FirstOrDefault() ?? "";
            groups.Add(new ModListMultiOptionGroup
            {
                WorkshopId = workshopId,
                Name = mappingName.Length > 0 ? mappingName : PackageLabel(options),
                SteamUrl = ManualModMappingHelper.SteamUrl(workshopId),
                Options = options
            });
        }

        return groups;
    }

    private static string PackageLabel(IReadOnlyList<ModListOption> options)
    {
        List<string> names = options
            .Select(option => option.Name)
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (names.Count == 0)
            return options[0].ModId;

        string prefix = names[0];
        foreach (string name in names.Skip(1))
        {
            int length = 0;
            int max = Math.Min(prefix.Length, name.Length);
            while (length < max
                   && char.ToLowerInvariant(prefix[length]) == char.ToLowerInvariant(name[length]))
            {
                length++;
            }
            prefix = prefix[..length];
            if (prefix.Length == 0)
                break;
        }

        // Do not end a short label in the middle of a word (for example "'93 Chevrolet S").
        if (prefix.Length > 0
            && names.Any(name => name.Length > prefix.Length && char.IsLetterOrDigit(name[prefix.Length]))
            && char.IsLetterOrDigit(prefix[^1]))
        {
            int cut = prefix.Length - 1;
            while (cut > 0 && char.IsLetterOrDigit(prefix[cut]))
                cut--;
            prefix = prefix[..(cut + 1)];
        }

        prefix = prefix.Trim().TrimEnd('-', ':', '/', ',', '(', '[').Trim();
        if (prefix.Contains('[') && !prefix.Contains(']'))
            prefix = prefix[..prefix.LastIndexOf('[')].Trim().TrimEnd('-', ':', '/', ',').Trim();
        if (prefix.Length >= 3 && prefix.Any(char.IsLetterOrDigit))
            return prefix;
        return options[0].Name;
    }

    private static ModListRow ResolveRow(
        int index,
        string modId,
        ModWorkshopScanResult scan,
        IReadOnlyList<ManualModMapping> mappings,
        IReadOnlySet<string> configuredWorkshops)
    {
        List<ManualModMapping> matchingMappings = mappings
            .Where(mapping => mapping.ModIds.Contains(modId, StringComparer.OrdinalIgnoreCase))
            .ToList();
        List<string> mappingWorkshops = matchingMappings
            .Select(mapping => mapping.WorkshopId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        // A mapping only counts as active when its Workshop item is in WorkshopItems=.
        List<string> configuredMappingWorkshops = mappingWorkshops
            .Where(configuredWorkshops.Contains)
            .ToList();

        if (configuredMappingWorkshops.Count == 1)
        {
            string workshopId = configuredMappingWorkshops[0];
            ModWorkshopCandidate? candidate = scan
                .FindByWorkshopId(workshopId)
                .FirstOrDefault(c => string.Equals(
                    c.ModId,
                    modId,
                    StringComparison.OrdinalIgnoreCase));
            ManualModMapping mapping = matchingMappings.First(m =>
                string.Equals(m.WorkshopId, workshopId, StringComparison.Ordinal));
            return new ModListRow
            {
                Index = index,
                ModId = modId,
                Name = FirstName(candidate?.DisplayName, mapping.DisplayName, modId),
                WorkshopId = workshopId,
                ManualMapping = true,
                Status = "manual",
                SteamUrl = ManualModMappingHelper.SteamUrl(workshopId)
            };
        }

        if (configuredMappingWorkshops.Count > 1)
        {
            return new ModListRow
            {
                Index = index,
                ModId = modId,
                Name = modId,
                WorkshopId = null,
                ManualMapping = true,
                Status = "ambiguous"
            };
        }

        IReadOnlyList<ModWorkshopCandidate> candidates = scan.Find(modId);
        List<string> candidateWorkshops = candidates
            .Select(candidate => candidate.WorkshopId)
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        List<string> configuredCandidates = candidateWorkshops
            .Where(configuredWorkshops.Contains)
            .ToList();

        if (configuredCandidates.Count == 1)
        {
            ModWorkshopCandidate? chosen = candidates.FirstOrDefault(candidate =>
                string.Equals(candidate.WorkshopId, configuredCandidates[0], StringComparison.Ordinal)
                && string.Equals(candidate.ModId, modId, StringComparison.OrdinalIgnoreCase));
            return new ModListRow
            {
                Index = index,
                ModId = modId,
                Name = FirstName(chosen?.DisplayName, modId),
                WorkshopId = configuredCandidates[0],
                ManualMapping = false,
                Status = "linked",
                SteamUrl = ManualModMappingHelper.SteamUrl(configuredCandidates[0])
            };
        }

        if (configuredCandidates.Count > 1)
        {
            return new ModListRow
            {
                Index = index,
                ModId = modId,
                Name = FirstName(candidates.FirstOrDefault()?.DisplayName, modId),
                WorkshopId = null,
                ManualMapping = false,
                Status = "ambiguous"
            };
        }

        if (candidateWorkshops.Count == 1)
        {
            ModWorkshopCandidate? chosen = candidates.FirstOrDefault(candidate =>
                string.Equals(candidate.WorkshopId, candidateWorkshops[0], StringComparison.Ordinal)
                && string.Equals(candidate.ModId, modId, StringComparison.OrdinalIgnoreCase));
            return new ModListRow
            {
                Index = index,
                ModId = modId,
                Name = FirstName(chosen?.DisplayName, modId),
                WorkshopId = candidateWorkshops[0],
                ManualMapping = false,
                Status = "unconfigured",
                SteamUrl = ManualModMappingHelper.SteamUrl(candidateWorkshops[0])
            };
        }

        if (candidateWorkshops.Count > 1)
        {
            return new ModListRow
            {
                Index = index,
                ModId = modId,
                Name = FirstName(candidates.FirstOrDefault()?.DisplayName, modId),
                WorkshopId = null,
                ManualMapping = false,
                Status = "ambiguous"
            };
        }

        ModWorkshopCandidate? local = candidates.FirstOrDefault();
        if (local is not null)
        {
            return new ModListRow
            {
                Index = index,
                ModId = modId,
                Name = FirstName(local.DisplayName, modId),
                WorkshopId = null,
                ManualMapping = false,
                Status = "local"
            };
        }

        if (mappingWorkshops.Count == 1)
        {
            // Mapped to a Workshop item that is not in WorkshopItems= (and nothing was scanned).
            return new ModListRow
            {
                Index = index,
                ModId = modId,
                Name = FirstName(matchingMappings[0].DisplayName, modId),
                WorkshopId = mappingWorkshops[0],
                ManualMapping = true,
                Status = "unconfigured",
                SteamUrl = ManualModMappingHelper.SteamUrl(mappingWorkshops[0])
            };
        }

        return new ModListRow
        {
            Index = index,
            ModId = modId,
            Name = modId,
            WorkshopId = null,
            ManualMapping = false,
            Status = "unknown"
        };
    }

    private static string FirstName(params string?[] values) =>
        values.FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.Trim() ?? "";

    public static object ToUiPayload(ModListRow row) => new
    {
        index = row.Index,
        workshopId = row.WorkshopId ?? "",
        modId = row.ModId,
        modIds = new[] { row.ModId },
        grouped = false,
        manualMapping = row.ManualMapping,
        steamUrl = row.SteamUrl,
        name = row.Name,
        status = row.Status,
        optionCount = row.OptionCount,
        enabledOptionCount = row.EnabledOptionCount
    };

    public static object ToUiPayload(ModListMultiOptionGroup group) => new
    {
        workshopId = group.WorkshopId,
        name = group.Name,
        steamUrl = group.SteamUrl,
        optionCount = group.Options.Count,
        enabledCount = group.Options.Count(option => option.Enabled),
        options = group.Options.Select(option => new
        {
            modId = option.ModId,
            name = option.Name,
            enabled = option.Enabled,
            index = option.Index
        }).ToArray()
    };

    public static object ToUiPayload(ModWorkshopOnlyItem item) => new
    {
        workshopId = item.WorkshopId,
        name = item.Name,
        steamUrl = item.SteamUrl
    };
}
