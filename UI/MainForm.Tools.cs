using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private async Task RunAdminCommandsSelfTestAsync()
    {
        string outPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZomboidManager",
            "admin_commands_selftest.json");

        try
        {
            await Task.Delay(1200);
            await _webView.CoreWebView2.ExecuteScriptAsync(
                "window.__adminSelfTestResult=null;window.runAdminCommandsSelfTest().then(function(r){window.__adminSelfTestResult=r;});");

            string? resultJson = null;
            for (int i = 0; i < 60; i++)
            {
                await Task.Delay(200);
                string raw = await _webView.CoreWebView2.ExecuteScriptAsync("window.__adminSelfTestResult");
                if (string.IsNullOrWhiteSpace(raw) || raw == "null")
                    continue;

                // Objects come back as JSON; strings are JSON-encoded with quotes.
                if (raw.StartsWith('{') || raw.StartsWith('['))
                    resultJson = raw;
                else
                    resultJson = JsonSerializer.Deserialize<string>(raw) ?? raw;
                break;
            }

            if (string.IsNullOrWhiteSpace(resultJson))
            {
                File.WriteAllText(outPath, """{"ok":false,"error":"no self-test result"}""");
            }
            else
            {
                File.WriteAllText(outPath, resultJson);
            }
        }
        catch (Exception ex)
        {
            File.WriteAllText(outPath, JsonSerializer.Serialize(new { ok = false, error = ex.Message }));
        }
        finally
        {
            BeginInvoke(() =>
            {
                try { Close(); }
                catch { /* ignore */ }
            });
        }
    }

    private void HandleGetAdminCommands()
    {
        try
        {
            string? json = TryReadAdminCommandsJson();
            if (string.IsNullOrWhiteSpace(json))
            {
                SendToWeb("admin_commands_data", new
                {
                    success = false,
                    message = Ui("logs.adminCommandsMissing")
                });
                return;
            }

            using JsonDocument doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("commands", out JsonElement commands)
                || commands.ValueKind != JsonValueKind.Array)
            {
                SendToWeb("admin_commands_data", new
                {
                    success = false,
                    message = Ui("logs.adminCommandsInvalid")
                });
                return;
            }

            // Pass the raw document so the frontend keeps the original schema.
            SendToWeb("admin_commands_data", new
            {
                success = true,
                json
            });
        }
        catch (Exception ex)
        {
            SendToWeb("admin_commands_data", new { success = false, message = ex.Message });
        }
    }

    private string? TryReadAdminCommandsJson()
    {
        string contentRoot = ResolveContentRoot();
        string diskPath = Path.Combine(contentRoot, "wwwroot", "data", "admin_commands.json");
        if (File.Exists(diskPath))
            return File.ReadAllText(diskPath);

        Assembly assembly = Assembly.GetExecutingAssembly();
        const string resourceName = "ui/wwwroot/data/admin_commands.json";
        using Stream? stream = assembly.GetManifestResourceStream(resourceName);
        if (stream is null)
            return null;

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

}
