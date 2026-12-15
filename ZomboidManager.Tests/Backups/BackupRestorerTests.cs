using System.IO.Compression;
using Microsoft.Data.Sqlite;

namespace ZomboidManager.Tests;

public sealed class BackupRestorerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "zm-restore-tests-" + Guid.NewGuid().ToString("N"));
    private string Data => Path.Combine(_root, "Zomboid");
    private string Backups => Path.Combine(_root, "Backups");

    public BackupRestorerTests()
    {
        Directory.CreateDirectory(Data);
        Directory.CreateDirectory(Backups);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void WriteLive(string relative, string content)
    {
        string path = Path.Combine(Data, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    private string ReadLive(string relative) => File.ReadAllText(Path.Combine(Data, relative));

    private string CreateZip(params (string Name, string Content)[] entries)
    {
        string path = Path.Combine(Backups, "backup.zip");
        using ZipArchive archive = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach ((string name, string content) in entries)
        {
            using var writer = new StreamWriter(archive.CreateEntry(name).Open());
            writer.Write(content);
        }

        return path;
    }

    private BackupRestoreResult Restore(
        string zip,
        Func<bool>? running = null,
        Action? swapStarting = null,
        CancellationToken token = default) =>
        BackupRestorer.Restore(zip, Data, Backups, running ?? (() => false), null, swapStarting, token);

    private void SeedLiveServer()
    {
        WriteLive(@"Server\servertest.ini", "live-ini");
        WriteLive(@"Server\other.ini", "other");
        WriteLive(@"Saves\Multiplayer\servertest\map.bin", "live-map");
        WriteLive(@"Saves\Multiplayer\servertest\newer.bin", "created after backup");
        WriteLive(@"Saves\Multiplayer\servertest\logs\a.txt", "log");
        WriteLive(@"Saves\Multiplayer\secondworld\map.bin", "second");
    }

    private string CreateServerZip() => CreateZip(
        ("Server/servertest.ini", "backup-ini"),
        ("Saves/Multiplayer/servertest/map.bin", "backup-map"),
        ("Saves/Multiplayer/servertest/chunks/1.bin", "chunk"),
        ("backup_info.json", "{}"));

    private void AssertLiveUntouched()
    {
        Assert.Equal("live-ini", ReadLive(@"Server\servertest.ini"));
        Assert.Equal("live-map", ReadLive(@"Saves\Multiplayer\servertest\map.bin"));
        Assert.Equal("created after backup", ReadLive(@"Saves\Multiplayer\servertest\newer.bin"));
        AssertNoStaging();
    }

    private void AssertNoStaging() =>
        Assert.Empty(Directory.GetDirectories(Data, BackupRestorer.StagingPrefix + "*"));

    [Fact]
    public void Restore_ReplacesTheWorldAndConfigButLeavesOtherServersAlone()
    {
        SeedLiveServer();

        BackupRestoreResult result = Restore(CreateServerZip());

        Assert.Equal(BackupRestoreStatus.Success, result.Status);
        Assert.Equal(3, result.FileCount);
        Assert.Equal("backup-ini", ReadLive(@"Server\servertest.ini"));
        Assert.Equal("backup-map", ReadLive(@"Saves\Multiplayer\servertest\map.bin"));
        Assert.Equal("chunk", ReadLive(@"Saves\Multiplayer\servertest\chunks\1.bin"));
        Assert.False(File.Exists(Path.Combine(Data, @"Saves\Multiplayer\servertest\newer.bin")));
        Assert.Equal("other", ReadLive(@"Server\other.ini"));
        Assert.Equal("second", ReadLive(@"Saves\Multiplayer\secondworld\map.bin"));
        AssertNoStaging();
    }

    [Fact]
    public void Restore_SafetyBackupBringsThePreviousStateBack()
    {
        SeedLiveServer();

        BackupRestoreResult first = Restore(CreateServerZip());
        Assert.Contains("_before-restore", first.SafetyBackupPath);

        BackupRestoreResult undo = Restore(first.SafetyBackupPath!);

        Assert.Equal(BackupRestoreStatus.Success, undo.Status);
        Assert.Equal("log", ReadLive(@"Saves\Multiplayer\servertest\logs\a.txt"));
        AssertLiveUntouched();
    }

    [Fact]
    public void Restore_WorksIntoAnEmptyDataFolderWithoutASafetyBackup()
    {
        BackupRestoreResult result = Restore(CreateServerZip());

        Assert.Equal(BackupRestoreStatus.Success, result.Status);
        Assert.Null(result.SafetyBackupPath);
        Assert.Equal("backup-map", ReadLive(@"Saves\Multiplayer\servertest\map.bin"));
    }

    [Fact]
    public void Restore_AcceptsTheDuplicateEntriesRealBackupsContain()
    {
        SeedLiveServer();
        string zip = CreateZip(
            ("Server/servertest_SandboxVars.lua", "vars"),
            ("Server/servertest_SandboxVars.lua", "vars"));

        Assert.Equal(BackupRestoreStatus.Success, Restore(zip).Status);
        Assert.Equal("vars", ReadLive(@"Server\servertest_SandboxVars.lua"));
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("Server/../../evil.txt")]
    [InlineData("Server/..\\..\\evil.txt")]
    [InlineData("C:/evil.txt")]
    [InlineData("/Server/evil.ini")]
    [InlineData("Saves/Multiplayer/../x/evil.txt")]
    [InlineData("Saves/Multiplayer/loose.txt")]
    [InlineData("Lua/evil.lua")]
    [InlineData("db/evil.exe")]
    [InlineData("db/sub/evil.db")]
    public void Restore_RejectsPathsABackupNeverContains(string entryName)
    {
        SeedLiveServer();
        string zip = CreateZip(("Server/servertest.ini", "backup-ini"), (entryName, "evil"));

        Assert.Equal(BackupRestoreStatus.InvalidBackup, Restore(zip).Status);
        Assert.Empty(Directory.GetFiles(_root, "evil*", SearchOption.AllDirectories));
        AssertLiveUntouched();
    }

    [Fact]
    public void Restore_RejectsAFileThatIsNoZip()
    {
        SeedLiveServer();
        string zip = Path.Combine(Backups, "broken.zip");
        File.WriteAllText(zip, "not a zip");

        Assert.Equal(BackupRestoreStatus.InvalidBackup, Restore(zip).Status);
        AssertLiveUntouched();
    }

    [Fact]
    public void Restore_RefusesWhileTheServerRuns()
    {
        SeedLiveServer();

        Assert.Equal(BackupRestoreStatus.ServerRunning, Restore(CreateServerZip(), () => true).Status);
        AssertLiveUntouched();
    }

    [Fact]
    public void Restore_RefusesWhenTheServerStartsWhileUnpacking()
    {
        SeedLiveServer();
        int checks = 0;

        BackupRestoreResult result = Restore(CreateServerZip(), () => ++checks > 1);

        Assert.Equal(BackupRestoreStatus.ServerRunning, result.Status);
        AssertLiveUntouched();
    }

    [Fact]
    public void Restore_CancelledBeforeTheSwapChangesNothing()
    {
        SeedLiveServer();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Equal(BackupRestoreStatus.Cancelled, Restore(CreateServerZip(), token: cts.Token).Status);
        AssertLiveUntouched();
    }

    [Fact]
    public void Restore_PutsEverythingBackWhenAFileIsLockedDuringTheSwap()
    {
        SeedLiveServer();
        FileStream? locked = null;
        try
        {
            BackupRestoreResult result = Restore(CreateServerZip(), swapStarting: () =>
                locked = new FileStream(
                    Path.Combine(Data, @"Saves\Multiplayer\servertest\map.bin"),
                    FileMode.Open,
                    FileAccess.Read,
                    FileShare.Read));

            Assert.Equal(BackupRestoreStatus.Failed, result.Status);
            Assert.True(File.Exists(result.SafetyBackupPath));
        }
        finally
        {
            locked?.Dispose();
        }

        AssertLiveUntouched();
    }

    private static SqliteConnection OpenDb(string path)
    {
        var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        return connection;
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private string ReadAccounts()
    {
        using SqliteConnection connection = OpenDb(Path.Combine(Data, "db", "servertest.db"));
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT group_concat(username) FROM whitelist";
        return command.ExecuteScalar()?.ToString() ?? "";
    }

    private string ZipEntries(List<BackupFileEntry> entries)
    {
        BackupResult result = BackupManager.WriteArchive(entries, Backups, Data, null, "", null, default);
        Assert.True(result.Success, result.Message);
        return result.Path!;
    }

    [Fact]
    public void AccountDatabase_IsBackedUpWhileOpenAndRestored()
    {
        Directory.CreateDirectory(Path.Combine(Data, "db"));
        string snapshots = Path.Combine(_root, "snapshots");
        string zip;
        using (SqliteConnection server = OpenDb(Path.Combine(Data, "db", "servertest.db")))
        {
            // WAL keeps fresh rows outside the .db file, so a plain file copy would miss alice.
            Execute(server, "PRAGMA journal_mode=WAL; CREATE TABLE whitelist(username TEXT); INSERT INTO whitelist VALUES('alice');");
            WriteLive(@"db\other.db", "another server");

            List<BackupFileEntry> entries = BackupManager.CollectAccountDatabases(Data, "servertest", snapshots);
            Assert.Equal("db/servertest.db", Assert.Single(entries).ZipPath);
            zip = ZipEntries(entries);
            Execute(server, "DELETE FROM whitelist; INSERT INTO whitelist VALUES('mallory');");
        }

        BackupRestoreResult result = Restore(zip);
        Assert.Equal(BackupRestoreStatus.Success, result.Status);
        Assert.Equal("alice", ReadAccounts());
        Assert.Equal("another server", ReadLive(@"db\other.db"));

        Assert.Equal(BackupRestoreStatus.Success, Restore(result.SafetyBackupPath!).Status);
        Assert.Equal("mallory", ReadAccounts());
    }

    [Fact]
    public void AccountDatabase_StaleSideFilesAreRemovedOnRestore()
    {
        WriteLive(@"db\servertest.db", "live");
        WriteLive(@"db\servertest.db-journal", "stale");

        Assert.Equal(BackupRestoreStatus.Success, Restore(CreateZip(("db/servertest.db", "backup"))).Status);

        Assert.Equal("backup", ReadLive(@"db\servertest.db"));
        Assert.False(File.Exists(Path.Combine(Data, @"db\servertest.db-journal")));
    }

    [Fact]
    public void AccountDatabase_FallsBackToARawCopyWhenSqliteCannotReadIt()
    {
        WriteLive(@"db\servertest.db", "this is not a SQLite database, but it is still worth keeping");

        List<BackupFileEntry> entries = BackupManager.CollectAccountDatabases(
            Data, "servertest", Path.Combine(_root, "snapshots"));

        Assert.Equal(Path.Combine(Data, "db", "servertest.db"), Assert.Single(entries).SourcePath);
    }

    [Fact]
    public void Restore_OlderBackupWithoutAccountsKeepsTheCurrentOnes()
    {
        SeedLiveServer();
        WriteLive(@"db\servertest.db", "accounts");

        Assert.Equal(BackupRestoreStatus.Success, Restore(CreateServerZip()).Status);
        Assert.Equal("accounts", ReadLive(@"db\servertest.db"));
    }

    [Fact]
    public void Restore_ReportsAMissingDataFolder()
    {
        BackupRestoreResult result = BackupRestorer.Restore(
            CreateServerZip(), Path.Combine(_root, "missing"), Backups, () => false);

        Assert.Equal(BackupRestoreStatus.DataFolderMissing, result.Status);
    }
}
