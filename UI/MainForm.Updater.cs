using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ZomboidManager;

public partial class MainForm
{
    private async Task MaybePromptStartupUpdateAsync()
    {
        try
        {
            // Let the first paint / settings hydrate finish before any network work.
            await Task.Delay(1500);
            if (IsDisposed || _updateInProgress)
                return;

            AppUpdater.CheckResult check = await AppUpdater.CheckAsync(CurrentVersion);
            if (!check.UpdateAvailable || string.IsNullOrWhiteSpace(check.DownloadUrl))
                return;

            string tag = check.LatestTag ?? string.Empty;
            string normalized = AppUpdater.NormalizeVersion(tag);
            if (string.Equals(_startupUpdateDismissedVersion, normalized, StringComparison.OrdinalIgnoreCase))
                return;

            if (IsDisposed)
                return;

            bool accepted = false;
            void Ask()
            {
                if (IsDisposed)
                    return;
                if (!Visible)
                {
                    // Ask once the window is opened instead of popping up out of nowhere.
                    _startupUpdatePromptDeferred = true;
                    return;
                }

                string display = tag.StartsWith("v", StringComparison.OrdinalIgnoreCase)
                    ? tag
                    : "v" + normalized;
                DialogResult answer = MessageBox.Show(
                    this,
                    Ui("appUpdate.startupPrompt", display),
                    Ui("appUpdate.startupTitle"),
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button2);
                accepted = answer == DialogResult.Yes;
                if (!accepted)
                    _startupUpdateDismissedVersion = normalized;
            }

            if (InvokeRequired)
                Invoke(Ask);
            else
                Ask();

            if (accepted)
                await CheckForUpdatesAsync();
        }
        catch
        {
            // No internet / GitHub down / rate limit — never block or nag on startup.
        }
    }

    private async Task CheckForUpdatesAsync()
    {
        if (_updateInProgress)
        {
            SendToWeb("update_result", new
            {
                status = "busy",
                text = Ui("appUpdate.inProgress")
            });
            return;
        }

        _updateInProgress = true;
        try
        {
            SendToWeb("update_result", new
            {
                status = "checking",
                text = Ui("appUpdate.checking")
            });

            AppUpdater.CheckResult check = await AppUpdater.CheckAsync(CurrentVersion);

            if (!check.UpdateAvailable)
            {
                bool looksLikeError = check.Message.Contains("failed", StringComparison.OrdinalIgnoreCase)
                    || check.Message.Contains("Could not", StringComparison.OrdinalIgnoreCase)
                    || check.Message.Contains("No GitHub release", StringComparison.OrdinalIgnoreCase);
                SendToWeb("update_result", new
                {
                    status = looksLikeError ? "error" : "up_to_date",
                    text = check.Message
                });
                return;
            }

            if (string.IsNullOrWhiteSpace(check.DownloadUrl))
            {
                SendToWeb("update_result", new
                {
                    status = "error",
                    text = check.Message
                });
                return;
            }

            string tag = check.LatestTag ?? "new version";
            string tempExe = Path.Combine(
                Path.GetTempPath(),
                $"ZomboidManager-update-{AppUpdater.NormalizeVersion(tag)}-{Guid.NewGuid():N}.exe");

            SendToWeb("update_result", new
            {
                status = "downloading",
                progress = 0,
                text = Ui("appUpdate.downloading", tag)
            });

            await AppUpdater.DownloadAsync(check.DownloadUrl, tempExe, progress =>
            {
                SendToWeb("update_result", new
                {
                    status = "downloading",
                    progress,
                    text = Ui("appUpdate.downloadingProgress", tag, progress)
                });
            });

            SendToWeb("update_result", new
            {
                status = "applying",
                text = Ui("appUpdate.restarting", tag)
            });
            await Task.Delay(500);

            string targetExe = AppUpdater.ResolveRunningExePath();
            AppUpdater.ApplyExeAndRestart(tempExe, targetExe, Environment.ProcessId);

            // Give the detached updater a moment to spawn before we tear down.
            await Task.Delay(300);

            BeginInvoke(() =>
            {
                try
                {
                    _webView?.Dispose();
                }
                catch
                {
                    // ignore
                }

                _allowClose = true;
                Close();
                Application.Exit();
                Environment.Exit(0);
            });
        }
        catch (Exception ex)
        {
            SendToWeb("update_result", new
            {
                status = "error",
                text = Ui("appUpdate.failed", ex.Message)
            });
        }
        finally
        {
            _updateInProgress = false;
        }
    }

    private const string DiscordInviteUrl = "https://discord.gg/2YJTzATKGn";
    private const string DonateUrl = "https://linktr.ee/vusco";

    private void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            SendToWeb("update_result", new
            {
                text = Ui("appUpdate.couldNotOpenLink", ex.Message)
            });
        }
    }

}
