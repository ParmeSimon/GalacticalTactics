using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Radar et brouillard de guerre du joueur.
    /// Chaque planète possédée émet un radar (cercle autour d'elle), chaque vaisseau un petit radar,
    /// d'autant plus court qu'il est loin des radars des planètes (GameConfig.ShipRadar).
    /// - Une planète entrée une fois dans le radar devient connue (et le reste).
    /// - Un vaisseau ennemi n'est visible que tant qu'il est dans le radar.
    /// </summary>
    public class Visibility
    {
        readonly GameState s;
        readonly HashSet<int> known;
        readonly List<(Vector2 pos, float r)> sources = new();

        public readonly HashSet<int> starsInRadar = new();
        public readonly HashSet<int> visibleFleets = new();

        /// <summary>Incrémenté à chaque changement de ce qui est connu ou possédé (pour redessiner les radars).</summary>
        public int Revision { get; private set; }

        public Visibility(GameState state)
        {
            s = state;
            known = new HashSet<int>(s.knownStars);
            Update(null);
        }

        public bool IsKnown(int starId) => known.Contains(starId);
        public bool IsStarVisible(StarData st) => st.ownerId == s.playerEmpireId || known.Contains(st.id);
        public bool IsFleetVisible(FleetData f) => visibleFleets.Contains(f.id);

        /// <summary>Le radar de cette planète sert-il au joueur ? Les siennes, et celles de ses alliés qui les partagent.</summary>
        public bool GivesRadar(StarData st) => st.ownerId == s.playerEmpireId || (st.IsOwned && Diplomacy.Allied(s, s.playerEmpireId, st.ownerId));

        public IEnumerable<(Vector2 pos, float r)> Sources => sources;

        /// <summary>Recalcule les radars. events == null : pas de notification (chargement de partie).</summary>
        public void Update(List<string> events)
        {
            int pid = s.playerEmpireId;
            sources.Clear();
            int ownedHash = 17;
            foreach (var st in s.stars)
            {
                if (!GivesRadar(st)) continue;
                sources.Add((st.Position, GameConfig.Radar(s, st)));
                ownedHash = ownedHash * 31 + st.id;
            }
            foreach (var f in s.fleets)
            {
                if (f.ownerId != pid) continue;
                float r = GameConfig.ShipRadar(s, f); // plus court loin de chez soi
                if (r > 0f) sources.Add((f.Position, r)); // radar éteint : ne voit plus rien, même tout près
            }

            // Planètes
            starsInRadar.Clear();
            bool changed = false;
            foreach (var st in s.stars)
            {
                if (!InRadar(st.Position)) continue;
                starsInRadar.Add(st.id);
                if (known.Add(st.id))
                {
                    s.knownStars.Add(st.id);
                    changed = true;
                    if (events != null && st.ownerId != pid) events.Add(Loc.F("Planète détectée : {0}.", st.name));
                }
            }

            // Premier contact : une planète connue ou une flotte repérée appartient à un rival.
            foreach (var st in s.stars)
                if (st.IsOwned && st.ownerId != pid && known.Contains(st.id)) Diplomacy.Meet(s, s.Empire(st.ownerId), events);

            // Vaisseaux
            foreach (var f in s.fleets)
            {
                // Une flotte entièrement équipée de modules d'invisibilité échappe aux radars.
                bool vis = f.ownerId == pid || (InRadar(f.Position) && !Equipment.IsStealthy(s.Empire(f.ownerId), f));
                if (vis) Diplomacy.Meet(s, s.Empire(f.ownerId), events);
                if (vis && visibleFleets.Add(f.id) && f.ownerId != pid && events != null)
                    events.Add(Loc.F("Vaisseau {0} détecté près de {1}.", Loc.T(s.Empire(f.ownerId).name), NearestOwned(f.Position)));
                else if (!vis) visibleFleets.Remove(f.id);
            }
            visibleFleets.RemoveWhere(id => s.fleets.Find(f => f.id == id) == null);

            // Le dessin des radars dépend des planètes possédées (toutes) et connues.
            int ownershipHash = 0;
            foreach (var st in s.stars)
                ownershipHash = ownershipHash * 7 + st.ownerId + 2 + (st.Has(BuildingType.CentreColonie) ? 1000 : 0); // radar allumé à la fin du centre
            foreach (var e in s.empires) ownershipHash = ownershipHash * 5 + e.radarLevel;
            int sig = ownedHash ^ ownershipHash ^ known.Count;
            if (changed || sig != lastSig) { lastSig = sig; Revision++; }
        }

        int lastSig;

        bool InRadar(Vector2 p)
        {
            foreach (var (pos, r) in sources)
                if ((p - pos).sqrMagnitude <= r * r) return true;
            return false;
        }

        string NearestOwned(Vector2 p)
        {
            StarData best = null;
            float bd = float.MaxValue;
            foreach (var st in s.stars)
            {
                if (st.ownerId != s.playerEmpireId) continue;
                float d = (st.Position - p).sqrMagnitude;
                if (d < bd) { bd = d; best = st; }
            }
            return best != null ? best.name : Loc.T("vos frontières");
        }
    }
}
