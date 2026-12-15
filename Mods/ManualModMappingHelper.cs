using System.Text.Json;

namespace ZomboidManager;

/// <summary>
/// Optional 1:N Workshop → Mod ID associations. Unmapped items keep the old 1:1 index pairing.
/// </summary>
public static class ManualModMappingHelper
{
    public static List<ManualModMapping> Normalize(IEnumerable<ManualModMapping>? mappings)
    {
        var result = new List<ManualModMapping>();
        var seenWorkshop = new HashSet<string>(StringComparer.Ordinal);

        foreach (ManualModMapping raw in mappings ?? Enumerable.Empty<ManualModMapping>())
        {
            string workshopId = (raw.WorkshopId ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(workshopId) || !seenWorkshop.Add(workshopId))
                continue;

            List<string> modIds = (raw.ModIds ?? new List<string>())
                .Select(id => (id ?? string.Empty).Trim())
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            result.Add(new ManualModMapping
            {
                WorkshopId = workshopId,
                DisplayName = (raw.DisplayName ?? string.Empty).Trim(),
                ModIds = modIds
            });
        }

        return result;
    }

    public static ManualModMapping? FindByWorkshopId(
        IEnumerable<ManualModMapping>? mappings,
        string workshopId)
    {
        string id = (workshopId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(id))
            return null;

        return Normalize(mappings).FirstOrDefault(m =>
            string.Equals(m.WorkshopId, id, StringComparison.Ordinal));
    }

    public static ManualModMapping? FindByModId(
        IEnumerable<ManualModMapping>? mappings,
        string modId)
    {
        string id = (modId ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(id))
            return null;

        return Normalize(mappings).FirstOrDefault(m =>
            m.ModIds.Contains(id, StringComparer.OrdinalIgnoreCase));
    }

    public static List<ManualModMapping> Upsert(
        IEnumerable<ManualModMapping>? mappings,
        string workshopId,
        IEnumerable<string>? modIds,
        string? displayName)
    {
        string id = (workshopId ?? string.Empty).Trim();
        List<ManualModMapping> normalized = Normalize(mappings);
        if (string.IsNullOrWhiteSpace(id))
            return normalized;

        List<string> incomingModIds = (modIds ?? Array.Empty<string>())
            .Select(value => (value ?? string.Empty).Trim())
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (incomingModIds.Count == 0)
        {
            // An empty selection must not erase an existing manual link.
            return normalized;
        }

        ManualModMapping? existing = normalized.FirstOrDefault(m =>
            string.Equals(m.WorkshopId, id, StringComparison.Ordinal));
        if (existing is null)
        {
            normalized.Add(new ManualModMapping
            {
                WorkshopId = id,
                DisplayName = (displayName ?? string.Empty).Trim(),
                ModIds = incomingModIds
            });
            return normalized;
        }

        // Keep already-configured IDs so a partial selection does not drop them.
        var mergedModIds = new List<string>(existing.ModIds);
        foreach (string modId in incomingModIds)
        {
            if (!mergedModIds.Contains(modId, StringComparer.OrdinalIgnoreCase))
                mergedModIds.Add(modId);
        }

        string mergedDisplayName = !string.IsNullOrWhiteSpace(existing.DisplayName)
            ? existing.DisplayName
            : (displayName ?? string.Empty).Trim();

        return normalized
            .Select(m => string.Equals(m.WorkshopId, id, StringComparison.Ordinal)
                ? new ManualModMapping
                {
                    WorkshopId = id,
                    DisplayName = mergedDisplayName,
                    ModIds = mergedModIds
                }
                : m)
            .ToList();
    }

    /// <summary>
    /// Label used in logs, UI check results, and Discord {mods}.
    /// Unmapped IDs keep Steam title (or the raw Workshop ID).
    /// </summary>
    public static string FormatUpdateLabel(
        string workshopId,
        string? steamTitle,
        IEnumerable<ManualModMapping>? mappings)
    {
        string fallback = string.IsNullOrWhiteSpace(steamTitle)
            ? (workshopId ?? string.Empty).Trim()
            : steamTitle.Trim();

        ManualModMapping? mapping = FindByWorkshopId(mappings, workshopId ?? string.Empty);
        if (mapping is null)
            return fallback;

        string name = !string.IsNullOrWhiteSpace(mapping.DisplayName)
            ? mapping.DisplayName
            : fallback;

        if (mapping.ModIds.Count == 0)
            return name;

        return $"{name} ({string.Join(", ", mapping.ModIds)})";
    }

    public sealed record ModMappingWarning(string ModId, string WorkshopId);

    public static List<ModMappingWarning> FindModIdsNotInConfiguredList(
        IEnumerable<ManualModMapping>? mappings,
        IEnumerable<string> configuredModIds)
    {
        var configured = new HashSet<string>(
            (configuredModIds ?? Enumerable.Empty<string>())
                .Select(id => (id ?? string.Empty).Trim())
                .Where(id => !string.IsNullOrWhiteSpace(id)),
            StringComparer.OrdinalIgnoreCase);

        var warnings = new List<ModMappingWarning>();
        foreach (ManualModMapping mapping in Normalize(mappings))
        {
            foreach (string modId in mapping.ModIds)
            {
                if (!configured.Contains(modId))
                    warnings.Add(new ModMappingWarning(modId, mapping.WorkshopId));
            }
        }

        return warnings;
    }

    public static List<string> WarnModIdsNotInConfiguredList(
        IEnumerable<ManualModMapping>? mappings,
        IEnumerable<string> configuredModIds)
    {
        return FindModIdsNotInConfiguredList(mappings, configuredModIds)
            .Select(warning =>
                $"Mod ID '{warning.ModId}' is mapped to Workshop {warning.WorkshopId} but is not in the configured Mods= list.")
            .ToList();
    }

    public static object ToUiPayload(ManualModMapping mapping) => new
    {
        workshopId = mapping.WorkshopId,
        modIds = mapping.ModIds,
        displayName = mapping.DisplayName
    };

    public static string SteamUrl(string? workshopId) =>
        string.IsNullOrWhiteSpace(workshopId)
            ? ""
            : $"https://steamcommunity.com/sharedfiles/filedetails/?id={workshopId.Trim()}";

    public static void RunSelfTest()
    {
        string outPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZomboidManager",
            "manual-mod-mapping-selftest.json");
        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);

        try
        {
            var scan = new ModWorkshopScanResult(new[]
            {
                new ModWorkshopCandidate(
                    "ZombieDismembermentB42",
                    "3811483602",
                    "Zombie Dismemberment",
                    ModMetadataSource.WorkshopContent,
                    SourcePath: "")
            });

            ModListPresentation presentation = ModListPresenter.Build(
                new[] { "111", "3811483602" },
                new[] { "LocalMod", "ZombieDismembermentB42" },
                scan,
                Array.Empty<ManualModMapping>());

            bool orderOk = presentation.Rows.Count == 2
                && presentation.Rows[0].ModId == "LocalMod"
                && presentation.Rows[0].Status == "unknown"
                && presentation.Rows[1].ModId == "ZombieDismembermentB42"
                && presentation.Rows[1].WorkshopId == "3811483602"
                && presentation.Rows[1].Status == "linked";
            bool workshopOnlyOk = presentation.WorkshopOnly.Count == 1
                && presentation.WorkshopOnly[0].WorkshopId == "111";

            var mapping = new ManualModMapping
            {
                WorkshopId = "3811483602",
                DisplayName = "Zombie Dismemberment",
                ModIds = new List<string> { "ZombieDismembermentB42" }
            };
            string label = FormatUpdateLabel(
                "3811483602",
                "Steam Title Ignored When Named",
                new[] { mapping });
            bool labelOk = label == "Zombie Dismemberment (ZombieDismembermentB42)";

            string unmappedLabel = FormatUpdateLabel("111", "Plain Mod", Array.Empty<ManualModMapping>());
            bool unmappedLabelOk = unmappedLabel == "Plain Mod";

            string discord = DiscordEventCatalog.ApplyTemplate(
                "🔔 **Game Server** – Mod Update: {mods}",
                new Dictionary<string, string> { ["mods"] = label });
            bool discordOk = discord.Contains("Zombie Dismemberment", StringComparison.Ordinal)
                && discord.Contains("ZombieDismembermentB42", StringComparison.Ordinal);

            List<string> warnings = WarnModIdsNotInConfiguredList(
                new[]
                {
                    mapping,
                    new ManualModMapping
                    {
                        WorkshopId = "999",
                        ModIds = new List<string> { "TypoMod" },
                        DisplayName = "Broken"
                    }
                },
                new[] { "ZombieDismembermentB42" });
            bool warnOk = warnings.Count == 1 && warnings[0].Contains("TypoMod", StringComparison.Ordinal);

            bool ok = orderOk && workshopOnlyOk && labelOk && unmappedLabelOk && discordOk && warnOk;
            File.WriteAllText(outPath, JsonSerializer.Serialize(new
            {
                ok,
                orderOk,
                workshopOnlyOk,
                labelOk,
                unmappedLabelOk,
                discordOk,
                warnOk,
                label,
                discord,
                warnings,
                rows = presentation.Rows.Select(row => new
                {
                    row.ModId,
                    row.WorkshopId,
                    row.Status
                }).ToList()
            }, new JsonSerializerOptions { WriteIndented = true }));
            Environment.ExitCode = ok ? 0 : 1;
        }
        catch (Exception ex)
        {
            File.WriteAllText(outPath, JsonSerializer.Serialize(new { ok = false, error = ex.ToString() }));
            Environment.ExitCode = 1;
        }
    }
}
