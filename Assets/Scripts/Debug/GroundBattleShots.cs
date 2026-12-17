using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics.DebugTools
{
    /// <summary>
    /// Outil de test du combat terrestre : lancé avec "-groundshot &lt;dossier&gt;", démarre une partie, envoie une flotte
    /// chargée de blindés sur une planète ennemie défendue, joue le débarquement et enregistre des captures d'écran.
    /// Sans cet argument, ne fait rien. SetupAssault sert aussi au menu de debug de l'éditeur.
    /// </summary>
    public class GroundBattleShots : MonoBehaviour
    {
        string dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-groundshot");
            if (i < 0 || i + 1 >= args.Length) return;
            Application.runInBackground = true;
            var go = new GameObject("GroundBattleShots");
            DontDestroyOnLoad(go);
            go.AddComponent<GroundBattleShots>().dir = args[i + 1];
        }

        /// <summary>
        /// Prépare un débarquement : la capitale d'un rival reçoit des blindés et deux stations de défense, une flotte
        /// du joueur chargée de blindés se met en orbite au-dessus (le combat se déclenche aussitôt).
        /// </summary>
        public static StarData SetupAssault(GameState s)
        {
            var enemy = s.empires.First(e => !e.isPlayer);
            var st = s.Star(enemy.capitalStarId);
            GameRules.SetGround(st, new[] { UnitType.Blinde, UnitType.Blinde, UnitType.Blinde, UnitType.CharLourd });
            for (int i = GameRules.Stations(st); i < 2; i++)
                if (Surface.FindSpot(s, st, BuildingType.StationDefense) is { } spot) Surface.AddBuilding(s, st, BuildingType.StationDefense, spot);
            s.fleets.RemoveAll(f => f.ownerId != s.playerEmpireId && (f.Position - st.Position).magnitude < 3f);
            var ships = new List<UnitType> { UnitType.VaisseauAmiral, UnitType.Corvette };
            s.fleets.Add(new FleetData
            {
                id = s.nextFleetId++, ownerId = s.playerEmpireId, type = ships[0], ships = ships,
                Position = st.Position, starId = st.id,
                cargo = new List<UnitType>
                {
                    UnitType.CharLourd, UnitType.CharLourd, UnitType.Blinde, UnitType.Blinde, UnitType.Blinde, UnitType.Artillerie,
                },
            });
            return st;
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(dir);
            var app = GameApp.Instance;
            yield return new WaitForSeconds(2f);
            var auth = Auth.AuthService.Instance;
            if (!auth.IsSignedIn) auth.SignInWithApple((ok, _) => { });
            yield return new WaitForSeconds(0.5f);
            GameSettings.SimulateGroundBattles = false;
            app.StartNewGame(new GameSetup { seed = 1234 });
            while (app.Loading) yield return null;
            yield return new WaitForSeconds(2f);
            SetupAssault(app.State);
            yield return new WaitForSeconds(0.6f);
            yield return Shot("g1_debarquement");
            yield return new WaitForSeconds(2.5f);
            yield return Shot("g2_au_sol");

            var screen = FindAnyObjectByType<UI.GroundBattleScreen>();
            if (screen != null)
            {
                screen.DebugSelectAll();
                screen.DebugAttackNearestStation();
                yield return new WaitForSeconds(0.3f);
                yield return Shot("g3_ordres");
                screen.DebugZoom(0.55f);
                yield return new WaitForSeconds(6f);
                yield return Shot("g4_combat");
                yield return new WaitForSeconds(6f);
                yield return Shot("g5_combat");
                screen.DebugFinish();
            }
            yield return new WaitForSeconds(3f);
            yield return Shot("g6_bilan");
            // Partie de test : on ne la laisse pas dans la liste des sauvegardes du joueur.
            SaveSystem.Delete(Path.Combine(Application.persistentDataPath, "saves", $"game_{app.State.gameId}.json"));
            Application.Quit();
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return new WaitForSeconds(0.3f);
        }
    }
}
