using System.Diagnostics;
using System.Text;

namespace ZomboidManager.Tests.Updates;

public sealed class AppUpdaterTests
{
    [Fact]
    public void UpdateScriptReplacesTheExeInFolderWithSpecialCharacters()
    {
        string root = Path.Combine(Path.GetTempPath(), "zm-update-" + Guid.NewGuid().ToString("N"));
        string folder = Path.Combine(root, "Müller 100% Їжак & Co");
        Directory.CreateDirectory(folder);
        try
        {
            string source = Path.Combine(folder, "new.exe");
            string target = Path.Combine(folder, "app.exe");
            string log = Path.Combine(folder, "update.log");
            string script = Path.Combine(root, "update.cmd");
            File.Copy(Path.Combine(Environment.SystemDirectory, "whoami.exe"), source);
            File.WriteAllText(target, "old");
            File.WriteAllText(
                script,
                AppUpdater.BuildUpdateScript(log, source, target, int.MaxValue),
                new UTF8Encoding(false));

            using Process process = Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c \"{script}\"",
                UseShellExecute = false,
                CreateNoWindow = true
            })!;
            Assert.True(process.WaitForExit(30_000));

            Assert.Contains("copy_ok", File.ReadAllText(log));
            Assert.True(new FileInfo(target).Length > 1000);
            Assert.False(File.Exists(source));
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* the started copy may still be closing */ }
        }
    }
}
