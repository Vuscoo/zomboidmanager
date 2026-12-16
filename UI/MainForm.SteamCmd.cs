using System.Text.Json;

namespace ZomboidManager;

public partial class MainForm
{
    private bool _steamCmdDownloadInFlight;
    private CancellationTokenSource? _steamCmdInstallCts;
    private bool _closeAfterSteamCmdInstall;
    private string? _lastResolvedSteamCmdPath;
    private int _steamCmdInfoGeneration;

    /// <summary>
    /// Finds the configured or an auto-detected SteamCMD. The lookup probes every PATH entry and can stall
    /// on an unreachable network share, so it runs off the UI thread. The result is never written to config:
    /// the configured path stays the user's own choice even while it is temporarily unavailable.
    /// </summary>
    private async Task<string?> ResolveSteamCmdPathAsync()
    {
        string? configuredPath = _config.SteamCmdPath;
        string? serverPath = _config.ServerPath;
        string? resolved = await Task.Run(() => SteamCmdLocator.Resolve(configuredPath, serverPath));
        string? previous = _lastResolvedSteamCmdPath;
        _lastResolvedSteamCmdPath = resolved;

        // The mod list scans the resolved SteamCMD library; a list sent before this lookup may miss items.
        if (_modListGeneration > 0
            && !string.Equals(previous, resolved, StringComparison.OrdinalIgnoreCase))
        {
            _ = HandleGetModListAsync();
        }

        return resolved;
    }

    private async Task PushSteamCmdInfoAsync()
    {
        int generation = ++_steamCmdInfoGeneration;
        string? resolved;
        try
        {
            resolved = await ResolveSteamCmdPathAsync();
        }
        catch
        {
            return;
        }

        if (generation != _steamCmdInfoGeneration)
            return;

        SendToWeb("steamcmd_info", new
        {
            found = resolved is not null,
            effectivePath = resolved ?? string.Empty,
            // A detected copy, not the configured path: Settings offers to save it.
            usingFallback = resolved is not null
                && !string.Equals(resolved, _config.SteamCmdPath, StringComparison.OrdinalIgnoreCase)
        });
    }

    /// <summary>Saves the detected SteamCMD as the configured path, on the user's request only.</summary>
    private async Task HandleUseDetectedSteamCmdPathAsync()
    {
        if (_steamCmdDownloadInFlight)
            return;

        string? resolved = await ResolveSteamCmdPathAsync();
        if (resolved is null)
        {
            SendToWeb("log", Ui("steamcmd.notInstalled"));
            await PushSteamCmdInfoAsync();
            return;
        }

        string? previousPath = _config.SteamCmdPath;
        if (!string.Equals(resolved, previousPath, StringComparison.OrdinalIgnoreCase))
        {
            _config.SteamCmdPath = resolved;
            try
            {
                ConfigManager.SaveImmediately(_config);
            }
            catch (Exception ex)
            {
                _config.SteamCmdPath = previousPath;
                string error = Ui("settings.steamCmdPathSaveFailed", ex.Message);
                SendToWeb("steamcmd_path_saved", new { success = false, message = error });
                SendToWeb("log", error);
                // Re-renders the hint, which enables the button again.
                await PushSteamCmdInfoAsync();
                return;
            }
        }

        // Only this field: a full settings reload would discard other unsaved edits in the form.
        SendToWeb("steamcmd_path_saved", new { success = true, path = resolved });
        SendToWeb("toast_success", new { message = Ui("settings.steamCmdPathSaved", resolved) });
        SendToWeb("log", Ui("settings.steamCmdPathSaved", resolved));
        await PushSteamCmdInfoAsync();
    }

    private async Task HandleDownloadSteamCmdAsync(JsonElement data)
    {
        bool thenUpdate = ReadSteamCmdFlag(data, "thenUpdate");

        if (_steamCmdDownloadInFlight)
        {
            SendToWeb("steamcmd_download_status", new
            {
                active = true,
                success = false,
                message = Ui("steamcmd.downloadBusy")
            });
            return;
        }

        // A server update or Workshop download may be running the steamcmd.exe this install would touch.
        if (IsServerMaintenanceActive)
        {
            PushSteamCmdDownloadStatus(
                false,
                message: Ui("steamcmd.installBlocked"),
                success: false);
            return;
        }

        _steamCmdDownloadInFlight = true;
        using var cts = new CancellationTokenSource();
        _steamCmdInstallCts = cts;
        string? readyPath = null;
        try
        {
            // The lookup can stall on an unreachable PATH entry; show the status and Cancel right away.
            PushSteamCmdDownloadStatus(true, message: Ui("steamcmd.searching"));
            readyPath = await ResolveSteamCmdPathAsync();
            // The lookup itself ignores the token: a Cancel pressed meanwhile must not end as "installed".
            cts.Token.ThrowIfCancellationRequested();
            if (readyPath is null)
            {
                SteamCmdInstallResult result = await SteamCmdInstaller.InstallAsync(
                    SteamCmdLocator.ManagedDirectory,
                    progress => PushSteamCmdDownloadStatus(true, progress),
                    cts.Token);

                if (result.Success)
                {
                    readyPath = await ResolveSteamCmdPathAsync() ?? result.ExecutablePath;
                    SendToWeb("log", Ui("steamcmd.installed"));
                }
                else
                {
                    PushSteamCmdDownloadStatus(
                        false,
                        message: Ui("steamcmd.installFailed", result.Message),
                        success: false);
                }
            }

            if (readyPath is not null)
            {
                PushSteamCmdDownloadStatus(
                    false,
                    message: Ui("steamcmd.installed"),
                    success: true,
                    path: readyPath);
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            readyPath = null;
            PushSteamCmdDownloadStatus(
                false,
                message: Ui("steamcmd.installCancelled"),
                success: false);
            SendToWeb("log", Ui("steamcmd.installCancelled"));
        }
        catch (Exception ex)
        {
            readyPath = null;
            PushSteamCmdDownloadStatus(
                false,
                message: Ui("steamcmd.installFailed", ex.Message),
                success: false);
        }
        finally
        {
            _steamCmdInstallCts = null;
            _steamCmdDownloadInFlight = false;
        }

        if (_closeAfterSteamCmdInstall)
        {
            _closeAfterSteamCmdInstall = false;
            // Not _allowClose: the regular close checks, such as the running-server prompt, still apply.
            _exitRequested = true;
            BeginInvoke(Close);
            return;
        }

        _ = PushSteamCmdInfoAsync();
        if (readyPath is not null && thenUpdate)
            await HandleUpdateServerAsync();
    }

    private void HandleCancelSteamCmdDownload()
    {
        try
        {
            _steamCmdInstallCts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The install already finished.
        }
    }

    /// <summary>
    /// Stops an install while the form tears down. Cancelling alone is not enough here: the installer kills
    /// its processes in an await continuation on the UI thread, which does not run once the form has closed.
    /// </summary>
    private void StopSteamCmdInstallForShutdown()
    {
        if (!_steamCmdDownloadInFlight)
            return;

        HandleCancelSteamCmdDownload();
        SteamCmdInstaller.StopSteamCmdProcessesIn(SteamCmdLocator.ManagedDirectory);
    }

    private void PromptCancelSteamCmdInstallAndClose()
    {
        DialogResult answer = MessageBox.Show(
            this,
            Ui("close.steamCmdInstallCancelPrompt"),
            Ui("close.title"),
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,
            MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.Yes)
        {
            // A later "No" withdraws an earlier "Yes"; the install it cancelled stays cancelled.
            _closeAfterSteamCmdInstall = false;
            return;
        }

        if (!_steamCmdDownloadInFlight)
        {
            BeginInvoke(Close);
            return;
        }

        _closeAfterSteamCmdInstall = true;
        HandleCancelSteamCmdDownload();
    }

    private void PushSteamCmdDownloadStatus(
        bool active,
        SteamCmdInstallProgress? progress = null,
        string? message = null,
        bool success = false,
        string? path = null)
    {
        string text = message ?? string.Empty;
        if (text.Length == 0 && progress is not null)
        {
            text = progress.Phase switch
            {
                "download" => Ui("steamcmd.downloading", progress.Percent ?? 0),
                "extract" => Ui("steamcmd.extracting"),
                "bootstrap" => Ui("steamcmd.bootstrapping"),
                "selfupdate" => Ui("steamcmd.selfUpdate"),
                _ => string.Empty
            };
        }

        SendToWeb("steamcmd_download_status", new
        {
            active,
            success,
            percent = progress?.Percent,
            message = text,
            path = path ?? string.Empty
        });
    }

    private static bool ReadSteamCmdFlag(JsonElement data, string name)
    {
        if (data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty(name, out JsonElement value))
        {
            return false;
        }

        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => bool.TryParse(value.GetString(), out bool parsed) && parsed,
            _ => false
        };
    }
}
