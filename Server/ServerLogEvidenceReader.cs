using System.Text;

namespace ZomboidManager;

public sealed record ServerLogScanResult(
    bool Found,
    string? FilePath,
    IReadOnlyList<string> CheckedFiles);

/// <summary>
/// Tails Project Zomboid server logs and looks for the boot-complete marker.
/// Files that existed before the watch are treated as historical: only newly appended
/// lines are read. A file created after the watch/session started is read from the beginning.
/// </summary>
public sealed class ServerLogEvidenceReader
{
    private const int HashWindow = 256;
    private const int ReadChunkSize = 64 * 1024;

    private readonly Dictionary<string, FileState> _files =
        new(StringComparer.OrdinalIgnoreCase);

    public void Reset(IEnumerable<string> roots)
    {
        _files.Clear();

        foreach (string file in EnumerateCandidateFiles(roots))
        {
            try
            {
                var info = new FileInfo(file);
                if (info.Exists)
                    _files[file] = CreateState(info, info.Length);
            }
            catch
            {
                // inaccessible file — it will be retried by Scan
            }
        }
    }

    /// <summary>
    /// Seeds positions relative to a server process start. Files created by the current
    /// session are read from the beginning; older files are skipped to EOF.
    /// </summary>
    public void ResetForSession(IEnumerable<string> roots, DateTime sessionStartedUtc)
    {
        _files.Clear();

        foreach (string file in EnumerateCandidateFiles(roots))
        {
            try
            {
                var info = new FileInfo(file);
                if (!info.Exists)
                    continue;
                long offset = info.CreationTimeUtc >= sessionStartedUtc.AddSeconds(-2)
                    ? 0L
                    : info.Length;
                _files[file] = CreateState(info, offset);
            }
            catch
            {
                // inaccessible file — it will be retried by Scan
            }
        }
    }

    public ServerLogScanResult Scan(IEnumerable<string> roots, DateTime sessionStartedUtc)
    {
        var checkedFiles = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (string file in EnumerateCandidateFiles(roots))
        {
            if (!seen.Add(file))
                continue;

            checkedFiles.Add(file);

            try
            {
                if (ScanFile(file, sessionStartedUtc))
                    return new ServerLogScanResult(true, file, checkedFiles);
            }
            catch
            {
                // locked/deleted/replaced mid-read — retry on the next tick
            }
        }

        return new ServerLogScanResult(false, null, checkedFiles);
    }

    private bool ScanFile(string file, DateTime sessionStartedUtc)
    {
        var info = new FileInfo(file);
        if (!info.Exists)
            return false;

        if (!_files.TryGetValue(file, out FileState? state))
        {
            long offset = info.CreationTimeUtc >= sessionStartedUtc.AddSeconds(-2)
                ? 0L
                : info.Length;
            state = CreateState(info, offset);
        }
        else
        {
            if (state.CreationTimeUtc != info.CreationTimeUtc
                || info.Length < state.Position)
            {
                state = CreateState(info, 0L);
            }
            else if (info.Length == state.Position
                && info.LastWriteTimeUtc == state.LastWriteTimeUtc)
            {
                _files[file] = state;
                return false;
            }
            else if (HasContentChanged(file, info, state))
            {
                state = CreateState(info, 0L);
            }
            else if (info.Length == state.Position)
            {
                _files[file] = state with { LastWriteTimeUtc = info.LastWriteTimeUtc };
                return false;
            }
        }

        if (info.Length <= state.Position)
        {
            _files[file] = state;
            return false;
        }

        bool found = ReadNewLines(file, ref state);
        state = UpdateTailHash(file, state);
        _files[file] = state;
        return found;
    }

    private static bool HasContentChanged(string file, FileInfo info, FileState state)
    {
        if (state.PrefixLength > 0 && state.PrefixHash.HasValue)
        {
            ulong? currentPrefix = ComputeHash(info, 0L, state.PrefixLength);
            if (currentPrefix.HasValue && currentPrefix.Value != state.PrefixHash.Value)
                return true;
        }

        if (state.Position > 0 && state.TailHash.HasValue)
        {
            int count = (int)Math.Min(HashWindow, state.Position);
            long start = state.Position - count;
            ulong? currentTail = ComputeHash(info, start, count);
            if (currentTail.HasValue && currentTail.Value != state.TailHash.Value)
                return true;
        }

        return false;
    }

    private bool ReadNewLines(string file, ref FileState state)
    {
        using var stream = new FileStream(
            file,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        stream.Seek(state.Position, SeekOrigin.Begin);

        long chunkStart = state.Position;
        long lastComplete = state.Position;
        var pending = new List<byte>();
        byte[] buffer = new byte[ReadChunkSize];

        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            int lineStart = 0;
            for (int i = 0; i < read; i++)
            {
                if (buffer[i] != (byte)'\n')
                    continue;

                bool lineFound;
                if (pending.Count == 0)
                {
                    lineFound = ContainsStartedMarker(buffer, lineStart, i - lineStart);
                }
                else
                {
                    var line = new byte[pending.Count + (i - lineStart)];
                    pending.CopyTo(line, 0);
                    Array.Copy(buffer, lineStart, line, pending.Count, i - lineStart);
                    lineFound = ContainsStartedMarker(line, 0, line.Length);
                    pending.Clear();
                }

                long lineEnd = chunkStart + i + 1;
                lastComplete = lineEnd;
                if (lineFound)
                {
                    state = state with { Position = lineEnd };
                    return true;
                }

                lineStart = i + 1;
            }

            for (int i = lineStart; i < read; i++)
                pending.Add(buffer[i]);

            chunkStart += read;
        }

        if (pending.Count > 0)
        {
            byte[] tail = pending.ToArray();
            if (ContainsStartedMarker(tail, 0, tail.Length))
            {
                state = state with { Position = chunkStart };
                return true;
            }
        }

        state = state with { Position = lastComplete };
        return false;
    }

    private static bool ContainsStartedMarker(byte[] bytes, int start, int length)
    {
        if (length <= 0)
            return false;

        string line = Encoding.UTF8.GetString(bytes, start, length);
        return line.Contains("SERVER STARTED", StringComparison.OrdinalIgnoreCase);
    }

    private static FileState CreateState(FileInfo info, long position)
    {
        int prefixLength = (int)Math.Min(info.Length, HashWindow);
        ulong? prefixHash = ComputeHash(info, 0L, prefixLength);
        ulong? tailHash = ComputeTailHash(info, position);
        return new FileState(
            position,
            info.CreationTimeUtc,
            info.LastWriteTimeUtc,
            prefixLength,
            prefixHash,
            tailHash);
    }

    private static FileState UpdateTailHash(string file, FileState state)
    {
        try
        {
            var info = new FileInfo(file);
            return state with
            {
                TailHash = ComputeTailHash(info, state.Position),
                LastWriteTimeUtc = info.LastWriteTimeUtc
            };
        }
        catch
        {
            return state;
        }
    }

    private static ulong? ComputeTailHash(FileInfo info, long position)
    {
        if (position <= 0)
            return 0UL;

        int count = (int)Math.Min(HashWindow, position);
        return ComputeHash(info, position - count, count);
    }

    private static ulong? ComputeHash(FileInfo info, long start, int count)
    {
        if (count <= 0)
            return 0UL;

        try
        {
            using var stream = new FileStream(
                info.FullName,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(start, SeekOrigin.Begin);

            byte[] buffer = new byte[count];
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read <= 0)
                    break;
                total += read;
            }

            if (total < count)
                return null;

            ulong hash = 14695981039346656037UL;
            for (int i = 0; i < total; i++)
            {
                hash ^= buffer[i];
                hash *= 1099511628211UL;
            }

            return hash;
        }
        catch
        {
            return null;
        }
    }

    private static IEnumerable<string> EnumerateCandidateFiles(IEnumerable<string> roots)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string root in roots ?? Array.Empty<string>())
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                continue;

            foreach (string name in new[] { "server-console.txt", "console.txt" })
            {
                string path = Path.Combine(root, name);
                if (File.Exists(path) && seen.Add(path))
                    yield return path;
            }

            foreach (string subfolder in new[] { "Logs", "logs" })
            {
                string directory = Path.Combine(root, subfolder);
                if (!Directory.Exists(directory))
                    continue;

                foreach (string file in EnumerateCandidateFilesInDirectory(directory))
                {
                    if (seen.Add(file))
                        yield return file;
                }

                string[] subDirectories;
                try
                {
                    subDirectories = Directory.GetDirectories(directory);
                }
                catch
                {
                    continue;
                }

                foreach (string subDirectory in subDirectories
                    .Where(IsLogSubdirectory)
                    .OrderByDescending(SafeLastWriteTime)
                    .Take(14))
                {
                    foreach (string file in EnumerateCandidateFilesInDirectory(subDirectory))
                    {
                        if (seen.Add(file))
                            yield return file;
                    }
                }
            }
        }
    }

    private static IEnumerable<string> EnumerateCandidateFilesInDirectory(string directory)
    {
        string[] files;
        try
        {
            files = Directory.GetFiles(directory, "*.txt", SearchOption.TopDirectoryOnly);
        }
        catch
        {
            yield break;
        }

        foreach (string file in files)
        {
            if (IsCandidateLogName(Path.GetFileName(file)))
                yield return file;
        }
    }

    private static bool IsLogSubdirectory(string path) =>
        Path.GetFileName(path).StartsWith("logs", StringComparison.OrdinalIgnoreCase);

    private static DateTime SafeLastWriteTime(string path)
    {
        try
        {
            DateTime latest = Directory.GetLastWriteTime(path);
            foreach (string file in EnumerateCandidateFilesInDirectory(path))
            {
                DateTime fileTime = File.GetLastWriteTime(file);
                if (fileTime > latest)
                    latest = fileTime;
            }

            return latest;
        }
        catch
        {
            return DateTime.MinValue;
        }
    }

    private static bool IsCandidateLogName(string fileName)
    {
        if (!fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            return false;

        return fileName.Contains("DebugLog-server", StringComparison.OrdinalIgnoreCase)
            || (fileName.Contains("DebugLog", StringComparison.OrdinalIgnoreCase)
                && fileName.Contains("server", StringComparison.OrdinalIgnoreCase))
            || string.Equals(fileName, "server-console.txt", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fileName, "console.txt", StringComparison.OrdinalIgnoreCase);
    }

    private sealed record FileState(
        long Position,
        DateTime CreationTimeUtc,
        DateTime LastWriteTimeUtc,
        int PrefixLength,
        ulong? PrefixHash,
        ulong? TailHash);
}
