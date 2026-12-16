using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private void HandleSaveDiscordSettings(JsonElement data)
    {
        string GetString(string name, string fallback = "")
        {
            if (data.ValueKind == JsonValueKind.Object
                && data.TryGetProperty(name, out JsonElement value)
                && value.ValueKind == JsonValueKind.String)
            {
                return value.GetString() ?? fallback;
            }

            return fallback;
        }

        bool GetBool(string name, bool fallback)
        {
            if (data.ValueKind != JsonValueKind.Object || !data.TryGetProperty(name, out JsonElement value))
                return fallback;
            return value.ValueKind switch
            {
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.String => bool.TryParse(value.GetString(), out bool b) && b,
                _ => fallback
            };
        }

        _config.DiscordWebhookUrl = GetString("discordWebhookUrl", _config.DiscordWebhookUrl).Trim();
        _config.DiscordNotifyEnabled = GetBool("discordNotifyEnabled", _config.DiscordNotifyEnabled);
        _config.DiscordStatusEnabled = GetBool("discordStatusEnabled", _config.DiscordStatusEnabled);

        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("discordEvents", out JsonElement eventsEl)
            && eventsEl.ValueKind == JsonValueKind.Array)
        {
            var slots = new List<DiscordEventSlot>();
            foreach (JsonElement item in eventsEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                string key = "";
                if (item.TryGetProperty("eventKey", out JsonElement keyEl)
                    && keyEl.ValueKind == JsonValueKind.String)
                {
                    key = keyEl.GetString() ?? "";
                }

                if (string.IsNullOrWhiteSpace(key))
                    continue;

                bool enabled = true;
                if (item.TryGetProperty("enabled", out JsonElement enEl))
                {
                    enabled = enEl.ValueKind switch
                    {
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        JsonValueKind.String => bool.TryParse(enEl.GetString(), out bool b) && b,
                        _ => true
                    };
                }

                string template = "";
                if (item.TryGetProperty("template", out JsonElement tplEl)
                    && tplEl.ValueKind == JsonValueKind.String)
                {
                    template = tplEl.GetString() ?? "";
                }

                slots.Add(new DiscordEventSlot
                {
                    EventKey = key.Trim(),
                    Enabled = enabled,
                    Template = template
                });
            }

            _config.DiscordEvents = DiscordEventCatalog.Normalize(slots, _config.DiscordCustomMessage);
            DiscordEventSlot? custom = _config.DiscordEvents
                .FirstOrDefault(s => s.EventKey == DiscordEventCatalog.CustomHourly);
            if (custom is not null)
                _config.DiscordCustomMessage = custom.Template ?? string.Empty;
        }

        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("discordCustomHours", out JsonElement hoursEl)
            && hoursEl.ValueKind == JsonValueKind.Array)
        {
            var hours = new List<int>();
            foreach (JsonElement item in hoursEl.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int h) && h is >= 0 and <= 23)
                    hours.Add(h);
                else if (item.ValueKind == JsonValueKind.String && int.TryParse(item.GetString(), out int parsed) && parsed is >= 0 and <= 23)
                    hours.Add(parsed);
            }
            _config.DiscordCustomHours = hours.Distinct().OrderBy(h => h).ToList();
        }

        ConfigManager.Save(_config);
        _ = SyncDiscordStatusAsync();
        SendToWeb("discord_settings_saved", new { success = true });
        HandleGetSettings();
    }

    private async Task HandleTestDiscordWebhookAsync(JsonElement data)
    {
        string url = _config.DiscordWebhookUrl;
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("discordWebhookUrl", out JsonElement urlEl)
            && urlEl.ValueKind == JsonValueKind.String)
        {
            string? fromUi = urlEl.GetString();
            if (!string.IsNullOrWhiteSpace(fromUi))
                url = fromUi.Trim();
        }

        (bool success, string message) = await DiscordNotifier.SendAsync(
            url,
            Ui("discord.testMessage"));
        SendToWeb("discord_test_result", new { success, message });
    }

    private async Task NotifyDiscordEventAsync(
        string eventKey,
        IReadOnlyDictionary<string, string>? placeholders = null)
    {
        if (!_config.DiscordNotifyEnabled || string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl))
            return;

        _config.DiscordEvents = DiscordEventCatalog.Normalize(
            _config.DiscordEvents,
            _config.DiscordCustomMessage);

        DiscordEventSlot? slot = _config.DiscordEvents
            .FirstOrDefault(s => string.Equals(s.EventKey, eventKey, StringComparison.OrdinalIgnoreCase));

        if (slot is null || !slot.Enabled || string.IsNullOrWhiteSpace(slot.Template))
            return;

        var vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["time"] = DateTime.Now.ToString("HH:mm"),
            ["date"] = DateTime.Now.ToString("yyyy-MM-dd"),
            ["datetime"] = DateTime.Now.ToString("g"),
            ["hour"] = DateTime.Now.Hour.ToString("00"),
            ["mods"] = "",
            ["minutes"] = ""
        };

        if (placeholders is not null)
        {
            foreach (KeyValuePair<string, string> pair in placeholders)
                vars[pair.Key] = pair.Value ?? string.Empty;
        }

        string content = DiscordEventCatalog.ApplyTemplate(slot.Template, vars);
        if (string.IsNullOrWhiteSpace(content))
            return;

        await NotifyDiscordAsync(content);
    }

    private async Task NotifyDiscordAsync(string content)
    {
        if (!_config.DiscordNotifyEnabled || string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl))
            return;

        try
        {
            (bool success, string message) = await DiscordNotifier.SendAsync(_config.DiscordWebhookUrl, content);
            if (!success)
                SendToWeb("log", Ui("discord.notifyFailed", message));
        }
        catch (Exception ex)
        {
            SendToWeb("log", Ui("discord.notifyError", ex.Message));
        }
    }

    /// <summary>Driven by <see cref="SchedulerHeartbeat"/>; same due logic as the former 20s Discord timer.</summary>
    private void TickDiscordCustomHourly()
    {
        DateTime now = DateTime.Now;
        if (now.Minute != 0)
        {
            _lastDiscordCustomHour = null;
            return;
        }

        int hour = now.Hour;
        if (_lastDiscordCustomHour == hour)
            return;

        if (!(_config.DiscordCustomHours?.Contains(hour) ?? false))
            return;

        if (!_config.DiscordNotifyEnabled || string.IsNullOrWhiteSpace(_config.DiscordWebhookUrl))
            return;

        _lastDiscordCustomHour = hour;
        _ = NotifyDiscordEventAsync(
            DiscordEventCatalog.CustomHourly,
            new Dictionary<string, string> { ["hour"] = hour.ToString("00") });
        SendToWeb("log", Ui("discord.hourlyPosted", hour));
    }

}
