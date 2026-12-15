namespace ZomboidManager.Tests;

public class PlayerListParserTests
{
    [Fact]
    public void Parse_ExtractsNamesAndSteamIds()
    {
        List<PlayerInfo> players =
            PlayerListParser.Parse("Players connected:\nAlice (76561198000000001), Bob");

        Assert.Equal(2, players.Count);
        Assert.Equal("Alice", players[0].Name);
        Assert.Equal("76561198000000001", players[0].SteamId);
        Assert.Equal("Bob", players[1].Name);
        Assert.Equal(string.Empty, players[1].SteamId);
    }

    [Fact]
    public void Parse_IgnoresDuplicateNames_CaseInsensitive()
    {
        List<PlayerInfo> players =
            PlayerListParser.Parse("Alice (76561198000000001), alice (76561198000000002)");

        PlayerInfo player = Assert.Single(players);
        Assert.Equal("Alice", player.Name);
        Assert.Equal("76561198000000001", player.SteamId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("RCON error: connection refused")]
    [InlineData("0")]
    [InlineData("Players connected (0)")]
    public void Parse_ReturnsEmpty_WhenNoPlayersAreConnected(string? raw)
    {
        Assert.Empty(PlayerListParser.Parse(raw));
    }
}
