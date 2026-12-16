using Microsoft.Data.Sqlite;

namespace ZomboidManager;

public static class PunishmentKinds
{
    public const string Warning = "warn";
    public const string Kick = "kick";
    public const string Ban = "ban";
    public const string BanSteamId = "banid";

    public static bool IsBan(string kind) => kind is Ban or BanSteamId;
}

public sealed record PlayerHistoryEntry(
    string Name,
    DateTime? FirstSeenUtc,
    DateTime? LastSeenUtc,
    TimeSpan Playtime,
    int SessionCount,
    string Note);

public sealed record PlayerSession(DateTime StartUtc, DateTime LastSeenUtc);

/// <param name="ExpiresUtc">End of a temporary ban; null for a permanent one.</param>
/// <param name="EndedUtc">When a ban was lifted or replaced by a newer one.</param>
public sealed record PunishmentEntry(
    long Id,
    DateTime Utc,
    string Player,
    string SteamId,
    string Kind,
    string Reason,
    DateTime? ExpiresUtc,
    DateTime? EndedUtc);

/// <summary>
/// Who played when, notes, and punishments, at %LocalAppData%\ZomboidManager\player_history.db.
/// </summary>
public sealed class PlayerHistoryStore : IDisposable
{
    public const int MaxNoteLength = 2000;

    /// <summary>A player missing for longer than this starts a new session.</summary>
    internal static readonly TimeSpan SessionGap = TimeSpan.FromMinutes(3);

    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    private readonly object _gate = new();
    private readonly SqliteConnection _connection;

    public PlayerHistoryStore(string? dbPath = null)
    {
        dbPath ??= Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZomboidManager",
            "player_history.db");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(dbPath))!);
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Pooling = false
        }.ToString());
        try
        {
            Open();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode is SqliteCorrupt or SqliteNotADatabase)
        {
            // A damaged history must not keep the app from starting.
            _connection.Close();
            File.Move(dbPath, dbPath + ".broken", overwrite: true);
            Open();
        }
    }

    private void Open()
    {
        _connection.Open();
        Execute(
            """
            PRAGMA journal_mode=WAL;
            CREATE TABLE IF NOT EXISTS sessions (
                id INTEGER PRIMARY KEY,
                name TEXT NOT NULL COLLATE NOCASE,
                start_ts INTEGER NOT NULL,
                last_ts INTEGER NOT NULL
            );
            CREATE INDEX IF NOT EXISTS ix_sessions_name ON sessions (name, last_ts);
            CREATE TABLE IF NOT EXISTS notes (
                name TEXT PRIMARY KEY COLLATE NOCASE,
                note TEXT NOT NULL
            );
            CREATE TABLE IF NOT EXISTS punishments (
                id INTEGER PRIMARY KEY,
                ts INTEGER NOT NULL,
                name TEXT NOT NULL COLLATE NOCASE,
                steam_id TEXT NOT NULL,
                kind TEXT NOT NULL,
                reason TEXT NOT NULL,
                expires_ts INTEGER,
                ended_ts INTEGER
            );
            """);
    }

    /// <summary>Extends the running session of every listed player or starts a new one.</summary>
    public void RecordOnline(IEnumerable<string> names, DateTime utcNow)
    {
        long now = ToMs(utcNow);
        lock (_gate)
        {
            using SqliteTransaction transaction = _connection.BeginTransaction();
            foreach (string name in names)
            {
                int extended = Execute(
                    """
                    UPDATE sessions SET last_ts = $now
                    WHERE id = (SELECT id FROM sessions WHERE name = $name ORDER BY last_ts DESC LIMIT 1)
                      AND last_ts BETWEEN $oldest AND $now
                    """,
                    transaction,
                    ("$now", now),
                    ("$name", name),
                    ("$oldest", now - (long)SessionGap.TotalMilliseconds));
                if (extended == 0)
                {
                    Execute(
                        "INSERT INTO sessions (name, start_ts, last_ts) VALUES ($name, $now, $now)",
                        transaction,
                        ("$now", now),
                        ("$name", name));
                }
            }

            transaction.Commit();
        }
    }

    /// <summary>Everyone who was seen, has a note, or was punished; the latest first.</summary>
    public IReadOnlyList<PlayerHistoryEntry> GetPlayers() => Query(
        """
        SELECT p.name, MIN(s.start_ts), MAX(s.last_ts),
               COALESCE(SUM(s.last_ts - s.start_ts), 0), COUNT(s.id),
               COALESCE((SELECT note FROM notes WHERE notes.name = p.name), '')
        FROM (
            SELECT name FROM sessions
            UNION SELECT name FROM notes
            UNION SELECT name FROM punishments WHERE name <> ''
        ) p
        LEFT JOIN sessions s ON s.name = p.name
        GROUP BY p.name COLLATE NOCASE
        ORDER BY MAX(s.last_ts) DESC, p.name COLLATE NOCASE
        """,
        reader => new PlayerHistoryEntry(
            reader.GetString(0),
            ReadTime(reader, 1),
            ReadTime(reader, 2),
            TimeSpan.FromMilliseconds(reader.GetInt64(3)),
            reader.GetInt32(4),
            reader.GetString(5)));

    public IReadOnlyList<PlayerSession> GetSessions(string name, int limit = 20) => Query(
        "SELECT start_ts, last_ts FROM sessions WHERE name = $name ORDER BY start_ts DESC LIMIT $limit",
        reader => new PlayerSession(FromMs(reader.GetInt64(0)), FromMs(reader.GetInt64(1))),
        ("$name", name),
        ("$limit", limit));

    public void SaveNote(string name, string note)
    {
        name = name.Trim();
        note = note.Trim();
        if (name.Length == 0)
            return;
        if (note.Length > MaxNoteLength)
            note = note[..MaxNoteLength];

        lock (_gate)
        {
            if (note.Length == 0)
            {
                Execute("DELETE FROM notes WHERE name = $name", null, ("$name", name));
                return;
            }

            Execute(
                """
                INSERT INTO notes (name, note) VALUES ($name, $note)
                ON CONFLICT (name) DO UPDATE SET note = excluded.note
                """,
                null,
                ("$name", name),
                ("$note", note));
        }
    }

    /// <summary>
    /// A new ban decides when earlier bans of the same player end. The same ban is replaced.
    /// Another one (name and SteamID are banned separately) still exists on the server next to
    /// the new one, so it takes over the new end: neither is lifted early or left behind.
    /// </summary>
    public void AddPunishment(
        string kind,
        string player,
        string steamId,
        string reason,
        DateTime utcNow,
        DateTime? expiresUtc = null)
    {
        object expires = expiresUtc is { } end ? ToMs(end) : DBNull.Value;
        lock (_gate)
        {
            using SqliteTransaction transaction = _connection.BeginTransaction();
            (string, object)[] values =
            [
                ("$now", ToMs(utcNow)),
                ("$name", player.Trim()),
                ("$steam", steamId.Trim()),
                ("$kind", kind),
                ("$reason", reason.Trim()),
                ("$expires", expires)
            ];
            if (PunishmentKinds.IsBan(kind))
            {
                const string same =
                    "(kind = $kind AND CASE kind WHEN 'ban' THEN name = $name ELSE steam_id = $steam END)";
                Execute(
                    $"""
                    UPDATE punishments
                    SET ended_ts = CASE WHEN {same} THEN $now END,
                        expires_ts = CASE WHEN {same} THEN expires_ts ELSE $expires END
                    WHERE ended_ts IS NULL AND kind IN ('ban', 'banid')
                      AND (($name <> '' AND name = $name) OR ($steam <> '' AND steam_id = $steam))
                    """,
                    transaction,
                    values);
            }

            Execute(
                """
                INSERT INTO punishments (ts, name, steam_id, kind, reason, expires_ts)
                VALUES ($now, $name, $steam, $kind, $reason, $expires)
                """,
                transaction,
                values);
            transaction.Commit();
        }
    }

    /// <summary>Closes the open bans that an unban command has just lifted.</summary>
    /// <param name="kind">The kind of ban the command lifts.</param>
    /// <param name="target">The player name for a ban, the SteamID for a SteamID ban.</param>
    public void EndBans(string kind, string target, DateTime utcNow)
    {
        lock (_gate)
        {
            Execute(
                $"""
                UPDATE punishments SET ended_ts = $now
                WHERE ended_ts IS NULL AND kind = $kind
                  AND {(kind == PunishmentKinds.BanSteamId ? "steam_id" : "name")} = $target
                """,
                null,
                ("$now", ToMs(utcNow)),
                ("$kind", kind),
                ("$target", target.Trim()));
        }
    }

    /// <summary>Temporary bans whose time is over but that are still active on the server.</summary>
    public IReadOnlyList<PunishmentEntry> GetExpiredBans(DateTime utcNow) => Query(
        PunishmentSelect + " WHERE ended_ts IS NULL AND expires_ts <= $now ORDER BY expires_ts",
        ReadPunishment,
        ("$now", ToMs(utcNow)));

    public IReadOnlyList<PunishmentEntry> GetPunishments(int limit = 500) => Query(
        PunishmentSelect + " ORDER BY ts DESC, id DESC LIMIT $limit",
        ReadPunishment,
        ("$limit", limit));

    public void Dispose() => _connection.Dispose();

    private const string PunishmentSelect =
        "SELECT id, ts, name, steam_id, kind, reason, expires_ts, ended_ts FROM punishments";

    private static PunishmentEntry ReadPunishment(SqliteDataReader reader) => new(
        reader.GetInt64(0),
        FromMs(reader.GetInt64(1)),
        reader.GetString(2),
        reader.GetString(3),
        reader.GetString(4),
        reader.GetString(5),
        ReadTime(reader, 6),
        ReadTime(reader, 7));

    private List<T> Query<T>(
        string sql,
        Func<SqliteDataReader, T> read,
        params (string Name, object Value)[] values)
    {
        lock (_gate)
        {
            using SqliteCommand command = CreateCommand(sql, null, values);
            using SqliteDataReader reader = command.ExecuteReader();
            var rows = new List<T>();
            while (reader.Read())
                rows.Add(read(reader));
            return rows;
        }
    }

    private int Execute(
        string sql,
        SqliteTransaction? transaction = null,
        params (string Name, object Value)[] values)
    {
        using SqliteCommand command = CreateCommand(sql, transaction, values);
        return command.ExecuteNonQuery();
    }

    private SqliteCommand CreateCommand(
        string sql,
        SqliteTransaction? transaction,
        (string Name, object Value)[] values)
    {
        SqliteCommand command = _connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        foreach ((string name, object value) in values)
            command.Parameters.AddWithValue(name, value);
        return command;
    }

    private static long ToMs(DateTime utc) => StatsHistoryStore.ToUnixMs(utc);

    private static DateTime FromMs(long ms) => StatsHistoryStore.FromUnixMs(ms);

    private static DateTime? ReadTime(SqliteDataReader reader, int column) =>
        reader.IsDBNull(column) ? null : FromMs(reader.GetInt64(column));
}
