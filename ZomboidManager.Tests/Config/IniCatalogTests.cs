namespace ZomboidManager.Tests;

public class IniCatalogTests
{
    [Fact]
    public void Resolve_KnownKey_ReturnsEnglishMetadata()
    {
        IniCatalog.Meta meta = IniCatalog.Resolve("MaxPlayers", "32", "en");

        Assert.Equal("Maximum players", meta.DisplayName);
        Assert.Equal("Players", meta.Category);
        Assert.Equal("number", meta.InputType);
        Assert.Equal(10, meta.Order);
    }

    [Fact]
    public void Resolve_KnownKey_ReturnsGermanMetadata()
    {
        IniCatalog.Meta meta = IniCatalog.Resolve("MaxPlayers", "32", "de");

        Assert.Equal("Maximale Spieleranzahl", meta.DisplayName);
        Assert.Equal("Spieler", meta.Category);
        Assert.Equal("number", meta.InputType);
        Assert.Equal(10, meta.Order);
    }

    [Theory]
    [InlineData("en", "Network")]
    [InlineData("de", "Netzwerk")]
    public void Resolve_UnknownPortKey_InfersCategoryAndNumberField(
        string language,
        string expectedCategory)
    {
        IniCatalog.Meta meta = IniCatalog.Resolve("CustomQueryPort", "16261", language);

        Assert.Equal("Custom Query Port", meta.DisplayName);
        Assert.Equal(expectedCategory, meta.Category);
        Assert.Equal("number", meta.InputType);
        Assert.Equal(500, meta.Order);
    }

    [Theory]
    [InlineData("AdminPassword", "secret", "en", "Security", "password")]
    [InlineData("AdminPassword", "secret", "de", "Sicherheit", "password")]
    [InlineData("SomeFlag", "true", "en", "Other", "checkbox")]
    [InlineData("SomeFlag", "true", "de", "Sonstiges", "checkbox")]
    [InlineData("MaxZombies", "100", "en", "Combat & PvP", "number")]
    [InlineData("MaxZombies", "100", "de", "Kampf & PvP", "number")]
    public void Resolve_UnknownKey_InfersLocalizedCategoryAndInputType(
        string key,
        string value,
        string language,
        string expectedCategory,
        string expectedInputType)
    {
        IniCatalog.Meta meta = IniCatalog.Resolve(key, value, language);

        Assert.Equal(expectedCategory, meta.Category);
        Assert.Equal(expectedInputType, meta.InputType);
    }

    [Theory]
    [InlineData("en", "Mods & Workshop")]
    [InlineData("de", "Mods & Workshop")]
    public void CategorySortIndex_UsesCatalogOrder_AndUnknownLast(
        string language,
        string firstCategory)
    {
        Assert.Equal(0, IniCatalog.CategorySortIndex(firstCategory, language));
        Assert.Equal(999, IniCatalog.CategorySortIndex("Unknown", language));
    }

    [Fact]
    public void PrettifyKey_InsertsSpaceBeforeCapital()
    {
        Assert.Equal("Max Players", IniCatalog.PrettifyKey("MaxPlayers"));
        Assert.Equal(string.Empty, IniCatalog.PrettifyKey(""));
    }

    [Fact]
    public void EveryKnownKey_ResolvesConsistentlyInAllLanguages()
    {
        Assert.NotEmpty(IniCatalog.KnownKeys);

        foreach (string key in IniCatalog.KnownKeys)
        {
            IniCatalog.Meta en = IniCatalog.Resolve(key, "1", "en");
            IniCatalog.Meta de = IniCatalog.Resolve(key, "1", "de");
            IniCatalog.Meta uk = IniCatalog.Resolve(key, "1", "uk");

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
        IniCatalog.Meta meta = IniCatalog.Resolve("CustomQueryPort", "16261", "uk");

        Assert.False(string.IsNullOrWhiteSpace(meta.DisplayName));
        Assert.InRange(IniCatalog.CategorySortIndex(meta.Category, "uk"), 0, 998);
    }
}
