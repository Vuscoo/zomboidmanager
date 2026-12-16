namespace ZomboidManager.Tests;

public class DiscordEventCatalogTests
{
    [Fact]
    public void Normalize_WithoutSlots_ReturnsAllDefinitionsInOrderWithDefaults()
    {
        List<DiscordEventSlot> slots = DiscordEventCatalog.Normalize(null);

        Assert.Equal(DiscordEventCatalog.Definitions.Length, slots.Count);
        Assert.Equal(
            DiscordEventCatalog.Definitions.Select(definition => definition.EventKey),
            slots.Select(slot => slot.EventKey));

        foreach ((DiscordEventDefinition definition, DiscordEventSlot slot) in
                 DiscordEventCatalog.Definitions.Zip(slots))
        {
            Assert.Equal(definition.DefaultEnabled, slot.Enabled);
            Assert.Equal(definition.DefaultTemplate, slot.Template);
        }
    }

    [Fact]
    public void PlayerEvents_AreOffUntilTheyAreSwitchedOn()
    {
        // An existing configuration does not know the events yet.
        List<DiscordEventSlot> slots = DiscordEventCatalog.Normalize(
            [new DiscordEventSlot { EventKey = DiscordEventCatalog.ServerCrashed, Template = "x" }]);

        Assert.False(slots.Single(slot => slot.EventKey == DiscordEventCatalog.PlayerJoined).Enabled);
        Assert.False(slots.Single(slot => slot.EventKey == DiscordEventCatalog.PlayerLeft).Enabled);
    }

    [Fact]
    public void EscapePlayerName_PreventsPingsAndFormatting()
    {
        Assert.Equal("Anna 42", DiscordEventCatalog.EscapePlayerName("Anna 42"));
        Assert.Equal("@\u200Beveryone", DiscordEventCatalog.EscapePlayerName("@everyone"));
        Assert.Equal("\\<@\u200B123\\> \\*\\*x\\*\\*", DiscordEventCatalog.EscapePlayerName("<@123> **x**"));
    }

    [Fact]
    public void Normalize_UsesLastDuplicateSlot_AndDropsUnknownKeys()
    {
        List<DiscordEventSlot> slots = DiscordEventCatalog.Normalize(
        [
            new DiscordEventSlot
            {
                EventKey = DiscordEventCatalog.ModsUpdated,
                Enabled = false,
                Template = "first {mods}"
            },
            new DiscordEventSlot
            {
                EventKey = DiscordEventCatalog.ModsUpdated,
                Enabled = true,
                Template = "second {mods}"
            },
            new DiscordEventSlot
            {
                EventKey = "removed_event",
                Enabled = false,
                Template = "old"
            }
        ]);

        DiscordEventSlot mods = Assert.Single(
            slots,
            slot => slot.EventKey == DiscordEventCatalog.ModsUpdated);

        Assert.True(mods.Enabled);
        Assert.Equal("second {mods}", mods.Template);
        Assert.DoesNotContain(slots, slot => slot.EventKey == "removed_event");
    }

    [Fact]
    public void Normalize_ReplacesLegacyDefaultTemplate()
    {
        List<DiscordEventSlot> slots = DiscordEventCatalog.Normalize(
        [
            new DiscordEventSlot
            {
                EventKey = DiscordEventCatalog.ServerRestarting,
                Enabled = true,
                Template = "🔴 **Game Server** – Server restarting"
            }
        ]);

        DiscordEventSlot restarting = Assert.Single(
            slots,
            slot => slot.EventKey == DiscordEventCatalog.ServerRestarting);

        DiscordEventDefinition definition = DiscordEventCatalog.Definitions
            .First(d => d.EventKey == DiscordEventCatalog.ServerRestarting);

        Assert.Equal(definition.DefaultTemplate, restarting.Template);
    }

    [Fact]
    public void ApplyTemplate_ReplacesPlaceholdersCaseInsensitively_AndKeepsUnknownOnes()
    {
        string result = DiscordEventCatalog.ApplyTemplate(
            "  {NAME} restarts at {time}; {missing}  ",
            new Dictionary<string, string>
            {
                ["name"] = "Alice",
                ["time"] = "12:00"
            });

        Assert.Equal("Alice restarts at 12:00; {missing}", result);
    }
}
