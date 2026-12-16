using System.Diagnostics;

namespace ZomboidManager;

/// <summary>CPU priority and allowed cores of the server process.</summary>
public static class ServerCpuSettings
{
    public const string Normal = "normal";
    public const string AboveNormal = "aboveNormal";
    public const string High = "high";

    /// <summary>Windows addresses at most 64 cores with one affinity mask.</summary>
    public static int CoreCount => Math.Min(Environment.ProcessorCount, 64);

    public static bool IsDefault(string priority, IReadOnlyCollection<int> cores) =>
        ToPriorityClass(priority) == ProcessPriorityClass.Normal && cores.Count == 0;

    /// <summary>"Realtime" is left out on purpose: it can freeze Windows.</summary>
    public static ProcessPriorityClass ToPriorityClass(string priority) => priority switch
    {
        High => ProcessPriorityClass.High,
        AboveNormal => ProcessPriorityClass.AboveNormal,
        _ => ProcessPriorityClass.Normal
    };

    /// <summary>Valid cores in order; empty means all, also when every core was picked.</summary>
    public static List<int> NormalizeCores(IEnumerable<int>? cores, int coreCount)
    {
        List<int> valid = (cores ?? []).Where(core => core >= 0 && core < coreCount).Distinct().Order().ToList();
        return valid.Count == coreCount ? [] : valid;
    }

    public static ulong ToAffinityMask(IReadOnlyCollection<int> cores, int coreCount) =>
        (cores.Count == 0 ? Enumerable.Range(0, coreCount) : cores)
            .Aggregate(0UL, (mask, core) => mask | (1UL << core));

    public static void Apply(int processId, string priority, IReadOnlyCollection<int> cores)
    {
        using Process process = Process.GetProcessById(processId);
        process.PriorityClass = ToPriorityClass(priority);
        process.ProcessorAffinity = unchecked((nint)ToAffinityMask(NormalizeCores(cores, CoreCount), CoreCount));
    }
}
