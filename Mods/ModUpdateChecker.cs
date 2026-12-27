using System.Diagnostics;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace ZomboidManager;

public sealed record WorkshopFileInfo(
    string WorkshopId,
    string Title,
    string Description,
    long TimeUpdated);

/// <summary>Display name and Workshop id of one item that received an update.</summary>
public sealed record ModUpdateInfo(string WorkshopId, string Name);

/// <summary>
/// Detects Steam Workshop mod updates via GetPublishedFileDetails (no API key).
/// State is stored under LocalAppData\ZomboidManager\mod_update_state.json.
/// </summary>
public static class ModUpdateChecker
{
    private const string ApiUrl =
        "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/";

    private const int BatchSize = 50;

    private static readonly string StateDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZomboidManager");

    private static readonly string StatePath = Path.Combine(StateDirectory, "mod_update_state.json");

    private static readonly string SelfTestStatePath = Path.Combine(StateDirectory, "mod_update_selftest_state.json");

    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(20)
    };

    private static readonly SemaphoreSlim CheckGate = new(1, 1);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private static readonly ModUpdateStateStore DefaultStateStore = new(StatePath, JsonOptions);

    public static string StateFilePath => StatePath;

    internal static string SelfTestStateFilePath => SelfTestStatePath;

    internal static ModUpdateStateStore CreateSelfTestStateStore() =>
        new(SelfTestStatePath, JsonOptions);

    /// <summary>
    /// Reads the public Workshop title/description for one item. Used by the Mod Manager
    /// add flow as a hint, never as the source of truth for the item's Mod IDs.
    /// </summary>
    public static async Task<WorkshopFileInfo?> GetWorkshopFileInfoAsync(string workshopId)
    {
        string id = (workshopId ?? string.Empty).Trim();
        IReadOnlyList<WorkshopFileInfo> details =
            await GetWorkshopFileInfosAsync(new[] { id }).ConfigureAwait(false);
        return details.FirstOrDefault(detail =>
            string.Equals(detail.WorkshopId, id, StringComparison.Ordinal));
    }

    public static async Task<IReadOnlyList<WorkshopFileInfo>> GetWorkshopFileInfosAsync(
        IEnumerable<string> workshopIds)
    {
        List<string> ids = (workshopIds ?? Array.Empty<string>())
            .Select(id => (id ?? string.Empty).Trim())
            .Where(ModWorkshopScanner.IsNumericWorkshopId)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (ids.Count == 0)
            return Array.Empty<WorkshopFileInfo>();

        try
        {
            List<WorkshopFileDetails> details = await FetchDetailsAsync(ids)
                .ConfigureAwait(false);
            return details
                .Where(detail => !string.IsNullOrWhiteSpace(detail.PublishedFileId))
                .Select(detail => new WorkshopFileInfo(
                    detail.PublishedFileId!,
                    string.IsNullOrWhiteSpace(detail.Title)
                        ? detail.PublishedFileId!
                        : detail.Title.Trim(),
                    detail.FileDescription ?? "",
                    detail.TimeUpdated))
                .ToList();
        }
        catch
        {
            return Array.Empty<WorkshopFileInfo>();
        }
    }

    /// <summary>
    /// Fetches current Workshop timestamps, returns display names of mods newer than stored state,
    /// then updates the stored timestamps. On API failure returns an empty list (caller should omit section).
    /// </summary>
    public static async Task<IReadOnlyList<string>> CheckForUpdatedModsAsync(
        IEnumerable<string> workshopIds,
        Action<string>? log = null,
        Func<string, string?, string>? formatLabel = null)
    {
        ModUpdateCheckResult result = await CheckForUpdatedModsResultAsync(
            workshopIds,
            log,
            formatLabel,
            commitState: true).ConfigureAwait(false);
        return result.UpdatedNames;
    }

    /// <summary>
    /// Like <see cref="CheckForUpdatedModsAsync"/>, but the caller decides when to
    /// persist the new Workshop timestamps. Use this when a deferred auto-restart must
    /// see the same update again on the next check.
    /// </summary>
    public static Task<ModUpdateCheckResult> CheckForUpdatedModsWithoutCommitAsync(
        IEnumerable<string> workshopIds,
        Action<string>? log = null,
        Func<string, string?, string>? formatLabel = null) =>
        CheckForUpdatedModsResultAsync(workshopIds, log, formatLabel, commitState: false);

    internal static Task<ModUpdateCheckResult> CheckForUpdatedModsWithStoreAsync(
        IEnumerable<string> workshopIds,
        ModUpdateStateStore stateStore,
        Action<string>? log = null,
        Func<string, string?, string>? formatLabel = null) =>
        CheckForUpdatedModsResultAsync(workshopIds, log, formatLabel, commitState: true, stateStore: stateStore);

    private static async Task<ModUpdateCheckResult> CheckForUpdatedModsResultAsync(
        IEnumerable<string> workshopIds,
        Action<string>? log,
        Func<string, string?, string>? formatLabel,
        bool commitState,
        ModUpdateStateStore? stateStore = null)
    {
        List<string> ids = workshopIds
            .Select(id => (id ?? string.Empty).Trim())
            .Where(id => !string.IsNullOrWhiteSpace(id) && id.All(char.IsDigit))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (ids.Count == 0)
            return ModUpdateCheckResult.Empty;

        ModUpdateStateStore store = stateStore ?? DefaultStateStore;
        await CheckGate.WaitAsync().ConfigureAwait(false);
        try
        {
            return await CheckForUpdatedModsCoreAsync(ids, log, formatLabel, commitState, store)
                .ConfigureAwait(false);
        }
        finally
        {
            CheckGate.Release();
        }
    }

    private static async Task<ModUpdateCheckResult> CheckForUpdatedModsCoreAsync(
        List<string> ids,
        Action<string>? log,
        Func<string, string?, string>? formatLabel,
        bool commitState,
        ModUpdateStateStore stateStore)
    {
        Dictionary<string, long> previous = stateStore.Load();
        List<WorkshopFileDetails> details;
        try
        {
            details = await FetchDetailsAsync(ids);
        }
        catch (Exception ex)
        {
            log?.Invoke("Mod update check skipped (Steam API): " + ex.Message);
            return ModUpdateCheckResult.Empty;
        }

        if (details.Count == 0)
        {
            log?.Invoke("Mod update check skipped: Steam returned no file details.");
            return ModUpdateCheckResult.Empty;
        }

        var updatedNames = new List<string>();
        var updatedIds = new List<string>();
        var updatedMods = new List<ModUpdateInfo>();
        var nextState = new Dictionary<string, long>(previous, StringComparer.Ordinal);

        foreach (WorkshopFileDetails detail in details)
        {
            if (string.IsNullOrWhiteSpace(detail.PublishedFileId))
                continue;

            string id = detail.PublishedFileId.Trim();
            if (previous.TryGetValue(id, out long oldUpdated) && detail.TimeUpdated > oldUpdated)
            {
                string steamTitle = string.IsNullOrWhiteSpace(detail.Title) ? id : detail.Title.Trim();
                string label = formatLabel?.Invoke(id, steamTitle) ?? steamTitle;
                if (string.IsNullOrWhiteSpace(label))
                    label = steamTitle;
                updatedNames.Add(label);
                updatedIds.Add(id);
                updatedMods.Add(new ModUpdateInfo(id, label));
            }

            nextState[id] = detail.TimeUpdated;
        }

        // Drop IDs that are no longer configured so the file stays in sync with the server.ini list.
        foreach (string stale in nextState.Keys.Except(ids, StringComparer.Ordinal).ToList())
            nextState.Remove(stale);

        var result = new ModUpdateCheckResult(
            updatedNames, updatedIds, ids, nextState, stateStore, updatedMods);
        if (commitState)
            result.Commit(log);

        return result;
    }

    public static async Task RunSelfTestAsync()
    {
        string outPath = Path.Combine(StateDirectory, "mod_update_selftest.json");
        Directory.CreateDirectory(StateDirectory);

        // Known live Project Zomboid Workshop item used only for API/path verification.
        const string sampleId = "2875848298"; // Common Sense

        try
        {
            ModUpdateStateStore selfTestStore = CreateSelfTestStateStore();

            List<WorkshopFileDetails> details = await FetchDetailsAsync(new[] { sampleId });
            WorkshopFileDetails? sample = details.FirstOrDefault(d => d.PublishedFileId == sampleId);
            if (sample is null || sample.TimeUpdated <= 0)
            {
                File.WriteAllText(outPath, JsonSerializer.Serialize(new
                {
                    ok = false,
                    error = "Steam API did not return a usable sample mod."
                }, JsonOptions));
                Console.WriteLine(File.ReadAllText(outPath));
                return;
            }

            // Simulate a prior older timestamp so the next check reports an update.
            selfTestStore.Save(new Dictionary<string, long>(StringComparer.Ordinal)
            {
                [sampleId] = sample.TimeUpdated - 1
            });

            IReadOnlyList<string> first = (await CheckForUpdatedModsResultAsync(
                new[] { sampleId },
                msg => Debug.WriteLine(msg),
                formatLabel: null,
                commitState: true,
                stateStore: selfTestStore)).UpdatedNames;

            IReadOnlyList<string> second = (await CheckForUpdatedModsResultAsync(
                new[] { sampleId },
                msg => Debug.WriteLine(msg),
                formatLabel: null,
                commitState: true,
                stateStore: selfTestStore)).UpdatedNames;

            Dictionary<string, long> stored = selfTestStore.Load();
            long storedTime = stored.TryGetValue(sampleId, out long saved) ? saved : 0;
            bool ok = first.Count == 1
                      && second.Count == 0
                      && storedTime == sample.TimeUpdated;

            File.WriteAllText(outPath, JsonSerializer.Serialize(new
            {
                ok,
                sampleId,
                title = sample.Title,
                timeUpdated = sample.TimeUpdated,
                firstCheck = first,
                secondCheck = second,
                storedTimeUpdated = storedTime
            }, JsonOptions));

            Console.WriteLine(File.ReadAllText(outPath));
        }
        catch (Exception ex)
        {
            File.WriteAllText(outPath, JsonSerializer.Serialize(new { ok = false, error = ex.Message }, JsonOptions));
            Console.WriteLine(File.ReadAllText(outPath));
        }
    }

    /// <summary>Items that Steam no longer offers. Throws when Steam cannot be asked.</summary>
    public static async Task<IReadOnlyList<string>> GetUnavailableWorkshopIdsAsync(IReadOnlyList<string> workshopIds)
    {
        const int steamFileNotFound = 9;
        List<string> ids = workshopIds.Where(ModWorkshopScanner.IsNumericWorkshopId).Distinct().ToList();
        return (await FetchAllDetailsAsync(ids))
            .Where(detail => detail.Result == steamFileNotFound || detail.Banned != 0)
            .Select(detail => detail.PublishedFileId ?? "")
            .Where(id => id.Length > 0)
            .ToList();
    }

    /// <summary>
    /// The "Required items" of a Workshop page. The public API does not contain them.
    /// Returns nothing when the page cannot be read.
    /// </summary>
    public static async Task<IReadOnlyList<string>> GetRequiredWorkshopIdsAsync(string workshopId)
    {
        try
        {
            return ParseRequiredItems(await Http.GetStringAsync(ManualModMappingHelper.SteamUrl(workshopId)));
        }
        catch
        {
            return [];
        }
    }

    internal static IReadOnlyList<string> ParseRequiredItems(string html) => Regex
        .Matches(html, @"filedetails/\?id=(\d+).[^>]*>\s*<div class=.requiredItem.>")
        .Select(match => match.Groups[1].Value)
        .Distinct()
        .ToList();

    /// <summary>Only items that Steam returned without an error.</summary>
    private static async Task<List<WorkshopFileDetails>> FetchDetailsAsync(IReadOnlyList<string> ids) =>
        (await FetchAllDetailsAsync(ids))
            .Where(detail => detail.Result == 1 && !string.IsNullOrWhiteSpace(detail.PublishedFileId))
            .ToList();

    private static async Task<List<WorkshopFileDetails>> FetchAllDetailsAsync(IReadOnlyList<string> ids)
    {
        var results = new List<WorkshopFileDetails>();

        for (int offset = 0; offset < ids.Count; offset += BatchSize)
        {
            List<string> batch = ids.Skip(offset).Take(BatchSize).ToList();
            var form = new List<KeyValuePair<string, string>>
            {
                new("itemcount", batch.Count.ToString())
            };
            for (int i = 0; i < batch.Count; i++)
                form.Add(new($"publishedfileids[{i}]", batch[i]));

            using var content = new FormUrlEncodedContent(form);
            using HttpResponseMessage response = await Http.PostAsync(ApiUrl, content);
            string body = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
                throw new InvalidOperationException($"HTTP {(int)response.StatusCode}: {body}");

            SteamApiRoot? root = JsonSerializer.Deserialize<SteamApiRoot>(body, JsonOptions);
            results.AddRange(root?.Response?.PublishedFileDetails ?? []);
        }

        return results;
    }

    public sealed class ModUpdateCheckResult
    {
        private readonly IReadOnlyList<string> _updatedIds;
        private readonly IReadOnlyList<string> _configuredIds;
        private readonly Dictionary<string, long>? _nextState;
        private readonly ModUpdateStateStore _stateStore;

        internal ModUpdateCheckResult(
            IReadOnlyList<string> updatedNames,
            IReadOnlyList<string> updatedIds,
            IReadOnlyList<string> configuredIds,
            Dictionary<string, long>? nextState,
            ModUpdateStateStore? stateStore = null,
            IReadOnlyList<ModUpdateInfo>? updatedMods = null)
        {
            UpdatedNames = updatedNames;
            _updatedIds = updatedIds.ToArray();
            _configuredIds = configuredIds.ToArray();
            _nextState = nextState;
            _stateStore = stateStore ?? DefaultStateStore;
            UpdatedMods = updatedMods?.ToArray()
                ?? updatedIds.Zip(updatedNames, (id, name) => new ModUpdateInfo(id, name)).ToArray();
        }

        public IReadOnlyList<string> UpdatedNames { get; }

        public IReadOnlyList<ModUpdateInfo> UpdatedMods { get; }

        public bool HasState => _nextState is not null;

        internal static ModUpdateCheckResult Empty { get; } =
            new(Array.Empty<string>(), Array.Empty<string>(), Array.Empty<string>(), null);

        public bool HasPendingUpdates()
        {
            if (_nextState is null || _updatedIds.Count == 0)
                return false;

            return _stateStore.HasPending(_nextState, _updatedIds);
        }

        public bool Commit(Action<string>? log = null)
        {
            if (_nextState is null)
                return true;

            return _stateStore.Commit(_configuredIds, _nextState, log);
        }
    }

    private sealed class SteamApiRoot
    {
        public SteamApiResponse? Response { get; set; }
    }

    private sealed class SteamApiResponse
    {
        [JsonPropertyName("publishedfiledetails")]
        public List<WorkshopFileDetails>? PublishedFileDetails { get; set; }
    }

    private sealed class WorkshopFileDetails
    {
        [JsonPropertyName("publishedfileid")]
        public string? PublishedFileId { get; set; }

        public int Result { get; set; }

        public string? Title { get; set; }

        [JsonPropertyName("description")]
        public string? FileDescription { get; set; }

        [JsonPropertyName("time_updated")]
        public long TimeUpdated { get; set; }

        public int Banned { get; set; }
    }
}
