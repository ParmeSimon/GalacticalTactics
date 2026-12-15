using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Génère une galaxie rectangulaire. Une même graine (seed) donne toujours la même galaxie.
    /// Coordonnées : de (0,0) à (width,height).
    /// </summary>
    public static class GalaxyGenerator
    {
        public static GameState Create(GameSetup setup)
        {
            var rng = new System.Random(setup.seed);
            var dims = GameConfig.GalaxyDimensions(setup.size);
            var state = new GameState
            {
                gameId = Guid.NewGuid().ToString("N").Substring(0, 12),
                seed = setup.seed,
                size = setup.size,
                difficulty = setup.difficulty,
                width = dims.x,
                height = dims.y,
            };

            PlaceStars(state, setup.starCount, rng);
            CreateEmpires(state, setup.playerRaceId, rng);
            return state;
        }

        static float Range(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        static void PlaceStars(GameState s, int count, System.Random rng)
        {
            const float margin = 3f;
            float minDist = Mathf.Sqrt(s.width * s.height / count) * 0.6f;
            var points = new List<Vector2>();
            int attempts = 0;

            while (points.Count < count)
            {
                var p = new Vector2(Range(rng, margin, s.width - margin), Range(rng, margin, s.height - margin));
                bool ok = true;
                foreach (var q in points)
                {
                    if ((p - q).sqrMagnitude < minDist * minDist) { ok = false; break; }
                }
                if (ok) points.Add(p);

                // Si la galaxie est trop serrée, on relâche la contrainte de distance.
                if (++attempts > count * 80)
                {
                    minDist *= 0.9f;
                    attempts = 0;
                }
            }

            var names = new NameGenerator(rng);
            for (int i = 0; i < points.Count; i++)
            {
                var cls = RollClass(rng);
                s.stars.Add(new StarData
                {
                    id = i,
                    name = names.Next(),
                    x = points[i].x,
                    y = points[i].y,
                    starClass = cls,
                    scale = cls switch
                    {
                        StarClass.Bleue => Range(rng, 1.2f, 1.5f),
                        StarClass.Rouge => Range(rng, 0.6f, 0.85f),
                        _ => Range(rng, 0.8f, 1.15f),
                    },
                    fabrication = RollStat(rng),
                    demography = RollStat(rng),
                });
            }
        }

        static int RollStat(System.Random rng)
        {
            int total = GameConfig.StatWeights.Sum();
            int r = rng.Next(total);
            for (int i = 0; i < GameConfig.StatSteps.Length; i++)
            {
                r -= GameConfig.StatWeights[i];
                if (r < 0) return GameConfig.StatSteps[i];
            }
            return 100;
        }

        static StarClass RollClass(System.Random rng)
        {
            double r = rng.NextDouble();
            if (r < 0.30) return StarClass.Rouge;
            if (r < 0.55) return StarClass.Jaune;
            if (r < 0.75) return StarClass.Orange;
            if (r < 0.90) return StarClass.Blanche;
            return StarClass.Bleue;
        }

        static void CreateEmpires(GameState s, string playerRaceId, System.Random rng)
        {
            int count = GameConfig.EmpireCount(s.size);
            var races = new List<RaceDef> { RaceCatalog.Get(playerRaceId) };
            races.AddRange(RaceCatalog.All.Where(r => r.Id != playerRaceId).OrderBy(_ => rng.Next()).Take(count - 1));

            // Points de départ éloignés les uns des autres (en proportion de la carte).
            var anchors = count switch
            {
                2 => new List<Vector2> { new(0.1f, 0.5f), new(0.9f, 0.5f) },
                3 => new List<Vector2> { new(0.1f, 0.15f), new(0.9f, 0.2f), new(0.5f, 0.88f) },
                _ => new List<Vector2> { new(0.1f, 0.15f), new(0.9f, 0.85f), new(0.9f, 0.15f), new(0.1f, 0.85f) },
            };
            anchors = anchors.OrderBy(_ => rng.Next()).ToList();

            var used = new HashSet<int>();
            for (int i = 0; i < races.Count; i++)
            {
                var anchor = new Vector2(anchors[i].x * s.width, anchors[i].y * s.height);
                var capital = s.stars
                    .Where(st => !used.Contains(st.id))
                    .OrderBy(st => (st.Position - anchor).sqrMagnitude)
                    .First();
                used.Add(capital.id);

                var race = races[i];
                var empire = new EmpireData
                {
                    id = i,
                    name = race.Name,
                    raceId = race.Id,
                    color = race.Color,
                    money = GameConfig.StartingMoney,
                    isPlayer = i == 0,
                    capitalStarId = capital.id,
                };
                empire.techs.AddRange(Research.StartingTechs);
                s.empires.Add(empire);

                capital.ownerId = i;
                capital.isCapital = true;
                capital.starClass = StarClass.Jaune;
                capital.scale = 1.1f;
                capital.fabrication = 100; // monde natal : équilibré, identique pour tous
                capital.demography = 100;
                // Ville de départ : la capitale couvre tout juste les besoins de ses habitants.
                foreach (var b in new[]
                {
                    BuildingType.CentreColonie, BuildingType.Maisons, BuildingType.Maisons,
                    BuildingType.Restaurant, BuildingType.Restaurant, BuildingType.Hopital,
                    BuildingType.PostePolice, BuildingType.CasernePompiers, BuildingType.Parc,
                    BuildingType.CentraleNucleaire, BuildingType.CentreAffaires, BuildingType.ChantierSpatial,
                    BuildingType.RechercheBatiments, BuildingType.RechercheVaisseaux,
                })
                    Surface.AddBuilding(s, capital, b);
                capital.armored = GameConfig.StartingArmored;
                Population.Settle(capital, Population.CapitalStart);

                EnsureNeighbour(s, capital, rng);

                // Chaque empire démarre avec un vaisseau colon prêt à partir.
                s.fleets.Add(new FleetData
                {
                    id = s.nextFleetId++,
                    ownerId = i,
                    type = UnitType.VaisseauColon,
                    Position = capital.Position,
                    starId = capital.id,
                });
            }
            s.playerEmpireId = 0;
        }

        /// <summary>
        /// Garantit au moins une planète libre dans le radar de départ de la capitale,
        /// sinon le joueur ne verrait aucune cible pour son premier vaisseau colon.
        /// </summary>
        static void EnsureNeighbour(GameState s, StarData capital, System.Random rng)
        {
            float range = GameConfig.Radars[0].Range;
            var nearest = s.stars.Where(st => st.id != capital.id && !st.IsOwned)
                .OrderBy(st => (st.Position - capital.Position).sqrMagnitude).First();
            if (Vector2.Distance(nearest.Position, capital.Position) <= range * 0.9f) return;

            var dir = (nearest.Position - capital.Position).normalized;
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f;
                var d = new Vector2(dir.x * Mathf.Cos(a) - dir.y * Mathf.Sin(a), dir.x * Mathf.Sin(a) + dir.y * Mathf.Cos(a));
                var p = capital.Position + d * range * 0.75f;
                if (p.x < 2 || p.y < 2 || p.x > s.width - 2 || p.y > s.height - 2) continue;
                if (s.stars.Any(st => st != nearest && (st.Position - p).sqrMagnitude < 25f)) continue;
                nearest.x = p.x;
                nearest.y = p.y;
                return;
            }
        }

        class NameGenerator
        {
            static readonly string[] Syllables =
            {
                "ae", "or", "al", "ka", "rex", "ion", "ta", "ve", "lis", "nor", "ul", "ze", "ty", "mar",
                "dra", "sel", "phi", "ra", "xen", "vo", "li", "ca", "sto", "rig", "bel", "mi", "os", "the",
                "zar", "en", "qua", "do", "ny", "ar", "us", "ki", "lo", "ser", "an", "te"
            };
            static readonly string[] Greek = { "Alpha", "Bêta", "Gamma", "Delta", "Epsilon", "Zêta", "Thêta", "Sigma", "Oméga" };

            readonly System.Random rng;
            readonly HashSet<string> used = new();

            public NameGenerator(System.Random rng) { this.rng = rng; }

            public string Next()
            {
                for (int tries = 0; tries < 50; tries++)
                {
                    int n = rng.Next(2, 4);
                    string name = "";
                    for (int i = 0; i < n; i++) name += Syllables[rng.Next(Syllables.Length)];
                    if (name.Length > 9) continue;
                    name = char.ToUpper(name[0]) + name.Substring(1);
                    if (rng.NextDouble() < 0.18) name = Greek[rng.Next(Greek.Length)] + " " + name;
                    if (used.Add(name)) return name;
                }
                string fallback = "Système " + (used.Count + 1);
                used.Add(fallback);
                return fallback;
            }
        }
    }
}
