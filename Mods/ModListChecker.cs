namespace ZomboidManager;

/// <summary>A mod that enabled mods need but that is not enabled itself.</summary>
/// <param name="WorkshopId">Known when the mod is installed or was found on the Workshop.</param>
/// <param name="Installed">The files are on this PC, so adding the IDs is enough.</param>
public sealed record MissingModDependency(
    string ModId,
    string Name,
    IReadOnlyList<string> RequiredBy,
    string? WorkshopId,
    bool Installed);

/// <summary>Finds problems in the configured mod lists. Build 42 writes mod IDs with a leading backslash.</summary>
public static class ModListChecker
{
    public static string PlainId(string modId) => modId.Trim().TrimStart('\\');

    /// <summary>The way this list writes mod IDs, so added entries look like the others.</summary>
    public static string FormatLike(IReadOnlyList<string> configuredModIds, string modId) =>
        configuredModIds.Count > 0 && configuredModIds.All(id => id.StartsWith('\\'))
            ? "\\" + PlainId(modId)
            : PlainId(modId);

    public static IReadOnlyList<string> FindDuplicates(IEnumerable<string> ids) => ids
        .GroupBy(PlainId, StringComparer.OrdinalIgnoreCase)
        .Where(group => group.Count() > 1)
        .Select(group => group.Key)
        .ToList();

    /// <summary>Follows installed dependencies too, so one click adds the whole chain.</summary>
    public static IReadOnlyList<MissingModDependency> FindMissingDependencies(
        IReadOnlyList<string> modIds,
        IReadOnlyList<string> workshopIds,
        ModWorkshopScanResult scan)
    {
        ModWorkshopCandidate? Pick(string modId)
        {
            IReadOnlyList<ModWorkshopCandidate> candidates = scan.Find(modId);
            return candidates.FirstOrDefault(c => c.WorkshopId is not null && workshopIds.Contains(c.WorkshopId))
                ?? candidates.FirstOrDefault();
        }

        var enabled = modIds.Select(PlainId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var requiredBy = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        var queue = new Queue<string>(enabled);
        while (queue.Count > 0)
        {
            string modId = queue.Dequeue();
            if (Pick(modId) is not { } mod)
                continue;

            foreach (string required in mod.Requires.Where(id => !enabled.Contains(id)))
            {
                if (!requiredBy.TryGetValue(required, out List<string>? names))
                {
                    requiredBy[required] = names = [];
                    missing.Add(required);
                    queue.Enqueue(required);
                }

                if (!names.Contains(mod.DisplayName))
                    names.Add(mod.DisplayName);
            }
        }

        return missing.Select(id =>
        {
            ModWorkshopCandidate? found = Pick(id);
            return new MissingModDependency(
                found?.ModId ?? id,
                found?.DisplayName ?? id,
                requiredBy[id],
                found?.WorkshopId,
                Installed: found is not null);
        }).ToList();
    }

    /// <summary>
    /// Picks the Workshop item of a missing mod from the items its dependents list as required:
    /// the one whose description names the mod ID, or the only one left.
    /// </summary>
    public static string? MatchRequiredItem(string modId, IReadOnlyList<WorkshopFileInfo> requiredItems)
    {
        WorkshopFileInfo? named = requiredItems.FirstOrDefault(item => ModWorkshopScanner
            .ParseModIdSuggestions(item.Description)
            .Contains(modId, StringComparer.OrdinalIgnoreCase));
        return named?.WorkshopId ?? (requiredItems.Count == 1 ? requiredItems[0].WorkshopId : null);
    }
}
