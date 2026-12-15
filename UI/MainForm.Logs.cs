using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private void HandleListLogs()
    {
        try
        {
            List<LogFileInfo> logs = LogViewer.ListImportantLogs(_config);
            string? resolvedDataPath = ServerDataPathResolver.ResolveConfigured(_config).DataPath;
            SendToWeb("log_list", new
            {
                success = true,
                zomboidLogsPath = string.IsNullOrWhiteSpace(resolvedDataPath)
                    ? ""
                    : Path.Combine(resolvedDataPath, "Logs"),
                serverLogsPath = string.IsNullOrWhiteSpace(_config.ServerPath)
                    ? ""
                    : Path.Combine(_config.ServerPath, "logs"),
                files = logs.Select(l => new
                {
                    path = l.Path,
                    name = l.Name,
                    source = l.Source,
                    sizeBytes = l.SizeBytes,
                    sizeLabel = FormatSize(l.SizeBytes),
                    lastWrite = l.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss")
                })
            });
        }
        catch (Exception ex)
        {
            SendToWeb("log_list", new { success = false, message = ex.Message, files = Array.Empty<object>() });
        }
    }

    private void ClearLogAnalyzeSession()
    {
        try
        {
            _logAnalyzeCts?.Cancel();
        }
        catch
        {
            // ignore
        }

        lock (_logAnalyzeLock)
            _logSession = null;
    }

    private void HandleReadLog(JsonElement data)
    {
        string path = "";
        if (data.ValueKind == JsonValueKind.Object
            && data.TryGetProperty("path", out JsonElement p)
            && p.ValueKind == JsonValueKind.String)
        {
            path = p.GetString() ?? "";
        }

        (bool success, string message, string content, bool truncated) = LogViewer.ReadLogTail(path, _config);
        SendToWeb("log_content", new
        {
            success,
            message,
            path,
            content,
            truncated
        });
    }

    private void HandleAnalyzeLog(JsonElement data)
    {
        string path = ReadJsonString(data, "path");
        _logAnalyzeCts?.Cancel();
        var cts = new CancellationTokenSource();
        _logAnalyzeCts = cts;
        CancellationToken token = cts.Token;
        List<ConfiguredModRef> mods = GetConfiguredModRefs();

        SendToWeb("log_analyze_progress", new { path, percent = 0, status = "loading" });

        _ = Task.Run(() =>
        {
            try
            {
                LogAnalyzeSession session = LogAnalyzeSession.Load(
                    path,
                    _config,
                    mods,
                    token,
                    pct => SendToWeb("log_analyze_progress", new { path, percent = pct, status = "loading" }));

                if (token.IsCancellationRequested)
                    return;

                lock (_logAnalyzeLock)
                {
                    if (token.IsCancellationRequested)
                        return;
                    _logSession = session;
                }
                SendToWeb("log_analyze_ready", session.Meta());
            }
            catch (OperationCanceledException)
            {
                // superseded by another analyze
            }
            catch (Exception ex)
            {
                if (token.IsCancellationRequested)
                    return;
                SendToWeb("log_analyze_ready", new
                {
                    success = false,
                    path,
                    message = ex.Message
                });
            }
        }, token);
    }

    private void HandleQueryLogEntries(JsonElement data)
    {
        LogAnalyzeSession? session;
        lock (_logAnalyzeLock)
            session = _logSession;
        if (session is null)
        {
            SendToWeb("log_entries", new { success = false, message = Ui("logs.noLogLoaded"), rows = Array.Empty<object>(), total = 0 });
            return;
        }

        try
        {
            string level = ReadJsonString(data, "level");
            string category = ReadJsonString(data, "category");
            string search = ReadJsonString(data, "search");
            string sortBy = ReadJsonString(data, "sortBy", "timestamp");
            string sortDir = ReadJsonString(data, "sortDir", "asc");
            int offset = ReadJsonInt(data, "offset", 0);
            int limit = ReadJsonInt(data, "limit", 150);
            object page = session.Query(level, category, search, sortBy, sortDir, offset, limit);
            SendToWeb("log_entries", new
            {
                success = true,
                path = session.FilePath,
                level,
                category,
                search,
                sortBy,
                sortDir,
                page
            });
        }
        catch (Exception ex)
        {
            SendToWeb("log_entries", new { success = false, message = ex.Message, rows = Array.Empty<object>(), total = 0 });
        }
    }

    private void HandleGetLogContext(JsonElement data)
    {
        LogAnalyzeSession? session;
        lock (_logAnalyzeLock)
            session = _logSession;
        if (session is null)
        {
            SendToWeb("log_context", new { success = false, message = Ui("logs.noLogLoaded") });
            return;
        }

        int index = ReadJsonInt(data, "index", -1);
        SendToWeb("log_context", session.GetContext(index));
    }

    private void HandleGetLogSystemInfo()
    {
        LogAnalyzeSession? session;
        lock (_logAnalyzeLock)
            session = _logSession;
        if (session is null)
        {
            SendToWeb("log_system_info", new { success = false, message = Ui("logs.noLogLoaded"), specs = Array.Empty<object>() });
            return;
        }

        SendToWeb("log_system_info", session.GetSystemInfo());
    }

    private void HandleGetLogModInfo()
    {
        LogAnalyzeSession? session;
        lock (_logAnalyzeLock)
            session = _logSession;
        if (session is null)
        {
            SendToWeb("log_mod_info", new { success = false, message = Ui("logs.noLogLoaded"), mods = Array.Empty<object>(), overrides = Array.Empty<object>() });
            return;
        }

        SendToWeb("log_mod_info", session.GetModInfo());
    }

    private void BrowseLogFile()
    {
        BeginInvoke(new Action(() =>
        {
            try
            {
                Activate();
                BringToFront();

                using var dialog = new OpenFileDialog
                {
                    Title = Ui("dialog.logFile"),
                    Filter = $"{Ui("dialog.logFiles")} (*.txt;*.log)|*.txt;*.log|{Ui("dialog.allFiles")} (*.*)|*.*",
                    CheckFileExists = true,
                    Multiselect = false
                };

                string initial = "";
                string? resolvedDataPath = ServerDataPathResolver.ResolveConfigured(_config).DataPath;
                if (!string.IsNullOrWhiteSpace(resolvedDataPath))
                {
                    string logs = Path.Combine(resolvedDataPath, "Logs");
                    initial = Directory.Exists(logs) ? logs : resolvedDataPath;
                }
                else if (!string.IsNullOrWhiteSpace(_config.ServerPath))
                {
                    string logs = Path.Combine(_config.ServerPath, "logs");
                    initial = Directory.Exists(logs) ? logs : _config.ServerPath;
                }

                if (!string.IsNullOrWhiteSpace(initial) && Directory.Exists(initial))
                    dialog.InitialDirectory = initial;

                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;

                string full = Path.GetFullPath(dialog.FileName);
                if (!LogViewer.IsAllowedLogPath(full, _config))
                {
                    SendToWeb("log_analyze_ready", new
                    {
                        success = false,
                        path = full,
                        message = Ui("logs.pathOutside")
                    });
                    return;
                }

                SendToWeb("log_file_selected", new { path = full, name = Path.GetFileName(full) });
                HandleAnalyzeLog(JsonSerializer.SerializeToElement(new { path = full }));
            }
            catch (Exception ex)
            {
                SendToWeb("log_analyze_ready", new { success = false, message = ex.Message });
            }
        }));
    }

}
