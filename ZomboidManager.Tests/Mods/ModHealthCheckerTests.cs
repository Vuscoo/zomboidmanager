namespace ZomboidManager.Tests;

public sealed class ModHealthCheckerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "zm-mod-health-tests-" + Guid.NewGuid().ToString("N"));
    private string WorkshopRoot => Path.Combine(_root, "workshop");
    private string LocalRoot => Path.Combine(_root, "mods");

    public ModHealthCheckerTests()
    {
        Directory.CreateDirectory(WorkshopRoot);
        Directory.CreateDirectory(LocalRoot);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); }
        catch { /* ignore temp cleanup */ }
    }

    private void WriteWorkshopMod(string workshopId, string folder, string infoRelativePath, string content)
    {
        string path = Path.Combine(WorkshopRoot, workshopId, "mods", folder, infoRelativePath, "mod.info");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private ModWorkshopScanResult Scan() =>
        ModWorkshopScanner.ScanRoots(new[] { WorkshopRoot }, new[] { LocalRoot });

    private static string Info(
        string id,
        string? name = null,
        string? require = null,
        string? incompatible = null,
        string? versionMin = null,
        string? versionMax = null,
        string? loadAfter = null,
        string? loadBefore = null)
    {
        var lines = new List<string>
        {
            $"id={id}",
            $"name={name ?? id}"
        };
        if (!string.IsNullOrWhiteSpace(require)) lines.Add($"require={require}");
        if (!string.IsNullOrWhiteSpace(incompatible)) lines.Add($"incompatible={incompatible}");
        if (!string.IsNullOrWhiteSpace(loadAfter)) lines.Add($"loadModAfter={loadAfter}");
        if (!string.IsNullOrWhiteSpace(loadBefore)) lines.Add($"loadModBefore={loadBefore}");
        if (!string.IsNullOrWhiteSpace(versionMin)) lines.Add($"versionMin={versionMin}");
        if (!string.IsNullOrWhiteSpace(versionMax)) lines.Add($"versionMax={versionMax}");
        return string.Join("\n", lines) + "\n";
    }

    [Fact]
    public void CleanSetup_ReportsNoIssues()
    {
        WriteWorkshopMod("100", "Lib", "42", Info("Lib"));
        WriteWorkshopMod("200", "Addon", "42", Info("Addon", require: @"\Lib"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100", "200" },
            new[] { "Lib", "Addon" },
            Scan());

        Assert.True(report.Success);
        Assert.Empty(report.Issues);
        Assert.Equal(0, report.ErrorCount);
        Assert.Equal(0, report.WarningCount);
    }

    [Fact]
    public void MissingLibrary_OffersEnableSuggestionWhenInstalled()
    {
        WriteWorkshopMod("100", "Lib", "42", Info("Lib"));
        WriteWorkshopMod("200", "Addon", "42", Info("Addon", require: @"\Lib"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100", "200" },
            new[] { "Addon" },
            Scan());

        ModHealthIssue issue = Assert.Single(report.Issues, item => item.Category == "missing-library");
        Assert.Equal("error", issue.Severity);
        Assert.Contains("Addon", issue.Title);
        Assert.Contains("Lib", issue.Title);
        Assert.Contains("Enable 'Lib' in Mods= before 'Addon'", issue.Suggestion);
        Assert.Contains("Lib", issue.ModIds);
        Assert.Contains(issue.Links, link => link.Url.Contains("id=100"));
    }

    [Fact]
    public void MissingLibrary_WhenNotInstalled_SuggestsInstallingIt()
    {
        WriteWorkshopMod("200", "Addon", "42", Info("Addon", require: @"\MissingLib"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "200" },
            new[] { "Addon" },
            Scan());

        ModHealthIssue issue = Assert.Single(report.Issues, item => item.Category == "missing-library");
        Assert.Contains("Install the missing library 'MissingLib'", issue.Suggestion);
    }

    [Fact]
    public void ConflictingPair_IsReportedOnce()
    {
        WriteWorkshopMod("100", "A", "42", Info("A", incompatible: @"\B"));
        WriteWorkshopMod("200", "B", "42", Info("B", incompatible: @"\A"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100", "200" },
            new[] { "A", "B" },
            Scan());

        ModHealthIssue issue = Assert.Single(report.Issues, item => item.Category == "conflict");
        Assert.Equal("error", issue.Severity);
        Assert.Equal(new[] { "A", "B" }, issue.ModIds);
        Assert.Equal("A", issue.ModNames["A"]);
        Assert.Equal("B", issue.ModNames["B"]);
        Assert.Contains("Disable or remove one", issue.Suggestion);
        Assert.Contains(issue.Links, link => link.Url.Contains("id=100"));
        Assert.Contains(issue.Links, link => link.Url.Contains("id=200"));
    }

    [Fact]
    public void DependencyAfterDependent_ReportsLoadOrderNotMissing()
    {
        WriteWorkshopMod("100", "Lib", "42", Info("Lib"));
        WriteWorkshopMod("200", "Addon", "42", Info("Addon", require: @"\Lib"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100", "200" },
            new[] { "Addon", "Lib" },
            Scan());

        Assert.DoesNotContain(report.Issues, issue => issue.Category == "missing-library");
        ModHealthIssue issue = Assert.Single(report.Issues, item => item.Category == "load-order");
        Assert.Contains("Lib should load before", issue.Title);
        Assert.Contains("Move 'Lib' before 'Addon'", issue.Suggestion);
        Assert.Equal("Lib", issue.MoveModId);
        Assert.Equal("Addon", issue.MoveBeforeModId);
    }

    [Fact]
    public void LegacyRootOnlyMod_IsFlaggedAsBuild41Layout()
    {
        WriteWorkshopMod("100", "Legacy", "", Info("Legacy"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100" },
            new[] { "Legacy" },
            Scan());

        ModHealthIssue issue = Assert.Single(report.Issues, item => item.Category == "version");
        Assert.Equal("error", issue.Severity);
        Assert.Contains("Build 41-style root mod.info layout", issue.Title);
    }

    [Fact]
    public void VersionRange_FlagsFutureMinimumAndOldMaximum()
    {
        WriteWorkshopMod("100", "Future", "42.24", Info("Future", versionMin: "42.24"));
        WriteWorkshopMod("200", "OldMax", "42", Info("OldMax", versionMax: "42.21"));
        WriteWorkshopMod("300", "Only41", "42", Info("Only41", versionMax: "41.78.16"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100", "200", "300" },
            new[] { "Future", "OldMax", "Only41" },
            Scan(),
            "42.23.0");

        ModHealthIssue future = Assert.Single(report.Issues, item => item.ModIds.Contains("Future"));
        Assert.Equal("error", future.Severity);
        Assert.Contains("requires a newer game build (42.24)", future.Title);

        ModHealthIssue oldMax = Assert.Single(report.Issues, item => item.ModIds.Contains("OldMax"));
        Assert.Equal("warning", oldMax.Severity);
        Assert.Contains("lists support only up to 42.21", oldMax.Title);

        ModHealthIssue build41 = Assert.Single(report.Issues, item => item.ModIds.Contains("Only41"));
        Assert.Equal("error", build41.Severity);
        Assert.Contains("Build 41-only mod", build41.Title);
    }

    [Fact]
    public void InvalidModId_IsFlaggedAsMalformedWarning()
    {
        WriteWorkshopMod("100", "Bad", "42", Info("Bad Mod"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100" },
            new[] { "Bad Mod" },
            Scan());

        ModHealthIssue issue = Assert.Single(report.Issues, item => item.Category == "malformed");
        Assert.Equal("warning", issue.Severity);
        Assert.Contains("unsupported characters", issue.Title);
        Assert.Contains("No ModStorage usage was found", issue.Suggestion);
        Assert.Contains("fine to keep", issue.Suggestion);
    }

    [Fact]
    public void InvalidModId_WithModStorageUse_ReportsRealProblem()
    {
        WriteWorkshopMod("100", "Bad Mod", "42", Info("Bad Mod"));
        string luaPath = Path.Combine(
            WorkshopRoot, "100", "mods", "Bad Mod", "42", "media", "lua", "server", "storage.lua");
        Directory.CreateDirectory(Path.GetDirectoryName(luaPath)!);
        File.WriteAllText(luaPath, "local reader = getFileReader(\"saved.txt\", true)\n");

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100" },
            new[] { "Bad Mod" },
            Scan());

        ModHealthIssue issue = Assert.Single(report.Issues, item => item.Category == "malformed");
        Assert.Contains("ModStorage usage was found", issue.Suggestion);
        Assert.Contains("will fail", issue.Suggestion);
        Assert.Contains("actual problem", issue.Detail);
    }

    [Fact]
    public void ActiveModInfo_UsesHighestVersionNotNewerThanServer()
    {
        WriteWorkshopMod("300", "OldLib", "42", Info("OldLib"));
        WriteWorkshopMod("400", "NewLib", "42", Info("NewLib"));
        WriteWorkshopMod("100", "V", Path.Combine("42.20"), Info("V", require: @"\OldLib", versionMin: "42.20"));
        WriteWorkshopMod("100", "V", Path.Combine("42.23"), Info("V", require: @"\NewLib", versionMin: "42.23"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "300", "400", "100" },
            new[] { "V", "OldLib" },
            Scan(),
            "42.23.0");

        ModHealthIssue issue = Assert.Single(report.Issues, item => item.Category == "missing-library");
        Assert.Contains("NewLib", issue.Title);
        Assert.DoesNotContain(report.Issues, item => item.Title.Contains("OldLib"));
    }

    [Fact]
    public void DuplicateEntriesAndUnconfiguredWorkshop_AreFlagged()
    {
        WriteWorkshopMod("100", "A", "42", Info("A"));
        WriteWorkshopMod("200", "B", "42", Info("B"));

        ModHealthReport report = ModHealthChecker.Check(
            new[] { "100", "100", "999" },
            new[] { "A", "A", "B" },
            Scan());

        Assert.Contains(report.Issues, item =>
            item.Category == "malformed" && item.Title.Contains("Duplicate Mods= entry: A"));
        Assert.Contains(report.Issues, item =>
            item.Category == "malformed" && item.Title.Contains("Duplicate WorkshopItems= entry: 100"));
        Assert.Contains(report.Issues, item =>
            item.Category == "malformed" && item.Title.Contains("Workshop item 999 is not installed"));
        Assert.Contains(report.Issues, item =>
            item.Category == "malformed" && item.Title.Contains("Workshop item not in WorkshopItems=: B"));
    }

    [Theory]
    [InlineData("de", "Doppelter Eintrag in Mods=: A")]
    [InlineData("uk", "Повторний запис у Mods=: A")]
    [InlineData("en", "Duplicate Mods= entry: A")]
    public void Findings_UseTheSelectedLanguage(string language, string expected)
    {
        ModHealthReport report = ModHealthChecker.Check([], ["A", "A"], null, language: language);

        Assert.Contains(report.Issues, item => item.Title == expected);
    }
}
