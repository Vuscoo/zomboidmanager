using System.Text.Json;

namespace ZomboidManager;

/// <summary>
/// Persists Workshop mod timestamps to disk atomically and maintains an in-memory floor
/// so a read-only or full-disk failure cannot trigger a 15-minute auto-restart loop.
/// </summary>
internal sealed class ModUpdateStateStore
{
    private readonly string _statePath;
    private readonly JsonSerializerOptions _jsonOptions;
    private readonly Action<string, string>? _writeAtomicOverride;
    private readonly object _lock = new();
    private readonly Dictionary<string, long> _inMemoryFloor = new(StringComparer.Ordinal);
    private string? _lastSaveErrorSignature;

    public ModUpdateStateStore(
        string statePath,
        JsonSerializerOptions? jsonOptions = null,
        Action<string, string>? writeAtomicOverride = null)
    {
        _statePath = statePath ?? throw new ArgumentNullException(nameof(statePath));
        _jsonOptions = jsonOptions ?? new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };
        _writeAtomicOverride = writeAtomicOverride;
    }

    public Dictionary<string, long> Load()
    {
        lock (_lock)
            return LoadNoLock();
    }

    public void Save(IReadOnlyDictionary<string, long> state)
    {
        lock (_lock)
        {
            SaveNoLock(state);
            _inMemoryFloor.Clear();
            _lastSaveErrorSignature = null;
        }
    }

    public bool HasPending(
        IReadOnlyDictionary<string, long> nextState,
        IEnumerable<string> updatedIds)
    {
        lock (_lock)
        {
            Dictionary<string, long> current = LoadNoLock();
            return ModUpdateStateMerge.HasPending(current, nextState, updatedIds);
        }
    }

    public bool Commit(
        IEnumerable<string> configuredIds,
        IReadOnlyDictionary<string, long> nextState,
        Action<string>? log = null)
    {
        lock (_lock)
        {
            Dictionary<string, long> current = LoadNoLock();
            Dictionary<string, long> merged = ModUpdateStateMerge.Merge(
                configuredIds,
                current,
                nextState);

            try
            {
                SaveNoLock(merged);
                _inMemoryFloor.Clear();
                _lastSaveErrorSignature = null;
                return true;
            }
            catch (Exception ex)
            {
                // Keep the committed timestamps in memory so the next poll does not
                // treat the same update as brand new and loop restarts every 15 minutes.
                _inMemoryFloor.Clear();
                foreach (KeyValuePair<string, long> kv in merged)
                    _inMemoryFloor[kv.Key] = kv.Value;

                string signature = ex.GetType().FullName + ":" + ex.Message;
                if (!string.Equals(_lastSaveErrorSignature, signature, StringComparison.Ordinal))
                {
                    _lastSaveErrorSignature = signature;
                    log?.Invoke("Mod update state save failed: " + ex.Message);
                }

                return false;
            }
        }
    }

    private Dictionary<string, long> LoadNoLock()
    {
        Dictionary<string, long> loaded = LoadFromDiskNoLock();
        foreach (KeyValuePair<string, long> kv in _inMemoryFloor)
        {
            if (!loaded.TryGetValue(kv.Key, out long existing) || kv.Value > existing)
                loaded[kv.Key] = kv.Value;
        }

        return loaded;
    }

    private Dictionary<string, long> LoadFromDiskNoLock()
    {
        try
        {
            if (!File.Exists(_statePath))
                return new Dictionary<string, long>(StringComparer.Ordinal);

            string json = File.ReadAllText(_statePath);
            Dictionary<string, long>? data =
                JsonSerializer.Deserialize<Dictionary<string, long>>(json, _jsonOptions);
            return data is null
                ? new Dictionary<string, long>(StringComparer.Ordinal)
                : new Dictionary<string, long>(data, StringComparer.Ordinal);
        }
        catch
        {
            return new Dictionary<string, long>(StringComparer.Ordinal);
        }
    }

    private void SaveNoLock(IReadOnlyDictionary<string, long> state)
    {
        string? directory = Path.GetDirectoryName(_statePath);
        if (!string.IsNullOrWhiteSpace(directory))
            Directory.CreateDirectory(directory);

        string json = JsonSerializer.Serialize(state, _jsonOptions);
        if (_writeAtomicOverride is not null)
        {
            _writeAtomicOverride(_statePath, json);
            return;
        }

        string tempPath = Path.Combine(
            string.IsNullOrWhiteSpace(directory) ? "." : directory,
            $"{Path.GetFileName(_statePath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _statePath, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
                // best-effort temp cleanup
            }
        }
    }
}
