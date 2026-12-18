using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Copie locale d'une partie en ligne. L'invité fait avancer sa copie entre deux instantanés de l'hôte (déplacements
    /// fluides, production, argent) sans IA ni combats ; chaque instantané reçu remplace son contenu.
    ///
    /// L'instantané est recopié dans les objets existants plutôt que de les remplacer : la carte, le panneau de planète
    /// et la flotte sélectionnée gardent leurs références. Ce que l'invité est seul à savoir est gardé : ses planètes
    /// découvertes (brouillard de guerre) et son empire.
    /// </summary>
    public static class Replica
    {
        /// <summary>
        /// Identifiants des flottes que l'invité crée lui-même en attendant l'hôte (vaisseau colon envoyé) : très loin de
        /// ceux de l'hôte, pour ne jamais prendre la place d'une vraie flotte. Le prochain instantané les remplace.
        /// </summary>
        public const int LocalFleetIds = 1_000_000;

        static readonly HashSet<string> KeptStateFields = new()
        {
            nameof(GameState.stars), nameof(GameState.empires), nameof(GameState.fleets),
            nameof(GameState.knownStars), nameof(GameState.playerEmpireId), nameof(GameState.tutorial),
            nameof(GameState.tutorialStep), nameof(GameState.nextFleetId),
        };

        /// <summary>Prépare une partie reçue de l'hôte pour l'empire de cet appareil.</summary>
        public static void Adopt(GameState s, int empireId)
        {
            s.replica = true;
            s.playerEmpireId = empireId;
            s.knownStars.Clear(); // ce sont celles de l'hôte : le radar de l'invité refait les siennes
            s.nextFleetId = Math.Max(s.nextFleetId, LocalFleetIds);
            Diplomacy.Load(s, empireId);
        }

        /// <summary>Recopie l'instantané de l'hôte dans la copie locale.</summary>
        public static void Merge(GameState local, GameState incoming)
        {
            CopyFields(incoming, local, KeptStateFields);
            local.nextFleetId = Math.Max(incoming.nextFleetId, LocalFleetIds);

            // Planètes et empires : mêmes listes chez tout le monde (les identifiants sont les index).
            for (int i = 0; i < local.stars.Count && i < incoming.stars.Count; i++)
            {
                var st = local.stars[i];
                var queue = MergeQueue(st.queue, incoming.stars[i].queue);
                CopyFields(incoming.stars[i], st, KeptStarFields);
                st.queue.Clear();
                st.queue.AddRange(queue);
            }
            for (int i = 0; i < local.empires.Count && i < incoming.empires.Count; i++) CopyFields(incoming.empires[i], local.empires[i]);

            // Flottes : celles qui existent déjà gardent leur objet ; les nouvelles arrivent ; les disparues s'en vont.
            var byId = new Dictionary<int, FleetData>();
            foreach (var f in local.fleets) byId[f.id] = f;
            var merged = new List<FleetData>(incoming.fleets.Count);
            foreach (var f in incoming.fleets)
            {
                if (byId.TryGetValue(f.id, out var mine))
                {
                    CopyFields(f, mine);
                    merged.Add(mine);
                }
                else merged.Add(f);
            }
            local.fleets.Clear();
            local.fleets.AddRange(merged);

            // Diplomatie : chaque empire montre sa relation avec ce commandant.
            Diplomacy.Load(local, local.playerEmpireId);
        }

        static readonly HashSet<string> KeptStarFields = new() { nameof(StarData.queue) };

        /// <summary>
        /// Commandes en cours : chaque commande déjà connue garde son objet (la carte de la planète et les barres de
        /// progression les suivent), mise à jour par celle de l'hôte qui lui correspond.
        /// </summary>
        static List<ProductionItem> MergeQueue(List<ProductionItem> local, List<ProductionItem> incoming)
        {
            var pool = new List<ProductionItem>(local);
            var result = new List<ProductionItem>(incoming.Count);
            foreach (var q in incoming)
            {
                int k = pool.FindIndex(m => m.isBuilding == q.isBuilding && m.building == q.building && m.unit == q.unit
                                            && m.tileX == q.tileX && m.tileY == q.tileY);
                if (k < 0) { result.Add(q); continue; }
                var mine = pool[k];
                pool.RemoveAt(k);
                CopyFields(q, mine);
                result.Add(mine);
            }
            return result;
        }

        /// <summary>Champs sérialisés (ceux de la sauvegarde) : les mêmes que dans l'instantané.</summary>
        static readonly Dictionary<Type, FieldInfo[]> fields = new();

        static void CopyFields<T>(T from, T to, HashSet<string> except = null)
        {
            if (!fields.TryGetValue(typeof(T), out var list))
            {
                list = typeof(T).GetFields(BindingFlags.Public | BindingFlags.Instance)
                                .Where(f => !f.IsNotSerialized && !f.IsInitOnly).ToArray();
                fields[typeof(T)] = list;
            }
            foreach (var f in list)
                if (except == null || !except.Contains(f.Name)) f.SetValue(to, f.GetValue(from));
        }
    }

    /// <summary>Combats réglés en ligne (GameState.combats), racontés à chaque camp dans sa langue.</summary>
    public static class CombatLog
    {
        /// <summary>Les combats de cet empire après lastId, et le nouveau dernier identifiant vu.</summary>
        public static int Collect(GameState s, int empireId, int lastId, List<string> events)
        {
            foreach (var r in s.combats)
            {
                if (r.id <= lastId) continue;
                lastId = r.id;
                if (r.attackerId != empireId && r.defenderId != empireId) continue;
                events.Add(Describe(s, r, empireId));
            }
            return lastId;
        }

        public static string Describe(GameState s, CombatRecord r, int viewer)
        {
            bool attacking = r.attackerId == viewer;
            var enemy = s.Empire(attacking ? r.defenderId : r.attackerId);
            string them = enemy == null ? "?" : Loc.T(enemy.name);
            string place = s.Star(r.starId)?.name ?? "?";
            int lost = attacking ? r.attackerLost : r.defenderLost;
            int killed = attacking ? r.defenderLost : r.attackerLost;

            if (r.assault)
            {
                if (attacking)
                    return r.conquered ? Loc.F("{0} conquise sur les {1} !", place, them)
                                       : Loc.F("{0} : débarquement repoussé par les {1} ({2} blindés perdus).", place, them, lost);
                return r.conquered ? Loc.F("Les {0} ont pris {1} !", them, place)
                                   : Loc.F("{0} : les {1} ont été repoussés ({2} blindés détruits).", place, them, killed);
            }
            bool wiped = attacking ? r.attackerWiped : r.defenderWiped;
            bool won = attacking ? r.defenderWiped : r.attackerWiped;
            if (wiped) return Loc.F("Près de {0} : flotte détruite par les {1}.", place, them);
            if (won) return Loc.F("Près de {0} : victoire sur les {1} ({2} vaisseaux perdus).", place, them, lost);
            return Loc.F("Près de {0} : combat contre les {1} ({2} vaisseaux perdus, {3} détruits).", place, them, lost, killed);
        }
    }
}
