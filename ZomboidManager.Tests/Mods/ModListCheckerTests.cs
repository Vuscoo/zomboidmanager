namespace ZomboidManager.Tests;

public class ModListCheckerTests
{
    private static ModWorkshopCandidate Mod(string id, string workshopId, params string[] requires) =>
        new(id, workshopId, id + " name", ModMetadataSource.WorkshopContent, id + workshopId) { Requires = requires };

    private static WorkshopFileInfo Item(string id, string description) => new(id, "Item " + id, description, 0);

    [Fact]
    public void Duplicates_IgnoreCaseAndTheBuild42Backslash() =>
        Assert.Equal(["A"], ModListChecker.FindDuplicates(["\\A", "B", "a"]));

    [Fact]
    public void FormatLike_KeepsTheStyleOfTheList()
    {
        Assert.Equal("\\C", ModListChecker.FormatLike(["\\A", "\\B"], "C"));
        Assert.Equal("C", ModListChecker.FormatLike(["A"], "\\C"));
        Assert.Equal("C", ModListChecker.FormatLike([], "C"));
    }

    [Fact]
    public void MissingDependencies_IncludeTheWholeChainAndNameTheirUsers()
    {
        var scan = new ModWorkshopScanResult(
        [
            Mod("Car", "1", "Base", "Tires"),
            Mod("Truck", "2", "Base"),
            Mod("Base", "3", "Core"),
            Mod("Core", "4", "Car")
        ]);

        IReadOnlyList<MissingModDependency> missing =
            ModListChecker.FindMissingDependencies(["\\Car", "\\Truck", "Unknown"], ["1", "2"], scan);

        Assert.Equal(["Base", "Tires", "Core"], missing.Select(mod => mod.ModId));
        Assert.Equal(["Car name", "Truck name"], missing[0].RequiredBy);
        Assert.Equal(("3", true), (missing[0].WorkshopId, missing[0].Installed));
        Assert.Equal(((string?)null, false), (missing[1].WorkshopId, missing[1].Installed));
    }

    [Fact]
    public void EnabledDependencies_AreNotReported()
    {
        var scan = new ModWorkshopScanResult([Mod("Car", "1", "base"), Mod("Base", "3")]);
        Assert.Empty(ModListChecker.FindMissingDependencies(["Car", "\\Base"], ["1", "3"], scan));
    }

    [Fact]
    public void RequiredItem_IsMatchedByItsDescription_OrWhenItIsTheOnlyOne()
    {
        WorkshopFileInfo tires = Item("5", "Nice\nMod ID: Tires");
        Assert.Equal("5", ModListChecker.MatchRequiredItem("tires", [Item("6", "Mod ID: Other"), tires]));
        Assert.Equal("6", ModListChecker.MatchRequiredItem("x", [Item("6", "")]));
        Assert.Null(ModListChecker.MatchRequiredItem("x", [Item("6", ""), tires]));
        Assert.Null(ModListChecker.MatchRequiredItem("x", []));
    }
}
