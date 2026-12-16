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
