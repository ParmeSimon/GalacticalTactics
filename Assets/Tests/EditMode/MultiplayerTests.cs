using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;
using UnityEngine;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Parties en ligne : plusieurs empires humains, ordres rejoués par l'hôte, copies des invités corrigées par
    /// les instantanés, combats tous réglés automatiquement.
    /// </summary>
    public class MultiplayerTests
    {
        static GameState Online(MapSize size = MapSize.Petite, int humans = 3, int seed = 4242)
        {
            var players = new List<PlayerSlot>();
            var races = RaceCatalog.All.Take(humans).ToList();
            for (int i = 0; i < humans; i++)
                players.Add(new PlayerSlot { playerId = "p" + i, name = "Commandant " + i, raceId = races[i].Id });
            var s = GalaxyGenerator.Create(new GameSetup { mapSize = size, seed = seed, players = players });
            Research.SyncBonuses(s);
            return s;
        }

        [Test]
        public void Generation_UnEmpireHumainParCommandant_LeResteALIA()
        {
            var s = Online(MapSize.Petite, humans: 3);
            Assert.IsTrue(s.multiplayer);
            Assert.AreEqual(MapSizeCatalog.Get(MapSize.Petite).Empires, s.empires.Count);
            var humans = s.empires.Where(e => e.isPlayer).ToList();
            Assert.AreEqual(3, humans.Count);
            CollectionAssert.AreEqual(new[] { "p0", "p1", "p2" }, humans.Select(e => e.playerId));
            CollectionAssert.AreEqual(RaceCatalog.All.Take(3).Select(r => r.Id), humans.Select(e => e.raceId));
            Assert.AreEqual(s.empires.Count, s.empires.Select(e => e.raceId).Distinct().Count(), "une race par empire");
            foreach (var e in humans) Assert.IsNotNull(s.Star(e.capitalStarId), "chaque humain a sa capitale");
        }

        /// <summary>Ces deux empires se sont découverts et se sont déclaré la guerre.</summary>
        static void War(GameState s, int a, int b)
        {
            foreach (var (x, y) in new[] { (a, b), (b, a) })
            {
                var bond = Diplomacy.Bond(s, x, y);
                bond.met = true;
                bond.relation = Relation.Guerre;
            }
        }

        [Test]
        public void Generation_MemeRaceDemandeeDeuxFois_LesDeuxLaJouent_AvecDesCouleursDifferentes()
        {
            var race = RaceCatalog.All[0].Id;
            var s = GalaxyGenerator.Create(new GameSetup
            {
                mapSize = MapSize.Duel, seed = 3,
                players = new List<PlayerSlot> { new() { playerId = "a", raceId = race }, new() { playerId = "b", raceId = race } },
            });
            Assert.AreEqual(2, s.empires.Count);
            Assert.AreEqual(race, s.empires[0].raceId);
            Assert.AreEqual(race, s.empires[1].raceId);
            Assert.AreNotEqual(s.empires[0].color, s.empires[1].color, "on distingue les deux empires sur la carte");
            Assert.IsTrue(s.empires.All(e => e.isPlayer));
        }

        // ---------------- Classement et peuples ----------------

        [Test]
        public void Elo_LeVainqueurGagne_LeTotalNeBougePas()
        {
            var after = Elo.Update(new[] { 1200, 1200 }, new[] { 1, 2 });
            Assert.AreEqual(1216, after[0]);
            Assert.AreEqual(1184, after[1]);

            // Battre un commandant bien mieux classé rapporte davantage.
            var upset = Elo.Update(new[] { 1000, 1400 }, new[] { 1, 2 });
            Assert.Greater(upset[0] - 1000, 16);

            // À quatre : chaque place compte, et la somme des scores est conservée (aux arrondis près).
            var four = Elo.Update(new[] { 1200, 1250, 1300, 1150 }, new[] { 2, 1, 4, 3 });
            Assert.Greater(four[1], 1250);
            Assert.Less(four[2], 1300);
            Assert.AreEqual(1200 + 1250 + 1300 + 1150, four.Sum(), 2);
        }

        [Test]
        public void Peuples_TroisGratuits_QuatreALAchat()
        {
            Assert.AreEqual(3, RaceCatalog.All.Count(r => r.Free));
            foreach (var r in RaceCatalog.All.Where(r => !r.Free))
            {
                Assert.AreEqual(RaceCatalog.RacePrice, r.Price);
                Assert.IsNotEmpty(r.Traits, $"{r.Id} : des traits à afficher");
                Assert.IsFalse(string.IsNullOrEmpty(r.Specialty), $"{r.Id} : comment le jouer");
            }

            var profile = new CosmeticProfile { crystals = RaceCatalog.RacePrice - 1 };
            var vex = RaceCatalog.Get("vex");
            Assert.IsTrue(profile.OwnsRace(RaceCatalog.Get("kraal")));
            Assert.IsFalse(profile.OwnsRace(vex));
            Assert.IsFalse(profile.BuyRace(vex), "pas assez de cristaux");
            profile.crystals += 1;
            Assert.IsTrue(profile.BuyRace(vex));
            Assert.AreEqual(0, profile.crystals);
            Assert.IsTrue(profile.OwnsRace(vex));
            Assert.IsFalse(profile.BuyRace(vex), "déjà débloqué");
        }

        [Test]
        public void Solo_InchangeParLeMultijoueur()
        {
            var s = TestGame.New();
            Assert.IsFalse(s.multiplayer);
            Assert.AreEqual(1, s.empires.Count(e => e.isPlayer));
            Assert.AreEqual(0, s.playerEmpireId);
        }

        [Test]
        public void EnLigne_LIAEnGuerreContreLIA_LesHumainsNeutres()
        {
            var s = Online();
            foreach (var a in s.empires)
            foreach (var b in s.empires)
                Assert.AreEqual(a.id != b.id && !a.isPlayer && !b.isPlayer, Diplomacy.AtWar(s, a.id, b.id), $"{a.id} / {b.id}");
        }

        [Test]
        public void EnLigne_DeclarationDeGuerre_ValePourLesDeuxCamps()
        {
            var s = Online();
            s.playerEmpireId = 0;
            var ai = s.empires.First(e => !e.isPlayer);
            Assert.IsFalse(Orders.DeclareWar(s, ai), "pas avant de les avoir découverts");
            Diplomacy.Bond(s, ai.id, 0).met = true;
            Diplomacy.Load(s, 0);
            Assert.IsTrue(Orders.DeclareWar(s, ai));
            Assert.IsTrue(Diplomacy.AtWar(s, 0, ai.id));
            Assert.IsTrue(Diplomacy.AtWar(s, ai.id, 0));
            Assert.AreEqual(0, Diplomacy.Bond(s, ai.id, 0).betrayals, "un peuple neutre n'est pas trahi");
            Assert.IsFalse(Diplomacy.AtWar(s, 1, ai.id), "les autres commandants restent neutres");
        }

        [Test]
        public void EnLigne_PaixEntreCommandants_ProposeepuisAcceptee()
        {
            var s = Online();
            War(s, 0, 1);
            s.playerEmpireId = 0;
            Diplomacy.Load(s, 0);
            var other = s.empires[1];
            Assert.IsTrue(Orders.Propose(s, other, Treaty.Paix));
            Assert.IsTrue(Diplomacy.AtWar(s, 0, 1), "rien n'est signé sans réponse");
            Assert.AreEqual(Treaty.Paix, Diplomacy.Pending(s, other));
            Assert.IsFalse(Diplomacy.CanPropose(s, other, Treaty.Paix, out _), "déjà envoyée");

            // L'autre commandant voit la proposition et l'accepte.
            var cmd = new GameCommand { type = OrderType.Answer, empireId = 1, a = 0, b = 1 };
            Assert.IsTrue(Orders.Apply(s, cmd));
            Assert.IsFalse(Diplomacy.AtWar(s, 0, 1));
            Assert.AreEqual(Relation.Paix, Diplomacy.Bond(s, 0, 1).relation);
            Assert.AreEqual(Relation.Paix, Diplomacy.Bond(s, 1, 0).relation);
            Assert.AreEqual(Treaty.Aucun, Diplomacy.Bond(s, 0, 1).offer);
        }

        [Test]
        public void EnLigne_Commerce_RapporteAuxDeuxCommandants()
        {
            var s = Online();
            foreach (var (a, b) in new[] { (0, 1), (1, 0) })
            {
                var bond = Diplomacy.Bond(s, a, b);
                bond.met = true;
                bond.relation = Relation.Paix;
                bond.trade = true;
            }
            Assert.AreEqual(1 + Diplomacy.TradeIncome, Diplomacy.TradeMultiplier(s, s.empires[0]), 1e-9);
            Assert.AreEqual(1 + Diplomacy.TradeIncome, Diplomacy.TradeMultiplier(s, s.empires[1]), 1e-9);
            Assert.AreEqual(1.0, Diplomacy.TradeMultiplier(s, s.empires[2]), 1e-9);
        }

        [Test]
        public void EnLigne_LesRadarsFontSeDecouvrirLesEmpires()
        {
            var s = Online(MapSize.Duel, humans: 2);
            Diplomacy.DiscoverAll(s);
            Assert.IsNull(Diplomacy.Find(s, 1, 0), "trop loin pour se voir");
            var scout = s.fleets.First(f => f.ownerId == 0);
            scout.Position = s.Star(s.empires[1].capitalStarId).Position;
            Diplomacy.DiscoverAll(s);
            Assert.IsTrue(Diplomacy.Bond(s, 1, 0).met);
            Assert.IsTrue(Diplomacy.Bond(s, 0, 1).met, "la rencontre vaut pour les deux");
            Assert.AreEqual(Relation.Neutre, Diplomacy.Bond(s, 0, 1).relation);
        }

        [Test]
        public void Copie_ChaqueCommandantVoitSesPropresRelations()
        {
            var host = Online();
            War(host, 0, 2);
            var guest = Online();
            Replica.Adopt(guest, 1);
            Replica.Merge(guest, host);
            Assert.AreEqual(Relation.Neutre, guest.empires[0].relation, "le commandant 1 n'est pas en guerre");
            Assert.IsFalse(guest.empires[2].met);

            var third = Online();
            Replica.Adopt(third, 2);
            Replica.Merge(third, host);
            Assert.AreEqual(Relation.Guerre, third.empires[0].relation);
            Assert.IsTrue(third.empires[0].met);
        }

        [Test]
        public void OrdreDUnInvite_AppliquePourSonEmpire()
        {
            var s = Online();
            s.playerEmpireId = 0; // l'hôte
            var guest = s.empires[1];
            var capital = s.Star(guest.capitalStarId);
            capital.buildings.Add(BuildingType.ChantierSpatial);
            double money = guest.money, hostMoney = s.empires[0].money;
            int queued = capital.queue.Count;

            var cmd = new GameCommand { type = OrderType.Recruit, empireId = guest.id, a = capital.id, b = (int)UnitType.Destroyer };
            Assert.IsTrue(Orders.Apply(s, cmd));
            Assert.AreEqual(queued + 1, capital.queue.Count);
            Assert.AreEqual(0, s.playerEmpireId, "l'hôte reste le joueur de son appareil");
            Assert.AreEqual(hostMoney, s.empires[0].money, "l'argent de l'hôte n'est pas touché");
            Assert.That(guest.money, Is.LessThanOrEqualTo(money));
        }

        [Test]
        public void OrdreDUnInvite_RefuseSurCeQuiNeLuiAppartientPas()
        {
            var s = Online();
            var hostFleet = s.fleets.First(f => f.ownerId == 0);
            var hostCapital = s.Star(s.empires[0].capitalStarId);
            var target = s.Star(s.empires[1].capitalStarId);

            Assert.IsFalse(Orders.Apply(s, new GameCommand { type = OrderType.Move, empireId = 1, a = target.id, b = hostFleet.id }));
            Assert.IsFalse(hostFleet.IsMoving);
            Assert.IsFalse(Orders.Apply(s, new GameCommand { type = OrderType.SetTax, empireId = 1, a = hostCapital.id, b = 0 }));
            var ai = s.empires.First(e => !e.isPlayer);
            Assert.IsFalse(Orders.Apply(s, new GameCommand { type = OrderType.StopResearch, empireId = ai.id }), "l'IA ne reçoit pas d'ordres");
        }

        [Test]
        public void OrdreDeLInterface_EnvoyeALHoteChezUnInvite()
        {
            var s = Online();
            Replica.Adopt(s, 2);
            var sent = new List<GameCommand>();
            Orders.Sink = sent.Add;
            try
            {
                var f = s.fleets.First(x => x.ownerId == 2);
                var target = s.stars.First(st => !st.IsOwned);
                Orders.OrderMove(s, f, target);
                Assert.IsTrue(f.IsMoving, "appliqué tout de suite sur la copie");
                Assert.AreEqual(1, sent.Count);
                Assert.AreEqual(OrderType.Move, sent[0].type);
                Assert.AreEqual(2, sent[0].empireId);
                Assert.AreEqual(f.id, sent[0].b);
                Assert.AreEqual(target.id, sent[0].a);

                // Un ordre refusé sur place n'est pas envoyé.
                var other = s.fleets.First(x => x.ownerId == 0);
                Orders.OrderJoin(s, f, other);
                Assert.AreEqual(1, sent.Count);
            }
            finally { Orders.Sink = null; }
        }

        [Test]
        public void Instantane_GardeLesObjetsEtLeBrouillardDeLInvite()
        {
            var host = Online(seed: 99);
            var guest = Online(seed: 99); // la même partie, reçue au départ
            Replica.Adopt(guest, 1);
            guest.knownStars.Add(5);
            var keptStar = guest.stars[3];
            var keptFleet = guest.fleets.First(f => f.ownerId == 1);
            var goneFleet = guest.fleets.First(f => f.ownerId == 0);

            // Chez l'hôte : le temps passe, une flotte disparaît, une autre arrive, une planète change.
            TestGame.Run(host, 5f);
            host.fleets.RemoveAll(f => f.id == goneFleet.id);
            var newFleet = new FleetData { id = host.nextFleetId++, ownerId = 0, type = UnitType.Destroyer, ships = new List<UnitType> { UnitType.Destroyer } };
            host.fleets.Add(newFleet);
            host.stars[3].population = 123;
            host.fleets.First(f => f.id == keptFleet.id).x = 42;

            Replica.Merge(guest, host);
            Assert.AreSame(keptStar, guest.stars[3]);
            Assert.AreEqual(123, keptStar.population);
            Assert.AreSame(keptFleet, guest.fleets.First(f => f.id == keptFleet.id), "même objet pour la carte et la sélection");
            Assert.AreEqual(42, keptFleet.x);
            Assert.IsFalse(guest.fleets.Any(f => f.id == goneFleet.id));
            Assert.IsTrue(guest.fleets.Any(f => f.id == newFleet.id));
            Assert.AreEqual(host.gameTime, guest.gameTime);
            Assert.AreEqual(1, guest.playerEmpireId);
            CollectionAssert.Contains(guest.knownStars, 5);
            Assert.IsTrue(guest.replica);
            Assert.That(guest.nextFleetId, Is.GreaterThanOrEqualTo(Replica.LocalFleetIds), "flottes créées en attendant l'hôte : jamais ses identifiants");
        }

        [Test]
        public void Instantane_GardeLesCommandesEnCours()
        {
            var host = Online(seed: 7);
            var guest = Online(seed: 7);
            Replica.Adopt(guest, 1);
            var hostStar = host.Star(host.empires[1].capitalStarId);
            var guestStar = guest.Star(guest.empires[1].capitalStarId);
            hostStar.queue.Clear();
            guestStar.queue.Clear();
            hostStar.queue.Add(new ProductionItem { unit = UnitType.Destroyer, total = 1000, progress = 400 });
            hostStar.queue.Add(new ProductionItem { isBuilding = true, building = BuildingType.Maisons, total = 60, progress = 10, tileX = 2, tileY = 3 });
            var mine = new ProductionItem { unit = UnitType.Destroyer, total = 1000, progress = 350 };
            guestStar.queue.Add(mine);

            Replica.Merge(guest, host);
            Assert.AreEqual(2, guestStar.queue.Count);
            Assert.AreSame(mine, guestStar.queue[0], "la commande déjà connue garde son objet");
            Assert.AreEqual(400, mine.progress, "avec l'avancement de l'hôte");
            Assert.IsTrue(guestStar.queue[1].isBuilding);
        }

        [Test]
        public void Copie_NeFaitPasJouerLIAniLesCombats()
        {
            var s = Online();
            Replica.Adopt(s, 1);
            var ai = s.empires.First(e => !e.isPlayer);
            ai.aiTimer = 0;
            var aiFleets = s.fleets.Where(f => f.ownerId == ai.id).Select(f => (f.id, f.IsMoving)).ToList();
            TestGame.Run(s, 30f);
            Assert.AreEqual(0, ai.aiTimer, "l'IA ne réfléchit pas sur une copie");
            foreach (var (id, moving) in aiFleets)
                Assert.AreEqual(moving, s.fleets.Single(f => f.id == id).IsMoving);
        }

        [Test]
        public void CombatEntreHumains_RegleAutomatiquementEtRaconteAuxDeuxCamps()
        {
            var s = Online(MapSize.Duel, humans: 2);
            War(s, 0, 1);
            s.fleets.Clear();
            var p = new Vector2(30, 30);
            s.fleets.Add(new FleetData { id = s.nextFleetId++, ownerId = 0, type = UnitType.Destroyer, Position = p,
                ships = Enumerable.Repeat(UnitType.Destroyer, 6).ToList() });
            s.fleets.Add(new FleetData { id = s.nextFleetId++, ownerId = 1, type = UnitType.Chasseur, Position = p + new Vector2(0.2f, 0),
                ships = Enumerable.Repeat(UnitType.Chasseur, 2).ToList() });

            AiWar.Tick(s, new List<string>());
            Assert.IsFalse(s.fleets.Any(f => f.ownerId == 1), "la petite flotte est détruite");
            Assert.AreEqual(1, s.combats.Count);

            var forHost = new List<string>();
            var forGuest = new List<string>();
            int last = CombatLog.Collect(s, 0, 0, forHost);
            CombatLog.Collect(s, 1, 0, forGuest);
            Assert.AreEqual(1, forHost.Count);
            Assert.AreEqual(1, forGuest.Count);
            Assert.AreNotEqual(forHost[0], forGuest[0], "chaque camp a son récit");
            Assert.AreEqual(0, CombatLog.Collect(s, 0, last, new List<string>()) - last, "déjà raconté");
        }

        [Test]
        public void DebarquementDUnHumain_RegleAutomatiquement()
        {
            var s = Online(MapSize.Duel, humans: 2);
            War(s, 0, 1);
            var target = s.Star(s.empires[1].capitalStarId);
            GameRules.ClearGround(target);
            target.buildings.RemoveAll(b => b == BuildingType.StationDefense);
            s.fleets.RemoveAll(f => f.ownerId == 1);
            var f = new FleetData { id = s.nextFleetId++, ownerId = 0, type = UnitType.Destroyer, Position = target.Position, starId = target.id,
                ships = new List<UnitType> { UnitType.Destroyer }, cargo = new List<UnitType> { UnitType.Blinde } };
            s.fleets.Add(f);

            AiWar.Tick(s, new List<string>());
            Assert.AreEqual(0, target.ownerId, "planète sans défense : conquise");
            Assert.IsTrue(s.combats.Single().conquered);
        }

        [Test]
        public void Production_ColonDUnInviteRejointSaFlotteCommeChezLeJoueur()
        {
            var s = Online(MapSize.Duel, humans: 2);
            s.playerEmpireId = 0; // l'hôte fait tourner la partie : le colon fini est celui de l'invité
            var guest = s.empires[1];
            var capital = s.Star(guest.capitalStarId);
            var war = s.fleets.First(f => f.ownerId == guest.id && f.starId == capital.id && !GameRules.IsLoneColonist(f));
            int before = war.Count;
            capital.queue.Add(new ProductionItem { unit = UnitType.VaisseauColon, total = 1, progress = 1 });
            capital.buildings.Add(BuildingType.ChantierSpatial);
            TestGame.Run(s, 1f);
            Assert.AreEqual(before + 1, war.Count, "règles du joueur pour tous les humains");
        }
    }
}
