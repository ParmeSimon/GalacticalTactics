using System;
using System.Linq;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Guide de la partie du tutoriel (TutorialGalaxy), en haut à gauche : une étape à la fois.
    /// Une étape explique une règle puis fixe un objectif, validé tout seul en lisant la partie ou l'interface ;
    /// les explications sans objectif se passent avec SUIVANT. Le guide se replie (RÉDUIRE) sur la carte d'une planète
    /// pour laisser voir les bâtiments ; les fenêtres plein écran (recherche, flotte…) passent par-dessus.
    /// </summary>
    public class TutorialGuide : MonoBehaviour
    {
        class Step
        {
            public string Title, Body, Goal;          // Goal null : simple explication
            public Func<TutorialGuide, bool> Done;
            public Func<TutorialGuide, string> Hint;  // remplace l'objectif quand il faut d'abord attendre ou corriger
        }

        // Valeurs des textes : {0} capitale, {1} planète à forte démographie, {2} planète industrielle,
        // {3} peuple rival, {4} sa colonie, {5} peuple du joueur.
        static readonly Step[] Steps =
        {
            new()
            {
                Title = "Bienvenue, Commandant",
                Body = "Vous dirigez les {5}. Ce tutoriel se joue dans une toute petite galaxie de 4 planètes : votre capitale {0}, " +
                       "deux planètes libres, et {4}, une colonie des {3}.\n\n" +
                       "Chaque étape a un objectif qui se valide tout seul. RÉDUIRE replie ce guide. La partie n'est pas sauvegardée.",
            },
            new()
            {
                Title = "La carte galactique",
                Body = "Glissez un doigt pour vous déplacer, pincez pour zoomer. En haut à gauche, PAUSE, x1, x2 et x4 règlent la vitesse : " +
                       "le jeu se déroule en temps réel.\n\n" +
                       "Le cercle autour de votre capitale est son radar : il révèle les planètes et les vaisseaux proches.",
                Goal = "Touchez la planète libre {1}.",
                Done = g => g.hud.Selected is { } st && (st.id == TutorialGalaxy.RichPlanetId || st.id == TutorialGalaxy.IndustrialPlanetId),
            },
            new()
            {
                Title = "Votre capitale",
                Body = "Une planète libre montre ses caractéristiques. Les vôtres ont trois boutons au-dessus d'elles : la production " +
                       "(vaisseaux et blindés), les informations « i » et la flèche qui ouvre la carte de la planète.",
                Goal = "Touchez votre capitale {0}, puis le bouton « i ».",
                Done = g => g.hud.ShowsInformation && g.hud.Selected.id == TutorialGalaxy.CapitalId,
            },
            new()
            {
                Title = "Habitants et moral",
                Body = "Vos habitants paient des impôts : c'est votre principale source d'argent. Leur nombre grandit tout seul jusqu'à " +
                       "la capacité de la planète, fixée par sa démographie.\n\n" +
                       "Le moral va de 0 à 100 % et rejoint peu à peu une valeur cible. Plus il est haut, plus les impôts rentrent. " +
                       "Sous 35 %, la population diminue ; sous 20 %, c'est l'émeute : plus aucun impôt.",
            },
            new()
            {
                Title = "Les impôts",
                Body = "Des impôts plus lourds rapportent plus, mais font baisser le moral. Modéré (20 %) est neutre ; Bas rend les habitants " +
                       "heureux ; Écrasant mène à l'émeute.\n\n" +
                       "Votre revenu par minute s'affiche en haut, sous votre argent. Aucun entretien : vous ne payez que ce que vous " +
                       "construisez ou recherchez.",
                Goal = "Changez le niveau d'impôt de {0} avec - ou +.",
                Done = g => g.Capital.taxLevel != Population.TaxDefault,
            },
            new()
            {
                Title = "Les besoins",
                Body = "Vos habitants ont besoin d'un logement, de nourriture, de santé, de sécurité et de protection contre les incendies. " +
                       "Le centre de colonie couvre 2 M d'habitants ; au-delà, il faut des bâtiments : maisons, restaurant, hôpital, " +
                       "poste de police, caserne de pompiers. Les blindés en garnison assurent aussi la sécurité.\n\n" +
                       "Regardez la ligne « Manque » : {0} manque de santé et de pompiers, son moral va baisser.",
            },
            new()
            {
                Title = "La carte de la planète",
                Body = "On construit sur la carte de la planète. Un bâtiment est payé dès qu'il est posé, puis bâti en 30 secondes ; " +
                       "plusieurs chantiers avancent en même temps.",
                Goal = "Touchez RETOUR, puis la flèche au-dessus de {0}.",
                Done = g => g.hud.SurfaceView != null && g.hud.SurfaceView.Star.id == TutorialGalaxy.CapitalId,
            },
            new()
            {
                Title = "Construire",
                Body = "En bas, les bâtiments sont rangés par famille. Touchez une carte : la fiche explique l'effet du bâtiment, ou ce qui " +
                       "empêche de le construire. Touchez la carte de la planète pour choisir l'emplacement, puis CONSTRUIRE ICI.",
                Goal = "Construisez une caserne de pompiers (famille HABITANTS).",
                Done = g => g.Built(BuildingType.CasernePompiers),
            },
            new()
            {
                Title = "Énergie et main-d'œuvre",
                Body = "En haut, deux compteurs : la main-d'œuvre libre et l'énergie en trop. La plupart des bâtiments emploient des habitants " +
                       "et consomment de l'énergie. S'il en manque, ils tournent au ralenti et le moral baisse : construisez une centrale, " +
                       "ou laissez la population grandir.",
            },
            new()
            {
                Title = "Les centres de recherche",
                Body = "L'hôpital n'est pas encore dans la liste : il faut d'abord découvrir la Médecine moderne. Elle demande le niveau " +
                       "urbain 1, c'est-à-dire un centre R&D urbain dans votre empire.\n\n" +
                       "Chaque centre ajoute un niveau à son domaine : urbain, spatial ou terrestre.",
                Goal = "Construisez un centre R&D urbain (famille RECHERCHE).",
                Done = g => g.Built(BuildingType.RechercheBatiments),
            },
            new()
            {
                Title = "Lancer une recherche",
                Body = "Revenez à la galaxie (bouton GALAXIE en haut à droite), touchez RECHERCHE en bas à droite, choisissez Médecine " +
                       "moderne dans le domaine urbain, puis RECHERCHER.\n\n" +
                       "Astuce : passez en x4 pour attendre moins longtemps.",
                Goal = "Lancez la recherche Médecine moderne.",
                Done = g => Research.Knows(g.s.Player, Medicine) || g.s.Player.researching == Medicine,
                Hint = g => Research.Level(g.s, g.s.Player, TechCategory.Urbain) == 0
                    ? Loc.T("Patientez : le centre R&D urbain est en construction.") : null,
            },
            new()
            {
                Title = "La recherche",
                Body = "Une seule recherche à la fois. Son prix est prélevé petit à petit, et une recherche arrêtée garde son avancement. " +
                       "Plus de centres que nécessaire la rendent plus rapide (jusqu'à x3).\n\n" +
                       "L'urbain débloque bâtiments et centrales, le spatial les vaisseaux, leurs équipements et les radars, " +
                       "le terrestre les blindés.",
            },
            new()
            {
                Title = "L'hôpital",
                Body = "Une fois la Médecine moderne découverte, l'hôpital apparaît dans la famille HABITANTS. Construisez-le sur {0} : " +
                       "la santé sera couverte et le moral remontera.",
                Goal = "Construisez un hôpital.",
                Done = g => g.Built(BuildingType.Hopital),
                Hint = g => !Research.Knows(g.s.Player, Medicine)
                    ? Loc.T("Patientez : la Médecine moderne est en cours de recherche.") : null,
            },
            new()
            {
                Title = "Commerce et loisirs",
                Body = "Le centre d'affaires ajoute 10 % des impôts de la planète, mais le commerce fatigue la population : chaque centre " +
                       "en plus coûte de plus en plus de moral. Le parc (+3) et plus tard le stade (+8) le font remonter.\n\n" +
                       "Un bon empire équilibre impôts, commerce et loisirs pour garder le moral bien au-dessus de 35 %.",
            },
            new()
            {
                Title = "Coloniser",
                Body = "Votre flotte, en orbite de {0}, transporte un vaisseau colon. Comparez les deux planètes libres : la démographie " +
                       "fixe la taille et la croissance de la population, la fabrication la vitesse de production.\n\n" +
                       "{1} a une forte démographie : elle rapportera beaucoup d'impôts. {2} produira vite.",
                Goal = "Touchez {1} ou {2}, puis COLONISER.",
                Done = g => g.Colonizing,
            },
            new()
            {
                Title = "Une nouvelle colonie",
                Body = "Le vaisseau colon bâtit d'abord un centre de colonie : 5 minutes de jeu (passez en x4). Les colons s'installent " +
                       "ensuite avec 200 000 habitants.\n\n" +
                       "Une jeune colonie rapporte peu : des impôts bas l'aident à grandir. Construisez-y des bâtiments à mesure que " +
                       "ses besoins apparaissent.",
                Goal = "Attendez la fondation de la colonie.",
                Done = g => g.ColonyFounded,
            },
            new()
            {
                Title = "Produire des unités",
                Body = "Le bouton de production d'une planète fabrique des vaisseaux (chantier spatial) et des blindés (usine de blindés). " +
                       "Une unité est payée petit à petit pendant sa fabrication : plus la planète a de chantiers ou d'usines, " +
                       "plus elle sort vite.\n\n" +
                       "La recherche débloque de nouveaux modèles et leurs équipements : missiles, boucliers et modules.",
            },
            new()
            {
                Title = "Embarquer des blindés",
                Body = "Pour prendre une planète, il faut des blindés. Touchez votre flotte en orbite de {0}, puis FLOTTE, puis EMBARQUER : " +
                       "le destroyer emporte un blindé de la garnison.\n\n" +
                       "Un blindé embarqué ne protège plus sa planète : surveillez la sécurité.",
                Goal = "Embarquez un blindé dans votre flotte.",
                Done = g => g.Conquered || g.s.fleets.Any(f => f.ownerId == g.s.playerEmpireId && f.CargoCount > 0),
            },
            new()
            {
                Title = "Partir à l'attaque",
                Body = "{4} appartient aux {3}. Touchez votre flotte, puis {4} : elle s'y rend. Hors de vos radars, ce que vous savez " +
                       "d'une planète peut être ancien ; vos vaisseaux ont leur propre petit radar.\n\n" +
                       "Si une flotte ennemie croise la vôtre, une bataille s'engage : vous la commandez, ou elle se règle seule " +
                       "(MENU > PARAMÈTRES).",
                Goal = "Envoyez la flotte et son blindé vers {4}.",
                Done = g => g.Conquered || g.s.fleets.Any(f => f.ownerId == g.s.playerEmpireId && f.CargoCount > 0
                    && (f.targetStarId == TutorialGalaxy.RivalPlanetId || (!f.IsMoving && f.starId == TutorialGalaxy.RivalPlanetId))),
            },
            new()
            {
                Title = "La diplomatie",
                Body = "Les {3} sont dans DIPLOMATIE, en bas à droite. Au départ, vous êtes en guerre avec tous les peuples. Leur opinion " +
                       "monte avec vos cadeaux et baisse avec les combats ; assez haute, elle permet la paix, un accord commercial " +
                       "(+5 % de revenus) ou une alliance (radars partagés).\n\n" +
                       "Pour ce tutoriel, restez en guerre avec les {3}.",
            },
            new()
            {
                Title = "La conquête",
                Body = "À son arrivée, la flotte débarque ses blindés. {4} n'a ni garnison ni station de défense : elle tombe aussitôt. " +
                       "Une planète défendue demande un combat au sol, que vous commandez ou qui se règle seul.",
                Goal = "Prenez {4}.",
                Done = g => g.Conquered,
                Hint = g => !Diplomacy.AtWar(g.s, g.s.playerEmpireId, TutorialGalaxy.Rival(g.s).id)
                    ? Loc.F("Vous êtes en paix avec les {0} : déclarez-leur la guerre dans DIPLOMATIE.", Loc.T(TutorialGalaxy.Rival(g.s).name)) : null,
            },
            new()
            {
                Title = "Victoire !",
                Body = "{4} rejoint votre empire. Vous connaissez l'essentiel : impôts et moral, besoins et bâtiments, recherche, " +
                       "colonisation et conquête.\n\n" +
                       "Dans une vraie partie, les rivaux grandissent, colonisent et attaquent. Bonne chance, Commandant !",
            },
        };

        const string Medicine = "medecine";
        const float Width = 600f, GalaxyTop = 136f;
        /// <summary>Temps pendant lequel « Objectif atteint » reste affiché avant l'étape suivante.</summary>
        const float DoneDelay = 1.2f;

        GameApp app;
        GameState s;
        GameHUD hud;
        RectTransform panel;
        Text counter, title, body, goal;
        Button toggle, next;
        GameObject nextRow;
        float doneTimer, hintTimer;
        bool? userCompact;
        bool wasOnSurface;

        StarData Capital => TutorialGalaxy.Capital(s);
        bool Conquered => TutorialGalaxy.RivalPlanet(s).ownerId == s.playerEmpireId;
        bool Built(BuildingType b) => s.stars.Any(st => st.ownerId == s.playerEmpireId && (st.Has(b) || st.IsQueued(b)));

        bool Colonizing => s.stars.Count(st => st.ownerId == s.playerEmpireId) > 1
                           || s.stars.Any(st => !st.IsOwned && GameRules.ColonistHeadingTo(s, s.playerEmpireId, st) != null);

        bool ColonyFounded => s.stars.Any(st => st.ownerId == s.playerEmpireId && st.id != TutorialGalaxy.CapitalId
                                                && st.id != TutorialGalaxy.RivalPlanetId && st.Has(BuildingType.CentreColonie));

        Step Current => Steps[Mathf.Clamp(s.tutorialStep, 0, Steps.Length - 1)];
        bool IsLast => s.tutorialStep >= Steps.Length - 1;

        public static TutorialGuide Create(RectTransform root, GameApp app, GameState s, GameHUD hud)
        {
            // Plein écran : le panneau s'ancre en haut à gauche de l'écran (un rectangle neuf est un carré centré).
            var guide = UIKit.Stretch(UIKit.NewRect(root, "TutorialGuide")).gameObject.AddComponent<TutorialGuide>();
            guide.app = app;
            guide.s = s;
            guide.hud = hud;
            guide.Build();
            guide.Show();
            return guide;
        }

        void Build()
        {
            var bg = UISkin.Panel(transform, "Panel");
            panel = bg.rectTransform;
            UIKit.Place(panel, new Vector2(0, 1), new Vector2(16, -GalaxyTop), new Vector2(Width, 0));
            var v = UIKit.VLayout(bg, 8);
            v.padding = new RectOffset(30, 30, 22, 24);
            bg.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

            var head = UIKit.Row(panel, UIMetrics.MinTouch, 12);
            counter = UISkin.Text(head, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBold);
            UIKit.Size(counter, -1, -1, 1);
            toggle = UISkin.Button(head, "", () => { userCompact = !Compact; Layout(); }, fontSize: 24, wings: false);
            UIKit.Size(toggle, -1, 170);

            title = UISkin.Text(panel, "", 32, UISkin.TextWarm, UISkin.FontTitle);
            body = UISkin.Text(panel, "", UIMetrics.TextMin, UISkin.TextSteel, UISkin.FontBody, TextAnchor.UpperLeft);
            body.lineSpacing = 1.05f;
            goal = UISkin.Text(panel, "", 26, UIKit.Gold, UISkin.FontBold);

            nextRow = UIKit.Row(panel, UIMetrics.MinTouch).gameObject;
            nextRow.GetComponent<HorizontalLayoutGroup>().childAlignment = TextAnchor.MiddleRight;
            next = UISkin.Button(nextRow.transform, "", Next, primary: true, fontSize: UIMetrics.TextButton, wings: false);
            UIKit.Size(next, -1, 260);
        }

        bool Compact => userCompact ?? false;

        object[] Args()
        {
            var rival = TutorialGalaxy.Rival(s);
            return new object[]
            {
                Capital.name, TutorialGalaxy.RichPlanet(s).name, TutorialGalaxy.IndustrialPlanet(s).name,
                Loc.T(rival.name), TutorialGalaxy.RivalPlanet(s).name, RaceCatalog.Of(s.Player).Name,
            };
        }

        /// <summary>Affiche l'étape en cours (après un changement d'étape, ou la reconstruction de l'interface).</summary>
        void Show()
        {
            var step = Current;
            var args = Args();
            counter.text = Loc.F("ÉTAPE {0} / {1}", s.tutorialStep + 1, Steps.Length);
            title.text = Loc.T(step.Title).ToUpperInvariant();
            body.text = Loc.F(step.Body, args);
            UIKit.SetLabel(next, Loc.T(IsLast ? "TERMINER" : "SUIVANT"));
            doneTimer = 0;
            UpdateGoal();
            Layout();
        }

        void UpdateGoal()
        {
            var step = Current;
            if (step.Goal == null) { goal.gameObject.SetActive(false); return; }
            goal.gameObject.SetActive(true);
            if (doneTimer > 0)
            {
                goal.text = Loc.T("Objectif atteint !");
                goal.color = UIKit.Good;
                return;
            }
            string hint = step.Hint?.Invoke(this);
            goal.text = hint ?? Loc.F("OBJECTIF : {0}", Loc.F(step.Goal, Args()));
            goal.color = hint != null ? UISkin.TextDim : UIKit.Gold;
        }

        /// <summary>Replié : seulement le numéro d'étape, le titre et l'objectif.</summary>
        void Layout()
        {
            bool compact = Compact;
            body.gameObject.SetActive(!compact);
            nextRow.SetActive(Current.Goal == null);
            UIKit.SetLabel(toggle, Loc.T(compact ? "DÉTAILS" : "RÉDUIRE"));
            // Sur la carte d'une planète, sous sa ligne d'information.
            float top = hud.SurfaceView != null ? SurfaceScreen.StripBottom + 10 : GalaxyTop;
            panel.anchoredPosition = new Vector2(16, -top);
        }

        void Next()
        {
            if (IsLast) { app.ShowHub(); return; }
            s.tutorialStep++;
            userCompact = null;
            Show();
        }

        void Update()
        {
            bool onSurface = hud.SurfaceView != null;
            if (onSurface != wasOnSurface)
            {
                wasOnSurface = onSurface;
                userCompact = onSurface ? true : null; // la carte de la planète a besoin de place
                Layout();
            }

            var step = Current;
            if (step.Done == null) return;
            if (doneTimer > 0)
            {
                doneTimer -= Time.unscaledDeltaTime;
                if (doneTimer <= 0) Next();
                return;
            }
            if (step.Done(this))
            {
                doneTimer = DoneDelay;
                UpdateGoal();
                return;
            }
            if ((hintTimer -= Time.unscaledDeltaTime) <= 0)
            {
                hintTimer = 0.25f;
                UpdateGoal();
            }
        }
    }
}
