using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics.DebugTools
{
    /// <summary>
    /// Outil de test : lancé avec "-autoshot &lt;dossier&gt;", parcourt le jeu et enregistre des captures d'écran.
    /// Sans cet argument, ne fait rien.
    /// </summary>
    public class AutoScreenshots : MonoBehaviour
    {
        string dir;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            var args = Environment.GetCommandLineArgs();
            int i = Array.IndexOf(args, "-autoshot");
            if (i < 0 || i + 1 >= args.Length) return;
            Application.runInBackground = true; // continue même sans le focus
            var go = new GameObject("AutoScreenshots");
            DontDestroyOnLoad(go);
            go.AddComponent<AutoScreenshots>().dir = args[i + 1];
        }

        IEnumerator Start()
        {
            Directory.CreateDirectory(dir);
            var app = GameApp.Instance;
            yield return new WaitForSeconds(2f);
            var auth = Auth.AuthService.Instance;
            if (auth.IsSignedIn) auth.SignOut(); // repart de l'écran de connexion
            yield return new WaitForSeconds(0.5f);
            yield return Shot("0_connexion");
            auth.SignInWithApple((ok, _) => { if (ok) app.ShowHub(); });
            yield return new WaitForSeconds(0.5f);
            yield return Shot("1_hub");

            app.ShowNewGame();
            yield return new WaitForSeconds(0.5f);
            yield return Shot("2_nouvelle_partie");
            var ng = FindAnyObjectByType<UI.NewGameScreen>();
            ng.DebugSelect("ithari", Difficulty.Cauchemar);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("2b_ithari_cauchemar");
            ng.DebugSelect("kraal", Difficulty.Facile);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("2c_kraal_facile");

            app.StartNewGame(new GameSetup { seed = 1234 });
            yield return new WaitForSeconds(1.5f);
            if (app.Loading) yield return Shot("2d_chargement");
            while (app.Loading) yield return null;
            yield return new WaitForSeconds(2f);
            yield return Shot("3_partie");
            app.Hud.DebugPage(1);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("3b_production");
            app.Hud.DebugPage(2);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("3c_information");
            app.Hud.DebugScroll(0.45f);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("3c2_information_milieu");
            app.Hud.DebugScroll(0f);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("3c3_information_bas");

            // Tous les vaisseaux de guerre en production (recherches débloquées pour la capture).
            foreach (var id in new[] { "spatial", "laser", "chasseurs", "propulsion", "croiseur", "champs", "particules", "amiral" })
                if (!app.State.Player.techs.Contains(id)) app.State.Player.techs.Add(id);
            app.Hud.DebugPage(1);
            yield return new WaitForSeconds(0.3f);
            app.Hud.DebugScroll(0f);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("3d_production_vaisseaux");
            // Règle de vitesse des flottes (journal) : le plus lent des navires principaux, les chasseurs suivent.
            foreach (var comp in new[]
                     {
                         new[] { UnitType.Chasseur, UnitType.Intercepteur },
                         new[] { UnitType.Corvette, UnitType.Chasseur },
                         new[] { UnitType.Destroyer, UnitType.DestroyerLourd, UnitType.Chasseur },
                         new[] { UnitType.VaisseauAmiral, UnitType.Corvette, UnitType.SuperChasseur },
                     })
            {
                var f = new FleetData { type = comp[0], ships = new List<UnitType>(comp) };
                Debug.Log($"VITESSE {GameRules.Composition(f)} => {GameRules.SpeedClass(f)}");
            }
            app.Hud.DebugPage(0);

            // Recherche : les technologies disponibles, puis l'une d'elles en cours.
            var rs = app.Hud.DebugOpenResearch();
            yield return new WaitForSeconds(0.5f);
            yield return Shot("7a_recherche");
            var player = app.State.Player;
            foreach (TechCategory cat in Enum.GetValues(typeof(TechCategory)))
                foreach (var tech in new List<TechDef>(Research.Available(app.State, player, cat)))
                    if (Research.Start(app.State, player, tech)) rs.DebugSelect(tech.Id); // une seule à la fois : la première
            yield return new WaitForSeconds(0.5f);
            yield return Shot("7b_recherche_en_cours");
            app.Hud.DebugCloseResearch();
            yield return new WaitForSeconds(0.3f);
            yield return Shot("7c_hud_recherche");

            // Diplomatie : un partenaire qui propose une alliance, puis un rival en guerre.
            var rivals = app.State.empires.FindAll(x => !x.isPlayer);
            foreach (var r in rivals.GetRange(0, 4)) Diplomacy.Meet(app.State, r, null);
            rivals[1].opinion = 70;
            Diplomacy.Propose(app.State, rivals[1], Treaty.Paix);
            Diplomacy.Propose(app.State, rivals[1], Treaty.Commerce);
            rivals[1].offer = Treaty.Alliance;
            rivals[1].offerUntil = app.State.gameTime + 600;
            var ds = app.Hud.DebugOpenDiplomacy();
            yield return new WaitForSeconds(0.4f);
            yield return Shot("7d_diplomatie_proposition");
            ds.DebugSelect(rivals[0]);
            yield return new WaitForSeconds(0.4f);
            yield return Shot("7e_diplomatie_guerre");
            app.Hud.DebugCloseDiplomacy();

            // Carte de la capitale.
            var capital = app.State.Star(app.State.Player.capitalStarId);
            app.Hud.DebugGoToPlanet(capital);
            yield return new WaitForSeconds(0.6f);
            yield return Shot("6a_planete");
            app.Hud.SurfaceView.DebugZoom(0.5f);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("6b_planete_vue_large");
            app.Hud.SurfaceView.DebugZoom(0.28f);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("6b1_carte_entiere");
            app.Hud.SurfaceView.DebugZoom(1.6f);
            app.Hud.SurfaceView.DebugRotate(120f);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("6b2_gros_plan_rotation");
            app.Hud.SurfaceView.DebugRotate(-120f);
            app.Hud.SurfaceView.DebugZoom(1.3f);
            app.Hud.SurfaceView.DebugSelectBuilding(BuildingType.CentraleNucleaire);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("6c_batiment_selectionne");
            app.Hud.SurfaceView.StartPlacement(BuildingType.CasernePompiers);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("6d_placement");
            app.Hud.SurfaceView.DebugConfirm();
            app.Speed = 4f;
            yield return new WaitForSeconds(1.5f);
            app.Speed = 1f;
            yield return Shot("6e_chantier");
            app.Hud.SurfaceView.DebugZoom(0.6f);
            app.Hud.SurfaceView.DebugNight(true);
            yield return new WaitForSeconds(0.3f);
            yield return Shot("6f_nuit");
            app.Hud.CloseSurface();
            yield return new WaitForSeconds(0.5f);

            // Un aperçu de chaque type de planète (colonies de démonstration).
            var seen = new HashSet<Biome>();
            foreach (var star in app.State.stars)
            {
                if (star.isCapital) continue;
                var biome = Surface.Get(app.State, star).Biome;
                if (!seen.Add(biome)) continue;
                star.ownerId = app.State.playerEmpireId;
                star.buildings.Clear();
                star.buildingTiles.Clear();
                foreach (var b in new[] { BuildingType.CentreColonie, BuildingType.Maisons, BuildingType.Maisons, BuildingType.Restaurant,
                             BuildingType.CentraleSolaire, BuildingType.Parc, BuildingType.Hopital, BuildingType.PostePolice })
                    Surface.AddBuilding(app.State, star, b);
                app.Hud.DebugGoToPlanet(star);
                yield return new WaitForSeconds(0.4f);
                app.Hud.SurfaceView.DebugZoom(0.55f);
                yield return new WaitForSeconds(0.3f);
                yield return Shot("6g_" + Surface.BiomeKey(biome));
                app.Hud.SurfaceView.DebugZoom(0.28f);
                yield return new WaitForSeconds(0.3f);
                yield return Shot("6h_" + Surface.BiomeKey(biome) + "_entier");
                File.WriteAllBytes(Path.Combine(dir, "relief_" + Surface.BiomeKey(biome) + ".png"),
                    Relief.DebugTexture(Surface.Get(app.State, star)).EncodeToPNG());
                app.Hud.CloseSurface();
                yield return new WaitForSeconds(0.3f);
            }

            // Toucher la capitale : 1er toucher = le vaisseau en orbite, 2e = la planète.
            var capStar = app.State.Star(app.State.Player.capitalStarId);
            app.Hud.DebugTap(capStar.Position);
            yield return new WaitForSeconds(0.4f);
            yield return Shot("3d_vaisseau_selectionne");
            app.Hud.DebugTap(capStar.Position);
            yield return new WaitForSeconds(0.4f);
            yield return Shot("3e_planete_selectionnee");
            // Envoi dans l'espace vide.
            app.Hud.DebugTap(capStar.Position);
            app.Hud.DebugTap(capStar.Position + new Vector2(5f, -6f));
            yield return new WaitForSeconds(2f);
            yield return Shot("3f_envoi_espace");

            // Envoie le vaisseau colon du joueur vers l'étoile libre la plus proche.
            var s = app.State;
            foreach (var f in s.fleets)
            {
                if (f.ownerId != s.playerEmpireId) continue;
                StarData best = null;
                foreach (var st in s.stars)
                    if (!st.IsOwned && (best == null || (st.Position - f.Position).sqrMagnitude < (best.Position - f.Position).sqrMagnitude)) best = st;
                GameRules.OrderMove(f, best);
            }

            // Laisse tourner la partie en vitesse x4 (≈ 2 min de jeu).
            app.Speed = 4f;
            yield return new WaitForSeconds(30f);
            yield return Shot("4_apres_2_min");

            // Radar quantique + vue d'ensemble, puis gros plan sur le bord de la carte.
            var cam = Camera.main;
            float size = cam.orthographicSize;

            // Une frégate hors du radar des planètes : son radar bleu doit apparaître.
            var home = app.State.Star(app.State.Player.capitalStarId);
            app.State.fleets.Add(new FleetData
            {
                id = app.State.nextFleetId++, ownerId = app.State.playerEmpireId, type = UnitType.Corvette,
                x = home.x + 8f, y = home.y + 1f, starId = -1, targetStarId = home.id,
            });
            app.Speed = 0f;
            cam.orthographicSize = 16f;
            cam.transform.position = new Vector3(home.x + 8f, home.y, -10);
            yield return new WaitForSeconds(1f);
            yield return Shot("4a_radar_vaisseau");
            app.Speed = 4f;
            foreach (var e in app.State.empires) e.radarLevel = GameConfig.Radars.Length - 1;
            var cap = app.State.Star(app.State.Player.capitalStarId);
            cam.orthographicSize = 60f;
            cam.transform.position = new Vector3(app.State.width / 2f, app.State.height / 2f, -10);
            yield return new WaitForSeconds(1f);
            yield return Shot("4b_vue_ensemble_quantique");
            cam.orthographicSize = 14f;
            cam.transform.position = new Vector3(cap.x, cap.y, -10);
            yield return new WaitForSeconds(1f);
            yield return Shot("4c_bord_carte");
            cam.orthographicSize = 5f;
            yield return new WaitForSeconds(0.5f);
            yield return Shot("4d_zoom_max");
            cam.orthographicSize = size;
            foreach (var e in app.State.empires) e.radarLevel = 0;
            yield return new WaitForSeconds(0.5f);

            app.State.Player.money += 100000;
            app.Hud.DebugOpenRadar();
            yield return new WaitForSeconds(1f);
            yield return Shot("5_radars");

            auth.SignOut();
            Application.Quit();
        }

        IEnumerator Shot(string name)
        {
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(Path.Combine(dir, name + ".png"));
            yield return new WaitForSeconds(0.5f);
        }
    }
}
