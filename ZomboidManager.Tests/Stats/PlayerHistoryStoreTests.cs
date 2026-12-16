namespace ZomboidManager.Tests;

public class PlayerHistoryStoreTests : IDisposable
{
    private const string SteamId = "76561198000000001";
    private static readonly DateTime Now = new(2026, 12, 1, 18, 0, 0, DateTimeKind.Utc);

    private readonly string _root = Path.Combine(
        Path.GetTempPath(),
        "zm-player-history-tests",
        Guid.NewGuid().ToString("N"));

    private string DbPath => Path.Combine(_root, "player_history.db");

    private PlayerHistoryStore Open() => new(DbPath);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void Sessions_GrowWhileOnline_AndStartAnewAfterAGap()
    {
        using PlayerHistoryStore store = Open();
        store.RecordOnline(["Anna"], Now);
        store.RecordOnline(["anna", "Ben"], Now.AddMinutes(2));
        store.RecordOnline(["Anna"], Now.AddMinutes(4));
        store.RecordOnline(["Anna"], Now.AddMinutes(60));
        store.RecordOnline(["Anna"], Now.AddMinutes(61));

        PlayerHistoryEntry anna = store.GetPlayers()[0];
        Assert.Equal("Anna", anna.Name, ignoreCase: true);
        Assert.Equal(2, anna.SessionCount);
        Assert.Equal(TimeSpan.FromMinutes(5), anna.Playtime);
        Assert.Equal(Now, anna.FirstSeenUtc);
        Assert.Equal(Now.AddMinutes(61), anna.LastSeenUtc);
        Assert.Equal(2, store.GetPlayers().Count);
        Assert.Equal(
            [
                new PlayerSession(Now.AddMinutes(60), Now.AddMinutes(61)),
                new PlayerSession(Now, Now.AddMinutes(4))
            ],
            store.GetSessions("ANNA"));
    }

    [Fact]
    public void DifferentSpellings_AreOnePlayer_AndDoNotCountPlaytimeTwice()
    {
        using PlayerHistoryStore store = Open();
        store.RecordOnline(["Anna"], Now);
        store.RecordOnline(["Anna"], Now.AddMinutes(2));
        store.SaveNote("ANNA", "Builder");
        store.AddPunishment(PunishmentKinds.Kick, "anna", "", "", Now);

        PlayerHistoryEntry anna = Assert.Single(store.GetPlayers());
        Assert.Equal(TimeSpan.FromMinutes(2), anna.Playtime);
        Assert.Equal("Builder", anna.Note);
    }

    [Fact]
    public void Note_IsKeptForUnseenPlayers_AndAnEmptyOneIsDeleted()
    {
        using (PlayerHistoryStore store = Open())
            store.SaveNote(" Carol ", "Nice");

        using PlayerHistoryStore reopened = Open();
        PlayerHistoryEntry carol = Assert.Single(reopened.GetPlayers());
        Assert.Equal(("Carol", "Nice", (DateTime?)null), (carol.Name, carol.Note, carol.LastSeenUtc));
        reopened.SaveNote("carol", " ");
        Assert.Empty(reopened.GetPlayers());
    }

    [Fact]
    public void TemporaryBan_IsDueOnlyAfterItsEnd_AndOnlyOnce()
    {
        using PlayerHistoryStore store = Open();
        store.AddPunishment(PunishmentKinds.Ban, "Anna", "", "Griefing", Now, Now.AddHours(1));
        store.AddPunishment(PunishmentKinds.Ban, "Ben", "", "", Now);

        Assert.Empty(store.GetExpiredBans(Now.AddMinutes(59)));
        Assert.Equal("Anna", Assert.Single(store.GetExpiredBans(Now.AddHours(1))).Player);
        store.EndBans(PunishmentKinds.Ban, "anna", Now.AddHours(1));
        Assert.Empty(store.GetExpiredBans(Now.AddHours(2)));
        Assert.Equal(Now.AddHours(1), store.GetPunishments().Single(p => p.Player == "Anna").EndedUtc);
        Assert.Null(store.GetPunishments().Single(p => p.Player == "Ben").EndedUtc);
    }

    [Fact]
    public void PermanentBan_ReplacesATemporaryOne()
    {
        using PlayerHistoryStore store = Open();
        store.AddPunishment(PunishmentKinds.Ban, "Anna", SteamId, "", Now, Now.AddHours(1));
        store.AddPunishment(PunishmentKinds.BanSteamId, "Anna", SteamId, "", Now, Now.AddHours(1));
        store.AddPunishment(PunishmentKinds.Ban, "Anna", SteamId, "Again", Now.AddMinutes(5));

        Assert.Empty(store.GetExpiredBans(Now.AddDays(1)));
        Assert.Equal(2, store.GetPunishments().Count(p => p.EndedUtc is null));
    }

    [Fact]
    public void OneUnban_LeavesTheOtherKindOfBanOpen()
    {
        using PlayerHistoryStore store = Open();
        store.AddPunishment(PunishmentKinds.Ban, "Anna", SteamId, "", Now);
        store.AddPunishment(PunishmentKinds.BanSteamId, "Anna", SteamId, "", Now);
        store.EndBans(PunishmentKinds.BanSteamId, SteamId, Now.AddMinutes(1));

        Assert.Equal(PunishmentKinds.Ban, Assert.Single(store.GetPunishments(), p => p.EndedUtc is null).Kind);
    }

    [Fact]
    public void DamagedFile_IsPutAside()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(DbPath, new string('x', 4096));

        using PlayerHistoryStore store = Open();
        store.RecordOnline(["Anna"], Now);

        Assert.Single(store.GetPlayers());
        Assert.True(File.Exists(DbPath + ".broken"));
    }
}
