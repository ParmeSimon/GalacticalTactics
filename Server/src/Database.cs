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
        folder = Path.GetDirectoryName(Path.GetFullPath(path));
        Directory.CreateDirectory(folder);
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
            CREATE TABLE IF NOT EXISTS sessions (
                hash TEXT PRIMARY KEY, player TEXT NOT NULL, created TEXT NOT NULL, seen TEXT NOT NULL);
            CREATE INDEX IF NOT EXISTS sessions_player ON sessions (player);
            """);
        // Bases d'avant les noms uniques : la colonne de la clé du nom (voir Names.Key).
        try { Exec(db, "ALTER TABLE players ADD COLUMN name_key TEXT NOT NULL DEFAULT ''"); }
        catch (SqliteException) { } // déjà là
        Exec(db, "CREATE UNIQUE INDEX IF NOT EXISTS players_name ON players (name_key) WHERE name_key <> ''");
        Exec(db, "DELETE FROM sessions WHERE seen < $old", ("$old", DateTime.UtcNow.AddDays(-SessionDays).ToString("o")));
    }

    /// <summary>Une session inutilisée pendant ce nombre de jours expire : le jeu se reconnecte alors avec Apple.</summary>
    public const int SessionDays = 180;
    /// <summary>Sessions gardées par commandant (une par appareil) : les plus anciennes sont effacées.</summary>
    public const int SessionsPerPlayer = 10;

    readonly string folder;

    /// <summary>
    /// Le dossier de la base et ses fichiers ne sont lisibles que par le compte du serveur (Linux). Appelé après l'ouverture,
    /// quand SQLite a créé ses fichiers (-wal, -shm).
    /// </summary>
    public void Protect()
    {
        if (OperatingSystem.IsWindows()) return;
        const UnixFileMode dirMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        try
        {
            File.SetUnixFileMode(folder, dirMode);
            foreach (var dir in Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories)) File.SetUnixFileMode(dir, dirMode);
            foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        catch (Exception e) { Console.WriteLine($"Droits des fichiers de la base : {e.Message}"); }
    }

    /// <summary>
    /// Copie de sauvegarde cohérente (VACUUM INTO, même pendant le jeu) dans backups/, une par jour ; garde les keep dernières.
    /// Rend le fichier écrit, ou null s'il existait déjà.
    /// </summary>
    public string Backup(int keep = 7)
    {
        var dir = Path.Combine(folder, "backups");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, $"galactical-{DateTime.UtcNow:yyyy-MM-dd}.db");
        if (File.Exists(file)) return null;
        using (var db = Open()) Exec(db, "VACUUM INTO $f", ("$f", file));
        foreach (var old in Directory.GetFiles(dir, "galactical-*.db").OrderByDescending(f => f).Skip(keep)) File.Delete(old);
        Protect();
        return file;
    }

    SqliteConnection Open()
    {
        var db = new SqliteConnection(connection);
        db.Open();
        // Ce qui est effacé (compte supprimé, session finie) est écrasé dans le fichier, pas seulement marqué libre.
        Exec(db, "PRAGMA secure_delete = ON");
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

    /// <summary>Crée le commandant à sa première connexion (sans nom : le jeu le lui fait choisir), sinon note sa venue.</summary>
    public PlayerInfo Create(string id)
    {
        using var db = Open();
        Exec(db, """
            INSERT INTO players (id, name, elo, created, seen) VALUES ($id, '', $elo, $now, $now)
            ON CONFLICT (id) DO UPDATE SET seen = $now
            """, ("$id", id), ("$elo", Protocol.StartElo), ("$now", Now));
        return Player(db, id);
    }

    /// <summary>Crée le commandant avec ce nom (tests et faux commandants).</summary>
    public PlayerInfo Touch(string id, string name)
    {
        Create(id);
        Rename(id, name);
        return Player(id);
    }

    /// <summary>Donne ce nom au commandant. Faux si un autre commandant porte déjà ce nom (même clé, voir Names.Key).</summary>
    public bool Rename(string id, string name)
    {
        using var db = Open();
        try
        {
            Exec(db, "UPDATE players SET name = $name, name_key = $key WHERE id = $id",
                ("$id", id), ("$name", Names.Clean(name)), ("$key", Names.Key(name)));
            return true;
        }
        catch (SqliteException e) when (e.SqliteErrorCode == 19) { return false; } // contrainte d'unicité
    }

    /// <summary>
    /// Suppression du compte en ligne (demandée depuis le jeu) : le commandant, son score et ses sessions disparaissent ;
    /// dans les parties déjà jouées, son nom est remplacé.
    /// </summary>
    public void DeleteAccount(string id)
    {
        using var db = Open();
        using var tx = db.BeginTransaction();
        Exec(db, "DELETE FROM sessions WHERE player = $id", ("$id", id));
        Exec(db, "DELETE FROM players WHERE id = $id", ("$id", id));
        Exec(db, "UPDATE seats SET name = 'Commandant disparu' WHERE player = $id", ("$id", id));
        tx.Commit();
    }

    // ---------------- Sessions ----------------

    /// <summary>Nouvelle session pour ce commandant : le secret à rendre au jeu (seule son empreinte est gardée).</summary>
    public string NewSession(string player)
    {
        var secret = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        using var db = Open();
        Exec(db, "INSERT INTO sessions (hash, player, created, seen) VALUES ($h, $p, $now, $now)",
            ("$h", Hash(secret)), ("$p", player), ("$now", Now));
        Exec(db, """
            DELETE FROM sessions WHERE player = $p AND hash NOT IN
                (SELECT hash FROM sessions WHERE player = $p ORDER BY seen DESC, created DESC LIMIT $keep)
            """, ("$p", player), ("$keep", SessionsPerPlayer));
        return secret;
    }

    /// <summary>Le commandant de cette session, ou null si elle n'existe pas (ou plus).</summary>
    public string SessionPlayer(string secret)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length > 100) return null;
        using var db = Open();
        var hash = Hash(secret);
        var player = Command(db, "SELECT player FROM sessions WHERE hash = $h AND seen >= $old",
            ("$h", hash), ("$old", DateTime.UtcNow.AddDays(-SessionDays).ToString("o"))).ExecuteScalar() as string;
        if (player != null) Exec(db, "UPDATE sessions SET seen = $now WHERE hash = $h", ("$h", hash), ("$now", Now));
        return player;
    }

    /// <summary>Déconnexion : la session ne sert plus.</summary>
    public void EndSession(string secret)
    {
        if (string.IsNullOrEmpty(secret)) return;
        using var db = Open();
        Exec(db, "DELETE FROM sessions WHERE hash = $h", ("$h", Hash(secret)));
    }

    static string Hash(string secret) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret)));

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
        using var r = Command(db, "SELECT name, elo, games, wins FROM players WHERE games > 0 AND name <> '' ORDER BY elo DESC, wins DESC LIMIT $n", ("$n", count)).ExecuteReader();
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
            try
            {
                Exec(db, """
                INSERT INTO players (id, name, name_key, elo, games, wins, created, seen) VALUES ($id, $name, $key, $elo, $games, $wins, $now, $now)
                ON CONFLICT (id) DO UPDATE SET name_key = $key
                """, ("$id", p.id), ("$name", p.name), ("$key", Names.Key(p.name)), ("$elo", p.elo), ("$games", p.games), ("$wins", p.wins), ("$now", Now));
            }
            catch (SqliteException e) when (e.SqliteErrorCode == 19) { } // nom déjà pris par un vrai commandant
        tx.Commit();
    }

    /// <summary>Retire les faux commandants du classement.</summary>
    public int RemoveFakes(string prefix)
    {
        using var db = Open();
        return Command(db, "DELETE FROM players WHERE id LIKE $p", ("$p", prefix + "%")).ExecuteNonQuery();
    }
}
