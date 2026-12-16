namespace ZomboidManager.Tests;

public class LogViewerTests : IDisposable
{
    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "zm-log-viewer-tests",
        Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void ServerConsoleInTheDataFolder_IsReadWhileTheServerStillWritesToIt()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Server"));
        File.WriteAllText(Path.Combine(_root, "Server", "servertest.ini"), "PublicName=Test");
        string log = Path.Combine(_root, "server-console.txt");
        File.WriteAllText(log, "Boom");
        var config = new AppConfig { ZomboidDataPath = _root };

        using var writer = new FileStream(log, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
        Assert.Contains(LogViewer.ListImportantLogs(config), file => file.Path == log);
        Assert.Equal((true, "OK", "Boom", false), LogViewer.ReadLogTail(log, config));

        string foreign = Path.Combine(_root, "server.txt");
        File.WriteAllText(foreign, "secret");
        Assert.False(LogViewer.ReadLogTail(foreign, config).success);
    }
}
