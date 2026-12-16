using System;
using System.Diagnostics;
using System.Linq;
using GalacticTactics.Core;
using NUnit.Framework;

namespace GalacticTactics.Tests
{
    /// <summary>
    /// Garde-fous pour l'iPhone :
    /// - l'écran tourne à 30, 60 ou 120 images/s (ProMotion) et le jeu peut aller jusqu'à x4 : le résultat
    ///   d'une partie ne doit pas dépendre du nombre d'images par seconde (GameApp avance de 0,1 s max par image, x4 => 0,4 s) ;
    /// - une longue session ne doit jamais produire de valeurs invalides (NaN, infini) ;
    /// - la simulation doit rester légère (batterie, chauffe) ;
    /// - iOS laisse quelques secondes à l'app passée en arrière-plan : la sauvegarde doit être petite et rapide.
    /// </summary>
    public class MobileTests
    {
        const float MaxStep = 0.4f; // 0,1 s par image au maximum, vitesse x4

        static GameState Scenario(float step, float seconds)
        {
            var s = TestGame.New(Difficulty.Moyen, seed: 4242);
            TestGame.Solo(s); // les rivaux décident à intervalles fixes : on les écarte pour comparer au centième
            var p = s.Player;
            var cap = TestGame.Factory(s);
            p.money = 2_000_000;
            GameRules.Build(s, cap, BuildingType.Parc);
            GameRules.Recruit(s, cap, UnitType.Chasseur);
            GameRules.Recruit(s, cap, UnitType.Blinde);
            var t = Research.Techs.First(x => Research.CanResearch(s, p, x, out _));
            Research.Start(s, p, t);
            var fleet = s.fleets.First(f => f.ownerId == p.id);
            GameRules.OrderMove(fleet, TestGame.NearestFreeStar(s, fleet.Position));
            TestGame.Run(s, seconds, step);
            return s;
        }

        [Test]
        public void MemeResultatA30_60_120ImagesParSecondeEtEnX4()
        {
            const float duration = 180f;
            var reference = Scenario(1f / 120f, duration);
            foreach (float step in new[] { 1f / 60f, 1f / 30f, MaxStep })
            {
                var s = Scenario(step, duration);
                string label = $"pas de {step:0.###} s";
                Assert.AreEqual(reference.Player.money, s.Player.money, Math.Abs(reference.Player.money) * 0.002 + 50, label + " : argent");
                Assert.AreEqual(reference.Player.researchProgress, s.Player.researchProgress, 0.5f, label + " : recherche");
                var q1 = TestGame.Capital(reference).queue;
                var q2 = TestGame.Capital(s).queue;
                Assert.AreEqual(q1.Count, q2.Count, label + " : file de production");
                for (int i = 0; i < q1.Count; i++)
                    Assert.AreEqual(q1[i].progress, q2[i].progress, q1[i].total * 0.01f, label + " : " + q1[i].Name);
                var f1 = reference.fleets.First(f => f.ownerId == reference.Player.id);
                var f2 = s.fleets.First(f => f.ownerId == s.Player.id);
                Assert.AreEqual(0f, (f1.Position - f2.Position).magnitude, 0.5f, label + " : position de la flotte");
            }
        }

        [Test]
        public void LongueSession_AucuneValeurInvalide()
        {
            foreach (Difficulty d in Enum.GetValues(typeof(Difficulty)))
            {
                var s = TestGame.New(d, seed: 99);
                TestGame.Run(s, 2 * 3600f, MaxStep); // deux heures de jeu
                foreach (var e in s.empires)
                    Assert.IsFalse(double.IsNaN(e.money) || double.IsInfinity(e.money), $"{d} {e.name} : argent");
                foreach (var st in s.stars.Where(st => st.IsOwned))
                {
                    Assert.IsFalse(double.IsNaN(st.population) || st.population < 0, $"{d} {st.name} : habitants");
                    Assert.IsFalse(float.IsNaN(st.morale), $"{d} {st.name} : moral");
                    Assert.IsTrue(st.queue.All(q => !float.IsNaN(q.progress)), $"{d} {st.name} : production");
                }
                foreach (var f in s.fleets)
                    Assert.IsFalse(float.IsNaN(f.x) || float.IsNaN(f.y), $"{d} flotte {f.id} : position");
            }
        }

        [Test, Category("Performance")]
        public void Simulation_LegereSurUneGrandeGalaxie()
        {
            // Six rivaux très réactifs (Cauchemar) et plus de planètes que dans une vraie partie.
            var s = GalaxyGenerator.Create(new GameSetup { difficulty = Difficulty.Cauchemar, seed = 5, starCount = 180 });
            var events = new System.Collections.Generic.List<string>();
            TestGame.Run(s, 120f, MaxStep); // chauffe : premières décisions, premières colonies
            const int frames = 3600; // une minute à 60 images/s
            var times = new double[frames];
            var sw = new Stopwatch();
            for (int i = 0; i < frames; i++)
            {
                sw.Restart();
                GameRules.Tick(s, 1f / 60f, events);
                times[i] = sw.Elapsed.TotalMilliseconds;
            }
            Array.Sort(times);
            double median = times[frames / 2], p99 = times[frames * 99 / 100];
            // Un iPhone va 2 à 4 fois moins vite qu'un ordinateur ; une image dure 16 ms à 60 images/s (8 ms à 120).
            // Cas courant : 0,5 ms ici. Pics (décisions de l'IA, carte d'une nouvelle colonie) : 4 ms ici, rares.
            Assert.Less(median, 0.5, $"médiane {median:0.000} ms par image");
            Assert.Less(p99, 4.0, $"99e centile {p99:0.000} ms par image");
        }

#if UNITY_5_3_OR_NEWER
        [Test, Category("Performance")]
        public void Sauvegarde_PetiteEtRapide()
        {
            var s = TestGame.New(Difficulty.Facile, seed: 8);
            TestGame.Run(s, 3600f, MaxStep); // une heure de jeu
            var sw = Stopwatch.StartNew();
            string json = UnityEngine.JsonUtility.ToJson(s);
            double ms = sw.Elapsed.TotalMilliseconds;
            Assert.Less(json.Length, 2_000_000, "taille de la sauvegarde");
            Assert.Less(ms, 100, $"écriture en {ms:0} ms (iOS coupe l'app passée en arrière-plan au bout de quelques secondes)");
        }
#endif
    }
}
