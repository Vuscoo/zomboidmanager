namespace ZomboidManager.Tests;

public class ModListPresenterTests
{
    private static ModWorkshopCandidate Candidate(
        string modId,
        string? workshopId,
        string? name = null,
        ModMetadataSource source = ModMetadataSource.WorkshopContent) =>
        new(
            modId,
            workshopId,
            name ?? modId,
            source,
            SourcePath: "");

    [Fact]
    public void Build_PreservesModsOrder_AndLinksPackMembersByIdentity()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("ModA1", "111", "Pack A"),
            Candidate("ModB", null, "Loose Local", ModMetadataSource.LocalMod),
            Candidate("ModA2", "111", "Pack A")
        });

        ModListPresentation result = ModListPresenter.Build(
            new[] { "111" },
            new[] { "ModA1", "LooseLocal", "ModB", "ModA2" },
            scan,
            Array.Empty<ManualModMapping>());

        Assert.Equal(
            new[] { "ModA1", "LooseLocal", "ModB", "ModA2" },
            result.Rows.Select(row => row.ModId).ToArray());
        Assert.Equal("111", result.Rows[0].WorkshopId);
        Assert.Equal("linked", result.Rows[0].Status);
        Assert.Equal("unknown", result.Rows[1].Status);
        Assert.Equal("local", result.Rows[2].Status);
        Assert.Equal("111", result.Rows[3].WorkshopId);
    }

    [Fact]
    public void Build_LinksZombieDismembermentByModId_NotByListPosition()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("ZombieDismembermentB42", "3811483602", "Zombie Dismemberment")
        });

        ModListPresentation result = ModListPresenter.Build(
            new[] { "3789600055", "3811483602" },
            new[] { "TryBeforeYouWear", "VanillaGearExpanded", "ZombieDismembermentB42" },
            scan,
            Array.Empty<ManualModMapping>());

        ModListRow row = result.Rows.Single(r => r.ModId == "ZombieDismembermentB42");
        Assert.Equal("3811483602", row.WorkshopId);
        Assert.Equal("Zombie Dismemberment", row.Name);
        Assert.Equal("linked", row.Status);
        Assert.Equal("unknown", result.Rows[0].Status);
    }

    [Fact]
    public void Build_ManualMappingWinsOverScanCandidate()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("LocalCopy", "111", "Old Link", ModMetadataSource.LocalWorkshopTxt)
        });
        var mapping = new ManualModMapping
        {
            WorkshopId = "222",
            DisplayName = "Confirmed",
            ModIds = new List<string> { "LocalCopy" }
        };

        ModListPresentation result = ModListPresenter.Build(
            new[] { "111", "222" },
            new[] { "LocalCopy" },
            scan,
            new[] { mapping });

        ModListRow row = Assert.Single(result.Rows);
        Assert.Equal("222", row.WorkshopId);
        Assert.True(row.ManualMapping);
        Assert.Equal("manual", row.Status);
    }

    [Fact]
    public void Build_ManualMappingUsesTheMatchingModNameFromThePack()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("PackModA", "111", "Pack Mod A"),
            Candidate("PackModB", "111", "Pack Mod B")
        });
        var mapping = new ManualModMapping
        {
            WorkshopId = "111",
            DisplayName = "Pack",
            ModIds = new List<string> { "PackModB" }
        };

        ModListPresentation result = ModListPresenter.Build(
            new[] { "111" },
            new[] { "PackModB" },
            scan,
            new[] { mapping });

        ModListRow row = Assert.Single(result.Rows);
        Assert.Equal("Pack Mod B", row.Name);
    }

    [Fact]
    public void Build_MarksAmbiguousWhenMultipleWorkshopItemsContainTheMod()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("SameMod", "111"),
            Candidate("SameMod", "222")
        });

        ModListPresentation result = ModListPresenter.Build(
            new[] { "111", "222" },
            new[] { "SameMod" },
            scan,
            Array.Empty<ManualModMapping>());

        ModListRow row = Assert.Single(result.Rows);
        Assert.Null(row.WorkshopId);
        Assert.Equal("ambiguous", row.Status);
    }

    [Fact]
    public void Build_ShowsAnUnconfiguredWorkshopLinkInsteadOfPretendingItIsActive()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("LocalCopy", "111", "Cached Copy")
        });

        ModListPresentation result = ModListPresenter.Build(
            Array.Empty<string>(),
            new[] { "LocalCopy" },
            scan,
            Array.Empty<ManualModMapping>());

        ModListRow row = Assert.Single(result.Rows);
        Assert.Equal("111", row.WorkshopId);
        Assert.Equal("unconfigured", row.Status);
        Assert.Equal("Cached Copy", row.Name);
    }

    [Fact]
    public void Build_ReportsWorkshopItemsWithoutActiveModsSeparately()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("Active", "111", "Active Mod")
        });

        ModListPresentation result = ModListPresenter.Build(
            new[] { "111", "222" },
            new[] { "Active" },
            scan,
            Array.Empty<ManualModMapping>());

        ModWorkshopOnlyItem only = Assert.Single(result.WorkshopOnly);
        Assert.Equal("222", only.WorkshopId);
        Assert.Equal("222", only.Name);
    }

    [Fact]
    public void Build_DoesNotHideConfiguredModsWhenNothingWasScanned()
    {
        ModListPresentation result = ModListPresenter.Build(
            Array.Empty<string>(),
            new[] { "PlainLocal" },
            new ModWorkshopScanResult(Array.Empty<ModWorkshopCandidate>()),
            Array.Empty<ManualModMapping>());

        ModListRow row = Assert.Single(result.Rows);
        Assert.Equal("PlainLocal", row.ModId);
        Assert.Equal("unknown", row.Status);
        Assert.Equal("PlainLocal", row.Name);
    }

    [Fact]
    public void Build_ManualMappingToUnconfiguredWorkshopItemIsUnconfiguredNotManual()
    {
        var mapping = new ManualModMapping
        {
            WorkshopId = "111",
            DisplayName = "Pack",
            ModIds = new List<string> { "ModA" }
        };

        ModListPresentation result = ModListPresenter.Build(
            Array.Empty<string>(),
            new[] { "ModA" },
            new ModWorkshopScanResult(Array.Empty<ModWorkshopCandidate>()),
            new[] { mapping });

        ModListRow row = Assert.Single(result.Rows);
        Assert.Equal("111", row.WorkshopId);
        Assert.True(row.ManualMapping);
        Assert.Equal("unconfigured", row.Status);
        Assert.Equal("Pack", row.Name);
    }

    [Fact]
    public void Build_ManualMappingToConfiguredWorkshopItemStaysManual()
    {
        var mapping = new ManualModMapping
        {
            WorkshopId = "111",
            DisplayName = "Pack",
            ModIds = new List<string> { "ModA" }
        };

        ModListPresentation result = ModListPresenter.Build(
            new[] { "111" },
            new[] { "ModA" },
            new ModWorkshopScanResult(Array.Empty<ModWorkshopCandidate>()),
            new[] { mapping });

        ModListRow row = Assert.Single(result.Rows);
        Assert.Equal("111", row.WorkshopId);
        Assert.True(row.ManualMapping);
        Assert.Equal("manual", row.Status);
    }

    [Fact]
    public void Build_BreaksOutPackagesWithMultipleOptionsAndMarksEnabledState()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("PackBase", "111", "Pack Base"),
            Candidate("PackOption", "111", "Pack Option"),
            Candidate("PackExtra", "111", "Pack Extra"),
            Candidate("Solo", "222", "Solo Mod")
        });

        ModListPresentation result = ModListPresenter.Build(
            new[] { "111", "222" },
            new[] { "PackOption", "Solo", "PackBase" },
            scan,
            Array.Empty<ManualModMapping>());

        ModListMultiOptionGroup group = Assert.Single(result.MultiOptionGroups);
        Assert.Equal("111", group.WorkshopId);
        Assert.Equal("Pack", group.Name);
        Assert.Equal("https://steamcommunity.com/sharedfiles/filedetails/?id=111", group.SteamUrl);
        Assert.Equal(
            new[] { "PackOption", "PackBase", "PackExtra" },
            group.Options.Select(option => option.ModId).ToArray());
        Assert.Equal(
            new[] { true, true, false },
            group.Options.Select(option => option.Enabled).ToArray());
        Assert.Equal(
            new[] { 1, 3, 0 },
            group.Options.Select(option => option.Index).ToArray());

        ModListRow packRow = result.Rows.Single(row => row.ModId == "PackOption");
        Assert.Equal(3, packRow.OptionCount);
        Assert.Equal(2, packRow.EnabledOptionCount);
        ModListRow soloRow = result.Rows.Single(row => row.ModId == "Solo");
        Assert.Equal(0, soloRow.OptionCount);
        Assert.Equal(0, soloRow.EnabledOptionCount);
    }

    [Fact]
    public void Build_DetectsMultipleOptionsFromManualMappingAndEnabledRows()
    {
        var mapping = new ManualModMapping
        {
            WorkshopId = "111",
            DisplayName = "My Multi Pack",
            ModIds = new List<string> { "ModA", "ModB" }
        };

        ModListPresentation result = ModListPresenter.Build(
            new[] { "111" },
            new[] { "ModA", "ModB" },
            new ModWorkshopScanResult(Array.Empty<ModWorkshopCandidate>()),
            new[] { mapping });

        ModListMultiOptionGroup group = Assert.Single(result.MultiOptionGroups);
        Assert.Equal("111", group.WorkshopId);
        Assert.Equal("My Multi Pack", group.Name);
        Assert.Equal(new[] { "ModA", "ModB" }, group.Options.Select(option => option.ModId).ToArray());
        Assert.All(group.Options, option => Assert.True(option.Enabled));
        Assert.All(result.Rows, row =>
        {
            Assert.Equal(2, row.OptionCount);
            Assert.Equal(2, row.EnabledOptionCount);
        });
    }

    [Fact]
    public void Build_UnconfiguredManualMappingFallsThroughToConfiguredScanLink()
    {
        var scan = new ModWorkshopScanResult(new[]
        {
            Candidate("ModA", "222", "Linked Mod")
        });
        var mapping = new ManualModMapping
        {
            WorkshopId = "111",
            DisplayName = "Pack",
            ModIds = new List<string> { "ModA" }
        };

        ModListPresentation result = ModListPresenter.Build(
            new[] { "222" },
            new[] { "ModA" },
            scan,
            new[] { mapping });

        ModListRow row = Assert.Single(result.Rows);
        Assert.Equal("222", row.WorkshopId);
        Assert.Equal("linked", row.Status);
    }
}
