using System;
using System.Collections.Generic;
using System.Linq;

namespace GalacticTactics.Core
{
    /// <summary>Les trois types d'emplacement d'un modèle de vaisseau ou de blindé.</summary>
    public enum EquipSlot { Missile, Bouclier, Module }

    /// <summary>Un équipement débloqué par la recherche et monté sur un modèle d'unité.</summary>
    public class EquipDef
    {
        public string Id;
        string name;
        public string Name { get => Loc.T(name); set => name = value; }
        public EquipSlot Slot;
        public bool Ground;        // true : blindés (terrestre) ; false : vaisseaux (spatial)
        public int Attack;         // par emplacement
        public int Hull;           // par emplacement
        public int Speed;          // classe de vitesse en plus (vaisseaux, une seule fois)
        public int Range;          // portée de tir en plus (blindés, une seule fois)
        public int Cargo;          // blindés emportés en plus par vaisseau
        public bool Stealth;       // invisible aux radars ennemis
        public long Cost;          // surcoût par emplacement, ajouté au prix de chaque unité

        public string Effect
        {
            get
            {
                var p = new List<string>();
                if (Attack > 0) p.Add(Loc.F("Att. +{0}", Attack));
                if (Hull > 0) p.Add(Loc.F("Coque +{0}", Hull));
                if (Speed > 0) p.Add(Loc.F("Vit. +{0}", Speed));
                if (Range > 0) p.Add(Loc.F("Portée +{0}", Range));
                if (Cargo > 0) p.Add(Loc.F("Soute +{0} blindés", Cargo));
                if (Stealth) p.Add(Loc.T("Invisible"));
                return string.Join(" • ", p);
            }
        }
    }

    /// <summary>Équipement choisi par l'empire pour un modèle : un choix par type d'emplacement, monté sur tous ses emplacements.</summary>
    [Serializable]
    public class UnitDesign
    {
        public UnitType unit;
        public string missile;
        public string shield;
        public string module;

        public string Get(EquipSlot slot) => slot switch
        {
            EquipSlot.Missile => missile,
            EquipSlot.Bouclier => shield,
            _ => module,
        };

        public void Set(EquipSlot slot, string id)
        {
            if (slot == EquipSlot.Missile) missile = id;
            else if (slot == EquipSlot.Bouclier) shield = id;
            else module = id;
        }
    }

    /// <summary>
    /// Équipement des modèles d'unités : chaque modèle a des emplacements (missiles, boucliers, modules).
    /// L'empire choisit, pour chaque modèle, l'équipement monté ; il s'applique à toutes les unités de ce modèle
    /// (les unités déjà construites sont rééquipées, contre paiement : voir GameRules.Equip) et augmente leur prix.
    /// </summary>
    public static class Equipment
    {
        public static readonly EquipDef[] All =
        {
            // ---- Spatial ----
            new() { Id = "missile_fusion", Name = "Missiles à fusion", Slot = EquipSlot.Missile, Attack = 6, Cost = 2000 },
            new() { Id = "torpille_proton", Name = "Torpilles à protons", Slot = EquipSlot.Missile, Attack = 14, Cost = 5000 },
            new() { Id = "missile_antimatiere", Name = "Missiles antimatière", Slot = EquipSlot.Missile, Attack = 30, Cost = 12000 },
            new() { Id = "deflecteur", Name = "Déflecteur", Slot = EquipSlot.Bouclier, Hull = 40, Cost = 3000 },
            new() { Id = "bouclier_phase", Name = "Bouclier à phase", Slot = EquipSlot.Bouclier, Hull = 100, Cost = 7000 },
            new() { Id = "bouclier_quantique", Name = "Bouclier quantique", Slot = EquipSlot.Bouclier, Hull = 220, Cost = 15000 },
            new() { Id = "calculateur_tir", Name = "Calculateur de tir", Slot = EquipSlot.Module, Attack = 8, Cost = 3500 },
            // Propulseurs : tous les vaisseaux vont à la vitesse 6, seuls les propulseurs les accélèrent.
            new() { Id = "propulseur_ionique", Name = "Propulseur ionique", Slot = EquipSlot.Module, Speed = 2, Cost = 2000 },
            new() { Id = "propulseur_aux", Name = "Propulseur auxiliaire", Slot = EquipSlot.Module, Speed = 4, Cost = 4000 },
            new() { Id = "propulseur_plasma", Name = "Propulseur à plasma", Slot = EquipSlot.Module, Speed = 6, Cost = 7000 },
            new() { Id = "hyperpropulseur", Name = "Hyperpropulseur", Slot = EquipSlot.Module, Speed = 8, Cost = 12000 },
            new() { Id = "nano_reparateurs", Name = "Nano-réparateurs", Slot = EquipSlot.Module, Hull = 60, Cost = 6000 },
            new() { Id = "module_furtif", Name = "Module d'invisibilité", Slot = EquipSlot.Module, Stealth = true, Cost = 9000 },
            new() { Id = "soute_blindes", Name = "Soute à blindés", Slot = EquipSlot.Module, Cargo = 2, Cost = 5000 },

            // ---- Terrestre ----
            new() { Id = "lance_roquettes", Name = "Lance-roquettes", Slot = EquipSlot.Missile, Ground = true, Attack = 5, Cost = 1500 },
            new() { Id = "missile_guide", Name = "Missiles guidés", Slot = EquipSlot.Missile, Ground = true, Attack = 12, Cost = 3500 },
            new() { Id = "canon_plasma", Name = "Canons à plasma", Slot = EquipSlot.Missile, Ground = true, Attack = 22, Cost = 7000 },
            new() { Id = "blindage_reactif", Name = "Blindage réactif", Slot = EquipSlot.Bouclier, Ground = true, Hull = 30, Cost = 2000 },
            new() { Id = "bouclier_personnel", Name = "Bouclier personnel", Slot = EquipSlot.Bouclier, Ground = true, Hull = 80, Cost = 5000 },
            new() { Id = "optiques_visee", Name = "Optiques de visée", Slot = EquipSlot.Module, Ground = true, Attack = 6, Cost = 2500 },
            new() { Id = "auto_reparation", Name = "Autoréparation", Slot = EquipSlot.Module, Ground = true, Hull = 40, Cost = 3500 },
            // Tourelles (emplacements d'armes) et modules de portée
            new() { Id = "tourelle_canon", Name = "Tourelle à canon", Slot = EquipSlot.Missile, Ground = true, Attack = 8, Cost = 2500 },
            new() { Id = "tourelle_lourde", Name = "Tourelle lourde", Slot = EquipSlot.Missile, Ground = true, Attack = 18, Cost = 6000 },
            new() { Id = "tourelle_double", Name = "Tourelle double", Slot = EquipSlot.Missile, Ground = true, Attack = 30, Cost = 11000 },
            new() { Id = "telemetre", Name = "Télémètre laser", Slot = EquipSlot.Module, Ground = true, Range = 2, Cost = 2500 },
            new() { Id = "radar_tir", Name = "Radar de tir", Slot = EquipSlot.Module, Ground = true, Range = 4, Cost = 5000 },
            new() { Id = "guidage_satellite", Name = "Guidage satellite", Slot = EquipSlot.Module, Ground = true, Range = 7, Cost = 9000 },
        };

        static readonly Dictionary<string, EquipDef> byId = All.ToDictionary(d => d.Id);

        static Equipment()
        {
            foreach (var d in All) d.Cost = (long)(d.Cost * GameConfig.CostScale); // même rythme que les unités
        }
        public static EquipDef Get(string id) => !string.IsNullOrEmpty(id) && byId.TryGetValue(id, out var d) ? d : null;

        public static string SlotName(EquipSlot s, bool plural) => Loc.T(s switch
        {
            EquipSlot.Missile => plural ? "Missiles" : "Missile",
            EquipSlot.Bouclier => plural ? "Boucliers" : "Bouclier",
            _ => plural ? "Modules" : "Module",
        });

        public static int Slots(UnitDef u, EquipSlot s) => s switch
        {
            EquipSlot.Missile => u.MissileSlots,
            EquipSlot.Bouclier => u.ShieldSlots,
            _ => u.ModuleSlots,
        };

        /// <summary>Technologie qui débloque cet équipement (null si aucune).</summary>
        public static TechDef TechFor(string id) => Research.Techs.FirstOrDefault(t => t.Equipment.Contains(id));

        public static bool IsUnlocked(EmpireData e, string id)
        {
            var t = TechFor(id);
            return t == null || Research.Knows(e, t.Id);
        }

        /// <summary>Équipements montables sur ce modèle et déjà découverts par l'empire.</summary>
        public static IEnumerable<EquipDef> Available(EmpireData e, UnitDef u, EquipSlot s) =>
            All.Where(d => d.Slot == s && d.Ground == !u.IsShip && IsUnlocked(e, d.Id)
                           && (d.Cargo == 0 || u.Carry > 0)); // soute : seulement sur les navires qui transportent des blindés

        public static UnitDesign Design(EmpireData e, UnitType u, bool create = false)
        {
            if (e == null) return null;
            e.designs ??= new List<UnitDesign>();
            var d = e.designs.FirstOrDefault(x => x.unit == u);
            if (d == null && create)
            {
                d = new UnitDesign { unit = u };
                e.designs.Add(d);
            }
            return d;
        }

        /// <summary>Équipements réellement montés (inconnus ou incompatibles ignorés).</summary>
        static IEnumerable<(EquipDef def, int slots)> Mounted(EmpireData e, UnitDef u)
        {
            var d = Design(e, u.Type);
            if (d == null) yield break;
            foreach (EquipSlot s in Enum.GetValues(typeof(EquipSlot)))
            {
                int n = Slots(u, s);
                var eq = Get(d.Get(s));
                if (n > 0 && eq != null && eq.Slot == s && eq.Ground == !u.IsShip) yield return (eq, n);
            }
        }

        public static int Attack(EmpireData e, UnitType t)
        {
            var u = GameConfig.Units[t];
            return u.Attack + Mounted(e, u).Sum(m => m.def.Attack * m.slots);
        }

        public static int Hull(EmpireData e, UnitType t)
        {
            var u = GameConfig.Units[t];
            return u.Hull + Mounted(e, u).Sum(m => m.def.Hull * m.slots);
        }

        public static int SpeedClass(EmpireData e, UnitType t)
        {
            var u = GameConfig.Units[t];
            return Math.Max(1, u.SpeedClass + (u.IsShip ? RaceCatalog.Of(e).ShipSpeedBonus : 0) + Mounted(e, u).Sum(m => m.def.Speed));
        }

        /// <summary>Le modèle porte-t-il un module d'invisibilité ?</summary>
        public static bool IsStealthy(EmpireData e, UnitType t) =>
            e != null && Mounted(e, GameConfig.Units[t]).Any(m => m.def.Stealth);

        /// <summary>
        /// Flotte invisible aux radars ennemis : tous ses navires portent un module d'invisibilité. Les chasseurs,
        /// qui n'ont pas de module, sont cachés par les navires qu'ils escortent ; seuls, ils restent visibles.
        /// </summary>
        public static bool IsStealthy(EmpireData e, FleetData f)
        {
            var main = f.Ships.Where(t => !GameConfig.Units[t].IsFighter).ToList();
            return e != null && main.Count > 0 && main.All(t => IsStealthy(e, t));
        }

        /// <summary>Portée de tir d'un modèle de blindé (portée de base 0, augmentée par les modules de portée).</summary>
        public static int Range(EmpireData e, UnitType t) => Mounted(e, GameConfig.Units[t]).Sum(m => m.def.Range);

        /// <summary>
        /// Blindés que transporte un vaisseau de ce modèle : sa capacité de base (destroyer 1, corvette 2, amiral 4),
        /// plus ses soutes (module cargo). Les chasseurs et le vaisseau colon n'en transportent pas.
        /// </summary>
        public static int Capacity(EmpireData e, UnitType t)
        {
            var u = GameConfig.Units[t];
            return u.Carry <= 0 ? 0 : u.Carry + Mounted(e, u).Sum(m => m.def.Cargo * m.slots);
        }

        /// <summary>Blindés que peut transporter toute la flotte.</summary>
        public static int Capacity(EmpireData e, FleetData f) => f.Ships.Sum(t => Capacity(e, t));

        public static long UnitCost(EmpireData e, UnitType t)
        {
            var u = GameConfig.Units[t];
            // Prix d'une commande : une unité, ou toute une escadrille de chasseurs (équipement monté sur chacun).
            // La race ne change que le prix du blindé lui-même, pas celui de son équipement.
            long price = u.IsShip ? u.Cost : (long)Math.Round(u.Cost * RaceCatalog.Of(e).TankCostMultiplier);
            return price + Mounted(e, u).Sum(m => m.def.Cost * m.slots) * u.Group;
        }

        // ---- Accès par identifiant d'empire (règles qui n'ont que la flotte) ----

        static readonly Dictionary<int, EmpireData> empires = new();

        public static void Sync(GameState s)
        {
            empires.Clear();
            foreach (var e in s.empires) empires[e.id] = e;
        }

        /// <summary>Empire portant cet identifiant dans la partie en cours (null sinon).</summary>
        public static EmpireData Empire(int id) => empires.TryGetValue(id, out var e) ? e : null;

        public static int SpeedClass(int empireId, UnitType t) =>
            empires.TryGetValue(empireId, out var e) ? SpeedClass(e, t) : GameConfig.Units[t].SpeedClass;
    }
}
