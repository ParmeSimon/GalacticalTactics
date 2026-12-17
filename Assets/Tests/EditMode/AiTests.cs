using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// IA des rivaux : chaque race a sa doctrine, les empires se développent et se font la guerre sans que le joueur les voie,
    /// et ils respectent la trêve et le plafond de vaisseaux.
    /// </summary>
    public class AiTests
    {
        static (GameState s, EmpireData a, EmpireData b) Rivals()
        {
            var s = TestGame.New();
            TestGame.Solo(s);
            var ai = s.empires.Where(e => !e.isPlayer).ToList();
            return (s, ai[0], ai[1]);
        }

        static FleetData AddFleet(GameState s, EmpireData e, StarData at, int cargo, params UnitType[] ships)
        {
            var f = new FleetData { id = s.nextFleetId++, ownerId = e.id, type = ships[0], ships = ships.ToList(), Position = at.Position, starId = at.id };
            for (int i = 0; i < cargo; i++) f.cargo.Add(UnitType.CharLourd);
            s.fleets.Add(f);
            return f;
        }

        [Test]
        public void ChaqueRaceASaDoctrine()
        {
            foreach (var race in RaceCatalog.All)
            {
                var d = AiDoctrine.Get(race.Id);
                Assert.AreEqual(race.Id, d.RaceId);
                foreach (var id in d.Priorities) Assert.IsNotNull(Research.Get(id), $"{race.Id} : technologie {id}");
                foreach (var id in d.Modules) Assert.AreEqual(EquipSlot.Module, Equipment.Get(id)?.Slot, $"{race.Id} : module {id}");
                Assert.IsTrue(d.Ships.Keys.Any(t => GameConfig.Units[t].Carry > 0), $"{race.Id} : il faut des transports de blindés");
            }
            Assert.Less(AiDoctrine.Get("kraal").WarAfter, AiDoctrine.Get("orrhun").WarAfter, "les Kraal attaquent avant les Orrhun");
            Assert.Less(AiDoctrine.Get("vex").Odds, AiDoctrine.Get("solarien").Odds, "les Vex prennent plus de risques que les Solariens");
        }

        [Test]
        public void LesRivauxGrandissentEtSeBattentSansLeJoueur()
        {
            var s = TestGame.New();
            var before = s.stars.Select(st => st.ownerId).ToArray();
            int conquests = 0;
            for (int minute = 0; minute < 120; minute++)
            {
                TestGame.Run(s, 60f, 1f);
                foreach (var st in s.stars)
                {
                    if (before[st.id] > 0 && st.ownerId != before[st.id]) conquests++;
                    before[st.id] = st.ownerId;
                }
                foreach (var e in s.empires.Where(e => !e.isPlayer))
                {
                    var ships = s.fleets.Where(f => f.ownerId == e.id).SelectMany(f => f.Ships).ToList();
                    int fighters = ships.Count(t => GameConfig.Units[t].IsFighter);
                    Assert.Less(fighters, AiController.MaxFighters + 30, $"{e.name} : chasseurs");
                    Assert.Less(ships.Count - fighters, AiController.MaxCapitalShips + 30, $"{e.name} : gros vaisseaux");
                }
            }
            Assert.Greater(conquests, 0, "des planètes changent de main");
            Assert.Greater(s.stars.Count(st => st.ownerId > 0), s.empires.Count - 1, "les rivaux colonisent");
        }

        [Test]
        public void PasDAttaqueContreLeJoueurPendantLaTreve()
        {
            var s = TestGame.New();
            float truce = DifficultyCatalog.Get(s.difficulty).AiPeaceMinutes * 60;
            while (s.gameTime < truce - 1)
            {
                TestGame.Run(s, 1f, 1f);
                Assert.IsFalse(s.fleets.Any(f => f.ownerId != s.playerEmpireId && f.CargoCount > 0 && s.Star(f.targetStarId)?.ownerId == s.playerEmpireId));
            }
        }

        [Test]
        public void UnRivalPrendUnePlaneteSansDefense()
        {
            var (s, a, b) = Rivals();
            var st = s.Star(b.capitalStarId);
            GameRules.ClearGround(st);
            s.fleets.RemoveAll(f => f.ownerId == b.id);
            AddFleet(s, a, st, 2, UnitType.Corvette);
            s.knownStars.Add(st.id);
            var events = new List<string>();
            AiWar.Tick(s, events);
            Assert.AreEqual(a.id, st.ownerId);
            Assert.AreEqual(2, st.armored, "les blindés débarqués forment la garnison");
            Assert.IsTrue(events.Any(x => x.Contains(st.name)), "le joueur connaît la planète : il est prévenu");
        }

        [Test]
        public void UneGrosseGarnisonRepousseUnPetitDebarquement()
        {
            var (s, a, b) = Rivals();
            var st = s.Star(b.capitalStarId);
            GameRules.SetGround(st, Enumerable.Repeat(UnitType.CharLourd, 10));
            s.fleets.RemoveAll(f => f.ownerId == b.id);
            AddFleet(s, a, st, 1, UnitType.Corvette);
            AiWar.Tick(s, null);
            Assert.AreEqual(b.id, st.ownerId);
            Assert.GreaterOrEqual(st.armored, 9);
            Assert.IsFalse(s.fleets.Any(f => f.ownerId == a.id && f.CargoCount > 0));
        }

        [Test]
        public void LaFlotteLaPlusForteGagneEntreRivaux()
        {
            var (s, a, b) = Rivals();
            s.fleets.Clear();
            var at = s.Star(b.capitalStarId);
            var strong = AddFleet(s, a, at, 0, Enumerable.Repeat(UnitType.Corvette, 5).ToArray());
            var weak = AddFleet(s, b, at, 0, UnitType.Destroyer);
            AiWar.Tick(s, null);
            Assert.IsTrue(s.fleets.Contains(strong));
            Assert.IsFalse(s.fleets.Contains(weak));
            Assert.AreEqual(5, strong.Count, "cinq corvettes contre un destroyer : aucune perte");
        }

        [Test]
        public void UnDebarquementChezLeJoueurPasseParLInterface()
        {
            var (s, a, _) = Rivals();
            var st = TestGame.Capital(s);
            var f = AddFleet(s, a, st, 3, UnitType.Corvette);
            AiWar.Tick(s, null);
            Assert.AreEqual(s.playerEmpireId, st.ownerId, "jamais réglé en cachette");
            Assert.AreEqual(f, GameRules.FindInvasion(s)?.fleet);
        }
    }
}
