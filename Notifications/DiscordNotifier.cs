using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;

namespace ZomboidManager;

public enum DiscordMessageOutcome
{
    Done,
    /// <summary>The message or its webhook no longer exists.</summary>
    Missing,
    Failed
}

/// <param name="Detail">The ID of a created message, otherwise the reason of a failure.</param>
public sealed record DiscordMessageResult(DiscordMessageOutcome Outcome, string Detail = "");

public static class DiscordNotifier
{
    private static readonly HttpClient Http = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public static async Task<(bool success, string message)> SendAsync(string? webhookUrl, string content)
    {
        if (string.IsNullOrWhiteSpace(webhookUrl))
            return (false, "Discord webhook URL is not configured.");

        if (string.IsNullOrWhiteSpace(content))
            return (false, "Message is empty.");

        if (!TryParseWebhookUrl(webhookUrl, out Uri uri))
            return (false, InvalidWebhookUrl);

        try
        {
            // Discord limit ~2000 chars
            string text = content.Length > 1900 ? content[..1900] + "…" : content;
            string json = JsonSerializer.Serialize(new { content = text }, JsonOptions);
            using var body = new StringContent(json, Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await Http.PostAsync(uri, body);
            if (!response.IsSuccessStatusCode)
            {
                string err = await response.Content.ReadAsStringAsync();
                return (false, $"Discord error {(int)response.StatusCode}: {err}");
            }

            return (true, "Message sent.");
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static async Task<DiscordMessageResult> CreateMessageAsync(string webhookUrl, object payload)
    {
        // Without wait=true Discord does not tell the ID of the new message.
        (DiscordMessageResult result, string body) =
            await RequestAsync(HttpMethod.Post, webhookUrl, "", "wait=true", payload);
        if (result.Outcome != DiscordMessageOutcome.Done)
            return result with { Outcome = DiscordMessageOutcome.Failed };

        using JsonDocument created = JsonDocument.Parse(body);
        string id = created.RootElement.GetProperty("id").GetString() ?? "";
        return new DiscordMessageResult(DiscordMessageOutcome.Done, id);
    }

    public static async Task<DiscordMessageResult> EditMessageAsync(string webhookUrl, string messageId, object payload) =>
        (await RequestAsync(HttpMethod.Patch, webhookUrl, messageId, "", payload)).Result;

    public static async Task<DiscordMessageResult> DeleteMessageAsync(string webhookUrl, string messageId) =>
        (await RequestAsync(HttpMethod.Delete, webhookUrl, messageId, "", null)).Result;

    private static async Task<(DiscordMessageResult Result, string Body)> RequestAsync(
        HttpMethod method,
        string webhookUrl,
        string messageId,
        string query,
        object? payload)
    {
        if (!TryBuildMessageUri(webhookUrl, messageId, query, out Uri uri))
            return (new DiscordMessageResult(DiscordMessageOutcome.Failed, InvalidWebhookUrl), "");

        try
        {
            using var request = new HttpRequestMessage(method, uri);
            if (payload is not null)
                request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using HttpResponseMessage response = await Http.SendAsync(request);
            string body = await response.Content.ReadAsStringAsync();
            if (response.IsSuccessStatusCode)
                return (new DiscordMessageResult(DiscordMessageOutcome.Done), body);

            DiscordMessageOutcome outcome = response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Unauthorized
                ? DiscordMessageOutcome.Missing
                : DiscordMessageOutcome.Failed;
            return (new DiscordMessageResult(outcome, $"Discord error {(int)response.StatusCode}: {body}"), body);
        }
        catch (Exception ex)
        {
            return (new DiscordMessageResult(DiscordMessageOutcome.Failed, ex.Message), "");
        }
    }

    /// <summary>Keeps the query of the webhook, which names the thread when one is used.</summary>
    internal static bool TryBuildMessageUri(string webhookUrl, string messageId, string query, out Uri uri)
    {
        if (!TryParseWebhookUrl(webhookUrl, out uri) || !messageId.All(char.IsAsciiDigit))
            return false;

        var builder = new UriBuilder(uri);
        if (messageId.Length > 0)
            builder.Path = builder.Path.TrimEnd('/') + "/messages/" + messageId;
        builder.Query = string.Join('&', new[] { builder.Query.TrimStart('?'), query }.Where(part => part.Length > 0));
        uri = builder.Uri;
        return true;
    }

    private const string InvalidWebhookUrl = "Webhook URL looks invalid (expected a Discord webhook HTTPS URL).";

    private static bool TryParseWebhookUrl(string webhookUrl, out Uri uri)
    {
        bool valid = Uri.TryCreate(webhookUrl, UriKind.Absolute, out Uri? parsed)
            && parsed.Scheme == Uri.UriSchemeHttps
            && IsAllowedDiscordWebhookHost(parsed.Host);
        uri = parsed!;
        return valid;
    }

    private static bool IsAllowedDiscordWebhookHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
            return false;

        // Exact Discord webhook hosts only (reject e.g. notdiscord.evil.com).
        return host.Equals("discord.com", StringComparison.OrdinalIgnoreCase)
            || host.Equals("discordapp.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".discord.com", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".discordapp.com", StringComparison.OrdinalIgnoreCase);
    }
}
