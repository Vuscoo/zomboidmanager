using System.IO.Compression;
using System.Text.Json;

namespace ZomboidManager.Tests;

public sealed class BackupRetentionTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zm-retention-tests-" + Guid.NewGuid().ToString("N"));

    public BackupRetentionTests() => Directory.CreateDirectory(_root);

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Create(string name, string server = "servertest")
    {
        string path = Path.Combine(_root, name);
        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create);
        using Stream stream = archive.CreateEntry("backup_info.json").Open();
        JsonSerializer.Serialize(stream, new
        {
            zomboidDataPath = @"C:\Zomboid",
            lastIniFilePath = $@"C:\Zomboid\Server\{server}.ini"
        });
        return path;
    }

    private string[] Remaining() =>
        Directory.GetFiles(_root).Select(path => Path.GetFileName(path)!).Order(StringComparer.Ordinal).ToArray();

    [Fact]
    public void Prune_KeepsTheNewestAndDeletesTheOldest()
    {
        Create("2026-12-01_03-00-00.zip");
        Create("2026-12-02_03-00-00.zip");
        Create("2026-12-03_03-00-00.zip");
        string newest = Create("2026-12-04_03-00-00.zip");

        BackupRetentionResult result = BackupRetention.Prune(newest, 2);

        Assert.Equal(["2026-12-02_03-00-00.zip", "2026-12-01_03-00-00.zip"], result.Deleted);
        Assert.Equal(["2026-12-03_03-00-00.zip", "2026-12-04_03-00-00.zip"], Remaining());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3)]
    public void Prune_DeletesNothingWhenOffOrBelowTheLimit(int keep)
    {
        Create("2026-12-01_03-00-00.zip");
        string newest = Create("2026-12-02_03-00-00.zip");

        Assert.Empty(BackupRetention.Prune(newest, keep).Deleted);
        Assert.Equal(2, Remaining().Length);
    }

    [Fact]
    public void Prune_NeverTouchesOtherFiles()
    {
        Create("2026-01-01_03-00-00_before-restore.zip");
        Create("before big mod update.zip");
        Create("2026-01-02_03-00-00.zip", server: "otherserver");
        File.WriteAllText(Path.Combine(_root, "2026-01-03_03-00-00.zip"), "damaged");
        Directory.CreateDirectory(Path.Combine(_root, "2026-01-04_03-00-00"));
        Create("2026-12-01_03-00-00.zip");
        string newest = Create("2026-12-02_03-00-00.zip");

        BackupRetentionResult result = BackupRetention.Prune(newest, 1);

        Assert.Equal(["2026-12-01_03-00-00.zip"], result.Deleted);
        Assert.Equal(5, Remaining().Length);
        Assert.True(Directory.Exists(Path.Combine(_root, "2026-01-04_03-00-00")));
    }

    [Fact]
    public void Prune_NeverDeletesTheNewBackupEvenIfTheClockWentBack()
    {
        Create("2026-12-05_03-00-00.zip");
        string created = Create("2026-12-01_03-00-00.zip");

        BackupRetention.Prune(created, 1);

        Assert.Equal(["2026-12-01_03-00-00.zip"], Remaining());
    }

    [Fact]
    public void Prune_OrdersCopiesFromTheSameSecond()
    {
        Create("2026-12-01_03-00-00.zip");
        Create("2026-12-01_03-00-00_2.zip");
        Create("2026-12-01_03-00-00_10.zip");
        string newest = Create("2026-12-02_03-00-00.zip");

        BackupRetention.Prune(newest, 2);

        Assert.Equal(["2026-12-01_03-00-00_10.zip", "2026-12-02_03-00-00.zip"], Remaining());
    }

    [Fact]
    public void Prune_ReportsALockedBackupAndContinues()
    {
        string locked = Create("2026-12-02_03-00-00.zip");
        Create("2026-12-01_03-00-00.zip");
        string newest = Create("2026-12-03_03-00-00.zip");

        using FileStream handle = new(locked, FileMode.Open, FileAccess.Read, FileShare.Read);
        BackupRetentionResult result = BackupRetention.Prune(newest, 1);

        Assert.Equal(["2026-12-02_03-00-00.zip"], result.Failed);
        Assert.Equal(["2026-12-01_03-00-00.zip"], result.Deleted);
    }
}
