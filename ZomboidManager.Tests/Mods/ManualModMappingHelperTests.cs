namespace ZomboidManager.Tests;

public class ManualModMappingHelperTests
{
    private static ManualModMapping Mapping(string workshopId, string displayName, params string[] modIds) =>
        new()
        {
            WorkshopId = workshopId,
            DisplayName = displayName,
            ModIds = modIds.ToList()
        };

    [Fact]
    public void Upsert_AddsNewModIdToExistingMappingWithoutDroppingOldOnes()
    {
        var mappings = new[] { Mapping("111", "Pack", "ModA", "ModB") };

        List<ManualModMapping> result = ManualModMappingHelper.Upsert(
            mappings,
            "111",
            new[] { "ModC" },
            "Steam Title");

        ManualModMapping mapping = Assert.Single(result);
        Assert.Equal("111", mapping.WorkshopId);
        Assert.Equal(new[] { "ModA", "ModB", "ModC" }, mapping.ModIds);
    }

    [Fact]
    public void Upsert_DoesNotDuplicateModIdsCaseInsensitively()
    {
        var mappings = new[] { Mapping("111", "Pack", "ModA", "ModB") };

        List<ManualModMapping> result = ManualModMappingHelper.Upsert(
            mappings,
            "111",
            new[] { "modb", "ModC" },
            "Steam Title");

        ManualModMapping mapping = Assert.Single(result);
        Assert.Equal(new[] { "ModA", "ModB", "ModC" }, mapping.ModIds);
    }

    [Fact]
    public void Upsert_KeepsExistingDisplayNameWhenPresent()
    {
        var mappings = new[] { Mapping("111", "Pack", "ModA") };

        List<ManualModMapping> result = ManualModMappingHelper.Upsert(
            mappings,
            "111",
            new[] { "ModB" },
            "  Steam Title  ");

        ManualModMapping mapping = Assert.Single(result);
        Assert.Equal("Pack", mapping.DisplayName);
    }

    [Fact]
    public void Upsert_UsesIncomingDisplayNameWhenExistingIsBlank()
    {
        var mappings = new[] { Mapping("111", "   ", "ModA") };

        List<ManualModMapping> result = ManualModMappingHelper.Upsert(
            mappings,
            "111",
            new[] { "ModB" },
            "  Steam Title  ");

        ManualModMapping mapping = Assert.Single(result);
        Assert.Equal("Steam Title", mapping.DisplayName);
    }

    [Fact]
    public void Upsert_EmptyIncomingModIdsLeavesMappingUntouched()
    {
        var mappings = new[]
        {
            Mapping("111", "Pack", "ModA", "ModB"),
            Mapping("222", "Other", "ModX")
        };

        List<ManualModMapping> result = ManualModMappingHelper.Upsert(
            mappings,
            "111",
            new[] { "  ", "" },
            "Steam Title");

        Assert.Equal(2, result.Count);
        Assert.Equal("111", result[0].WorkshopId);
        Assert.Equal("Pack", result[0].DisplayName);
        Assert.Equal(new[] { "ModA", "ModB" }, result[0].ModIds);
        Assert.Equal("222", result[1].WorkshopId);
        Assert.Equal(new[] { "ModX" }, result[1].ModIds);
    }

    [Fact]
    public void Upsert_NewWorkshopIdAppendsMappingAndKeepsOthers()
    {
        var mappings = new[] { Mapping("111", "Pack", "ModA") };

        List<ManualModMapping> result = ManualModMappingHelper.Upsert(
            mappings,
            "222",
            new[] { "ModB", "ModB" },
            "  Steam Title  ");

        Assert.Equal(2, result.Count);
        Assert.Equal("111", result[0].WorkshopId);
        Assert.Equal(new[] { "ModA" }, result[0].ModIds);
        Assert.Equal("222", result[1].WorkshopId);
        Assert.Equal("Steam Title", result[1].DisplayName);
        Assert.Equal(new[] { "ModB" }, result[1].ModIds);
    }
}
