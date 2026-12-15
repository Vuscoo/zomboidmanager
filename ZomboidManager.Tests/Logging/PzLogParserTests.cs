namespace ZomboidManager.Tests;

public class PzLogParserTests
{
    private static readonly string[] SampleLines =
    [
        "[12-08-26 20:33:52.520] LOG  : General      f:0> CPU: AMD Ryzen 7 5700X 8-Core Processor, vendor: AuthenticAMD, cores: 8, threads: 16.",
        "[12-08-26 20:33:52.673] LOG  : General      f:0> java.runtime.version=25.0.1+8-LTS.",
        "[12-08-26 20:33:52.687] LOG  : General      f:0> version=42.20.2 ffe7a8a4b1 demo=false.",
        "[12-08-26 20:34:26.645] LOG  : Mod          f:0 st:0> loading ModLoadOrderSorter_b42.",
        "[12-08-26 20:34:26.646] LOG  : Mod          f:0 st:0> mod \"ModLoadOrderSorter_b42\" overrides media/lua/shared/translate/en/ui.json.",
        "[12-08-26 20:34:37.671] ERROR: General      f:0 st:0> AdvancedAnimator$1.visitFileFailed> Exception thrown",
        "\tjava.nio.file.NoSuchFileException: D:\\workshop\\mods\\common\\media\\AnimSets.",
        "\tStack trace:",
        "\t\tjava.base/java.lang.Thread.run(Unknown Source).",
        "LOG  : General      f:0> console line without timestamp.",
        "[12-08-26 20:35:47.783][warn] Got message from server: hello."
    ];

    [Fact]
    public void ParseLines_MergesContinuationLinesIntoErrorEntry()
    {
        List<LogEntry> entries = PzLogParser.ParseLines(SampleLines);

        LogEntry stack = Assert.Single(
            entries,
            entry => entry.Message.Contains("Exception thrown", StringComparison.Ordinal));

        Assert.Equal("ERROR", stack.Level);
        Assert.Equal("General", stack.Category);
        Assert.True(stack.EndLine > stack.StartLine);
        Assert.Contains("Stack trace:", stack.Raw);
    }

    [Fact]
    public void ParseLines_ParsesChatAndUntimestampedLines()
    {
        List<LogEntry> entries = PzLogParser.ParseLines(SampleLines);

        Assert.Contains(
            entries,
            entry => entry.Category == "Chat"
                     && entry.Level == "WARN"
                     && entry.Message == "Got message from server: hello.");

        Assert.Contains(
            entries,
            entry => entry.Level == "LOG"
                     && entry.Category == "General"
                     && entry.Message == "console line without timestamp.");
    }

    [Fact]
    public void ExtractSystemInfo_ReadsCpuJavaAndGameVersion()
    {
        List<LogSystemSpec> specs = PzLogParser.ExtractSystemInfo(PzLogParser.ParseLines(SampleLines));

        Assert.Contains(
            specs,
            spec => spec.Label == "CPU"
                    && spec.Value.StartsWith("AMD Ryzen 7 5700X", StringComparison.Ordinal));

        Assert.Contains(
            specs,
            spec => spec.Label == "Java runtime" && spec.Value == "25.0.1+8-LTS");

        Assert.Contains(
            specs,
            spec => spec.Label == "Game version"
                    && spec.Value.StartsWith("42.20.2", StringComparison.Ordinal));
    }

    [Fact]
    public void ExtractModInfo_MapsConfiguredWorkshopId()
    {
        List<LogEntry> entries = PzLogParser.ParseLines(SampleLines);
        var configured = new List<ConfiguredModRef>
        {
            new() { ModId = "ModLoadOrderSorter_b42", WorkshopId = "3423660713" }
        };

        (List<LogLoadedMod> mods, List<LogFileOverride> overrides) =
            PzLogParser.ExtractModInfo(entries, configured);

        LogLoadedMod mod = Assert.Single(mods);
        Assert.Equal("ModLoadOrderSorter_b42", mod.Id);
        Assert.Equal("3423660713", mod.WorkshopId);

        LogFileOverride fileOverride = Assert.Single(overrides);
        Assert.Equal("ModLoadOrderSorter_b42", fileOverride.ModId);
        Assert.Equal("media/lua/shared/translate/en/ui.json", fileOverride.Path);
    }
}
