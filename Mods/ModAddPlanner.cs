namespace ZomboidManager;

public sealed record ModAddPreviewMod(
    string ModId,
    string Name,
    bool AlreadyConfigured);

public sealed class ModAddPreview
{
    public string WorkshopId { get; init; } = "";
    public string Title { get; init; } = "";
    public IReadOnlyList<ModAddPreviewMod> Mods { get; init; } = Array.Empty<ModAddPreviewMod>();
    public bool WorkshopAlreadyConfigured { get; init; }
    public bool NeedsManualModIds { get; init; }
    public bool UsesSteamSuggestions { get; init; }
}

public sealed record ModAddPreviewSession(
    string PreviewId,
    string IniPath,
    long IniLength,
    DateTime IniWriteTimeUtc,
    string WorkshopId,
    string Title);

public static class ModAddPreviewGuard
{
    public static bool Matches(
        ModAddPreviewSession? session,
        string? previewId,
        string? workshopId,
        string? currentIniPath,
        long currentIniLength,
        DateTime currentIniWriteTimeUtc)
    {
        if (session is null)
            return false;
        if (string.IsNullOrWhiteSpace(previewId)
            || !string.Equals(session.PreviewId, previewId.Trim(), StringComparison.Ordinal))
        {
            return false;
        }
        if (!string.Equals(session.WorkshopId, (workshopId ?? "").Trim(), StringComparison.Ordinal))
            return false;
        if (string.IsNullOrWhiteSpace(currentIniPath))
            return false;

        string sessionPath;
        string currentPath;
        try
        {
            sessionPath = Path.GetFullPath(session.IniPath);
            currentPath = Path.GetFullPath(currentIniPath);
        }
        catch
        {
            return false;
        }

        return string.Equals(sessionPath, currentPath, StringComparison.OrdinalIgnoreCase)
               && session.IniLength == currentIniLength
               && session.IniWriteTimeUtc == currentIniWriteTimeUtc;
    }
}

public static class ModAddPlanner
{
    public static ModAddPreview Build(
        string workshopId,
        string? title,
        IEnumerable<ModWorkshopCandidate>? foundMods,
        IEnumerable<string>? suggestedModIds,
        IEnumerable<string>? configuredModIds,
        IEnumerable<string>? configuredWorkshopIds)
    {
        string id = (workshopId ?? string.Empty).Trim();
        var configuredMods = new HashSet<string>(
            (configuredModIds ?? Array.Empty<string>())
                .Select(value => (value ?? string.Empty).Trim())
                .Where(value => !string.IsNullOrWhiteSpace(value)),
            StringComparer.OrdinalIgnoreCase);
        var configuredWorkshops = new HashSet<string>(
            (configuredWorkshopIds ?? Array.Empty<string>())
                .Select(value => (value ?? string.Empty).Trim())
                .Where(value => !string.IsNullOrWhiteSpace(value)),
            StringComparer.Ordinal);

        var mods = new List<ModAddPreviewMod>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (ModWorkshopCandidate candidate in foundMods ?? Array.Empty<ModWorkshopCandidate>())
        {
            string modId = (candidate.ModId ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(modId) || !seen.Add(modId))
                continue;

            mods.Add(new ModAddPreviewMod(
                modId,
                string.IsNullOrWhiteSpace(candidate.DisplayName) ? modId : candidate.DisplayName,
                configuredMods.Contains(modId)));
        }

        bool usedSuggestions = false;
        if (mods.Count == 0)
        {
            foreach (string rawId in suggestedModIds ?? Array.Empty<string>())
            {
                string modId = (rawId ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(modId) || !seen.Add(modId))
                    continue;

                usedSuggestions = true;
                mods.Add(new ModAddPreviewMod(
                    modId,
                    modId,
                    configuredMods.Contains(modId)));
            }
        }

        return new ModAddPreview
        {
            WorkshopId = id,
            Title = string.IsNullOrWhiteSpace(title) ? id : title.Trim(),
            Mods = mods,
            WorkshopAlreadyConfigured = configuredWorkshops.Contains(id),
            NeedsManualModIds = mods.Count == 0,
            UsesSteamSuggestions = usedSuggestions
        };
    }
}
