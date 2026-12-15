namespace ZomboidManager.Tests;

public class ServerLogEvidenceReaderTests
{
    private static readonly DateTime WatchStart = DateTime.UtcNow.AddMinutes(-5);

    private static string CreateRoot(out string logsDirectory)
    {
        string root = Path.Combine(
            Path.GetTempPath(),
            "zomboidmanager-tests",
            Guid.NewGuid().ToString("N"));
        logsDirectory = Path.Combine(root, "Logs");
        Directory.CreateDirectory(logsDirectory);
        return root;
    }

    private static string CreateServerLog(string logsDirectory, string name = "2026-12-02_16-52_DebugLog-server.txt")
    {
        string path = Path.Combine(logsDirectory, name);
        File.WriteAllText(path, "booting...\n");
        return path;
    }

    [Fact]
    public void Scan_IgnoresMarkerThatExistedBeforeWatch()
    {
        string root = CreateRoot(out string logs);
        string log = CreateServerLog(logs);
        File.AppendAllText(log, "*** SERVER STARTED ****\n");
        File.SetCreationTimeUtc(log, WatchStart.AddHours(-2));

        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });

        ServerLogScanResult first = reader.Scan(new[] { root }, WatchStart);

        Assert.False(first.Found);
        Assert.Contains(first.CheckedFiles, path =>
            string.Equals(path, log, StringComparison.OrdinalIgnoreCase));

        File.AppendAllText(log, "new session line\n*** SERVER STARTED ****\n");

        ServerLogScanResult second = reader.Scan(new[] { root }, WatchStart);

        Assert.True(second.Found);
        Assert.Equal(log, second.FilePath);
    }

    [Fact]
    public void Scan_FindsMarkerInNewSessionFile()
    {
        string root = CreateRoot(out string logs);
        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });

        string log = CreateServerLog(logs);
        File.AppendAllText(log, "*** SERVER STARTED ****\n");

        ServerLogScanResult result = reader.Scan(new[] { root }, WatchStart);

        Assert.True(result.Found);
        Assert.Equal(log, result.FilePath);
    }

    [Fact]
    public void Scan_FindsMarkerInRootDiscoveredAfterWatchStarted()
    {
        string firstRoot = CreateRoot(out _);
        string lateRoot = CreateRoot(out string lateLogs);
        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { firstRoot });

        string log = CreateServerLog(lateLogs);
        File.AppendAllText(log, "*** SERVER STARTED ****\n");

        ServerLogScanResult result = reader.Scan(
            new[] { firstRoot, lateRoot },
            WatchStart);

        Assert.True(result.Found);
        Assert.Equal(log, result.FilePath);
    }

    [Fact]
    public void Scan_ReReadsFileAfterTruncation()
    {
        string root = CreateRoot(out string logs);
        string log = CreateServerLog(logs);
        File.AppendAllText(log, new string('x', 4096));

        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });
        reader.Scan(new[] { root }, WatchStart);

        File.WriteAllText(log, "rotated\n*** SERVER STARTED ****\n");

        ServerLogScanResult result = reader.Scan(new[] { root }, WatchStart);

        Assert.True(result.Found);
    }

    [Fact]
    public void Scan_DoesNotRereadHistoricalShortFileOnBenignAppend()
    {
        string root = CreateRoot(out string logs);
        string log = CreateServerLog(logs);
        File.AppendAllText(log, "*** SERVER STARTED ****\n");
        File.SetCreationTimeUtc(log, WatchStart.AddHours(-2));

        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });
        File.AppendAllText(log, "ordinary line without marker\n");

        ServerLogScanResult result = reader.Scan(new[] { root }, WatchStart);

        Assert.False(result.Found);
    }

    [Fact]
    public void ResetForSession_ReadsCurrentFileAndSkipsHistoricalFile()
    {
        string root = CreateRoot(out string logs);
        string oldLog = Path.Combine(logs, "a_old_DebugLog-server.txt");
        File.WriteAllText(oldLog, "*** SERVER STARTED ****\n");
        File.SetCreationTimeUtc(oldLog, WatchStart.AddHours(-2));

        string currentLog = Path.Combine(logs, "current_DebugLog-server.txt");
        File.WriteAllText(currentLog, "*** SERVER STARTED ****\n");
        File.SetCreationTimeUtc(currentLog, WatchStart.AddSeconds(1));

        var reader = new ServerLogEvidenceReader();
        reader.ResetForSession(new[] { root }, WatchStart);
        ServerLogScanResult result = reader.Scan(new[] { root }, WatchStart);

        Assert.True(result.Found);
        Assert.Equal(currentLog, result.FilePath);
    }

    [Fact]
    public void Scan_DetectsRewriteThatKeepsThePrefix()
    {
        string root = CreateRoot(out string logs);
        string log = Path.Combine(logs, "2026-12-02_16-52_DebugLog-server.txt");
        File.WriteAllText(log, new string('H', 265));

        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });
        reader.Scan(new[] { root }, WatchStart);

        File.WriteAllText(
            log,
            new string('H', 256) + "\n*** SERVER STARTED ****\n" + new string('y', 100));

        ServerLogScanResult result = reader.Scan(new[] { root }, WatchStart);

        Assert.True(result.Found);
    }

    [Fact]
    public void Scan_FindsMarkerInLastLineWithoutNewline()
    {
        string root = CreateRoot(out string logs);
        string log = CreateServerLog(logs);

        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });
        File.AppendAllText(log, "*** SERVER STARTED ****");

        ServerLogScanResult result = reader.Scan(new[] { root }, WatchStart);

        Assert.True(result.Found);
    }

    [Fact]
    public void Scan_FindsMarkerInDatedSubfolder()
    {
        string root = CreateRoot(out string logs);
        string dated = Path.Combine(logs, "logs_2026-12-02");
        Directory.CreateDirectory(dated);
        string log = Path.Combine(dated, "2026-12-02_16-52_DebugLog-server.txt");

        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });
        File.WriteAllText(log, "*** SERVER STARTED ****\n");
        ServerLogScanResult result = reader.Scan(new[] { root }, WatchStart);

        Assert.True(result.Found);
        Assert.Equal(log, result.FilePath);
    }

    [Fact]
    public void Scan_FindsMarkerSplitAcrossScans()
    {
        string root = CreateRoot(out string logs);
        string log = CreateServerLog(logs);

        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });

        File.AppendAllText(log, "*** SERVER STAR");
        ServerLogScanResult first = reader.Scan(new[] { root }, WatchStart);
        Assert.False(first.Found);

        File.AppendAllText(log, "TED ****\n");
        ServerLogScanResult second = reader.Scan(new[] { root }, WatchStart);

        Assert.True(second.Found);
    }

    [Fact]
    public void Scan_DetectsRewriteThatGrowsLargerThanOldOffset()
    {
        string root = CreateRoot(out string logs);
        string log = CreateServerLog(logs);
        File.AppendAllText(log, new string('x', 4096));

        var reader = new ServerLogEvidenceReader();
        reader.Reset(new[] { root });
        reader.Scan(new[] { root }, WatchStart);

        File.WriteAllText(log, "*** SERVER STARTED ****\n" + new string('y', 8192));

        ServerLogScanResult result = reader.Scan(new[] { root }, WatchStart);

        Assert.True(result.Found);
    }

    [Fact]
    public void Scan_DoesNotThrowWhenRootIsMissing()
    {
        var reader = new ServerLogEvidenceReader();
        string missing = Path.Combine(Path.GetTempPath(), "zomboidmanager-tests", Guid.NewGuid().ToString("N"));

        reader.Reset(new[] { missing });
        ServerLogScanResult result = reader.Scan(new[] { missing }, WatchStart);

        Assert.False(result.Found);
    }
}
