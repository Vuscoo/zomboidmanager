using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private void WireBroadcastEvents()
    {
        _broadcastManager.BroadcastDue += (index, slot) =>
        {
            _ = HandleBroadcastDueAsync(index, slot);
        };
    }

    private void RestoreBroadcastFromConfig()
    {
        _config.BroadcastMessages = BroadcastManager.Normalize(_config.BroadcastMessages);
        DateTime?[] previousNextSendAt = _config.BroadcastMessages
            .Select(s => s.NextSendAt)
            .ToArray();

        _broadcastManager.UpdateSlots(_config.BroadcastMessages);
        _config.BroadcastMessages = _broadcastManager.Slots.ToList();

        // Only persist when recalculated NextSendAt values actually changed.
        bool nextSendChanged = !_config.BroadcastMessages
            .Select(s => s.NextSendAt)
            .SequenceEqual(previousNextSendAt);
        if (nextSendChanged)
            ConfigManager.Save(_config);
    }

    private List<object> BuildBroadcastMessagesPayload()
    {
        var status = _broadcastManager.BuildStatusPayload();
        // Extract list via anonymous rebuild for settings_data consistency
        return _broadcastManager.Slots.Select((slot, index) =>
        {
            DateTime now = DateTime.Now;
            string nextLabel = string.Empty;
            if (slot.Enabled && slot.NextSendAt is DateTime next)
            {
                if (next <= now)
                    nextLabel = "Next: due now";
                else
                {
                    TimeSpan delta = next - now;
                    if (delta.TotalMinutes < 1)
                        nextLabel = "Next: in under a minute";
                    else if (delta.TotalHours < 1)
                        nextLabel = $"Next: in {(int)Math.Ceiling(delta.TotalMinutes)} minutes";
                    else if (delta.TotalDays < 1)
                    {
                        int hours = (int)Math.Floor(delta.TotalHours);
                        int mins = delta.Minutes;
                        nextLabel = mins > 0 ? $"Next: in {hours}h {mins}m" : $"Next: in {hours} hours";
                    }
                    else
                        nextLabel = $"Next: {next:g}";
                }
            }

            return (object)new
            {
                index,
                message = slot.Message ?? string.Empty,
                mode = slot.Mode,
                scheduledTime = slot.ScheduledTime ?? string.Empty,
                intervalValue = slot.IntervalValue,
                intervalUnit = slot.IntervalUnit,
                enabled = slot.Enabled,
                nextSendAt = slot.NextSendAt?.ToString("o"),
                nextLabel
            };
        }).ToList();
    }

    private void HandleGetBroadcastMessages()
    {
        SendToWeb("broadcast_status", _broadcastManager.BuildStatusPayload());
    }

    private void HandleSaveBroadcastMessages(JsonElement data)
    {
        var slots = new List<BroadcastMessageSlot>();
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("broadcastMessages", out JsonElement arr)
            && arr.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in arr.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                string mode = item.TryGetProperty("mode", out JsonElement modeEl)
                    ? modeEl.GetString() ?? "oneTime"
                    : "oneTime";
                string unit = item.TryGetProperty("intervalUnit", out JsonElement unitEl)
                    ? unitEl.GetString() ?? "hours"
                    : "hours";
                int interval = 1;
                if (item.TryGetProperty("intervalValue", out JsonElement iv))
                {
                    if (iv.ValueKind == JsonValueKind.Number && iv.TryGetInt32(out int n))
                        interval = n;
                    else if (iv.ValueKind == JsonValueKind.String && int.TryParse(iv.GetString(), out int parsed))
                        interval = parsed;
                }

                bool enabled = false;
                if (item.TryGetProperty("enabled", out JsonElement en))
                {
                    enabled = en.ValueKind switch
                    {
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        JsonValueKind.String => bool.TryParse(en.GetString(), out bool b) && b,
                        _ => false
                    };
                }

                slots.Add(new BroadcastMessageSlot
                {
                    Message = item.TryGetProperty("message", out JsonElement msg) ? msg.GetString() ?? "" : "",
                    Mode = mode,
                    ScheduledTime = item.TryGetProperty("scheduledTime", out JsonElement st) ? st.GetString() ?? "" : "",
                    IntervalValue = Math.Max(1, interval),
                    IntervalUnit = unit,
                    Enabled = enabled
                });
            }
        }

        _broadcastManager.UpdateSlots(slots);
        _config.BroadcastMessages = _broadcastManager.Slots.ToList();
        ConfigManager.Save(_config);
        SendToWeb("broadcast_status", _broadcastManager.BuildStatusPayload());
        SendToWeb("log", Ui("broadcast.saved"));
    }

    private async Task HandleSendBroadcastNowAsync(JsonElement data)
    {
        int index = -1;
        string text = "";

        if (data.ValueKind == JsonValueKind.Object)
        {
            if (data.TryGetProperty("index", out JsonElement indexEl)
                && indexEl.TryGetInt32(out int parsedIndex))
            {
                index = parsedIndex;
            }

            if (data.TryGetProperty("message", out JsonElement msgEl)
                && msgEl.ValueKind == JsonValueKind.String)
            {
                text = (msgEl.GetString() ?? "").Trim();
            }
        }

        if (index < 0 || index >= BroadcastManager.MaxSlots)
        {
            SendToWeb("broadcast_send_result", new
            {
                success = false,
                index,
                message = Ui("broadcast.invalidSlot")
            });
            return;
        }

        if (string.IsNullOrWhiteSpace(text)
            && index < _broadcastManager.Slots.Count)
        {
            text = (_broadcastManager.Slots[index].Message ?? "").Trim();
        }

        if (string.IsNullOrWhiteSpace(text))
        {
            SendToWeb("broadcast_send_result", new
            {
                success = false,
                index,
                message = Ui("broadcast.emptyMessage")
            });
            return;
        }

        try
        {
            if (!IsJavaServerOnline())
            {
                SendToWeb("broadcast_send_result", new
                {
                    success = false,
                    index,
                    message = Ui("broadcast.serverOffline")
                });
                return;
            }

            string command = BroadcastRconCommand.FormatOutgoingMessage(text);
            SendToWeb("log", Ui("broadcast.logSendNowCommand", index + 1, command));

            string response = await _rconManager.SendCommandAsync(
                _config.RconHost,
                _config.RconPort,
                _config.RconPassword,
                command);

            bool success = !string.IsNullOrWhiteSpace(response)
                && !response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase);

            // Intentional: do not MarkSent / alter schedule for manual sends.
            SendToWeb("broadcast_send_result", new
            {
                success,
                index,
                message = success
                    ? Ui("broadcast.sentNow", index + 1)
                    : (string.IsNullOrWhiteSpace(response) ? Ui("broadcast.rconFailed") : response)
            });
            SendToWeb("log", success
                ? Ui("broadcast.logSentNowUnchanged", index + 1)
                : Ui("broadcast.logSendNowFailed", index + 1, response));
        }
        catch (Exception ex)
        {
            SendToWeb("broadcast_send_result", new
            {
                success = false,
                index,
                message = ex.Message
            });
            SendToWeb("log", Ui("broadcast.logSendNowFailed", index + 1, ex.Message));
        }
    }

    private async Task HandleBroadcastDueAsync(int index, BroadcastMessageSlot slot)
    {
        lock (_broadcastInFlight)
        {
            if (!_broadcastInFlight.Add(index))
                return;
        }

        try
        {
            if (!await Task.Run(IsJavaServerOnline))
            {
                if (_broadcastManager.MarkFailed(index))
                    SendToWeb("log", Ui("broadcast.logSkippedOffline", index + 1));
                return;
            }

            string text = (slot.Message ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(text))
                return;

            string command = BroadcastRconCommand.FormatOutgoingMessage(text);

            string response = await _rconManager.SendCommandAsync(
                _config.RconHost,
                _config.RconPort,
                _config.RconPassword,
                command);

            bool success = !string.IsNullOrWhiteSpace(response)
                && !response.StartsWith("RCON error", StringComparison.OrdinalIgnoreCase);

            if (!success)
            {
                if (_broadcastManager.MarkFailed(index))
                    SendToWeb("log", Ui("broadcast.logFailedRcon", index + 1, response));
                return;
            }

            _broadcastManager.MarkSent(index);
            _config.BroadcastMessages = _broadcastManager.Slots.ToList();
            ConfigManager.Save(_config);
            SendToWeb("log", Ui("broadcast.logSent", index + 1));
            SendToWeb("broadcast_status", _broadcastManager.BuildStatusPayload());
        }
        catch (Exception ex)
        {
            if (_broadcastManager.MarkFailed(index))
                SendToWeb("log", Ui("broadcast.logFailed", index + 1, ex.Message));
        }
        finally
        {
            lock (_broadcastInFlight)
                _broadcastInFlight.Remove(index);
        }
    }

}
