namespace ZomboidManager.Tests;

public class SandboxCatalogTests
{
    [Fact]
    public void Resolve_KnownOverride_ReturnsEnglishMetadata()
    {
        SandboxCatalog.Meta meta = SandboxCatalog.Resolve("MultiHitZombies", "true", "en");

        Assert.Equal("Multiple hits on zombies", meta.DisplayName);
        Assert.Equal("Combat", meta.Category);
        Assert.Equal("checkbox", meta.InputType);
        Assert.Equal(10, meta.Order);
    }

    [Fact]
    public void Resolve_KnownOverride_ReturnsGermanMetadata()
    {
        SandboxCatalog.Meta meta = SandboxCatalog.Resolve("MultiHitZombies", "true", "de");

        Assert.Equal("Mehrfachtreffer bei Zombies", meta.DisplayName);
        Assert.Equal("Kampf", meta.Category);
        Assert.Equal("checkbox", meta.InputType);
        Assert.Equal(10, meta.Order);
    }

    [Theory]
    [InlineData("en", "Vehicles")]
    [InlineData("de", "Fahrzeuge")]
    public void Resolve_UnknownKey_InfersLocalizedCategory(
        string language,
        string expectedCategory)
    {
        SandboxCatalog.Meta meta = SandboxCatalog.Resolve("VehicleSpawnChance", "0.5", language);

        Assert.Equal("Vehicle Spawn Chance", meta.DisplayName);
        Assert.Equal(expectedCategory, meta.Category);
        Assert.Equal("number", meta.InputType);
        Assert.Equal(500, meta.Order);
    }

    [Theory]
    [InlineData("en", "World & Time")]
    [InlineData("de", "Welt & Zeit")]
    public void CategorySortIndex_StartsWithWorldAndTime(
        string language,
        string firstCategory)
    {
        Assert.Equal(0, SandboxCatalog.CategorySortIndex(firstCategory, language));
        Assert.Equal(999, SandboxCatalog.CategorySortIndex("Unknown", language));
    }

    [Fact]
    public void EveryKnownKey_ResolvesConsistentlyInAllLanguages()
    {
        Assert.NotEmpty(SandboxCatalog.KnownKeys);

        foreach (string key in SandboxCatalog.KnownKeys)
        {
            SandboxCatalog.Meta en = SandboxCatalog.Resolve(key, "1", "en");
            SandboxCatalog.Meta de = SandboxCatalog.Resolve(key, "1", "de");
            SandboxCatalog.Meta uk = SandboxCatalog.Resolve(key, "1", "uk");

            Assert.False(string.IsNullOrWhiteSpace(en.DisplayName), key);
            Assert.False(string.IsNullOrWhiteSpace(de.DisplayName), key);
            Assert.False(string.IsNullOrWhiteSpace(uk.DisplayName), key);
            Assert.False(string.IsNullOrWhiteSpace(en.Category), key);
            Assert.False(string.IsNullOrWhiteSpace(de.Category), key);
            Assert.False(string.IsNullOrWhiteSpace(uk.Category), key);
            Assert.Equal(en.InputType, de.InputType);
            Assert.Equal(en.InputType, uk.InputType);
            Assert.Equal(en.Order, de.Order);
            Assert.Equal(en.Order, uk.Order);
        }
    }

    [Fact]
    public void UkrainianUnknownKey_ResolvesRegisteredCategory()
    {
        SandboxCatalog.Meta meta = SandboxCatalog.Resolve("VehicleSpawnChance", "0.5", "uk");

        Assert.False(string.IsNullOrWhiteSpace(meta.DisplayName));
        Assert.InRange(SandboxCatalog.CategorySortIndex(meta.Category, "uk"), 0, 998);
    }
}
