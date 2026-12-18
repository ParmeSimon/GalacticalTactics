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
        /// <summary>
        /// Crée la partie. Pur calcul, sans appel au moteur : peut tourner en arrière-plan (écran de chargement).
        /// onEmpire(prêts, total) : appelé, sur le même fil, après chaque empire installé (c'est le plus long).
        /// </summary>
        public static GameState Create(GameSetup setup, Action<int, int> onEmpire = null)
        {
            if (setup.tutorial) return TutorialGalaxy.Create(setup);
            var rng = new System.Random(setup.seed);
            var size = MapSizeCatalog.Get(setup.mapSize);
            var state = new GameState
            {
                gameId = Guid.NewGuid().ToString("N").Substring(0, 12),
                seed = setup.seed,
                difficulty = setup.difficulty,
                mapSize = setup.mapSize,
                width = size.Dimensions.x,
                height = size.Dimensions.y,
                multiplayer = setup.players != null,
            };

            // Les humains : le joueur seul, ou chaque commandant d'une partie en ligne (la carte s'agrandit au besoin).
            var humans = setup.players != null && setup.players.Count > 0
                ? setup.players
                : new List<PlayerSlot> { new() { raceId = setup.playerRaceId } };
            PlaceStars(state, setup.starCount > 0 ? setup.starCount : size.Stars, rng);
            CreateEmpires(state, humans, Math.Max(size.Empires, humans.Count), rng, onEmpire);
            Constellations.Assign(state, rng); // noms « Sol 1 », « Orion 4 »… une fois les capitales placées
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

        /// <summary>Couleurs de repli quand deux empires de la même race se partagent la carte.</summary>
        static readonly Color[] SpareColors =
        {
            new(0.95f, 0.85f, 0.25f), new(0.25f, 0.85f, 0.95f), new(0.95f, 0.35f, 0.75f), new(0.45f, 0.95f, 0.35f),
            new(0.95f, 0.55f, 0.15f), new(0.6f, 0.45f, 0.95f), new(0.9f, 0.9f, 0.9f), new(0.55f, 0.3f, 0.15f),
        };

        /// <summary>La couleur de la race, ou la plus éloignée des couleurs déjà prises si elle est trop proche de l'une d'elles.</summary>
        static Color DistinctColor(Color wanted, List<Color> taken)
        {
            static float Gap(Color a, Color b) => (a.r - b.r) * (a.r - b.r) + (a.g - b.g) * (a.g - b.g) + (a.b - b.b) * (a.b - b.b);
            float Nearest(Color c) => taken.Count == 0 ? float.MaxValue : taken.Min(t => Gap(c, t));
            if (Nearest(wanted) > 0.05f) return wanted;
            return SpareColors.OrderByDescending(Nearest).First();
        }

        static void CreateEmpires(GameState s, List<PlayerSlot> humans, int count, System.Random rng, Action<int, int> onEmpire)
        {
            var diff = DifficultyCatalog.Get(s.difficulty);
            // Les humains (en ligne, plusieurs commandants peuvent jouer la même race), puis des rivaux tirés au hasard
            // parmi les autres races, et parmi toutes si la carte a plus de places que de races.
            var races = humans.Select(h => RaceCatalog.Get(h.raceId)).ToList();
            var rivals = RaceCatalog.All.Where(r => !races.Contains(r)).OrderBy(_ => rng.Next()).ToList();
            while (races.Count + rivals.Count < count) rivals.AddRange(RaceCatalog.All.OrderBy(_ => rng.Next()));
            races.AddRange(rivals.Take(count - races.Count));
            var colors = new List<Color>();

            // Points de départ régulièrement espacés sur un anneau (en proportion de la carte) : personne ne
            // commence coincé au centre, qui reste une zone libre à conquérir. Rotation et ordre tirés au hasard.
            var anchors = new List<Vector2>();
            double turn = rng.NextDouble() * Math.PI * 2;
            for (int i = 0; i < count; i++)
            {
                double a = turn + i * Math.PI * 2 / count;
                anchors.Add(new Vector2(0.5f + 0.4f * (float)Math.Cos(a), 0.5f + 0.38f * (float)Math.Sin(a)));
            }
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
                bool isPlayer = i < humans.Count;
                var empire = new EmpireData
                {
                    id = i,
                    name = race.NameFr,
                    raceId = race.Id,
                    color = DistinctColor(race.Color, colors),
                    money = isPlayer ? diff.StartMoney : diff.AiStartMoney,
                    isPlayer = isPlayer,
                    playerId = isPlayer ? humans[i].playerId : null,
                    commander = isPlayer ? humans[i].name : null,
                    capitalStarId = capital.id,
                    aiTimer = i * 0.7f, // les rivaux ne réfléchissent pas tous à la même image
                    // On découvre les autres peuples en neutres ; les empires de l'IA restent en guerre entre eux
                    // (en ligne, les relations sont par paire : GameState.bonds).
                    relation = Relation.Neutre,
                };
                colors.Add(empire.color);
                empire.techs.AddRange(Research.StartingTechs);
                s.empires.Add(empire);

                capital.ownerId = i;
                capital.isCapital = true;
                capital.starClass = StarClass.Jaune;
                capital.scale = 1.1f;
                capital.fabrication = 100; // monde natal : équilibré, identique pour tous
                capital.demography = 100;

                // Les rivaux ont toujours une capitale complète ; celle du joueur dépend de la difficulté.
                var town = isPlayer ? diff.Town : StartTown.Complete;
                foreach (var b in TownBuildings(town))
                    Surface.AddBuilding(s, capital, b);
                capital.armored = isPlayer ? diff.StartArmored : GameConfig.StartingArmored;
                Population.Settle(capital, town switch
                {
                    StartTown.Complete => Population.CapitalStart,
                    StartTown.Reduite => CapitalReduced,
                    _ => Population.Colonists,
                });

                // Facile : une deuxième planète déjà colonisée, voisine de la capitale.
                if (isPlayer && diff.StartPlanets > 1)
                    FoundStartColony(s, capital, i, used);

                EnsureNeighbour(s, capital, rng);

                // Flotte de guerre de départ : destroyers et chasseurs groupés en orbite de la capitale.
                var war = new List<UnitType>();
                for (int k = 0; k < (isPlayer ? diff.StartDestroyers : diff.AiStartDestroyers); k++) war.Add(UnitType.Destroyer);
                for (int k = 0; k < (isPlayer ? diff.StartFighters : diff.AiStartFighters); k++) war.Add(UnitType.Chasseur);

                // Vaisseaux colons : celui du joueur voyage dans sa flotte de guerre s'il en a une
                // (bouton COLONISER sur une planète libre pour l'envoyer) ; ceux de l'IA restent seuls.
                int colonShips = isPlayer ? (diff.StartColonShip ? 1 : 0) : diff.AiStartColonShips;
                for (int k = 0; k < colonShips; k++)
                {
                    if (isPlayer && war.Count > 0) { war.Add(UnitType.VaisseauColon); continue; }
                    s.fleets.Add(new FleetData
                    {
                        id = s.nextFleetId++,
                        ownerId = i,
                        type = UnitType.VaisseauColon,
                        ships = new List<UnitType> { UnitType.VaisseauColon },
                        Position = capital.Position,
                        starId = capital.id,
                    });
                }

                if (war.Count > 0)
                {
                    s.fleets.Add(new FleetData
                    {
                        id = s.nextFleetId++,
                        ownerId = i,
                        type = war[0],
                        ships = war,
                        Position = capital.Position,
                        starId = capital.id,
                    });
                }
                onEmpire?.Invoke(i + 1, races.Count);
            }
            s.playerEmpireId = 0;
        }

        const double CapitalReduced = 2_000_000;   // habitants d'une capitale « réduite » (difficile)
        const double StartColonyPeople = 1_000_000;

        /// <summary>Bâtiments de la ville de départ selon son niveau.</summary>
        static BuildingType[] TownBuildings(StartTown town) => town switch
        {
            // Couvre largement la population maximale de la capitale (15 M d'habitants).
            StartTown.Complete => new[]
            {
                BuildingType.CentreColonie, BuildingType.Maisons, BuildingType.Maisons,
                BuildingType.Restaurant, BuildingType.Restaurant, BuildingType.Hopital,
                BuildingType.PostePolice, BuildingType.CasernePompiers, BuildingType.Parc,
                BuildingType.CentraleNucleaire, BuildingType.CentreAffaires, BuildingType.ChantierSpatial,
                BuildingType.RechercheBatiments, BuildingType.RechercheVaisseaux,
            },
            // Le strict minimum pour 2 M d'habitants : les autres besoins ne sont couverts que par le centre.
            StartTown.Reduite => new[]
            {
                BuildingType.CentreColonie, BuildingType.Maisons, BuildingType.Restaurant,
                BuildingType.CentraleNucleaire, BuildingType.ChantierSpatial,
            },
            _ => new[] { BuildingType.CentreColonie },
        };

        /// <summary>Colonie de départ supplémentaire (facile) : la planète libre la plus proche, avec une petite ville.</summary>
        static void FoundStartColony(GameState s, StarData capital, int ownerId, HashSet<int> used)
        {
            var star = s.stars
                .Where(st => !used.Contains(st.id) && !st.IsOwned)
                .OrderBy(st => (st.Position - capital.Position).sqrMagnitude)
                .FirstOrDefault();
            if (star == null) return;
            used.Add(star.id);
            star.ownerId = ownerId;
            star.fabrication = Mathf.Max(star.fabrication, 100);
            star.demography = Mathf.Max(star.demography, 100);
            foreach (var b in new[]
            {
                BuildingType.CentreColonie, BuildingType.Maisons, BuildingType.Restaurant,
                BuildingType.CentraleNucleaire, BuildingType.CentreAffaires,
            })
                Surface.AddBuilding(s, star, b);
            star.armored = 1;
            Population.Settle(star, StartColonyPeople);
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
