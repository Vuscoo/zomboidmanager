using System.IO.Compression;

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

    [Fact]
    public void Restore_ReportsAMissingDataFolder()
    {
        BackupRestoreResult result = BackupRestorer.Restore(
            CreateServerZip(), Path.Combine(_root, "missing"), Backups, () => false);

        Assert.Equal(BackupRestoreStatus.DataFolderMissing, result.Status);
    }
}
