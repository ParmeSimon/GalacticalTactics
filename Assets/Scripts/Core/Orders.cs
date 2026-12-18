using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Ordre du joueur. Numéros fixes : ils passent par le réseau.</summary>
    public enum OrderType
    {
        Build = 1, Demolish = 2, CancelProduction = 3, Recruit = 4, Equip = 5, UpgradeRadar = 6,
        Move = 7, MoveTo = 8, Join = 9, Embark = 10, Disembark = 11, SendColonist = 12, SetTax = 13,
        StartResearch = 14, StopResearch = 15,
        Propose = 16, Answer = 17, Give = 18, DeclareWar = 19,
    }

    /// <summary>Un ordre, avec tout ce qu'il faut pour le rejouer sur un autre appareil (identifiants, pas d'objets).</summary>
    [Serializable]
    public class GameCommand
    {
        public OrderType type;
        public int empireId;
        public int a = -1, b = -1, c = -1; // planète, flotte, index, type… selon l'ordre
        public float x, y;
        public string text;                // technologie, équipement
    }

    /// <summary>
    /// Toutes les actions du joueur sur la partie passent par ici plutôt que par GameRules directement.
    /// En solo et chez l'hôte d'une partie en ligne, l'ordre est simplement appliqué. Chez un invité, il est appliqué
    /// tout de suite sur sa copie (l'interface réagit sans attendre) puis envoyé à l'hôte par Sink : c'est la version
    /// de l'hôte qui compte, son prochain instantané corrige la copie au besoin.
    /// </summary>
    public static class Orders
    {
        /// <summary>Invité d'une partie en ligne : envoie l'ordre à l'hôte. Null en solo et chez l'hôte.</summary>
        public static Action<GameCommand> Sink;

        // ---------------- Ordres de l'interface (empire du joueur de cet appareil) ----------------

        public static bool Build(GameState s, StarData star, BuildingType b, Vector2Int? at = null) =>
            Issue(s, new GameCommand { type = OrderType.Build, a = star.id, b = (int)b, c = at.HasValue ? 1 : 0, x = at?.x ?? 0, y = at?.y ?? 0 });

        public static bool Demolish(GameState s, StarData star, int index) =>
            Issue(s, new GameCommand { type = OrderType.Demolish, a = star.id, b = index });

        public static bool CancelProduction(GameState s, StarData star, ProductionItem item) =>
            Issue(s, new GameCommand { type = OrderType.CancelProduction, a = star.id, b = star.queue.IndexOf(item) });

        public static bool Recruit(GameState s, StarData star, UnitType u) =>
            Issue(s, new GameCommand { type = OrderType.Recruit, a = star.id, b = (int)u });

        public static bool Equip(GameState s, UnitType t, EquipSlot slot, string id) =>
            Issue(s, new GameCommand { type = OrderType.Equip, a = (int)t, b = (int)slot, text = id });

        public static bool StartRadarUpgrade(GameState s) => Issue(s, new GameCommand { type = OrderType.UpgradeRadar });

        public static void OrderMove(GameState s, FleetData f, StarData target) =>
            Issue(s, new GameCommand { type = OrderType.Move, a = target.id, b = f.id });

        public static void OrderMoveTo(GameState s, FleetData f, Vector2 point) =>
            Issue(s, new GameCommand { type = OrderType.MoveTo, b = f.id, x = point.x, y = point.y });

        public static bool OrderJoin(GameState s, FleetData f, FleetData target) =>
            Issue(s, new GameCommand { type = OrderType.Join, b = f.id, c = target.id });

        public static void Embark(GameState s, FleetData f) => Issue(s, new GameCommand { type = OrderType.Embark, b = f.id });

        public static void Disembark(GameState s, FleetData f) => Issue(s, new GameCommand { type = OrderType.Disembark, b = f.id });

        /// <summary>Envoie un vaisseau colon de cette flotte vers la planète ; renvoie le colon parti (null si refusé).</summary>
        public static FleetData SendColonist(GameState s, FleetData from, StarData target, List<string> events = null)
        {
            var cmd = new GameCommand { type = OrderType.SendColonist, a = target.id, b = from.id };
            return Issue(s, cmd, events) ? lastColonist : null;
        }

        public static void SetTax(GameState s, StarData st, int level) =>
            Issue(s, new GameCommand { type = OrderType.SetTax, a = st.id, b = level });

        public static bool StartResearch(GameState s, TechDef t) =>
            Issue(s, new GameCommand { type = OrderType.StartResearch, text = t.Id });

        public static void StopResearch(GameState s) => Issue(s, new GameCommand { type = OrderType.StopResearch });

        // Diplomatie (a : l'autre empire)
        public static bool Propose(GameState s, EmpireData other, Treaty t) =>
            Issue(s, new GameCommand { type = OrderType.Propose, a = other.id, b = (int)t });

        public static bool Answer(GameState s, EmpireData other, bool accept) =>
            Issue(s, new GameCommand { type = OrderType.Answer, a = other.id, b = accept ? 1 : 0 });

        public static bool Give(GameState s, EmpireData other, long money) =>
            Issue(s, new GameCommand { type = OrderType.Give, a = other.id, text = money.ToString(System.Globalization.CultureInfo.InvariantCulture) });

        public static bool DeclareWar(GameState s, EmpireData other) =>
            Issue(s, new GameCommand { type = OrderType.DeclareWar, a = other.id });

        static bool Issue(GameState s, GameCommand cmd, List<string> events = null)
        {
            cmd.empireId = s.playerEmpireId;
            if (!Apply(s, cmd, events)) return false;
            Sink?.Invoke(cmd);
            return true;
        }

        static FleetData lastColonist;

        // ---------------- Application ----------------

        /// <summary>
        /// Applique l'ordre pour l'empire qui l'a donné (cmd.empireId) : l'hôte s'en sert pour les ordres reçus de ses invités.
        /// Refuse tout ce qui ne lui appartient pas (planète, flotte). Les règles lisent « le joueur » (s.Player) : le temps de
        /// l'ordre, c'est cet empire.
        /// </summary>
        public static bool Apply(GameState s, GameCommand cmd, List<string> events = null)
        {
            var e = s.Empire(cmd.empireId);
            if (e == null || !e.isPlayer) return false;
            int viewer = s.playerEmpireId;
            s.playerEmpireId = e.id;
            try { return Run(s, e, cmd, events); }
            catch (Exception ex)
            {
                // Un ordre devenu impossible (index décalé par un instantané…) ne doit jamais arrêter la partie.
                Debug.LogWarning($"Ordre {cmd.type} ignoré : {ex.Message}");
                return false;
            }
            finally { s.playerEmpireId = viewer; }
        }

        static bool Run(GameState s, EmpireData e, GameCommand cmd, List<string> events)
        {
            StarData Mine(int id) => s.Star(id) is { } st && st.ownerId == e.id ? st : null;
            FleetData MyFleet(int id) => s.fleets.Find(f => f.id == id && f.ownerId == e.id);

            switch (cmd.type)
            {
                case OrderType.Build:
                {
                    var st = Mine(cmd.a);
                    if (st == null || !Enum.IsDefined(typeof(BuildingType), cmd.b)) return false;
                    Vector2Int? at = cmd.c == 1 ? new Vector2Int((int)cmd.x, (int)cmd.y) : null;
                    return GameRules.Build(s, st, (BuildingType)cmd.b, at);
                }
                case OrderType.Demolish:
                {
                    var st = Mine(cmd.a);
                    return st != null && cmd.b >= 0 && cmd.b < st.buildings.Count && GameRules.Demolish(s, st, cmd.b);
                }
                case OrderType.CancelProduction:
                {
                    var st = Mine(cmd.a);
                    if (st == null || cmd.b < 0 || cmd.b >= st.queue.Count) return false;
                    return GameRules.CancelProduction(s, st, st.queue[cmd.b]);
                }
                case OrderType.Recruit:
                {
                    var st = Mine(cmd.a);
                    return st != null && Enum.IsDefined(typeof(UnitType), cmd.b) && GameRules.Recruit(s, st, (UnitType)cmd.b);
                }
                case OrderType.Equip:
                    return Enum.IsDefined(typeof(UnitType), cmd.a) && Enum.IsDefined(typeof(EquipSlot), cmd.b)
                           && GameRules.Equip(s, e, (UnitType)cmd.a, (EquipSlot)cmd.b, cmd.text);
                case OrderType.UpgradeRadar:
                    return GameRules.StartRadarUpgrade(e);
                case OrderType.Move:
                {
                    var f = MyFleet(cmd.b);
                    var target = s.Star(cmd.a);
                    if (f == null || target == null) return false;
                    GameRules.OrderMove(f, target);
                    return true;
                }
                case OrderType.MoveTo:
                {
                    var f = MyFleet(cmd.b);
                    if (f == null || !float.IsFinite(cmd.x) || !float.IsFinite(cmd.y)) return false;
                    // Un point hors de la carte (ordre trafiqué) est ramené sur son bord.
                    GameRules.OrderMoveTo(f, new Vector2(Mathf.Clamp(cmd.x, 0f, s.width), Mathf.Clamp(cmd.y, 0f, s.height)));
                    return true;
                }
                case OrderType.Join:
                {
                    var f = MyFleet(cmd.b);
                    var target = MyFleet(cmd.c);
                    return f != null && target != null && GameRules.OrderJoin(s, f, target);
                }
                case OrderType.Embark:
                {
                    var f = MyFleet(cmd.b);
                    if (f == null) return false;
                    GameRules.Embark(s, f);
                    return true;
                }
                case OrderType.Disembark:
                {
                    var f = MyFleet(cmd.b);
                    if (f == null) return false;
                    GameRules.Disembark(s, f);
                    return true;
                }
                case OrderType.SendColonist:
                {
                    var f = MyFleet(cmd.b);
                    var target = s.Star(cmd.a);
                    if (f == null || target == null || !f.Ships.Contains(UnitType.VaisseauColon)) return false;
                    lastColonist = GameRules.SendColonist(s, f, target, events);
                    return true;
                }
                case OrderType.SetTax:
                {
                    var st = Mine(cmd.a);
                    if (st == null) return false;
                    Population.SetTax(st, cmd.b);
                    return true;
                }
                case OrderType.StartResearch:
                {
                    var t = Research.Get(cmd.text);
                    return t != null && Research.Start(s, e, t);
                }
                case OrderType.StopResearch:
                    Research.Stop(e);
                    return true;
                case OrderType.Propose:
                case OrderType.Answer:
                case OrderType.Give:
                case OrderType.DeclareWar:
                {
                    var other = s.Empire(cmd.a);
                    if (other == null || other == e) return false;
                    bool done = false;
                    Diplomacy.View(s, e.id, () => done = cmd.type switch
                    {
                        OrderType.Propose => Diplomacy.Propose(s, other, (Treaty)cmd.b),
                        OrderType.Answer => Diplomacy.Answer(s, other, cmd.b == 1),
                        OrderType.Give => long.TryParse(cmd.text, System.Globalization.NumberStyles.Integer,
                                              System.Globalization.CultureInfo.InvariantCulture, out long money)
                                          && Diplomacy.Give(s, other, money),
                        _ => Diplomacy.DeclareWar(s, other),
                    });
                    return done;
                }
                default:
                    return false;
            }
        }
    }
}
