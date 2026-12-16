using System.Text.Json;
using System.Text.RegularExpressions;

namespace ZomboidManager;

public sealed record CrashSuspect(string Name, string WorkshopId, int Errors);

/// <param name="Cause">"memory", "port", "java" or empty when the log shows no known cause.</param>
public sealed record CrashReport(
    DateTime TimeUtc,
    int? ExitCode,
    string Cause,
    string LogPath,
    IReadOnlyList<string> Errors,
    IReadOnlyList<CrashSuspect> Suspects);

/// <summary>Summarizes the end of a server log after a crash.</summary>
public static class CrashReportBuilder
{
    public const int MaxErrors = 5;
    public const int MaxSuspects = 3;

    /// <summary>Errors long before the crash say little about it.</summary>
    private const int InspectedErrors = 50;
    private const int MaxErrorLength = 400;

    // Lua stack traces name the mod of every line: "file: X.lua line # 12 | MOD: Some Mod".
    private static readonly Regex LuaMod = new(@"\|\s*MOD:\s*([^\r\n|]+)", RegexOptions.Compiled);
    private static readonly Regex WorkshopPath = new(
        $@"{ModWorkshopScanner.ProjectZomboidWorkshopAppId}[\\/]+(\d+)",
        RegexOptions.Compiled);

    public static CrashReport Build(
        DateTime timeUtc,
        int? exitCode,
        string logPath,
        IReadOnlyList<string> logLines,
        IReadOnlyList<string> javaCrashLines,
        IReadOnlyList<ModWorkshopCandidate> installedMods)
    {
        List<LogEntry> errors = PzLogParser.ParseLines(logLines)
            .Where(entry => entry.Level == "ERROR")
            .TakeLast(InspectedErrors)
            .ToList();

        List<string> shown = errors
            .Select(entry => Shorten(entry.Message))
            .Append(JavaFrame(javaCrashLines))
            .Where(text => text.Length > 0)
            .Reverse()
            .Distinct()
            .Take(MaxErrors)
            .ToList();

        List<CrashSuspect> suspects = errors
            .AsEnumerable()
            .Reverse()
            .SelectMany(entry => FindMods(entry.Raw, installedMods).Distinct())
            .GroupBy(mod => mod)
            .OrderByDescending(group => group.Count())
            .Take(MaxSuspects)
            .Select(group => new CrashSuspect(group.Key.Name, group.Key.WorkshopId, group.Count()))
            .ToList();

        string cause = FindCause(string.Join('\n', logLines.TakeLast(300).Concat(javaCrashLines)));
        if (cause.Length == 0 && javaCrashLines.Count > 0)
            cause = "java";
        return new CrashReport(timeUtc, exitCode, cause, logPath, shown, suspects);
    }

    private static IEnumerable<(string Name, string WorkshopId)> FindMods(
        string text,
        IReadOnlyList<ModWorkshopCandidate> installedMods)
    {
        foreach (Match match in LuaMod.Matches(text))
        {
            string name = match.Groups[1].Value.Trim();
            ModWorkshopCandidate? mod = installedMods.FirstOrDefault(mod =>
                string.Equals(mod.DisplayName, name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(mod.ModId, ModListChecker.PlainId(name), StringComparison.OrdinalIgnoreCase));
            yield return (mod?.DisplayName ?? name, mod?.WorkshopId ?? "");
        }

        foreach (Match match in WorkshopPath.Matches(text))
        {
            string workshopId = match.Groups[1].Value;
            ModWorkshopCandidate? mod = installedMods.FirstOrDefault(mod => mod.WorkshopId == workshopId);
            yield return (mod?.DisplayName ?? workshopId, workshopId);
        }
    }

    private static string FindCause(string text)
    {
        bool Contains(params string[] needles) =>
            needles.Any(needle => text.Contains(needle, StringComparison.OrdinalIgnoreCase));

        if (Contains("OutOfMemoryError", "insufficient memory", "Could not reserve enough space"))
            return "memory";
        return Contains("BindException", "Address already in use") ? "port" : "";
    }

    /// <summary>Java names the failing library below "Problematic frame:" in its own crash file.</summary>
    private static string JavaFrame(IReadOnlyList<string> lines)
    {
        string? frame = lines
            .SkipWhile(line => !line.Contains("Problematic frame", StringComparison.OrdinalIgnoreCase))
            .Skip(1)
            .FirstOrDefault();
        return frame is null ? "" : "Java: " + frame.Trim('#', ' ');
    }

    /// <summary>The first two lines: "Exception thrown" alone does not help, the exception follows below.</summary>
    private static string Shorten(string message)
    {
        string text = string.Join('\n', message
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Take(2));
        return text.Length > MaxErrorLength ? text[..MaxErrorLength] + "…" : text;
    }
}

/// <summary>Keeps the last crash report until the user dismisses it.</summary>
public sealed class CrashReportStore(string path)
{
    public static string DefaultPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZomboidManager",
        "last_crash.json");

    public void Save(CrashReport report) => File.WriteAllText(path, JsonSerializer.Serialize(report));

    public CrashReport? Load()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<CrashReport>(File.ReadAllText(path)) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Delete() => File.Delete(path);
}
