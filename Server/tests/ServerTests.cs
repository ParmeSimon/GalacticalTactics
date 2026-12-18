using GalacticTactics.Core;
using GalacticTactics.Server;
using NUnit.Framework;

namespace GalacticTactics.Server.Tests;

/// <summary>Faux jeu connecté : garde ce que le serveur lui envoie.</summary>
sealed class FakeClient : IClient
{
    public string PlayerId { get; init; }
    public string Name { get; set; }
    public IReadOnlyCollection<string> Races { get; init; } = Array.Empty<string>();
    public string Session { get; init; }
    public string SessionSecret => Session;
    public void Rename(string name) => Name = name;
    public readonly List<NetMessage> Received = new();
    public readonly List<byte[]> Snapshots = new();
    public bool Closed;

    public void Send(NetMessage m) => Received.Add(Json.Read<NetMessage>(Json.Write(m))); // comme sur le réseau
    public void SendBinary(byte[] data) => Snapshots.Add(data);
    public void Close() => Closed = true;
    public NetMessage Last(string t) => Received.LastOrDefault(m => m.t == t);
}

public class ServerTests
{
    string dbPath;
    Database db;
    Hub hub;

    [SetUp]
    public void SetUp()
    {
        dbPath = Path.Combine(Path.GetTempPath(), $"gt-test-{Guid.NewGuid():N}.db");
        db = new Database(dbPath);
        hub = new Hub(db);
    }

    [TearDown]
    public void TearDown()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var f in Directory.GetFiles(Path.GetDirectoryName(dbPath), Path.GetFileName(dbPath) + "*")) File.Delete(f);
    }

    FakeClient Connect(string id, params string[] races)
    {
        var c = new FakeClient { PlayerId = id, Name = "Cdt " + id, Races = races };
        db.Touch(c.PlayerId, c.Name);
        hub.Post(() => hub.Connected(c));
        hub.Step(0);
        return c;
    }

    void Send(FakeClient c, NetMessage m)
    {
        hub.Post(() => hub.Handle(c, m));
        hub.Step(0);
    }

    /// <summary>Deux commandants dans un salon de duel, partie lancée.</summary>
    (FakeClient a, FakeClient b, Room room) Duel()
    {
        var a = Connect("a");
        var b = Connect("b");
        Send(a, new NetMessage { t = Protocol.Create, map = (int)MapSize.Duel, raceId = "kraal" });
        var code = a.Last(Protocol.Lobby).room.code;
        Send(b, new NetMessage { t = Protocol.Join, code = code, raceId = "kraal" });
        Send(a, new NetMessage { t = Protocol.Start });
        return (a, b, hub.Rooms.Values.Single());
    }

    // ---------------- Comptes ----------------

    [Test]
    public async Task Comptes_SessionsEtJetons()
    {
        var auth = new Auth(dev: true, "com.galacticaltactics.game", db);
        var first = await auth.Identify(Protocol.DevPrefix + "abc");
        Assert.AreEqual("dev-abc", first.PlayerId);
        Assert.IsNotNull(first.Session, "une session est rendue au jeu");

        var again = await auth.Identify(Protocol.SessionPrefix + first.Session);
        Assert.AreEqual("dev-abc", again.PlayerId, "la session suffit ensuite");
        Assert.IsNull(again.Session);

        var bad = await auth.Identify(Protocol.SessionPrefix + "inconnue");
        Assert.IsNull(bad.PlayerId);
        Assert.IsTrue(bad.Expired, "le jeu doit se reconnecter avec Apple");

        db.EndSession(first.Session);
        Assert.IsTrue((await auth.Identify(Protocol.SessionPrefix + first.Session)).Expired, "déconnexion");

        Assert.IsNull((await auth.Identify(Protocol.ApplePrefix + "pas.un.jeton")).PlayerId, "jeton Apple invalide");
        Assert.IsNull((await new Auth(dev: false, "x", db).Identify(Protocol.DevPrefix + "abc")).PlayerId, "dev refusé en production");
    }

    // ---------------- Sécurité ----------------

    [Test]
    public void Securite_ConnexionsParAdresseEtBlocageApresEchecs()
    {
        var guard = new Guard();
        for (int i = 0; i < Guard.MaxPerAddress; i++) Assert.IsTrue(guard.TryEnter("1.2.3.4"));
        Assert.IsFalse(guard.TryEnter("1.2.3.4"), "trop de connexions depuis la même adresse");
        Assert.IsTrue(guard.TryEnter("5.6.7.8"), "les autres adresses passent");
        guard.Leave("1.2.3.4");
        Assert.IsTrue(guard.TryEnter("1.2.3.4"), "une place s'est libérée");

        for (int i = 0; i < Guard.MaxFailures - 1; i++) guard.Failed("9.9.9.9");
        Assert.IsFalse(guard.Blocked("9.9.9.9"));
        guard.Failed("9.9.9.9");
        Assert.IsTrue(guard.Blocked("9.9.9.9"), "bloquée après trop d'identifications ratées");
        Assert.IsFalse(guard.Blocked("5.6.7.8"));
        guard.Succeeded("9.9.9.9");
        Assert.IsFalse(guard.Blocked("9.9.9.9"));
    }

    [Test]
    public void Securite_SessionsLimiteesParCommandant()
    {
        db.Create("p");
        var secrets = Enumerable.Range(0, Database.SessionsPerPlayer + 3).Select(_ => db.NewSession("p")).ToList();
        Assert.AreEqual(Database.SessionsPerPlayer, secrets.Count(x => db.SessionPlayer(x) == "p"), "les plus anciennes sont effacées");
        Assert.AreEqual("p", db.SessionPlayer(secrets[^1]), "la dernière marche");
        Assert.IsNull(db.SessionPlayer(secrets[0]));
    }

    [Test]
    public void Securite_SauvegardeQuotidienne()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"gt-backup-{Guid.NewGuid():N}");
        try
        {
            var local = new Database(Path.Combine(dir, "galactical.db"));
            local.Touch("p", "Amiral");
            var file = local.Backup();
            Assert.IsTrue(File.Exists(file));
            Assert.IsNull(local.Backup(), "une seule par jour");
            var copy = new Database(file);
            Assert.AreEqual("Amiral", copy.Player("p").name, "la copie contient les commandants");
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(dir, true);
        }
    }

    [Test]
    public void Securite_OrdreDeplacementHorsCarteRamene()
    {
        var (a, _, room) = Duel();
        int ea = a.Last(Protocol.Start).empireId;
        var fleet = room.State.fleets.First(f => f.ownerId == ea);
        Send(a, new NetMessage { t = Protocol.Command, cmd = new GameCommand { type = OrderType.MoveTo, b = fleet.id, x = float.PositiveInfinity, y = 5 } });
        Assert.IsFalse(fleet.moveToPoint, "infini refusé");
        Send(a, new NetMessage { t = Protocol.Command, cmd = new GameCommand { type = OrderType.MoveTo, b = fleet.id, x = 1e9f, y = -1e9f } });
        Assert.IsTrue(fleet.moveToPoint);
        Assert.AreEqual(room.State.width, fleet.tx);
        Assert.AreEqual(0f, fleet.ty);
    }

    [Test]
    public void Comptes_NomObligatoireEtUnique()
    {
        var a = Connect("a");
        db.Create("b");
        var b = new FakeClient { PlayerId = "b", Name = "" };
        hub.Post(() => hub.Connected(b));
        hub.Step(0);
        Assert.AreEqual("", b.Last(Protocol.Welcome).me.name, "nouveau compte : pas de nom");

        Send(b, new NetMessage { t = Protocol.Create, map = (int)MapSize.Duel });
        Assert.IsNull(b.Last(Protocol.Lobby), "pas de partie sans nom");

        Send(b, new NetMessage { t = Protocol.SetName, name = "x" });
        Assert.IsNotNull(b.Last(Protocol.Error));
        Send(b, new NetMessage { t = Protocol.SetName, name = "cdt-A" }); // même clé que « Cdt a »
        Assert.AreEqual("Ce nom est déjà pris.", b.Last(Protocol.Error).text);

        Send(b, new NetMessage { t = Protocol.SetName, name = "  Nova   Rider " });
        Assert.AreEqual("Nova Rider", b.Last(Protocol.Named).me.name);
        Assert.AreEqual("Nova Rider", b.Name);
        Send(b, new NetMessage { t = Protocol.Create, map = (int)MapSize.Duel });
        Assert.IsNotNull(b.Last(Protocol.Lobby));
        Assert.IsNull(Names.Problem("Amiral Kessan"));
        Assert.IsNotNull(Names.Problem("Admin du jeu"));
        Assert.IsNotNull(Names.Problem("<b>gras</b>"));
    }

    [Test]
    public void Comptes_Suppression()
    {
        var a = Connect("a");
        Send(a, new NetMessage { t = Protocol.Create, map = (int)MapSize.Duel });
        Send(a, new NetMessage { t = Protocol.DeleteAccount });
        Assert.IsNotNull(a.Last(Protocol.Deleted));
        Assert.IsTrue(a.Closed);
        Assert.IsNull(db.Player("a"));
        Assert.IsEmpty(hub.Rooms, "son salon disparaît");
    }

    // ---------------- Données de test ----------------

    [Test]
    public void Fakes_ClassementEtSalonsARejoindre()
    {
        Fakes.Seed(db);
        hub.Fakes = true;
        var me = Connect("moi");
        Send(me, new NetMessage { t = Protocol.Leaderboard });
        Assert.GreaterOrEqual(me.Last(Protocol.Board).board.Count, 20, "faux classement");

        Send(me, new NetMessage { t = Protocol.List });
        var open = me.Last(Protocol.Rooms).rooms;
        Assert.AreEqual(4, open.Count);
        Assert.IsTrue(open.All(r => r.players.Count >= 1 && r.players.Count < r.seats));

        // On rejoint : on devient le créateur et on lance seul, l'IA joue les faux commandants.
        var target = open[0];
        Send(me, new NetMessage { t = Protocol.Join, roomId = target.id });
        Assert.AreEqual("moi", me.Last(Protocol.Lobby).room.host);
        Send(me, new NetMessage { t = Protocol.Start });
        var room = hub.Rooms[target.id];
        Assert.IsTrue(room.Started);
        Assert.IsTrue(room.State.empires.Where(e => e.isPlayer && e.playerId != "moi").All(e => e.autopilot));
        Assert.IsFalse(room.State.Empire(room.Find("moi").EmpireId).autopilot);

        // Un nouveau faux salon remplace celui qui a été lancé.
        Send(me, new NetMessage { t = Protocol.List });
        Assert.AreEqual(4, me.Last(Protocol.Rooms).rooms.Count);
    }

    // ---------------- JSON ----------------

    [Test]
    public void Json_SeulementLesChampsCommeJsonUtility()
    {
        var s = GalaxyGenerator.Create(new GameSetup { mapSize = MapSize.Duel, seed = 7 });
        var json = Json.Write(s);
        StringAssert.DoesNotContain("\"Player\"", json, "propriété");
        StringAssert.DoesNotContain("\"Display\"", json, "propriété");
        StringAssert.DoesNotContain("\"replica\"", json, "[NonSerialized]");
        StringAssert.DoesNotContain("\"magnitude\"", json, "propriété d'un Vector2");
        StringAssert.Contains("\"empires\"", json);
        StringAssert.Contains("\"difficulty\":", json);
        StringAssert.DoesNotContain("\"difficulty\":\"", json, "énumérations en nombres");

        var back = Json.Unpack<GameState>(Json.Pack(s));
        Assert.AreEqual(s.stars.Count, back.stars.Count);
        Assert.AreEqual(s.empires[1].color.r, back.empires[1].color.r);
        Assert.AreEqual(s.stars[3].Position, back.stars[3].Position);
        Assert.AreEqual(Json.Write(s), Json.Write(back), "rien ne se perd");
    }

    // ---------------- Salons ----------------

    [Test]
    public void Salon_CreerRejoindreParCode_ChoisirSaRace()
    {
        var a = Connect("a");
        var b = Connect("b", "vex");
        Send(a, new NetMessage { t = Protocol.Create, map = (int)MapSize.Petite, isPrivate = true, raceId = "solarien" });
        var room = a.Last(Protocol.Lobby).room;
        Assert.AreEqual(4, room.seats);

        Send(b, new NetMessage { t = Protocol.List });
        Assert.IsEmpty(b.Last(Protocol.Rooms).rooms, "salon privé : invisible dans la liste");

        Send(b, new NetMessage { t = Protocol.Join, code = room.code.ToLowerInvariant(), raceId = "solarien" });
        Assert.AreEqual(2, a.Last(Protocol.Lobby).room.players.Count);
        Assert.IsTrue(a.Last(Protocol.Lobby).room.players.All(p => p.raceId == "solarien"), "deux commandants, même race");

        Send(b, new NetMessage { t = Protocol.Race, raceId = "vex" });
        Assert.AreEqual("vex", a.Last(Protocol.Lobby).room.players[1].raceId, "race achetée");
        Send(a, new NetMessage { t = Protocol.Race, raceId = "synthari" });
        Assert.AreEqual("solarien", a.Last(Protocol.Lobby).room.players[0].raceId, "race payante non achetée : refusée");
    }

    [Test]
    public void Salon_SeulLeCreateurLance_LeDernierQuiPartFermeLeSalon()
    {
        var a = Connect("a");
        var b = Connect("b");
        Send(a, new NetMessage { t = Protocol.Create, map = (int)MapSize.Duel });
        Send(b, new NetMessage { t = Protocol.Join, roomId = a.Last(Protocol.Lobby).room.id });
        Send(b, new NetMessage { t = Protocol.Start });
        Assert.IsNotNull(b.Last(Protocol.Error));
        Assert.IsNull(hub.Rooms.Values.Single().State);

        Send(a, new NetMessage { t = Protocol.Leave });
        Assert.AreEqual("b", b.Last(Protocol.Lobby).room.host, "le créateur parti, le suivant le remplace");
        Send(b, new NetMessage { t = Protocol.Leave });
        Assert.IsEmpty(hub.Rooms);
    }

    // ---------------- Partie ----------------

    [Test]
    public void Partie_ChacunRecoitSonEmpireEtLEtat_PuisDesInstantanes()
    {
        var (a, b, room) = Duel();
        int ea = a.Last(Protocol.Start).empireId, eb = b.Last(Protocol.Start).empireId;
        Assert.AreNotEqual(ea, eb);
        Assert.AreEqual(1, a.Snapshots.Count);
        var s = Json.Unpack<GameState>(a.Snapshots[0]);
        Assert.IsTrue(s.multiplayer);
        Assert.AreEqual("Cdt a", s.Empire(ea).commander);

        double before = room.State.gameTime;
        hub.Step(1f);
        Assert.AreEqual(before + GameConfig.TimeScale * GameConfig.OnlineSpeed, room.State.gameTime, 1e-3, "vitesse fixe x2");
        Assert.AreEqual(2, a.Snapshots.Count);
        Assert.AreEqual(2, b.Snapshots.Count);
    }

    [Test]
    public void Partie_UnOrdreVautPourLEmpireDuJoueur_QuoiQueDiseLeJeu()
    {
        var (a, b, room) = Duel();
        int ea = a.Last(Protocol.Start).empireId, eb = b.Last(Protocol.Start).empireId;
        var capital = room.State.Star(room.State.Empire(ea).capitalStarId);
        int tax = capital.taxLevel == 3 ? 4 : 3;
        Send(a, new NetMessage { t = Protocol.Command, cmd = new GameCommand { type = OrderType.SetTax, empireId = eb, a = capital.id, b = tax } });
        Assert.AreEqual(tax, capital.taxLevel);

        var theirs = room.State.Star(room.State.Empire(eb).capitalStarId);
        int theirTax = theirs.taxLevel;
        Send(a, new NetMessage { t = Protocol.Command, cmd = new GameCommand { type = OrderType.SetTax, empireId = eb, a = theirs.id, b = theirTax == 3 ? 4 : 3 } });
        Assert.AreEqual(theirTax, theirs.taxLevel, "pas sur la planète d'un autre");
    }

    [Test]
    public void Partie_UnAbsentEstJoueParLIA_PersonneEnLigne_PauseEtReprise()
    {
        var (a, b, room) = Duel();
        int eb = b.Last(Protocol.Start).empireId;
        hub.Post(() => hub.Disconnected(b));
        hub.Step(0);
        Assert.IsTrue(room.State.Empire(eb).autopilot);
        Assert.IsFalse(a.Last(Protocol.Presence).online);

        hub.Post(() => hub.Disconnected(a));
        hub.Step(0);
        Assert.IsEmpty(hub.Rooms, "plus personne : la partie s'arrête");

        var b2 = Connect("b");
        Send(b2, new NetMessage { t = Protocol.MyGames });
        var game = b2.Last(Protocol.Games).games.Single();
        Assert.AreEqual(room.Id, game.id);
        Assert.AreEqual(2, game.humans);

        Send(b2, new NetMessage { t = Protocol.Resume, gameId = game.id });
        Assert.AreEqual(eb, b2.Last(Protocol.Start).empireId);
        var resumed = hub.Rooms[game.id];
        Assert.IsFalse(resumed.State.Empire(eb).autopilot);
        Assert.IsTrue(resumed.State.empires.Single(e => e.isPlayer && e.id != eb).autopilot, "l'autre est toujours absent");

        var a2 = Connect("a");
        Assert.IsNotNull(a2.Last(Protocol.Start), "en se reconnectant, il retrouve la partie qui tourne");
    }

    [Test]
    public void Partie_DernierCommandantDebout_Gagne_EtLeClassementBouge()
    {
        var (a, b, room) = Duel();
        int eb = b.Last(Protocol.Start).empireId;
        foreach (var st in room.State.stars.Where(st => st.ownerId == eb)) st.ownerId = -1;
        Assert.IsTrue(hub.CheckEnd(room));

        var ra = a.Last(Protocol.Ended).result;
        var rb = b.Last(Protocol.Ended).result;
        Assert.AreEqual(1, ra.placement);
        Assert.AreEqual(2, rb.placement);
        Assert.IsTrue(ra.ranked);
        Assert.Greater(ra.eloAfter, ra.eloBefore);
        Assert.Less(rb.eloAfter, rb.eloBefore);
        Assert.AreEqual("Cdt a", ra.winner);

        Assert.IsEmpty(hub.Rooms);
        var top = db.Top(10);
        Assert.AreEqual("Cdt a", top[0].name);
        Assert.AreEqual(1, top[0].wins);
        Assert.AreEqual(1, db.Player("b").games);
        Send(a, new NetMessage { t = Protocol.MyGames });
        Assert.IsEmpty(a.Last(Protocol.Games).games, "partie terminée : plus dans Mes parties");
    }

    [Test]
    public void Connexion_DepuisUnAutreAppareil_RemplaceLaPremiere()
    {
        var first = Connect("a");
        var second = Connect("a");
        Assert.IsTrue(first.Closed);
        Assert.IsFalse(second.Closed);
    }
}
