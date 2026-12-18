using GalacticTactics.Core;
using Microsoft.Data.Sqlite;

namespace GalacticTactics.Server;

/// <summary>Un commandant d'une partie enregistrée.</summary>
public sealed class Seat
{
    public string PlayerId, Name, RaceId;
    public int EmpireId, Placement, EloBefore, EloAfter;
}

/// <summary>
/// Base SQLite (un seul fichier, Server/data/galactical.db par défaut) : commandants et leur score, parties en cours
/// (état complet compressé, pour les reprendre) et parties terminées.
/// Appelée depuis la boucle de jeu et depuis les connexions : chaque appel ouvre sa propre connexion.
/// </summary>
public sealed class Database
{
    readonly string connection;

    public Database(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        connection = new SqliteConnectionStringBuilder { DataSource = path, Cache = SqliteCacheMode.Shared }.ToString();
        using var db = Open();
        Exec(db, """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS players (
                id TEXT PRIMARY KEY, name TEXT NOT NULL, elo INTEGER NOT NULL, games INTEGER NOT NULL DEFAULT 0,
                wins INTEGER NOT NULL DEFAULT 0, created TEXT NOT NULL, seen TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS players_elo ON players (elo DESC);
            CREATE TABLE IF NOT EXISTS games (
                id TEXT PRIMARY KEY, map INTEGER NOT NULL, difficulty INTEGER NOT NULL, status TEXT NOT NULL,
                created TEXT NOT NULL, updated TEXT NOT NULL, minutes REAL NOT NULL DEFAULT 0, empires INTEGER NOT NULL, state BLOB);
            CREATE TABLE IF NOT EXISTS seats (
                game TEXT NOT NULL, player TEXT NOT NULL, name TEXT NOT NULL, race TEXT NOT NULL, empire INTEGER NOT NULL,
                placement INTEGER NOT NULL DEFAULT 0, elo_before INTEGER NOT NULL DEFAULT 0, elo_after INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (game, player));
            CREATE INDEX IF NOT EXISTS seats_player ON seats (player);
            """);
    }

    SqliteConnection Open()
    {
        var db = new SqliteConnection(connection);
        db.Open();
        return db;
    }

    static void Exec(SqliteConnection db, string sql, params (string, object)[] args) => Command(db, sql, args).ExecuteNonQuery();

    static SqliteCommand Command(SqliteConnection db, string sql, params (string name, object value)[] args)
    {
        var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }

    static string Now => DateTime.UtcNow.ToString("o");

    // ---------------- Commandants ----------------

    /// <summary>Crée le commandant à sa première connexion, sinon met à jour son nom.</summary>
    public PlayerInfo Touch(string id, string name)
    {
        using var db = Open();
        Exec(db, """
            INSERT INTO players (id, name, elo, created, seen) VALUES ($id, $name, $elo, $now, $now)
            ON CONFLICT (id) DO UPDATE SET name = $name, seen = $now
            """, ("$id", id), ("$name", name), ("$elo", Protocol.StartElo), ("$now", Now));
        return Player(db, id);
    }

    public PlayerInfo Player(string id)
    {
        using var db = Open();
        return Player(db, id);
    }

    static PlayerInfo Player(SqliteConnection db, string id)
    {
        using var r = Command(db, """
            SELECT name, elo, games, wins,
                   (SELECT COUNT(*) + 1 FROM players o WHERE o.games > 0 AND o.elo > p.elo)
            FROM players p WHERE id = $id
            """, ("$id", id)).ExecuteReader();
        if (!r.Read()) return null;
        return new PlayerInfo { id = id, name = r.GetString(0), elo = r.GetInt32(1), games = r.GetInt32(2), wins = r.GetInt32(3), rank = r.GetInt32(4) };
    }

    /// <summary>Les meilleurs commandants (au moins une partie classée).</summary>
    public List<RankRow> Top(int count)
    {
        using var db = Open();
        using var r = Command(db, "SELECT name, elo, games, wins FROM players WHERE games > 0 ORDER BY elo DESC, wins DESC LIMIT $n", ("$n", count)).ExecuteReader();
        var rows = new List<RankRow>();
        while (r.Read()) rows.Add(new RankRow { rank = rows.Count + 1, name = r.GetString(0), elo = r.GetInt32(1), games = r.GetInt32(2), wins = r.GetInt32(3) });
        return rows;
    }

    // ---------------- Parties ----------------

    public void SaveGame(string id, GameState s, IEnumerable<Seat> seats, bool finished = false)
    {
        var state = Json.Pack(s);
        using var db = Open();
        using var tx = db.BeginTransaction();
        Exec(db, """
            INSERT INTO games (id, map, difficulty, status, created, updated, minutes, empires, state)
            VALUES ($id, $map, $diff, $status, $now, $now, $min, $emp, $state)
            ON CONFLICT (id) DO UPDATE SET status = $status, updated = $now, minutes = $min, state = $state
            """, ("$id", id), ("$map", (int)s.mapSize), ("$diff", (int)s.difficulty), ("$status", finished ? "finished" : "running"),
            ("$now", Now), ("$min", s.gameTime / 60.0), ("$emp", s.empires.Count), ("$state", finished ? null : state));
        foreach (var seat in seats)
            Exec(db, """
                INSERT INTO seats (game, player, name, race, empire, placement, elo_before, elo_after)
                VALUES ($g, $p, $n, $r, $e, $pl, $eb, $ea)
                ON CONFLICT (game, player) DO UPDATE SET name = $n, placement = $pl, elo_before = $eb, elo_after = $ea
                """, ("$g", id), ("$p", seat.PlayerId), ("$n", seat.Name), ("$r", seat.RaceId), ("$e", seat.EmpireId),
                ("$pl", seat.Placement), ("$eb", seat.EloBefore), ("$ea", seat.EloAfter));
        tx.Commit();
    }

    /// <summary>Partie en cours enregistrée, avec ses commandants ; null si elle n'existe pas ou est terminée.</summary>
    public (GameState state, List<Seat> seats)? LoadGame(string id)
    {
        using var db = Open();
        byte[] state;
        using (var r = Command(db, "SELECT state FROM games WHERE id = $id AND status = 'running'", ("$id", id)).ExecuteReader())
        {
            if (!r.Read() || r.IsDBNull(0)) return null;
            state = (byte[])r[0];
        }
        return (Json.Unpack<GameState>(state), Seats(db, id));
    }

    static List<Seat> Seats(SqliteConnection db, string game)
    {
        using var r = Command(db, "SELECT player, name, race, empire, placement, elo_before, elo_after FROM seats WHERE game = $g ORDER BY empire", ("$g", game)).ExecuteReader();
        var seats = new List<Seat>();
        while (r.Read())
            seats.Add(new Seat
            {
                PlayerId = r.GetString(0), Name = r.GetString(1), RaceId = r.GetString(2), EmpireId = r.GetInt32(3),
                Placement = r.GetInt32(4), EloBefore = r.GetInt32(5), EloAfter = r.GetInt32(6),
            });
        return seats;
    }

    /// <summary>Parties en cours de ce commandant, les plus récentes d'abord (sans leur état).</summary>
    public List<GameInfo> GamesOf(string player)
    {
        using var db = Open();
        var games = new List<GameInfo>();
        using (var r = Command(db, """
            SELECT g.id, g.map, g.difficulty, g.empires, g.minutes, s.race FROM games g JOIN seats s ON s.game = g.id
            WHERE s.player = $p AND g.status = 'running' AND s.placement = 0 ORDER BY g.updated DESC LIMIT 20
            """, ("$p", player)).ExecuteReader())
            while (r.Read())
                games.Add(new GameInfo { id = r.GetString(0), map = r.GetInt32(1), difficulty = r.GetInt32(2), empires = r.GetInt32(3), minutes = (float)r.GetDouble(4), raceId = r.GetString(5) });
        foreach (var g in games)
        {
            var seats = Seats(db, g.id);
            g.humans = seats.Count;
            g.commanders = seats.Select(x => x.Name).ToList();
        }
        return games;
    }

    /// <summary>Fin de partie : places, nouveaux scores (seats[i].EloAfter) et parties jouées, d'un seul coup.</summary>
    public void Finish(string id, GameState s, List<Seat> seats, bool ranked)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        if (ranked)
            foreach (var seat in seats)
                Exec(db, "UPDATE players SET elo = $elo, games = games + 1, wins = wins + $win WHERE id = $id",
                    ("$elo", seat.EloAfter), ("$win", seat.Placement == 1 ? 1 : 0), ("$id", seat.PlayerId));
        tx.Commit();
        SaveGame(id, s, seats, finished: true);
    }

    public int Elo(string player) => Player(player)?.elo ?? Protocol.StartElo;

    // ---------------- Faux commandants (tests) ----------------

    /// <summary>Ajoute les faux commandants qui manquent (leur score n'est pas remis à zéro s'ils existent déjà).</summary>
    public void SeedFakes(IEnumerable<PlayerInfo> fakes)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        foreach (var p in fakes)
            Exec(db, """
                INSERT INTO players (id, name, elo, games, wins, created, seen) VALUES ($id, $name, $elo, $games, $wins, $now, $now)
                ON CONFLICT (id) DO NOTHING
                """, ("$id", p.id), ("$name", p.name), ("$elo", p.elo), ("$games", p.games), ("$wins", p.wins), ("$now", Now));
        tx.Commit();
    }

    /// <summary>Retire les faux commandants du classement.</summary>
    public int RemoveFakes(string prefix)
    {
        using var db = Open();
        return Command(db, "DELETE FROM players WHERE id LIKE $p", ("$p", prefix + "%")).ExecuteNonQuery();
    }
}
