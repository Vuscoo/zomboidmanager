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

        return new ModListPresentation
        {
            Rows = rows,
            WorkshopOnly = workshopOnly,
            Warnings = scan.Warnings
        };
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
        status = row.Status
    };

    public static object ToUiPayload(ModWorkshopOnlyItem item) => new
    {
        workshopId = item.WorkshopId,
        name = item.Name,
        steamUrl = item.SteamUrl
    };
}
