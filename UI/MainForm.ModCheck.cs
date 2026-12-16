using System.Text.Json;

namespace ZomboidManager;

/// <summary>Checks the mod lists for missing dependencies, duplicates, and deleted Workshop items.</summary>
public partial class MainForm
{
    private const int MaxRequiredItemPages = 10;

    private readonly Dictionary<string, IReadOnlyList<string>> _requiredItemsCache = new(StringComparer.Ordinal);

    private async Task CheckModListAsync(
        string path,
        long iniLength,
        DateTime iniWriteTimeUtc,
        IReadOnlyList<string> workshopIds,
        IReadOnlyList<string> modIds,
        ModWorkshopScanResult scan,
        int generation)
    {
        try
        {
            IReadOnlyList<MissingModDependency> missing = await Task.Run(() =>
                ModListChecker.FindMissingDependencies(modIds, workshopIds, scan));
            IReadOnlyList<string> unavailable = [];
            bool steamFailed = false;

            void Send(bool checking)
            {
                if (!IsCurrentModListState(path, iniLength, iniWriteTimeUtc, generation))
                    return;
                SendToWeb("mod_check", new
                {
                    checking,
                    steamFailed,
                    path,
                    duplicateMods = ModListChecker.FindDuplicates(modIds),
                    duplicateWorkshopIds = ModListChecker.FindDuplicates(workshopIds),
                    missing = missing.Select(mod => new
                    {
                        modId = mod.ModId,
                        name = mod.Name,
                        requiredBy = mod.RequiredBy,
                        workshopId = mod.WorkshopId,
                        installed = mod.Installed
                    }),
                    unavailable = unavailable.Select(id => new
                    {
                        workshopId = id,
                        name = scan.FindByWorkshopId(id).FirstOrDefault()?.DisplayName ?? "",
                        steamUrl = ManualModMappingHelper.SteamUrl(id)
                    })
                });
            }

            // Steam can take a while; everything that is known locally is shown at once.
            Send(checking: true);
            try
            {
                unavailable = await ModUpdateChecker.GetUnavailableWorkshopIdsAsync(workshopIds);
            }
            catch
            {
                steamFailed = true;
            }

            var resolved = new List<MissingModDependency>();
            foreach (MissingModDependency mod in missing)
            {
                resolved.Add(mod.Installed || steamFailed
                    ? mod
                    : mod with { WorkshopId = await FindRequiredWorkshopItemAsync(mod.ModId, workshopIds, scan) });
            }

            missing = resolved;
            Send(checking: false);
        }
        catch (Exception ex)
        {
            AppLog.Write("Mod check failed: " + ex.Message);
        }
    }

    private async Task<string?> FindRequiredWorkshopItemAsync(
        string modId,
        IReadOnlyList<string> workshopIds,
        ModWorkshopScanResult scan)
    {
        List<string> dependents = scan.All
            .Where(mod => mod.WorkshopId is not null
                && mod.Requires.Contains(modId, StringComparer.OrdinalIgnoreCase))
            .Select(mod => mod.WorkshopId!)
            .Where(workshopIds.Contains)
            .Distinct()
            .Take(MaxRequiredItemPages)
            .ToList();

        var required = new List<string>();
        foreach (string dependent in dependents)
        {
            if (!_requiredItemsCache.TryGetValue(dependent, out IReadOnlyList<string>? items))
            {
                items = await ModUpdateChecker.GetRequiredWorkshopIdsAsync(dependent);
                if (items.Count > 0)
                    _requiredItemsCache[dependent] = items;
            }

            required.AddRange(items);
        }

        IReadOnlyList<WorkshopFileInfo> infos = await ModUpdateChecker.GetWorkshopFileInfosAsync(
            required.Where(id => !workshopIds.Contains(id)));
        return ModListChecker.MatchRequiredItem(modId, infos);
    }

    private void HandleAddMissingMods(JsonElement data) => ChangeModList(data, iniPath =>
    {
        List<string> configured = GetConfiguredModIds();
        var workshopIds = new List<string>();
        var modIds = new List<string>();
        foreach (JsonElement mod in data.GetProperty("mods").EnumerateArray())
        {
            modIds.Add(ModListChecker.FormatLike(configured, ReadJsonString(mod, "modId")));
            workshopIds.Add(ReadJsonString(mod, "workshopId"));
        }

        IniModListPatcher.AppendMissing(iniPath, workshopIds, modIds);
    });

    private void HandleRemoveDuplicateMods(JsonElement data) =>
        ChangeModList(data, iniPath => IniModListPatcher.RemoveDuplicates(iniPath));
}
