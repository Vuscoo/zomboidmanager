using Microsoft.Data.Sqlite;

namespace ZomboidManager.Tests.Stats;

public sealed class StatsHistoryStoreTests
{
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
