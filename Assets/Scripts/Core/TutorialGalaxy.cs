using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Galaxie du tutoriel : 4 planètes à des places fixes, pour que chaque étape du guide se déroule toujours pareil.
    /// La capitale manque de santé et de protection contre les incendies (le moral baisse : le joueur construit) ;
    /// deux planètes libres sont dans son radar (colonisation) ; une colonie rivale sans défense est plus loin (conquête).
    /// Le rival ne joue pas (GameRules.Tick) et ne fait aucune proposition (Diplomacy).
    /// </summary>
    public static class TutorialGalaxy
    {
        public const int CapitalId = 0, RichPlanetId = 1, IndustrialPlanetId = 2, RivalPlanetId = 3;
        /// <summary>Habitants de la capitale : au-delà des 2 M couverts par le centre de colonie, des besoins manquent.</summary>
        public const double CapitalPeople = 3_000_000;
        public const double RivalPeople = 1_500_000;
        /// <summary>Blindés en garnison : la sécurité est couverte, et le destroyer peut en embarquer un.</summary>
        public const int CapitalArmored = 3;
        /// <summary>De quoi payer chaque étape (caserne, centre R&D, médecine, hôpital) avec de la marge pour essayer le reste.</summary>
        public const long StartMoney = 250_000;

        static readonly Vector2 Size = new(64, 36);

        public static GameState Create(GameSetup setup)
        {
            var rng = new System.Random(setup.seed);
            var player = RaceCatalog.Get(setup.playerRaceId);
            var rival = RaceCatalog.All.First(r => r.Playable && r.Id != player.Id);
            var s = new GameState
            {
                gameId = Guid.NewGuid().ToString("N").Substring(0, 12),
                seed = setup.seed,
                difficulty = Difficulty.Moyen,
                mapSize = MapSize.Duel,
                width = Size.x,
                height = Size.y,
                tutorial = true,
            };

            // Les planètes libres sont à moins de 9 de la capitale : dans le radar de départ de toutes les races.
            AddStar(s, new Vector2(18, 18), StarClass.Jaune, 1.1f, 100, 100);
            AddStar(s, new Vector2(25, 22), StarClass.Bleue, 1.3f, 75, 150);
            AddStar(s, new Vector2(21, 10), StarClass.Orange, 0.95f, 150, 75);
            AddStar(s, new Vector2(46, 18), StarClass.Jaune, 1f, 100, 100);

            var capital = s.stars[CapitalId];
            var home = AddEmpire(s, player, capital, StartMoney, isPlayer: true);
            foreach (var b in new[]
            {
                BuildingType.CentreColonie, BuildingType.Maisons, BuildingType.Restaurant,
                BuildingType.CentraleNucleaire, BuildingType.ChantierSpatial,
            })
                Surface.AddBuilding(s, capital, b);
            capital.armored = CapitalArmored;
            Population.Settle(capital, CapitalPeople);

            var target = s.stars[RivalPlanetId];
            AddEmpire(s, rival, target, 0, isPlayer: false);
            Surface.AddBuilding(s, target, BuildingType.CentreColonie);
            Surface.AddBuilding(s, target, BuildingType.Maisons);
            Population.Settle(target, RivalPeople);
            s.knownStars.Add(target.id); // repérée d'avance : le joueur peut la viser, premier contact dès le départ

            // Flotte de départ : un destroyer (une soute à blindés), une escadrille de chasseurs et le vaisseau colon.
            var ships = new List<UnitType> { UnitType.Destroyer };
            for (int i = 0; i < 5; i++) ships.Add(UnitType.Chasseur);
            ships.Add(UnitType.VaisseauColon);
            s.fleets.Add(new FleetData
            {
                id = s.nextFleetId++,
                ownerId = home.id,
                type = UnitType.Destroyer,
                ships = ships,
                Position = capital.Position,
                starId = capital.id,
            });

            s.playerEmpireId = home.id;
            Constellations.Assign(s, rng);
            return s;
        }

        public static StarData Capital(GameState s) => s.Star(CapitalId);
        public static StarData RichPlanet(GameState s) => s.Star(RichPlanetId);
        public static StarData IndustrialPlanet(GameState s) => s.Star(IndustrialPlanetId);
        public static StarData RivalPlanet(GameState s) => s.Star(RivalPlanetId);
        public static EmpireData Rival(GameState s) => s.empires.First(e => !e.isPlayer);

        static void AddStar(GameState s, Vector2 at, StarClass cls, float scale, int fabrication, int demography)
        {
            s.stars.Add(new StarData
            {
                id = s.stars.Count,
                name = "",
                x = at.x,
                y = at.y,
                starClass = cls,
                scale = scale,
                fabrication = fabrication,
                demography = demography,
            });
        }

        static EmpireData AddEmpire(GameState s, RaceDef race, StarData capital, long money, bool isPlayer)
        {
            var e = new EmpireData
            {
                id = s.empires.Count,
                name = race.NameFr,
                raceId = race.Id,
                color = race.Color,
                money = money,
                isPlayer = isPlayer,
                capitalStarId = capital.id,
            };
            e.techs.AddRange(Research.StartingTechs);
            s.empires.Add(e);
            capital.ownerId = e.id;
            capital.isCapital = true;
            return e;
        }
    }
}
