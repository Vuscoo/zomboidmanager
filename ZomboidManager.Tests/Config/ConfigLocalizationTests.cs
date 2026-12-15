namespace ZomboidManager.Tests;

public class ConfigLocalizationTests
{
    [Theory]
    [InlineData("en", "Maximum players", "Players")]
    [InlineData("de", "Maximale Spieleranzahl", "Spieler")]
    [InlineData("uk", "Максимальна кількість гравців", "Гравці")]
    public void IniEntries_UseSelectedLanguage(
        string language,
        string expectedDisplayName,
        string expectedCategory)
    {
        var raw = new Dictionary<string, string> { ["MaxPlayers"] = "32" };

        IniEntry entry = Assert.Single(IniManager.ParseToEntries(raw, language));

        Assert.Equal(expectedDisplayName, entry.DisplayName);
        Assert.Equal(expectedCategory, entry.Category);
    }

    [Theory]
    [InlineData("en", "Multiple hits on zombies", "Combat")]
    [InlineData("de", "Mehrfachtreffer bei Zombies", "Kampf")]
    [InlineData("uk", "Декілька ударів по зомбі", "Бій")]
    public void SandboxEntries_UseSelectedLanguage(
        string language,
        string expectedDisplayName,
        string expectedCategory)
    {
        var raw = new Dictionary<string, string> { ["MultiHitZombies"] = "true" };

        IniEntry entry = Assert.Single(SandboxManager.ParseToEntries(raw, language));

        Assert.Equal(expectedDisplayName, entry.DisplayName);
        Assert.Equal(expectedCategory, entry.Category);
    }

    [Fact]
    public void LegacyDefaultModWarning_IsCleared()
    {
        var config = new AppConfig
        {
            ModUpdateAutoRestart = new ModUpdateAutoRestartConfig
            {
                WarningMessage =
                    "A mod has been updated. The server will restart in {minutes} minutes to apply the update."
            }
        };

        ConfigManager.NormalizeModUpdateAutoRestart(config);

        Assert.Equal(string.Empty, config.ModUpdateAutoRestart.WarningMessage);
    }

    [Fact]
    public void CustomModWarning_IsKept()
    {
        var config = new AppConfig
        {
            ModUpdateAutoRestart = new ModUpdateAutoRestartConfig
            {
                WarningMessage = "Custom warning"
            }
        };

        ConfigManager.NormalizeModUpdateAutoRestart(config);

        Assert.Equal("Custom warning", config.ModUpdateAutoRestart.WarningMessage);
    }
}
