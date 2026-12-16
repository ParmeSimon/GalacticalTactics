using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Regroupe les planètes voisines en constellations et les nomme « Sol 1 », « Sol 2 »…
    /// Une constellation est un amas de planètes proches, jamais dispersé sur la carte.
    /// Chaque race commence dans sa constellation d'origine (les Solariens dans Sol), sa capitale porte le numéro 1.
    /// </summary>
    public static class Constellations
    {
        /// <summary>Taille moyenne visée d'une constellation.</summary>
        public const int AverageSize = 7;

        /// <summary>Constellation d'origine de chaque race (sa capitale y est le numéro 1).</summary>
        public static readonly Dictionary<string, string> Homes = new()
        {
            ["solarien"] = "Sol",
            ["kraal"] = "Korvan",
            ["ithari"] = "Thalys",
            ["synthari"] = "Axiome",
            ["nysseen"] = "Nébula",
        };

        /// <summary>Amas le plus proche du centre de la galaxie, et le plus éloigné.</summary>
        public const string CentralName = "Central", OuterName = "Exterior";

        /// <summary>Noms choisis, utilisés en premier.</summary>
        static readonly string[] Preferred = { "Nébula", "Korvan", "Thalys", "Axiome" };

        /// <summary>Réserve, tirée au hasard pour les autres amas.</summary>
        static readonly string[] Reserve =
        {
            "Orion", "Lyra", "Vega", "Cygnus", "Rigel", "Sirius", "Antarès", "Draco", "Hydra", "Perseus", "Andromède",
            "Aquila", "Carina", "Héliôs", "Séléné", "Icare", "Atlas", "Hypérion", "Élysée", "Achéron", "Nyx", "Astrée",
            "Kessar", "Valdor", "Ombrie", "Nérath", "Vaxis", "Orthos", "Myriade",
        };

        /// <summary>Forme les constellations et renomme toutes les planètes. À appeler une fois les capitales placées.</summary>
        public static void Assign(GameState s, System.Random rng)
        {
            var stars = s.stars;
            var capitals = s.empires.Select(e => s.Star(e.capitalStarId)).Where(c => c != null).ToList();
            int k = Mathf.Max(capitals.Count, Mathf.Max(1, Mathf.RoundToInt(stars.Count / (float)AverageSize)));

            // Germes : les capitales (une constellation chacune), puis les planètes les plus isolées des germes déjà choisis.
            var centers = capitals.Select(c => c.Position).ToList();
            if (centers.Count == 0) centers.Add(stars[rng.Next(stars.Count)].Position);
            while (centers.Count < k)
                centers.Add(stars.OrderByDescending(st => centers.Min(c => (st.Position - c).sqrMagnitude)).First().Position);

            // Regroupement par voisinage (k-moyennes) ; chaque capitale reste dans sa propre constellation.
            var group = new int[stars.Count];
            for (int iter = 0; iter < 12; iter++)
            {
                for (int i = 0; i < stars.Count; i++)
                {
                    int cap = capitals.IndexOf(stars[i]);
                    group[i] = cap >= 0 ? cap : Nearest(centers, stars[i].Position);
                }
                for (int g = capitals.Count; g < centers.Count; g++) // les centres des amas d'origine restent sur la capitale
                {
                    var members = Enumerable.Range(0, stars.Count).Where(i => group[i] == g).ToList();
                    if (members.Count == 0) continue;
                    centers[g] = new Vector2(members.Average(i => stars[i].x), members.Average(i => stars[i].y));
                }
            }

            // Noms des amas.
            var names = new string[centers.Count];
            var taken = new HashSet<string>();
            for (int g = 0; g < capitals.Count; g++)
            {
                var race = s.empires.First(e => e.capitalStarId == capitals[g].id).raceId;
                if (Homes.TryGetValue(race, out var home) && taken.Add(home)) names[g] = home;
            }
            var used = Enumerable.Range(0, centers.Count).Where(g => group.Contains(g)).ToList();
            var free = used.Where(g => names[g] == null).ToList();
            var middle = new Vector2(s.width / 2f, s.height / 2f);
            if (free.Count > 0)
            {
                int central = free.OrderBy(g => (centers[g] - middle).sqrMagnitude).First();
                names[central] = CentralName;
                taken.Add(CentralName);
                free.Remove(central);
            }
            if (free.Count > 0)
            {
                int outer = free.OrderByDescending(g => (centers[g] - middle).sqrMagnitude).First();
                names[outer] = OuterName;
                taken.Add(OuterName);
                free.Remove(outer);
            }
            var pool = new Queue<string>(Preferred.Concat(Reserve.OrderBy(_ => rng.Next())).Where(n => !taken.Contains(n)));
            int extra = 1;
            foreach (int g in free) names[g] = pool.Count > 0 ? pool.Dequeue() : $"Secteur {extra++}";

            // Numéros : la capitale d'abord, puis du centre vers le bord de l'amas.
            foreach (int g in used)
            {
                var origin = g < capitals.Count ? capitals[g].Position : centers[g];
                var members = Enumerable.Range(0, stars.Count).Where(i => group[i] == g)
                    .OrderBy(i => (stars[i].Position - origin).sqrMagnitude).ToList();
                for (int n = 0; n < members.Count; n++)
                {
                    var st = stars[members[n]];
                    st.constellation = names[g];
                    st.name = $"{names[g]} {n + 1}";
                }
            }
        }

        static int Nearest(List<Vector2> centers, Vector2 p)
        {
            int best = 0;
            float bestD = float.MaxValue;
            for (int c = 0; c < centers.Count; c++)
            {
                float d = (centers[c] - p).sqrMagnitude;
                if (d < bestD) { bestD = d; best = c; }
            }
            return best;
        }
    }
}
