using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ZomboidManager.Tests.Stats;

public sealed class StatsHistoryStoreTests
{
    [Fact]
    public void ModUpdateRestart_RoundTripsModsAndBuildsWorkshopLinks()
    {
        string dir = Directory.CreateTempSubdirectory("zm-stats-").FullName;
        string db = Path.Combine(dir, "stats.db");
        try
        {
            using var store = new StatsHistoryStore(db);
            store.AddRestart(DateTime.UtcNow.AddMinutes(-5), RestartReasons.ModUpdate, new[]
            {
                new StatsRestartMod("3851705649", "Some Mod"),
                new StatsRestartMod("3614959302", "RV Military"),
                new StatsRestartMod("3851705649", "Duplicate")
            });

            StatsDashboard dash = store.QueryDashboard("24h", 2, 30);
            StatsRestartEvent restart = Assert.Single(dash.Restarts);
            Assert.Equal(RestartReasons.ModUpdate, restart.Reason);
            Assert.Collection(restart.Mods,
                mod =>
                {
                    Assert.Equal("3851705649", mod.WorkshopId);
                    Assert.Equal("Some Mod", mod.Name);
                },
                mod =>
                {
                    Assert.Equal("3614959302", mod.WorkshopId);
                    Assert.Equal("RV Military", mod.Name);
                });

            JsonElement payload = JsonSerializer.SerializeToElement(store.ToPayload(dash));
            JsonElement mods = payload.GetProperty("restarts")[0].GetProperty("mods");
            Assert.Equal(2, mods.GetArrayLength());
            Assert.Equal("Some Mod", mods[0].GetProperty("name").GetString());
            Assert.Equal(
                "https://steamcommunity.com/sharedfiles/filedetails/?id=3851705649",
                mods[0].GetProperty("steamUrl").GetString());
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void OlderHistoryDatabase_GetsTheModsColumnAndKeepsOldRestarts()
    {
        string dir = Directory.CreateTempSubdirectory("zm-stats-").FullName;
        string db = Path.Combine(dir, "stats.db");
        try
        {
            using (var conn = new SqliteConnection($"Data Source={db}"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText =
                    """
                    CREATE TABLE restarts (
                      id INTEGER PRIMARY KEY AUTOINCREMENT,
                      ts INTEGER NOT NULL,
                      reason TEXT NOT NULL
                    );
                    INSERT INTO restarts (ts, reason) VALUES ($ts, 'mod-update');
                    """;
                cmd.Parameters.AddWithValue("$ts", StatsHistoryStore.ToUnixMs(DateTime.UtcNow.AddMinutes(-10)));
                cmd.ExecuteNonQuery();
            }
            SqliteConnection.ClearAllPools();

            using (var store = new StatsHistoryStore(db))
            {
                StatsRestartEvent old = Assert.Single(store.QueryDashboard("24h", 2, 30).Restarts);
                Assert.Empty(old.Mods);

                store.AddRestart(DateTime.UtcNow.AddMinutes(-1), RestartReasons.ModUpdate, new[]
                {
                    new StatsRestartMod("42", "Fresh Mod")
                });
                List<StatsRestartEvent> restarts = store.QueryDashboard("24h", 2, 30).Restarts.ToList();
                Assert.Equal(2, restarts.Count);
                Assert.Equal("Fresh Mod", Assert.Single(restarts[0].Mods).Name);
                Assert.Empty(restarts[1].Mods);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void SessionLeftOpenByACrashEndsAtTheLastSample()
    {
        string dir = Directory.CreateTempSubdirectory("zm-stats-").FullName;
        string db = Path.Combine(dir, "stats.db");
        try
        {
            DateTime start = DateTime.UtcNow.AddHours(-10);
            using (var store = new StatsHistoryStore(db))
            {
                store.NoteOnline(start);
                store.AddSample(start.AddHours(1), 2, 10, 10, 1);
                // No NoteOffline: the manager was killed.
            }

            using (var store = new StatsHistoryStore(db))
            {
                StatsUptime uptime = store.QueryDashboard("24h", 2, 30).Uptime;
                Assert.Equal(1, uptime.ActualHours, 1);
                Assert.Equal(10, uptime.ExpectedHours, 1);
            }
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }
}
