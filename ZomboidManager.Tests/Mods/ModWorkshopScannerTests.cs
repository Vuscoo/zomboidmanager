namespace ZomboidManager.Tests;

public class ModWorkshopScannerTests : IDisposable
{
    private readonly string _root;

    public ModWorkshopScannerTests()
    {
        _root = Path.Combine(
            Path.GetTempPath(),
            "zm-mod-scanner-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private string WorkshopRoot => Path.Combine(_root, "workshop", "content", "108600");
    private string ModsRoot => Path.Combine(_root, "Zomboid", "mods");

    private static void WriteModInfo(string folder, string id, string name)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(
            Path.Combine(folder, "mod.info"),
            $"id={id}\nname={name}\n");
    }

    private static void WriteWorkshopTxt(string folder, string workshopId, params string[] modIds)
    {
        Directory.CreateDirectory(folder);
        var lines = new List<string> { $"Workshop ID: {workshopId}" };
        lines.AddRange(modIds.Select(id => $"Mod ID: {id}"));
        File.WriteAllText(Path.Combine(folder, "workshop.txt"), string.Join('\n', lines));
    }

    private string AddWorkshopItem(string workshopId)
    {
        string itemRoot = Path.Combine(WorkshopRoot, workshopId);
        Directory.CreateDirectory(itemRoot);
        return itemRoot;
    }

    private string AddLocalMod(string folder)
    {
        Directory.CreateDirectory(ModsRoot);
        return Path.Combine(ModsRoot, folder);
    }

    private ModWorkshopScanResult Scan() =>
        ModWorkshopScanner.ScanRoots(
            workshopContentRoots: new[] { WorkshopRoot },
            localModRoots: new[] { ModsRoot });

    [Fact]
    public void ScanRoots_MapsEveryModOfAWorkshopItemToItsFolderId()
    {
        string itemRoot = AddWorkshopItem("3811483602");
        WriteModInfo(
            Path.Combine(itemRoot, "mods", "ZombieDismemberment"),
            "ZombieDismembermentB42",
            "Zombie Dismemberment");

        ModWorkshopScanResult scan = Scan();

        ModWorkshopCandidate candidate = Assert.Single(scan.Find("ZombieDismembermentB42"));
        Assert.Equal("3811483602", candidate.WorkshopId);
        Assert.Equal("Zombie Dismemberment", candidate.DisplayName);
        Assert.Equal(ModMetadataSource.WorkshopContent, candidate.Source);
    }

    [Fact]
    public void ScanRoots_ReadsVersionedModInfo()
    {
        string itemRoot = AddWorkshopItem("3487532256");
        WriteModInfo(
            Path.Combine(itemRoot, "mods", "Versioned", "42"),
            "VersionedMod",
            "Versioned Mod");

        ModWorkshopCandidate candidate = Assert.Single(Scan().Find("VersionedMod"));

        Assert.Equal("3487532256", candidate.WorkshopId);
    }

    [Fact]
    public void ScanRoots_ReadsWorkshopTxtForLocalModWithMultipleModIds()
    {
        string modFolder = AddLocalMod("MyBundle");
        WriteModInfo(Path.Combine(modFolder, "ModA"), "ModA", "Mod A");
        WriteModInfo(Path.Combine(modFolder, "ModB"), "ModB", "Mod B");
        WriteWorkshopTxt(modFolder, "999", "ModA", "ModB");

        ModWorkshopScanResult scan = Scan();

        Assert.Equal("999", Assert.Single(scan.Find("ModA")).WorkshopId);
        Assert.Equal("999", Assert.Single(scan.Find("ModB")).WorkshopId);
    }

    [Fact]
    public void ScanRoots_DoesNotLinkAModThatWorkshopTxtDoesNotDeclare()
    {
        string modFolder = AddLocalMod("Bundle");
        WriteModInfo(Path.Combine(modFolder, "ModA"), "ModA", "Mod A");
        WriteModInfo(Path.Combine(modFolder, "ModB"), "ModB", "Mod B");
        WriteWorkshopTxt(modFolder, "100", "ModA");

        ModWorkshopScanResult scan = Scan();

        Assert.Equal("100", Assert.Single(scan.Find("ModA")).WorkshopId);
        Assert.Null(Assert.Single(scan.Find("ModB")).WorkshopId);
    }

    [Fact]
    public void ScanRoots_DoesNotCrossPairMultipleWorkshopIdsAndModIds()
    {
        string modFolder = AddLocalMod("AmbiguousBundle");
        WriteWorkshopTxt(modFolder, "100", "ModA", "ModB");
        File.AppendAllText(
            Path.Combine(modFolder, "workshop.txt"),
            "\nWorkshop ID: 200");

        ModWorkshopScanResult scan = Scan();

        Assert.Null(Assert.Single(scan.Find("ModA")).WorkshopId);
        Assert.Null(Assert.Single(scan.Find("ModB")).WorkshopId);
    }

    [Fact]
    public void ScanRoots_ReportsConflictingWorkshopItemsSeparately()
    {
        string first = AddWorkshopItem("111");
        string second = AddWorkshopItem("222");
        WriteModInfo(Path.Combine(first, "mods", "Same"), "SameMod", "Same");
        WriteModInfo(Path.Combine(second, "mods", "Same"), "SameMod", "Same");

        IReadOnlyList<ModWorkshopCandidate> candidates = Scan().Find("SameMod");

        Assert.Equal(2, candidates.Count);
        Assert.Equal(
            new[] { "111", "222" },
            candidates.Select(c => c.WorkshopId).OrderBy(id => id).ToArray());
    }

    [Fact]
    public void ScanRoots_MarksLocalModWithoutWorkshopTxt()
    {
        WriteModInfo(AddLocalMod("PlainLocal"), "PlainLocal", "Plain Local");

        ModWorkshopCandidate candidate = Assert.Single(Scan().Find("PlainLocal"));

        Assert.Null(candidate.WorkshopId);
        Assert.Equal(ModMetadataSource.LocalMod, candidate.Source);
    }

    [Theory]
    [InlineData("3811483602", "3811483602")]
    [InlineData("https://steamcommunity.com/sharedfiles/filedetails/?id=3811483602", "3811483602")]
    [InlineData("https://steamcommunity.com/sharedfiles/filedetails/?id=3811483602&searchtext=zombie", "3811483602")]
    [InlineData("https://steamcommunity.com/workshop/filedetails/?id=3811483602", "3811483602")]
    [InlineData("steam://url/CommunityFilePage/3811483602", "3811483602")]
    [InlineData(" 3811483602 ", "3811483602")]
    public void ParseWorkshopId_AcceptsNumericIdsAndSteamUrls(string input, string expected)
    {
        Assert.Equal(expected, ModWorkshopScanner.ParseWorkshopId(input));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData("https://example.com/?id=3811483602")]
    [InlineData("https://steamcommunity.com/sharedfiles/filedetails/?id=not-a-number")]
    [InlineData("https://steamcommunity.com/sharedfiles/filedetails/?id=123;456")]
    public void ParseWorkshopId_RejectsInvalidInput(string input)
    {
        Assert.Null(ModWorkshopScanner.ParseWorkshopId(input));
    }

    [Fact]
    public void ParseModIdSuggestions_ReadsModIdLinesFromSteamDescription()
    {
        const string description =
            "Workshop ID: 3811483602\nMod ID: ZombieDismembermentB42\n\n" +
            "[b]Mod ID:[/b] ZombieDismembermentB42";

        IReadOnlyList<string> suggestions =
            ModWorkshopScanner.ParseModIdSuggestions(description);

        Assert.Equal(new[] { "ZombieDismembermentB42" }, suggestions);
    }

    [Fact]
    public void ParseModIdSuggestions_KeepsPlusAndTrimsSentencePunctuation()
    {
        IReadOnlyList<string> suggestions =
            ModWorkshopScanner.ParseModIdSuggestions("Mod ID: Foo+Bar.");

        Assert.Equal(new[] { "Foo+Bar" }, suggestions);
    }

    [Fact]
    public void ParseModIdSuggestions_SplitsSemicolonAndCommaSeparatedIds()
    {
        IReadOnlyList<string> suggestions =
            ModWorkshopScanner.ParseModIdSuggestions("Mod IDs: A; B; C");

        Assert.Equal(new[] { "A", "B", "C" }, suggestions);
    }

    [Fact]
    public void ParseModIdSuggestions_ReadsBulletListUnderEmptyHeader()
    {
        IReadOnlyList<string> suggestions =
            ModWorkshopScanner.ParseModIdSuggestions("Mod IDs:\n- ModA\n- ModB\n\nOther text");

        Assert.Equal(new[] { "ModA", "ModB" }, suggestions);
    }

    [Fact]
    public void ParseModIdSuggestions_DropsTrailingDescriptionWords()
    {
        IReadOnlyList<string> suggestions =
            ModWorkshopScanner.ParseModIdSuggestions("Mod ID: Foo (required)");

        Assert.Equal(new[] { "Foo" }, suggestions);
    }

    [Fact]
    public void ParseModIdSuggestions_NeverReturnsBulletDashAsId()
    {
        Assert.Empty(ModWorkshopScanner.ParseModIdSuggestions("Mod IDs:\n-\n"));
    }

    [Fact]
    public void Scan_FindsWorkshopContentThroughTheServerLibraryRoot()
    {
        string library = Path.Combine(_root, "SteamLibrary");
        string serverPath = Path.Combine(
            library, "steamapps", "common", "Project Zomboid Dedicated Server");
        Directory.CreateDirectory(serverPath);
        WriteModInfo(
            Path.Combine(
                library,
                "steamapps",
                "workshop",
                "content",
                "108600",
                "9999999999",
                "mods",
                "TestWorkshopMod"),
            "TestWorkshopModZZZ",
            "Test Workshop Mod");

        var config = new AppConfig { ServerPath = serverPath };
        ModWorkshopScanResult scan = ModWorkshopScanner.Scan(config);

        ModWorkshopCandidate candidate = Assert.Single(scan.Find("TestWorkshopModZZZ"));
        Assert.Equal("9999999999", candidate.WorkshopId);
    }

    [Fact]
    public void FindWorkshopContentRootsUnder_FindsCustomSteamLibrary()
    {
        string library = Path.Combine(_root, "Games", "SteamLibrary");
        string content = Path.Combine(
            library, "steamapps", "workshop", "content", "108600");
        Directory.CreateDirectory(Path.Combine(
            content, "9999999999", "mods", "FoundMod"));
        File.WriteAllText(
            Path.Combine(content, "9999999999", "mods", "FoundMod", "mod.info"),
            "id=FoundMod\nname=Found Mod\n");

        IReadOnlyList<string> roots =
            ModWorkshopScanner.FindWorkshopContentRootsUnder(_root, maxDepth: 5);

        Assert.Contains(content, roots, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void FindWorkshopContentRootsUnder_FindsServerFolderWithoutSteamapps()
    {
        string server = Path.Combine(_root, "PZServer");
        string content = Path.Combine(
            server, "workshop", "content", "108600");
        Directory.CreateDirectory(Path.Combine(
            content, "9999999999", "mods", "FoundMod"));

        IReadOnlyList<string> roots =
            ModWorkshopScanner.FindWorkshopContentRootsUnder(_root, maxDepth: 5);

        Assert.Contains(content, roots, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Scan_FindsPortableServerWorkshopContentUnderServerSubfolder()
    {
        string portable = Path.Combine(_root, "PZ-Server-Portable");
        WriteModInfo(
            Path.Combine(
                portable,
                "server",
                "steamapps",
                "workshop",
                "content",
                "108600",
                "9999999998",
                "mods",
                "PortableMod"),
            "PortableModZZZ",
            "Portable Mod");

        var config = new AppConfig { ServerPath = portable };
        ModWorkshopScanResult scan = ModWorkshopScanner.Scan(config);

        ModWorkshopCandidate candidate = Assert.Single(scan.Find("PortableModZZZ"));
        Assert.Equal("9999999998", candidate.WorkshopId);
    }

    [Fact]
    public void Scan_PortableLayout_LinksLocalModToServerWorkshopItem()
    {
        string portable = Path.Combine(_root, "PZ-Server-Portable");
        WriteModInfo(
            Path.Combine(portable, "Zomboid", "mods", "ZombieDismemberment"),
            "ZombieDismembermentB42",
            "Zombie Dismemberment");
        WriteModInfo(
            Path.Combine(
                portable,
                "server",
                "steamapps",
                "workshop",
                "content",
                "108600",
                "3811483602",
                "mods",
                "ZombieDismemberment",
                "common"),
            "ZombieDismembermentB42",
            "Zombie Dismemberment");

        var config = new AppConfig { ServerPath = portable };
        ModWorkshopScanResult scan = ModWorkshopScanner.Scan(config);
        ModListPresentation presentation = ModListPresenter.Build(
            new[] { "3811483602" },
            new[] { "ZombieDismembermentB42" },
            scan,
            Array.Empty<ManualModMapping>());

        ModListRow row = Assert.Single(presentation.Rows);
        Assert.Equal("linked", row.Status);
        Assert.Equal("3811483602", row.WorkshopId);
    }

    [Fact]
    public void BuildConfiguredRoots_IncludesTheStartBatServerFolder()
    {
        string server = Path.Combine(_root, "PZServer");
        var config = new AppConfig
        {
            ServerPath = server,
            StartBat = "StartServer64.bat"
        };

        (List<string> workshopRoots, List<string> modRoots) =
            ModWorkshopScanner.BuildConfiguredRoots(config);

        Assert.Contains(
            Path.Combine(server, "steamapps", "workshop", "content", "108600"),
            workshopRoots,
            StringComparer.OrdinalIgnoreCase);
        Assert.Contains(
            Path.Combine(server, "workshop", "content", "108600"),
            workshopRoots,
            StringComparer.OrdinalIgnoreCase);
        Assert.Contains(
            Path.Combine(server, "mods"),
            modRoots,
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildConfiguredRoots_IncludesConfiguredAndResolvedSteamCmdLibraries()
    {
        string configured = Path.Combine(_root, "configured-steamcmd");
        string resolved = Path.Combine(_root, "resolved-steamcmd");
        var config = new AppConfig { SteamCmdPath = Path.Combine(configured, "steamcmd.exe") };

        (List<string> workshopRoots, _) = ModWorkshopScanner.BuildConfiguredRoots(
            config,
            Path.Combine(resolved, "steamcmd.exe"));

        Assert.Contains(
            Path.Combine(configured, "steamapps", "workshop", "content", "108600"),
            workshopRoots,
            StringComparer.OrdinalIgnoreCase);
        Assert.Contains(
            Path.Combine(resolved, "steamapps", "workshop", "content", "108600"),
            workshopRoots,
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildConfiguredRoots_UsesTheLoadedIniPathToFindTheServerLibrary()
    {
        string server = Path.Combine(_root, "PZServer");
        var config = new AppConfig
        {
            LastIniFilePath = Path.Combine(
                server, "Zomboid", "Server", "servertest.ini")
        };

        (List<string> workshopRoots, _) = ModWorkshopScanner.BuildConfiguredRoots(config);

        Assert.Contains(
            Path.Combine(server, "steamapps", "workshop", "content", "108600"),
            workshopRoots,
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void ScanWithExtraWorkshopRoots_UsesADiscoveredLibrary()
    {
        string library = Path.Combine(_root, "SteamLibrary");
        string content = Path.Combine(
            library, "steamapps", "workshop", "content", "108600");
        WriteModInfo(
            Path.Combine(content, "9999999999", "mods", "FoundMod"),
            "FoundModZZZ",
            "Found Mod");

        ModWorkshopScanResult scan = ModWorkshopScanner.ScanWithExtraWorkshopRoots(
            new AppConfig(),
            new[] { content });

        ModWorkshopCandidate candidate = Assert.Single(scan.Find("FoundModZZZ"));
        Assert.Equal("9999999999", candidate.WorkshopId);
    }

    [Fact]
    public void MergeSteamDescriptionCandidates_FillsMissingLocalMetadata()
    {
        var scan = new ModWorkshopScanResult(Array.Empty<ModWorkshopCandidate>());
        var details = new[]
        {
            new WorkshopFileInfo(
                "3811483602",
                "Zombie Dismemberment",
                "Mod ID: ZombieDismembermentB42\nMod ID: UnrelatedMod",
                0)
        };

        ModWorkshopScanResult merged = ModWorkshopScanner.MergeSteamDescriptionCandidates(
            scan,
            details,
            new[] { "ZombieDismembermentB42" });

        ModWorkshopCandidate candidate = Assert.Single(merged.Find("ZombieDismembermentB42"));
        Assert.Equal("3811483602", candidate.WorkshopId);
        Assert.Equal("Zombie Dismemberment", candidate.DisplayName);
        Assert.Equal(ModMetadataSource.SteamDescription, candidate.Source);
        Assert.Empty(merged.Find("UnrelatedMod"));
    }

    [Fact]
    public void MergeSteamDescriptionCandidates_DoesNotOverrideLocallyScannedWorkshop()
    {
        var local = new ModWorkshopCandidate(
            "LocalMod",
            "111",
            "Local",
            ModMetadataSource.WorkshopContent,
            "mod.info");
        var scan = new ModWorkshopScanResult(new[] { local });
        var details = new[]
        {
            new WorkshopFileInfo("111", "Steam", "Mod ID: OtherMod", 0)
        };

        ModWorkshopScanResult merged = ModWorkshopScanner.MergeSteamDescriptionCandidates(
            scan,
            details,
            new[] { "OtherMod" });

        Assert.Empty(merged.Find("OtherMod"));
        Assert.Single(merged.Find("LocalMod"));
    }

    [Fact]
    public void NormalizeWorkshopContentPath_AcceptsLibrarySteamappsWorkshopOrContentRoot()
    {
        string library = Path.Combine(_root, "SteamLibrary");
        string content = Path.Combine(
            library, "steamapps", "workshop", "content", "108600");
        Directory.CreateDirectory(content);

        Assert.Equal(
            content,
            ModWorkshopScanner.NormalizeWorkshopContentPath(library),
            ignoreCase: true);
        Assert.Equal(
            content,
            ModWorkshopScanner.NormalizeWorkshopContentPath(
                Path.Combine(library, "steamapps")),
            ignoreCase: true);
        Assert.Equal(
            content,
            ModWorkshopScanner.NormalizeWorkshopContentPath(
                Path.Combine(library, "steamapps", "workshop")),
            ignoreCase: true);
        Assert.Equal(
            content,
            ModWorkshopScanner.NormalizeWorkshopContentPath(content),
            ignoreCase: true);
    }

    [Fact]
    public void BuildConfiguredRoots_UsesTheExplicitWorkshopContentPath()
    {
        string content = Path.Combine(_root, "custom", "108600");
        var config = new AppConfig { WorkshopContentPath = content };

        (List<string> workshopRoots, _) = ModWorkshopScanner.BuildConfiguredRoots(config);

        Assert.Contains(content, workshopRoots, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildConfiguredRoots_DerivesWorkshopRootFromServerLibraryPath()
    {
        var config = new AppConfig
        {
            ServerPath = @"D:\SteamLibrary\steamapps\common\Project Zomboid Dedicated Server"
        };

        (List<string> workshopRoots, _) = ModWorkshopScanner.BuildConfiguredRoots(config);

        Assert.Contains(
            @"D:\SteamLibrary\steamapps\workshop\content\108600",
            workshopRoots,
            StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void ParseSteamLibraryPaths_ReadsEveryLibraryFromVdf()
    {
        const string vdf = """
            "libraryfolders"
            {
                "0" { "path" "C:\\Program Files (x86)\\Steam" }
                "1" { "path" "H:\\SteamLibrary" }
            }
            """;

        IReadOnlyList<string> paths = ModWorkshopScanner.ParseSteamLibraryPaths(vdf);

        Assert.Equal(
            new[] { @"C:\Program Files (x86)\Steam", @"H:\SteamLibrary" },
            paths);
    }

    [Fact]
    public void ParseModIdSuggestions_IgnoresWorkshopIdsAndEmptyDescriptions()
    {
        Assert.Empty(ModWorkshopScanner.ParseModIdSuggestions(null));
        Assert.Empty(ModWorkshopScanner.ParseModIdSuggestions("Workshop ID: 3811483602"));
    }

    [Fact]
    public void Requires_ComesFromTheNewestGameVersionFolder()
    {
        string mod = Path.Combine(AddWorkshopItem("111"), "mods", "Car");
        foreach ((string folder, string require) in new[] { ("42.13", @"\New, \Other"), ("42", @"\Old"), ("common", "Never") })
        {
            WriteModInfo(Path.Combine(mod, folder), "Car", "Car");
            File.AppendAllText(Path.Combine(mod, folder, "mod.info"), $"require={require}\n");
        }

        Assert.Equal(["New", "Other"], Assert.Single(Scan().Find("Car")).Requires);
    }
}
