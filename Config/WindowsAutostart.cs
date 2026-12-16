using Microsoft.Win32;

namespace ZomboidManager;

/// <summary>
/// Per-user "start with Windows" entry. The registry is the only source of truth, so the
/// setting stays correct when the entry is removed outside the app.
/// </summary>
public static class WindowsAutostart
{
    public const string LaunchArgument = "--autostart";

    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "ZomboidManager";

    public static bool IsAutostartLaunch(IEnumerable<string> args) =>
        args.Any(arg => string.Equals(arg, LaunchArgument, StringComparison.OrdinalIgnoreCase));

    public static bool IsEnabled() => ReadCommand() is not null;

    public static void SetEnabled(bool enabled)
    {
        using RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
        if (enabled)
            key.SetValue(ValueName, BuildCommand(AppUpdater.ResolveRunningExePath()));
        else
            key.DeleteValue(ValueName, throwOnMissingValue: false);
    }

    /// <summary>Points the entry at this EXE when the registered one no longer exists, e.g. after moving the folder.</summary>
    public static void RepairMovedExe()
    {
        try
        {
            string? registered = ParseExePath(ReadCommand());
            if (registered is not null && !File.Exists(registered))
                SetEnabled(true);
        }
        catch
        {
            // Autostart is optional; never block the app start.
        }
    }

    internal static string BuildCommand(string exePath) => $"\"{exePath}\" {LaunchArgument}";

    internal static string? ParseExePath(string? command)
    {
        if (command is null || !command.StartsWith('"'))
            return null;

        int end = command.IndexOf('"', 1);
        return end > 1 ? command[1..end] : null;
    }

    private static string? ReadCommand()
    {
        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) as string;
        }
        catch
        {
            return null;
        }
    }
}
