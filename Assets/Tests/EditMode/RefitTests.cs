using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>Changer l'équipement d'un modèle se paie pour chaque unité déjà construite.</summary>
    public class RefitTests
    {
        GameState s;
        EmpireData e;
        StarData cap;

        [SetUp]
        public void SetUp()
        {
            s = TestGame.New(Difficulty.Moyen, seed: 777);
            TestGame.Solo(s);
            TestGame.Learn(s, "missiles");
            e = s.Player;
            e.money = 1_000_000;
            cap = TestGame.Factory(s);
            s.fleets.Clear();
        }

        void Fleet(int owner, params UnitType[] ships) => s.fleets.Add(new FleetData
        {
            id = s.nextFleetId++, ownerId = owner, type = ships[0], ships = new List<UnitType>(ships), Position = cap.Position,
        });

        static long PerUnit(UnitType t, string id) => Equipment.Get(id).Cost * GameConfig.Units[t].MissileSlots;

        [Test]
        public void Prix_ParUniteDejaConstruite_ToutesFlottesConfondues()
        {
            Fleet(e.id, UnitType.Destroyer, UnitType.Destroyer, UnitType.Corvette);
            Fleet(e.id, UnitType.Destroyer);
            Fleet(1, UnitType.Destroyer); // ennemi : non compté
            long cost = 3 * PerUnit(UnitType.Destroyer, "missile_fusion");
            Assert.AreEqual(cost, GameRules.RefitCost(s, e, UnitType.Destroyer, EquipSlot.Missile, "missile_fusion"));
            Assert.IsTrue(GameRules.Equip(s, e, UnitType.Destroyer, EquipSlot.Missile, "missile_fusion"));
            Assert.AreEqual(1_000_000 - cost, e.money, 0.01);
            // Déjà monté : rien à repayer. Retirer : gratuit et sans remboursement.
            Assert.AreEqual(0, GameRules.RefitCost(s, e, UnitType.Destroyer, EquipSlot.Missile, "missile_fusion"));
            Assert.IsTrue(GameRules.Equip(s, e, UnitType.Destroyer, EquipSlot.Missile, null));
            Assert.AreEqual(1_000_000 - cost, e.money, 0.01);
        }

        [Test]
        public void FondsInsuffisants_RienNeChange()
        {
            Fleet(e.id, UnitType.Destroyer);
            e.money = PerUnit(UnitType.Destroyer, "missile_fusion") - 1;
            double before = e.money;
            Assert.IsFalse(GameRules.Equip(s, e, UnitType.Destroyer, EquipSlot.Missile, "missile_fusion"));
            Assert.AreEqual(before, e.money);
            Assert.IsNull(Equipment.Design(e, UnitType.Destroyer)?.Get(EquipSlot.Missile));
        }

        [Test]
        public void AucuneUnite_GratuitMemeSansArgent()
        {
            e.money = 0;
            Assert.IsTrue(GameRules.Equip(s, e, UnitType.Destroyer, EquipSlot.Missile, "missile_fusion"));
            Assert.AreEqual(0, e.money);
        }

        [Test]
        public void EquipementInconnuOuNonDecouvert_Refuse()
        {
            Assert.IsFalse(GameRules.Equip(s, e, UnitType.Destroyer, EquipSlot.Missile, "missile_antimatiere"));
            Assert.IsFalse(GameRules.Equip(s, e, UnitType.Chasseur, EquipSlot.Module, "soute_blindes"));
        }

        [Test]
        public void CommandeEnCours_PasseAuNouveauPrix()
        {
            GameRules.Recruit(s, cap, UnitType.Destroyer);
            GameRules.Equip(s, e, UnitType.Destroyer, EquipSlot.Missile, "missile_fusion");
            var q = cap.queue.Single();
            Assert.AreEqual(Equipment.UnitCost(e, UnitType.Destroyer), q.total, 0.5f);
            GameRules.Equip(s, e, UnitType.Destroyer, EquipSlot.Missile, null);
            Assert.AreEqual(GameConfig.Units[UnitType.Destroyer].Cost, q.total, 0.5f);
        }

        [Test]
        public void Blindes_EnGarnisonSontComptes()
        {
            cap.armored = 0;
            cap.garrison.Clear();
            int others = GameRules.UnitsInService(s, e, UnitType.Blinde);
            GameRules.AddGround(cap, UnitType.Blinde);
            GameRules.AddGround(cap, UnitType.Blinde);
            GameRules.AddGround(cap, UnitType.CharLourd);
            Assert.AreEqual(others + 2, GameRules.UnitsInService(s, e, UnitType.Blinde));
        }
    }
}
