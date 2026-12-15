namespace ZomboidManager;

/// <summary>
/// Persistent application error log. Used for unhandled exceptions and for managed
/// console exits that fail before Java can produce its own server log.
/// </summary>
public static class AppLog
{
    private const long MaxBytes = 5 * 1024 * 1024;
    private static readonly object Sync = new();

    public static void Write(string message, string? directory = null)
    {
        try
        {
            System.Diagnostics.Debug.WriteLine(message);
            string target = string.IsNullOrWhiteSpace(directory)
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ZomboidManager")
                : directory!;

            Directory.CreateDirectory(target);
            string path = Path.Combine(target, "error.log");
            lock (Sync)
            {
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                    File.Move(path, Path.Combine(target, "error.old.log"), overwrite: true);
                File.AppendAllText(
                    path,
                    $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // logging must never break the application
        }
    }
}
