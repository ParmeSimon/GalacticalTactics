using System.Collections.Concurrent;
using System.Diagnostics;
using GalacticTactics.Core;

namespace GalacticTactics.Server;

/// <summary>Un jeu connecté (une connexion WebSocket, ou un faux client dans les tests).</summary>
public interface IClient
{
    string PlayerId { get; }
    string Name { get; }
    /// <summary>Races débloquées dans la boutique du jeu (déclarées par le jeu à la connexion).</summary>
    IReadOnlyCollection<string> Races { get; }
    /// <summary>Session créée à cette connexion (à rendre au jeu dans welcome), sinon null.</summary>
    string Session { get; }
    /// <summary>Session à effacer quand le joueur se déconnecte de son compte.</summary>
    string SessionSecret { get; }
    void Rename(string name);
    void Send(NetMessage m);
    void SendBinary(byte[] data);
    void Close();
}

/// <summary>Un commandant dans un salon ou dans une partie. Client : null s'il est déconnecté.</summary>
public sealed class Member
{
    public string PlayerId, Name, RaceId;
    public int Elo, EmpireId = -1;
    public IClient Client;
}

/// <summary>Salon puis partie : tant que State est null, on attend les joueurs.</summary>
public sealed class Room
{
    public string Id, Code, HostId;
    public MapSize Map;
    public Difficulty Difficulty;
    public bool IsPrivate;
    /// <summary>Salon de test rempli de faux commandants (voir Fakes) : le premier vrai joueur qui entre en devient le créateur.</summary>
    public bool Fake;
    public readonly List<Member> Members = new();
    public GameState State;
    public float SnapshotTimer = Protocol.SnapshotSeconds, EndTimer, SaveTimer = 60f;

    public bool Started => State != null;
    public int Seats => MapSizeCatalog.Get(Map).Empires;
    public Member Find(string playerId) => Members.Find(m => m.PlayerId == playerId);
    public IEnumerable<Member> Online => Members.Where(m => m.Client != null);
}

/// <summary>
/// Le cœur du serveur : salons, parties et joueurs connectés. Tout se passe sur un seul fil (la boucle de jeu) :
/// les connexions y déposent leurs messages (Post), la boucle les traite entre deux pas de simulation.
/// Les règles du jeu gardent des données statiques par processus (Research.SyncBonuses) : chaque partie les
/// remet à jour avant d'être simulée.
/// </summary>
public sealed class Hub
{
    /// <summary>Pas de la boucle, en secondes réelles.</summary>
    public const float StepSeconds = 0.1f;
    const float MaxStep = 0.4f;             // plus grand pas de simulation (secondes de jeu), comme dans le jeu
    const float EndCheckSeconds = 2f, SaveSeconds = 60f;
    const string CodeLetters = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    readonly Database db;
    readonly ConcurrentQueue<Action> inbox = new();
    readonly Dictionary<string, Room> rooms = new();      // par identifiant de salon (= identifiant de la partie une fois lancée)
    readonly Dictionary<string, Room> roomOf = new();     // salon ou partie où se trouve chaque joueur connecté
    readonly Dictionary<string, IClient> clients = new(); // une connexion par joueur
    readonly Random random = new();

    public Hub(Database db) => this.db = db;

    /// <summary>Faux salons ouverts en permanence (tests, GT_FAKES).</summary>
    public bool Fakes;

    public IReadOnlyDictionary<string, Room> Rooms => rooms;

    /// <summary>Depuis n'importe quel fil : sera exécuté par la boucle de jeu.</summary>
    public void Post(Action action) => inbox.Enqueue(action);

    /// <summary>Boucle de jeu, sur son propre fil, jusqu'à l'arrêt du serveur.</summary>
    public void Run(CancellationToken stop)
    {
        var clock = Stopwatch.StartNew();
        double last = 0;
        while (!stop.IsCancellationRequested)
        {
            double now = clock.Elapsed.TotalSeconds;
            Step((float)Math.Min(now - last, 1.0));
            last = now;
            double wait = StepSeconds - (clock.Elapsed.TotalSeconds - now);
            if (wait > 0) Thread.Sleep(TimeSpan.FromSeconds(wait));
        }
        SaveAll();
    }

    /// <summary>Traite les messages reçus puis fait avancer chaque partie de realSeconds (appelé par Run, ou par les tests).</summary>
    public void Step(float realSeconds)
    {
        while (inbox.TryDequeue(out var action))
        {
            try { action(); }
            catch (Exception e) { Console.WriteLine($"Message ignoré : {e}"); }
        }
        foreach (var room in rooms.Values.Where(r => r.Started).ToList())
        {
            try { Simulate(room, realSeconds); }
            catch (Exception e) { Console.WriteLine($"Partie {room.Id} : {e}"); }
        }
    }

    // ---------------- Connexions ----------------

    public void Connected(IClient client)
    {
        if (clients.TryGetValue(client.PlayerId, out var old) && old != client)
        {
            Detach(old, quiet: true); // connecté ailleurs : l'ancienne connexion s'efface
            old.Send(new NetMessage { t = Protocol.Error, text = "Connecté depuis un autre appareil." });
            old.Close();
        }
        clients[client.PlayerId] = client;
        var me = db.Player(client.PlayerId);
        client.Send(new NetMessage { t = Protocol.Welcome, me = me, token = client.Session });

        // Revenu pendant une partie qui tourne encore : il la retrouve tout de suite.
        var running = rooms.Values.FirstOrDefault(r => r.Started && r.Find(client.PlayerId) != null);
        if (running != null) Attach(running, client);
    }

    public void Disconnected(IClient client)
    {
        if (!clients.TryGetValue(client.PlayerId, out var current) || current != client) return;
        clients.Remove(client.PlayerId);
        Detach(client, quiet: false);
    }

    /// <summary>Le joueur quitte son salon ou sa partie (l'IA prend le relais de son empire).</summary>
    void Detach(IClient client, bool quiet)
    {
        if (!roomOf.Remove(client.PlayerId, out var room)) return;
        var member = room.Find(client.PlayerId);
        if (member == null) return;
        if (!room.Started)
        {
            room.Members.Remove(member);
            if (room.Members.Count == 0) { rooms.Remove(room.Id); return; }
            if (room.HostId == member.PlayerId) room.HostId = room.Members[0].PlayerId;
            BroadcastLobby(room);
            return;
        }
        member.Client = null;
        var e = room.State.Empire(member.EmpireId);
        if (e != null && e.placement == 0) e.autopilot = true;
        if (!quiet) Broadcast(room, new NetMessage { t = Protocol.Presence, empireId = member.EmpireId, name = member.Name, online = false });
        if (!room.Online.Any()) Pause(room);
    }

    /// <summary>Plus personne : la partie s'arrête et attend dans « Mes parties ».</summary>
    void Pause(Room room)
    {
        Save(room);
        rooms.Remove(room.Id);
        Console.WriteLine($"Partie {room.Id} en pause (plus de joueurs connectés).");
    }

    // ---------------- Messages ----------------

    public void Handle(IClient client, NetMessage m)
    {
        // Sans nom, on ne joue pas : le jeu fait d'abord choisir un nom (SetName).
        if (string.IsNullOrEmpty(client.Name) && m.t is Protocol.Create or Protocol.Join or Protocol.Resume or Protocol.Start)
        {
            Error(client, "Choisissez d'abord votre nom de commandant.");
            return;
        }
        switch (m.t)
        {
            case Protocol.SetName: SetName(client, m.name); break;
            case Protocol.DeleteAccount: DeleteAccount(client); break;
            case Protocol.SignOut:
                Detach(client, quiet: false);
                db.EndSession(client.SessionSecret);
                client.Close();
                break;
            case Protocol.Ping: client.Send(new NetMessage { t = Protocol.Pong, n = m.n }); break;
            case Protocol.List: SendRooms(client); break;
            case Protocol.Create: Create(client, m); break;
            case Protocol.Join: Join(client, m); break;
            case Protocol.Race: ChooseRace(client, m.raceId, m.races); break;
            case Protocol.Leave: Detach(client, quiet: false); break;
            case Protocol.Start: Start(client); break;
            case Protocol.Command: Command(client, m.cmd); break;
            case Protocol.MyGames: MyGames(client); break;
            case Protocol.Resume: Resume(client, m.gameId); break;
            case Protocol.Leaderboard:
                client.Send(new NetMessage { t = Protocol.Board, board = db.Top(50), me = db.Player(client.PlayerId) });
                break;
            default: Error(client, "Message inconnu."); break;
        }
    }

    void SetName(IClient client, string name)
    {
        var problem = Names.Problem(name);
        if (problem != null) { Error(client, problem); return; }
        var clean = Names.Clean(name);
        if (!db.Rename(client.PlayerId, clean)) { Error(client, "Ce nom est déjà pris."); return; }
        client.Rename(clean);
        if (roomOf.TryGetValue(client.PlayerId, out var room) && room.Find(client.PlayerId) is { } member)
        {
            member.Name = clean;
            if (!room.Started) BroadcastLobby(room);
        }
        client.Send(new NetMessage { t = Protocol.Named, me = db.Player(client.PlayerId) });
    }

    /// <summary>Le compte en ligne disparaît (exigé par Apple) : ses parties continuent, jouées par l'IA.</summary>
    void DeleteAccount(IClient client)
    {
        Detach(client, quiet: false);
        foreach (var room in rooms.Values.ToList())
            if (room.Find(client.PlayerId) is { } member)
            {
                if (!room.Started) room.Members.Remove(member);
                else member.Name = "Commandant disparu";
            }
        db.DeleteAccount(client.PlayerId);
        clients.Remove(client.PlayerId);
        client.Send(new NetMessage { t = Protocol.Deleted });
        client.Close();
        Console.WriteLine($"Compte supprimé : {client.PlayerId}.");
    }

    static void Error(IClient client, string text) => client.Send(new NetMessage { t = Protocol.Error, text = text });

    void SendRooms(IClient client)
    {
        if (Fakes) GalacticTactics.Server.Fakes.KeepRooms(rooms, random);
        var list = rooms.Values.Where(r => !r.Started && !r.IsPrivate && r.Members.Count < r.Seats).Select(Info).ToList();
        client.Send(new NetMessage { t = Protocol.Rooms, rooms = list });
    }

    RoomInfo Info(Room r) => new()
    {
        id = r.Id, code = r.Code, host = r.HostId, map = (int)r.Map, difficulty = (int)r.Difficulty, seats = r.Seats, isPrivate = r.IsPrivate,
        players = r.Members.Select(x => new SeatInfo { playerId = x.PlayerId, name = x.Name, raceId = x.RaceId, elo = x.Elo }).ToList(),
    };

    void BroadcastLobby(Room room)
    {
        var info = Info(room);
        foreach (var m in room.Online) m.Client.Send(new NetMessage { t = Protocol.Lobby, room = info });
    }

    static void Broadcast(Room room, NetMessage m)
    {
        foreach (var member in room.Online) member.Client.Send(m);
    }

    /// <summary>La race demandée si ce joueur peut la jouer, sinon la première race gratuite.</summary>
    string Allowed(IClient client, string raceId)
    {
        var race = RaceCatalog.All.Find(r => r.Id == raceId);
        if (race != null && (race.Free || client.Races.Contains(race.Id)
            || (bought.TryGetValue(client.PlayerId, out var extra) && extra.Contains(race.Id)))) return race.Id;
        return RaceCatalog.All.First(r => r.Free).Id;
    }

    void Create(IClient client, NetMessage m)
    {
        Detach(client, quiet: false);
        var map = Enum.IsDefined(typeof(MapSize), m.map) ? (MapSize)m.map : MapSize.Petite;
        var difficulty = Difficulty.Moyen; // pas de choix de difficulté en ligne : l'IA joue au niveau normal
        var room = new Room
        {
            Id = Guid.NewGuid().ToString("N")[..12], Code = NewCode(), HostId = client.PlayerId,
            Map = map, Difficulty = difficulty, IsPrivate = m.isPrivate,
        };
        rooms[room.Id] = room;
        Enter(room, client, m.raceId);
    }

    string NewCode()
    {
        while (true)
        {
            var code = new string(Enumerable.Range(0, 5).Select(_ => CodeLetters[random.Next(CodeLetters.Length)]).ToArray());
            if (!rooms.Values.Any(r => r.Code == code)) return code;
        }
    }

    void Join(IClient client, NetMessage m)
    {
        var code = m.code?.Trim().ToUpperInvariant();
        var room = !string.IsNullOrEmpty(m.roomId) && rooms.TryGetValue(m.roomId, out var byId) ? byId
            : !string.IsNullOrEmpty(code) ? rooms.Values.FirstOrDefault(r => r.Code == code) : null;
        if (room == null || room.Started) { Error(client, "Cette partie n'existe plus ou a déjà commencé."); return; }
        if (room.Find(client.PlayerId) != null) { BroadcastLobby(room); return; }
        if (room.Members.Count >= room.Seats) { Error(client, "Cette partie est complète."); return; }
        Detach(client, quiet: false);
        Enter(room, client, m.raceId);
        if (room.Fake && room.HostId.StartsWith(GalacticTactics.Server.Fakes.Prefix))
        {
            room.HostId = client.PlayerId; // salon de test : le premier vrai joueur le lance quand il veut
            BroadcastLobby(room);
        }
    }

    void Enter(Room room, IClient client, string raceId)
    {
        room.Members.Add(new Member
        {
            PlayerId = client.PlayerId, Name = client.Name, RaceId = Allowed(client, raceId), Elo = db.Elo(client.PlayerId), Client = client,
        });
        roomOf[client.PlayerId] = room;
        BroadcastLobby(room);
    }

    /// <summary>Races achetées depuis la connexion (le jeu les renvoie avec son choix de race, depuis le salon).</summary>
    readonly Dictionary<string, HashSet<string>> bought = new();

    void ChooseRace(IClient client, string raceId, List<string> races = null)
    {
        if (races != null)
        {
            if (!bought.TryGetValue(client.PlayerId, out var set)) bought[client.PlayerId] = set = new HashSet<string>();
            foreach (var r in races.Take(16)) if (r != null) set.Add(r);
        }
        if (!roomOf.TryGetValue(client.PlayerId, out var room) || room.Started) return;
        room.Find(client.PlayerId).RaceId = Allowed(client, raceId);
        BroadcastLobby(room);
    }

    // ---------------- Partie ----------------

    void Start(IClient client)
    {
        if (!roomOf.TryGetValue(client.PlayerId, out var room) || room.Started) return;
        if (room.HostId != client.PlayerId) { Error(client, "Seul le créateur de la partie peut la lancer."); return; }

        var players = room.Members.Select(m => new PlayerSlot { playerId = m.PlayerId, name = m.Name, raceId = m.RaceId }).ToList();
        var s = GalaxyGenerator.Create(new GameSetup
        {
            difficulty = room.Difficulty, mapSize = room.Map, seed = random.Next(), players = players,
            playerRaceId = players[0].raceId,
        });
        room.State = s;
        foreach (var m in room.Members)
        {
            var e = s.empires.First(x => x.playerId == m.PlayerId);
            m.EmpireId = e.id;
            if (m.Client == null) e.autopilot = true; // absent au lancement (ou faux commandant) : l'IA joue pour lui
        }
        Save(room);
        Console.WriteLine($"Partie {room.Id} lancée : {room.Members.Count} commandants, carte {room.Map}.");
        foreach (var m in room.Online) Welcome(room, m);
    }

    /// <summary>Envoie au commandant de quoi jouer : son empire, puis tout de suite l'état de la partie.</summary>
    void Welcome(Room room, Member m)
    {
        m.Client.Send(new NetMessage { t = Protocol.Start, gameId = room.Id, empireId = m.EmpireId, map = (int)room.Map });
        m.Client.SendBinary(Json.Pack(room.State));
    }

    void Attach(Room room, IClient client)
    {
        if (roomOf.TryGetValue(client.PlayerId, out var current) && current != room) Detach(client, quiet: false);
        var member = room.Find(client.PlayerId);
        member.Client = client;
        member.Name = client.Name;
        roomOf[client.PlayerId] = room;
        var e = room.State.Empire(member.EmpireId);
        if (e != null) e.autopilot = false;
        Welcome(room, member);
        Broadcast(room, new NetMessage { t = Protocol.Presence, empireId = member.EmpireId, name = member.Name, online = true });
    }

    void Resume(IClient client, string gameId)
    {
        if (string.IsNullOrEmpty(gameId)) return;
        if (!rooms.TryGetValue(gameId, out var room))
        {
            var saved = db.LoadGame(gameId);
            if (saved == null) { Error(client, "Cette partie est terminée."); return; }
            var (state, seats) = saved.Value;
            room = new Room { Id = gameId, Code = "", HostId = seats.FirstOrDefault()?.PlayerId, Map = state.mapSize, Difficulty = state.difficulty, State = state };
            foreach (var seat in seats)
                room.Members.Add(new Member { PlayerId = seat.PlayerId, Name = seat.Name, RaceId = seat.RaceId, EmpireId = seat.EmpireId, Elo = db.Elo(seat.PlayerId) });
            foreach (var e in state.empires.Where(e => e.isPlayer)) e.autopilot = true; // chacun reprend la main en revenant
            rooms[room.Id] = room;
        }
        if (room.Find(client.PlayerId) == null) { Error(client, "Vous ne faites pas partie de cette partie."); return; }
        Attach(room, client);
    }

    void MyGames(IClient client)
    {
        var games = db.GamesOf(client.PlayerId);
        foreach (var g in games) g.running = rooms.ContainsKey(g.id);
        client.Send(new NetMessage { t = Protocol.Games, games = games });
    }

    void Command(IClient client, GameCommand cmd)
    {
        if (cmd == null || !roomOf.TryGetValue(client.PlayerId, out var room) || !room.Started) return;
        var member = room.Find(client.PlayerId);
        if (member == null || room.State.Empire(member.EmpireId) is not { placement: 0 }) return;
        cmd.empireId = member.EmpireId; // jamais celui annoncé par le jeu
        Research.SyncBonuses(room.State);
        Orders.Apply(room.State, cmd);
    }

    void Simulate(Room room, float realSeconds)
    {
        var s = room.State;
        Research.SyncBonuses(s);
        var events = new List<string>();
        float dt = realSeconds * GameConfig.TimeScale * GameConfig.OnlineSpeed;
        for (; dt > 0f; dt -= MaxStep) GameRules.Tick(s, Math.Min(dt, MaxStep), events);

        room.SnapshotTimer -= realSeconds;
        if (room.SnapshotTimer <= 0)
        {
            room.SnapshotTimer = Protocol.SnapshotSeconds;
            var snapshot = Json.Pack(s);
            foreach (var m in room.Online) m.Client.SendBinary(snapshot);
        }
        room.EndTimer -= realSeconds;
        if (room.EndTimer <= 0)
        {
            room.EndTimer = EndCheckSeconds;
            if (CheckEnd(room)) return;
        }
        room.SaveTimer -= realSeconds;
        if (room.SaveTimer <= 0)
        {
            room.SaveTimer = SaveSeconds;
            Save(room);
        }
    }

    /// <summary>
    /// Place de chaque commandant éliminé (plus aucune planète), et fin de la partie quand il ne reste qu'un commandant
    /// (ou aucun, ou plus aucun empire de l'IA dans une partie à un seul humain). Vrai si la partie est finie.
    /// </summary>
    public bool CheckEnd(Room room)
    {
        var s = room.State;
        var humans = s.empires.Where(e => e.isPlayer).ToList();
        bool Alive(EmpireData e) => s.stars.Exists(st => st.ownerId == e.id);
        var alive = humans.Where(e => e.placement == 0 && Alive(e)).ToList();
        foreach (var e in humans.Where(e => e.placement == 0 && !Alive(e)))
        {
            e.placement = alive.Count + 1;
            e.autopilot = false;
            var member = room.Members.Find(m => m.EmpireId == e.id);
            member?.Client?.Send(new NetMessage { t = Protocol.Info, text = "Votre dernière planète est tombée : votre empire est vaincu." });
        }
        bool aiLeft = s.empires.Any(e => !e.isPlayer && Alive(e));
        bool over = alive.Count == 0 || (alive.Count == 1 && (humans.Count > 1 || !aiLeft));
        if (!over) return false;
        foreach (var e in alive) e.placement = 1;
        Finish(room);
        return true;
    }

    void Finish(Room room)
    {
        var s = room.State;
        var seats = Seats(room);
        bool ranked = seats.Count >= 2;
        var before = seats.Select(x => db.Elo(x.PlayerId)).ToArray();
        var after = ranked ? Elo.Update(before, seats.Select(x => x.Placement).ToArray()) : before;
        for (int i = 0; i < seats.Count; i++)
        {
            seats[i].EloBefore = before[i];
            seats[i].EloAfter = after[i];
        }
        db.Finish(room.Id, s, seats, ranked);
        string winner = seats.FirstOrDefault(x => x.Placement == 1)?.Name;
        for (int i = 0; i < seats.Count; i++)
        {
            var member = room.Find(seats[i].PlayerId);
            member?.Client?.Send(new NetMessage
            {
                t = Protocol.Ended, gameId = room.Id,
                result = new GameResult { placement = seats[i].Placement, players = seats.Count, eloBefore = before[i], eloAfter = after[i], winner = winner, ranked = ranked },
            });
            if (member?.Client != null) roomOf.Remove(member.PlayerId);
        }
        rooms.Remove(room.Id);
        Console.WriteLine($"Partie {room.Id} terminée, vainqueur : {winner ?? "aucun"}.");
    }

    static List<Seat> Seats(Room room) => room.Members.Select(m => new Seat
    {
        PlayerId = m.PlayerId, Name = m.Name, RaceId = m.RaceId, EmpireId = m.EmpireId,
        Placement = room.State.Empire(m.EmpireId)?.placement ?? 0,
    }).ToList();

    void Save(Room room)
    {
        if (!room.Started) return;
        try { db.SaveGame(room.Id, room.State, Seats(room)); }
        catch (Exception e) { Console.WriteLine($"Sauvegarde de {room.Id} impossible : {e.Message}"); }
    }

    void SaveAll()
    {
        foreach (var room in rooms.Values.Where(r => r.Started)) Save(room);
    }
}
