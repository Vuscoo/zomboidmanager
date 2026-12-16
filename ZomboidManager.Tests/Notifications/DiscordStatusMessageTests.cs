using System.Text.Json;

namespace ZomboidManager.Tests;

public class DiscordStatusMessageTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 18, 0, 0, DateTimeKind.Local);

    private static JsonElement Build(DiscordStatusInfo info, string language = "en") =>
        JsonSerializer.SerializeToElement(DiscordStatusMessage.BuildPayload(info, language, Now));

    private static string Field(JsonElement payload, int index) =>
        payload.GetProperty("embeds")[0].GetProperty("fields")[index].GetProperty("value").GetString()!;

    [Fact]
    public void OnlineServer_ShowsPlayersAndNextRestart()
    {
        JsonElement payload = Build(new DiscordStatusInfo("My server", "online", 3, 16, Now.AddHours(1)));
        long unix = new DateTimeOffset(Now.AddHours(1)).ToUnixTimeSeconds();

        Assert.Equal("My server", payload.GetProperty("embeds")[0].GetProperty("title").GetString());
        Assert.Equal("Online", Field(payload, 0));
        Assert.Equal("3 / 16", Field(payload, 1));
        Assert.Equal($"<t:{unix}:R>", Field(payload, 2));
        Assert.Empty(payload.GetProperty("allowed_mentions").GetProperty("parse").EnumerateArray());
    }

    [Theory]
    [InlineData("online")]
    [InlineData("starting")]
    [InlineData("unverified")]
    [InlineData("offline")]
    public void EveryState_HasATextInEveryLanguage(string state)
    {
        foreach (string language in new[] { "en", "de", "uk" })
        {
            JsonElement payload = Build(new DiscordStatusInfo("", state, null, 0, null), language);
            Assert.DoesNotContain("discordStatus", payload.GetRawText());
            Assert.Equal("–", Field(payload, 1));
            Assert.Equal("–", Field(payload, 2));
        }
    }

    [Theory]
    [InlineData("https://discord.com/api/webhooks/1/abc", "", "wait=true", "https://discord.com/api/webhooks/1/abc?wait=true")]
    [InlineData("https://discord.com/api/webhooks/1/abc/", "42", "", "https://discord.com/api/webhooks/1/abc/messages/42")]
    [InlineData("https://discord.com/api/webhooks/1/abc?thread_id=7", "42", "", "https://discord.com/api/webhooks/1/abc/messages/42?thread_id=7")]
    [InlineData("https://discord.com/api/webhooks/1/abc?thread_id=7", "", "wait=true", "https://discord.com/api/webhooks/1/abc?thread_id=7&wait=true")]
    public void MessageUri_KeepsTheThreadOfTheWebhook(string webhook, string messageId, string query, string expected)
    {
        Assert.True(DiscordNotifier.TryBuildMessageUri(webhook, messageId, query, out Uri uri));
        Assert.Equal(expected, uri.AbsoluteUri);
    }

    [Theory]
    [InlineData("https://example.com/api/webhooks/1/abc", "42")]
    [InlineData("http://discord.com/api/webhooks/1/abc", "42")]
    [InlineData("", "42")]
    [InlineData("https://discord.com/api/webhooks/1/abc", "../2")]
    public void MessageUri_RefusesForeignAddresses(string webhook, string messageId) =>
        Assert.False(DiscordNotifier.TryBuildMessageUri(webhook, messageId, "", out _));
}
