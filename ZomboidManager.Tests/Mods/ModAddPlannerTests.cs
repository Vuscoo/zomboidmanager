namespace ZomboidManager.Tests;

public class ModAddPlannerTests
{
    private static ModWorkshopCandidate Candidate(string modId, string? name = null) =>
        new(
            modId,
            "3811483602",
            name ?? modId,
            ModMetadataSource.WorkshopContent,
            SourcePath: "");

    [Fact]
    public void Build_PrefersInstalledMetadataAndMarksAlreadyConfiguredMods()
    {
        ModAddPreview preview = ModAddPlanner.Build(
            "3811483602",
            "Zombie Dismemberment",
            foundMods: new[]
            {
                Candidate("ZombieDismembermentB42", "Zombie Dismemberment")
            },
            suggestedModIds: new[] { "WrongGuess" },
            configuredModIds: new[] { "ZombieDismembermentB42" },
            configuredWorkshopIds: Array.Empty<string>());

        Assert.False(preview.NeedsManualModIds);
        ModAddPreviewMod mod = Assert.Single(preview.Mods);
        Assert.Equal("ZombieDismembermentB42", mod.ModId);
        Assert.Equal("Zombie Dismemberment", mod.Name);
        Assert.True(mod.AlreadyConfigured);
        Assert.False(preview.WorkshopAlreadyConfigured);
    }

    [Fact]
    public void Build_UsesSteamSuggestionsWhenInstalledMetadataIsMissing()
    {
        ModAddPreview preview = ModAddPlanner.Build(
            "3811483602",
            "Zombie Dismemberment",
            foundMods: Array.Empty<ModWorkshopCandidate>(),
            suggestedModIds: new[] { "ZombieDismembermentB42", "ZombieDismembermentB42" },
            configuredModIds: Array.Empty<string>(),
            configuredWorkshopIds: new[] { "3811483602" });

        ModAddPreviewMod mod = Assert.Single(preview.Mods);
        Assert.Equal("ZombieDismembermentB42", mod.ModId);
        Assert.False(mod.AlreadyConfigured);
        Assert.True(preview.WorkshopAlreadyConfigured);
        Assert.True(preview.UsesSteamSuggestions);
    }

    [Fact]
    public void Build_RequestsManualModIdsWhenNothingWasFound()
    {
        ModAddPreview preview = ModAddPlanner.Build(
            "3811483602",
            "",
            foundMods: Array.Empty<ModWorkshopCandidate>(),
            suggestedModIds: Array.Empty<string>(),
            configuredModIds: Array.Empty<string>(),
            configuredWorkshopIds: Array.Empty<string>());

        Assert.True(preview.NeedsManualModIds);
        Assert.Empty(preview.Mods);
        Assert.Equal("3811483602", preview.Title);
    }

    [Fact]
    public void Upsert_MergesModIdsIntoExistingMappingForTheSameWorkshop()
    {
        var current = new[]
        {
            new ManualModMapping
            {
                WorkshopId = "111",
                DisplayName = "Old",
                ModIds = new List<string> { "A" }
            },
            new ManualModMapping
            {
                WorkshopId = "222",
                DisplayName = "Keep",
                ModIds = new List<string> { "B" }
            }
        };

        List<ManualModMapping> updated = ManualModMappingHelper.Upsert(
            current,
            "111",
            new[] { "A", "C", "A" },
            "New");

        Assert.Equal(2, updated.Count);
        ManualModMapping merged = updated.Single(m => m.WorkshopId == "111");
        Assert.Equal("Old", merged.DisplayName);
        Assert.Equal(new[] { "A", "C" }, merged.ModIds);
        Assert.Equal("Keep", updated.Single(m => m.WorkshopId == "222").DisplayName);
    }

    [Fact]
    public void Upsert_DoesNotEraseAnExistingMappingWhenSelectionIsEmpty()
    {
        var existing = new ManualModMapping
        {
            WorkshopId = "111",
            DisplayName = "Keep Me",
            ModIds = new List<string> { "A" }
        };

        List<ManualModMapping> updated = ManualModMappingHelper.Upsert(
            new[] { existing },
            "111",
            Array.Empty<string>(),
            "New Name");

        ManualModMapping kept = Assert.Single(updated);
        Assert.Equal("Keep Me", kept.DisplayName);
        Assert.Equal(new[] { "A" }, kept.ModIds);
    }

    [Fact]
    public void FindByModId_ReturnsMappingThatContainsTheMod()
    {
        var mapping = new ManualModMapping
        {
            WorkshopId = "3811483602",
            DisplayName = "Zombie Dismemberment",
            ModIds = new List<string> { "ZombieDismembermentB42" }
        };

        ManualModMapping? found = ManualModMappingHelper.FindByModId(
            new[] { mapping },
            "zombiedismembermentb42");

        Assert.NotNull(found);
        Assert.Equal("3811483602", found!.WorkshopId);
        Assert.Null(ManualModMappingHelper.FindByModId(new[] { mapping }, "Other"));
    }
}

public class ModAddPreviewGuardTests
{
    private static ModAddPreviewSession Session() => new(
        PreviewId: "preview-1",
        IniPath: @"C:\Zomboid\Server\servertest.ini",
        IniLength: 100,
        IniWriteTimeUtc: new DateTime(2026, 12, 4, 10, 0, 0, DateTimeKind.Utc),
        WorkshopId: "3811483602",
        Title: "Zombie Dismemberment");

    [Fact]
    public void Matches_AcceptsTheSamePreviewAndFileSnapshot()
    {
        ModAddPreviewSession session = Session();

        Assert.True(ModAddPreviewGuard.Matches(
            session,
            "preview-1",
            "3811483602",
            @"C:\Zomboid\Server\servertest.ini",
            100,
            session.IniWriteTimeUtc));
    }

    [Theory]
    [InlineData("other-preview", "3811483602", @"C:\Zomboid\Server\servertest.ini", 100L)]
    [InlineData("preview-1", "999", @"C:\Zomboid\Server\servertest.ini", 100L)]
    [InlineData("preview-1", "3811483602", @"C:\Zomboid\Server\other.ini", 100L)]
    [InlineData("preview-1", "3811483602", @"C:\Zomboid\Server\servertest.ini", 101L)]
    public void Matches_RejectsChangedPreviewTarget(
        string previewId,
        string workshopId,
        string iniPath,
        long length)
    {
        ModAddPreviewSession session = Session();

        Assert.False(ModAddPreviewGuard.Matches(
            session,
            previewId,
            workshopId,
            iniPath,
            length,
            session.IniWriteTimeUtc));
    }

    [Fact]
    public void Matches_RejectsAChangedWriteTime()
    {
        ModAddPreviewSession session = Session();

        Assert.False(ModAddPreviewGuard.Matches(
            session,
            "preview-1",
            "3811483602",
            session.IniPath,
            session.IniLength,
            session.IniWriteTimeUtc.AddSeconds(1)));
    }
}
