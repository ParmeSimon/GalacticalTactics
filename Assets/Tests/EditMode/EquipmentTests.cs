using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Équipement par modèle, verrouillé : chaque modèle a des emplacements missiles / boucliers / modules ;
    /// l'équipement monté s'ajoute par emplacement (la vitesse une seule fois) et augmente le prix ;
    /// les blindés ne prennent que de l'équipement terrestre, les vaisseaux que du spatial.
    /// </summary>
    public class EquipmentTests
    {
        /// <summary>Identifiants enregistrés dans les sauvegardes (modèles équipés) : à ne jamais supprimer ni renommer.</summary>
        static readonly string[] SavedIds =
        {
            "missile_fusion", "torpille_proton", "missile_antimatiere", "deflecteur", "bouclier_phase", "bouclier_quantique",
            "calculateur_tir", "propulseur_aux", "nano_reparateurs",
            "lance_roquettes", "missile_guide", "canon_plasma", "blindage_reactif", "bouclier_personnel", "optiques_visee", "auto_reparation",
        };

        EmpireData e;

        [SetUp]
        public void SetUp()
        {
            var s = TestGame.New();
            e = s.Player;
            e.designs.Clear();
        }

        [Test]
        public void IdentifiantsDesSauvegardesToujoursPresents()
        {
            var missing = SavedIds.Where(id => Equipment.Get(id) == null).ToList();
            Assert.IsEmpty(missing, "équipements disparus : " + string.Join(", ", missing));
        }

        [Test]
        public void SansEquipement_ModeleDeBase()
        {
            foreach (var u in GameConfig.Units.Values)
            {
                Assert.AreEqual(u.Attack, Equipment.Attack(e, u.Type), u.Name);
                Assert.AreEqual(u.Hull, Equipment.Hull(e, u.Type), u.Name);
                Assert.AreEqual(u.Cost, Equipment.UnitCost(e, u.Type), u.Name);
            }
        }

        [Test]
        public void Transport_Destroyer1_Corvette2_Amiral4_PlusAvecUneSoute()
        {
            Assert.AreEqual(1, Equipment.Capacity(e, UnitType.Destroyer));
            Assert.AreEqual(2, Equipment.Capacity(e, UnitType.Corvette));
            Assert.AreEqual(4, Equipment.Capacity(e, UnitType.VaisseauAmiral));
            Assert.AreEqual(0, Equipment.Capacity(e, UnitType.Chasseur), "les chasseurs ne transportent pas");
            Assert.AreEqual(0, Equipment.Capacity(e, UnitType.VaisseauColon));

            Equipment.Design(e, UnitType.Corvette, create: true).Set(EquipSlot.Module, "soute_blindes");
            Assert.Greater(Equipment.Capacity(e, UnitType.Corvette), 2, "la soute en ajoute");
            Equipment.Design(e, UnitType.Chasseur, create: true).Set(EquipSlot.Module, "soute_blindes");
            Assert.AreEqual(0, Equipment.Capacity(e, UnitType.Chasseur), "pas de soute sur un chasseur");
        }

        [Test]
        public void Chasseurs_DuPlusFaibleAuPlusFort_ChasseurSuperChasseurIntercepteur()
        {
            var order = new[] { UnitType.Chasseur, UnitType.SuperChasseur, UnitType.Intercepteur };
            for (int i = 1; i < order.Length; i++)
            {
                var weak = GameConfig.Units[order[i - 1]];
                var strong = GameConfig.Units[order[i]];
                Assert.Greater(strong.Attack + strong.Hull, weak.Attack + weak.Hull, $"{strong.Name} > {weak.Name}");
                Assert.GreaterOrEqual(strong.Attack, weak.Attack, $"{strong.Name} : attaque");
                Assert.Greater(strong.Hull, weak.Hull, $"{strong.Name} : coque");
            }
        }

        [Test]
        public void PrixReelsDesVaisseaux()
        {
            var prices = new (UnitType unit, long cost)[]
            {
                (UnitType.Chasseur, 20000), (UnitType.SuperChasseur, 35000), (UnitType.Intercepteur, 60000), // l'escadrille de 5
                (UnitType.Destroyer, 85000), (UnitType.DestroyerLourd, 105000), (UnitType.Corvette, 150000),
                (UnitType.CorvetteLourde, 200000), (UnitType.VaisseauAmiral, 300000), (UnitType.VaisseauColon, 120000),
            };
            foreach (var (unit, cost) in prices) Assert.AreEqual(cost, Equipment.UnitCost(e, unit), unit.ToString());
        }

        [Test]
        public void Chasseurs_SansModule_MemeDansUneAncienneSauvegarde()
        {
            foreach (var u in GameConfig.Units.Values.Where(x => x.IsFighter))
            {
                Assert.AreEqual(0, u.ModuleSlots, u.Name);
                Equipment.Design(e, u.Type, create: true).Set(EquipSlot.Module, "propulseur_aux");
                Assert.AreEqual(u.SpeedClass, Equipment.SpeedClass(e, u.Type), u.Name + " : module ignoré");
                Assert.AreEqual(u.Cost, Equipment.UnitCost(e, u.Type), u.Name + " : module non facturé");
            }
        }

        [Test]
        public void Invisibilite_LesChasseursSuiventLesNaviresQuIlsEscortent()
        {
            var escorted = new FleetData { type = UnitType.Destroyer, ships = new() { UnitType.Destroyer, UnitType.Chasseur } };
            var alone = new FleetData { type = UnitType.Chasseur, ships = new() { UnitType.Chasseur } };
            Assert.IsFalse(Equipment.IsStealthy(e, escorted), "sans module");
            Equipment.Design(e, UnitType.Destroyer, create: true).Set(EquipSlot.Module, "module_furtif");
            Assert.IsTrue(Equipment.IsStealthy(e, escorted), "destroyer furtif et son escorte");
            Assert.IsFalse(Equipment.IsStealthy(e, alone), "chasseurs seuls");
        }

        [Test]
        public void Equipement_SAjouteParEmplacement_VitesseUneFois()
        {
            var u = GameConfig.Units[UnitType.Destroyer];
            var missile = Equipment.Get("missile_fusion");
            var shield = Equipment.Get("deflecteur");
            var engine = Equipment.Get("propulseur_aux");
            var d = Equipment.Design(e, u.Type, create: true);
            d.Set(EquipSlot.Missile, missile.Id);
            d.Set(EquipSlot.Bouclier, shield.Id);
            d.Set(EquipSlot.Module, engine.Id);

            Assert.AreEqual(u.Attack + missile.Attack * u.MissileSlots, Equipment.Attack(e, u.Type));
            Assert.AreEqual(u.Hull + shield.Hull * u.ShieldSlots, Equipment.Hull(e, u.Type));
            Assert.AreEqual(u.SpeedClass + engine.Speed, Equipment.SpeedClass(e, u.Type));
            Assert.AreEqual(u.Cost + missile.Cost * u.MissileSlots + shield.Cost * u.ShieldSlots + engine.Cost * u.ModuleSlots,
                            Equipment.UnitCost(e, u.Type));
        }

        [Test]
        public void Blindes_EquipementTerrestreSeulement()
        {
            foreach (var eq in Equipment.All) e.techs.Add(Equipment.TechFor(eq.Id).Id); // tout découvert
            foreach (var u in GameConfig.Units.Values)
                foreach (EquipSlot slot in System.Enum.GetValues(typeof(EquipSlot)))
                    foreach (var eq in Equipment.Available(e, u, slot))
                        Assert.AreEqual(!u.IsShip, eq.Ground, $"{eq.Id} proposé sur {u.Name}");
        }

        [Test]
        public void EquipementIncompatible_Ignore()
        {
            var d = Equipment.Design(e, UnitType.Blinde, create: true);
            d.Set(EquipSlot.Missile, "missile_fusion"); // équipement spatial sur un blindé
            Assert.AreEqual(GameConfig.Units[UnitType.Blinde].Attack, Equipment.Attack(e, UnitType.Blinde));
            Assert.AreEqual(GameConfig.Units[UnitType.Blinde].Cost, Equipment.UnitCost(e, UnitType.Blinde));
        }

        [Test]
        public void ChaqueEquipementADebloquerDansSonDomaine()
        {
            foreach (var eq in Equipment.All)
            {
                var t = Equipment.TechFor(eq.Id);
                Assert.IsNotNull(t, eq.Id);
                Assert.AreEqual(eq.Ground ? TechCategory.Terrestre : TechCategory.Spatial, t.Category, eq.Id);
            }
        }

        [Test]
        public void EquipementNonDecouvert_PasPropose()
        {
            var u = GameConfig.Units[UnitType.Destroyer];
            var eq = Equipment.Get("missile_antimatiere");
            e.techs.Remove(Equipment.TechFor(eq.Id).Id);
            CollectionAssert.DoesNotContain(Equipment.Available(e, u, EquipSlot.Missile).ToList(), eq);
        }
    }
}
