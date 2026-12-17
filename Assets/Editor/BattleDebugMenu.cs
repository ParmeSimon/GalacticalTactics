using System.Collections.Generic;
using System.Linq;
using GalacticTactics.Core;
using UnityEditor;
using UnityEngine;

namespace GalacticTactics.EditorTools
{
    /// <summary>
    /// Debug : place une flotte du joueur et une flotte ennemie au même endroit, près de la capitale.
    /// La rencontre déclenche aussitôt la bataille (vue de bataille si « Simuler les combats » est sur Non).
    /// En Play Mode, partie lancée.
    /// </summary>
    public static class BattleDebugMenu
    {
        const string MenuPath = "Galactical Tactics/Debug/Lancer une bataille";

        static readonly (UnitType type, int count)[] Fleet =
        {
            (UnitType.VaisseauAmiral, 1), (UnitType.Destroyer, 3), (UnitType.DestroyerLourd, 2),
            (UnitType.Corvette, 4), (UnitType.Chasseur, 30),
        };

        [MenuItem(MenuPath)]
        static void StartBattle()
        {
            var s = GameApp.Instance.State;
            var enemy = s.empires.First(e => e.id != s.playerEmpireId);
            var at = s.Star(s.Player.capitalStarId).Position + new Vector2(3f, 2f);
            AddFleet(s, s.playerEmpireId, at);
            AddFleet(s, enemy.id, at);
        }

        [MenuItem(MenuPath, true)]
        static bool CanStartBattle() =>
            Application.isPlaying && GameApp.Instance != null && GameApp.Instance.State is { } s
            && s.empires.Any(e => e.id != s.playerEmpireId);

        const string GroundPath = "Galactical Tactics/Debug/Lancer un débarquement";

        /// <summary>Flotte chargée de blindés en orbite d'une capitale ennemie défendue : le combat terrestre démarre aussitôt.</summary>
        [MenuItem(GroundPath)]
        static void StartGroundBattle() => DebugTools.GroundBattleShots.SetupAssault(GameApp.Instance.State);

        [MenuItem(GroundPath, true)]
        static bool CanStartGroundBattle() => CanStartBattle();

        static void AddFleet(GameState s, int ownerId, Vector2 at)
        {
            var ships = new List<UnitType>();
            foreach (var (type, count) in Fleet) ships.AddRange(Enumerable.Repeat(type, count));
            s.fleets.Add(new FleetData { id = s.nextFleetId++, ownerId = ownerId, type = ships[0], ships = ships, Position = at });
        }
    }
}
