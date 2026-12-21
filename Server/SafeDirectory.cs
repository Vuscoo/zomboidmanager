namespace ZomboidManager;

/// <summary>Best-effort directory deletion with brief retries for files temporarily held by scanners.</summary>
internal static class SafeDirectory
{
    public static bool TryDelete(string path, int attempts = 4)
    {
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
                return true;
            }
            catch (Exception ex) when (attempt < attempts && ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(150 * attempt);
            }
            catch
            {
                return false;
            }
        }
        return false;
    }
}
