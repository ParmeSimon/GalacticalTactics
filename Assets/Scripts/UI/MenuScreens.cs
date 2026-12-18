using System.Collections.Generic;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>Écrans du hub : accueil, chargement, tutoriel (nouvelle partie : NewGameScreen).</summary>
    public static class MenuScreens
    {
        // ---------------- Accueil ----------------

        public static GameObject Hub(RectTransform root, GameApp app)
        {
            var screen = UIKit.Stretch(UIKit.NewRect(root, "Hub"));

            // Dégradé sombre à gauche pour la lisibilité du menu.
            var shade = UIKit.Overlay(screen, new Color(0, 0, 0, 0.75f));
            shade.sprite = ProceduralArt.FadeRight;
            shade.rectTransform.anchorMax = new Vector2(0.6f, 1);
            shade.raycastTarget = false;

            // Halo froid derrière le titre pour détacher la pierre sombre du fond spatial.
            var halo = UIKit.NewRect(screen, "TitleHalo").gameObject.AddComponent<Image>();
            halo.sprite = ProceduralArt.Glow;
            halo.color = new Color(0.4f, 0.5f, 0.85f, 0.22f);
            halo.raycastTarget = false;
            UIKit.Place(halo.rectTransform, new Vector2(0, 1), new Vector2(-110, 120), new Vector2(980, 570));

            // Titre gravé dans la pierre (image générée).
            var titleSprite = UISkin.Sprite("title");
            var title = UIKit.NewRect(screen, "Title").gameObject.AddComponent<Image>();
            title.sprite = titleSprite;
            title.preserveAspect = true;
            title.raycastTarget = false;
            const float titleW = 600f;
            float titleH = titleSprite != null ? titleW * titleSprite.rect.height / titleSprite.rect.width : 300f;
            UIKit.Place(title.rectTransform, new Vector2(0, 1), new Vector2(60, -18), new Vector2(titleW, titleH));

            // Menu dans un cadre orné, centré sous le titre.
            var frame = UISkin.Panel(screen, "MenuFrame");
            UIKit.Place(frame.rectTransform, new Vector2(0, 0), new Vector2(60 + (titleW - 540) / 2, 24), new Vector2(540, 516));
            UIKit.VLayout(frame, UIMetrics.TouchGap, 0, TextAnchor.MiddleCenter);
            var pad = frame.GetComponent<VerticalLayoutGroup>();
            pad.padding = new RectOffset(70, 70, 34, 34);

            var latest = SaveSystem.Latest();
            var cont = UISkin.Button(frame.transform, latest != null
                    ? Loc.T("CONTINUER") + $"\n<size=24><color=#{UIKit.Hex(UISkin.TextDim)}>{Loc.T(latest.raceName)} — {GameConfig.Duration(latest.gameTime)}</color></size>"
                    : Loc.T("CONTINUER"),
                () => app.LoadGame(latest.path), fontSize: UIMetrics.TextButton);
            cont.interactable = latest != null;
            UIKit.Size(cont, 100);

            UIKit.Size(UISkin.Button(frame.transform, Loc.T("NOUVELLE PARTIE"), app.ShowNewGame, primary: true, fontSize: 36), 100);
            UIKit.Size(UISkin.Button(frame.transform, Loc.T("CHARGER UNE PARTIE"), app.ShowLoad, fontSize: UIMetrics.TextButton), 100);
            UIKit.Size(UISkin.Button(frame.transform, Loc.T("TUTORIEL"), app.ShowTutorial, fontSize: UIMetrics.TextButton), 100);

            var version = UISkin.Text(screen, UIKit.VersionText, 24, UISkin.TextDim, UISkin.FontBody, TextAnchor.LowerRight);
            UIKit.Place(version.rectTransform, new Vector2(1, 0), new Vector2(-30, 20), new Vector2(300, 34));

            ShopScreen.HubPanel(screen, app);

            // Barre du haut à droite : compte connecté (et titre équipé), paramètres, déconnexion.
            var bar = UIKit.NewRect(screen, "TopBar");
            UIKit.Place(bar, new Vector2(1, 1), new Vector2(-30, -24), new Vector2(760, 80));
            UIKit.HLayout(bar, UIMetrics.TouchGap, 0, TextAnchor.MiddleRight);
            var auth = Auth.AuthService.Instance;
            bool signedIn = auth != null && auth.IsSignedIn;
            string who = !signedIn ? "" : string.IsNullOrEmpty(auth.DisplayName) ? Loc.T("Connecté") : Loc.F("Connecté : {0}", auth.DisplayName);
            var commanderTitle = Profile.Equipped(CosmeticCategory.Title);
            if (commanderTitle != null)
                who += $"\n<color=#{UIKit.Hex(commanderTitle.Primary)}><b>{commanderTitle.Name}</b></color>";
            UIKit.Size(UISkin.Text(bar, who, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.MiddleRight), -1, -1, 1);
            UIKit.Size(UISkin.Button(bar, Loc.T("PARAMÈTRES"), () => SettingsScreen.Open(screen), fontSize: 26, wings: false), -1, 220);
            if (signedIn) UIKit.Size(UISkin.Button(bar, Loc.T("DÉCONNEXION"), auth.SignOut, fontSize: 26, wings: false), -1, 220);
            return screen.gameObject;
        }

        // ---------------- Chargement ----------------

        static readonly Color StoneText = new(0.78f, 0.74f, 0.67f);

        static RectTransform ModalPanel(RectTransform screen, string title)
        {
            UIKit.Overlay(screen, new Color(0, 0, 0, 0.4f)).raycastTarget = false;
            var panel = UISkin.Panel(screen);
            UIKit.Place(panel.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1240, 720));
            var t = UISkin.Text(panel.transform, title, 40, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter);
            UIKit.Place(t.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(1000, 56));
            var d = UIKit.NewRect(panel.transform, "Divider").gameObject.AddComponent<Image>();
            d.sprite = UISkin.Sprite("divider");
            d.raycastTarget = false;
            UIKit.Place(d.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -84), new Vector2(560, 24));
            return panel.rectTransform;
        }

        static void PlaceBottom(Button b, float anchorX, float x, float width)
        {
            UIKit.Place((RectTransform)b.transform, new Vector2(anchorX, 0), new Vector2(x, 30), new Vector2(width, UIMetrics.MinTouch));
        }

        public static GameObject Load(RectTransform root, GameApp app)
        {
            var screen = UIKit.Stretch(UIKit.NewRect(root, "Load"));
            var panel = ModalPanel(screen, Loc.T("CHARGER UNE PARTIE"));

            var listArea = UIKit.NewRect(panel, "List");
            UIKit.Stretch(listArea, 60, 150, 60, 124);
            var list = UIKit.ScrollArea(listArea, UIMetrics.TouchGap);

            var saves = SaveSystem.List();
            if (saves.Count == 0)
                UIKit.Size(UISkin.Text(list, Loc.T("Aucune sauvegarde pour l'instant."), UIMetrics.TextBody, UISkin.TextDim, null, TextAnchor.MiddleCenter), 80);

            foreach (var info in saves)
            {
                var item = info;
                var card = UIKit.Panel(list, UIKit.CardColor, "Save");
                UIKit.Size(card, 124);
                var h = UIKit.HLayout(card, UIMetrics.TouchGap);
                h.padding = new RectOffset(28, 14, 14, 14);
                var local = item.savedAt.ToLocalTime();
                var details = Loc.F(item.colonies > 1 ? "Difficulté {0} • {1} colonies • {2:dd/MM/yyyy HH:mm}" : "Difficulté {0} • {1} colonie • {2:dd/MM/yyyy HH:mm}",
                    Loc.T(item.difficultyName).ToLowerInvariant(), item.colonies, local);
                var text = $"<b>{Loc.T(item.raceName).ToUpperInvariant()}</b>  —  " + Loc.F("{0} de jeu", GameConfig.Duration(item.gameTime)) + "\n" +
                           $"<size={UIMetrics.TextMin}><color=#{UIKit.Hex(UISkin.TextDim)}>{details}</color></size>";
                UIKit.Size(UISkin.Text(card.transform, text, 32, UISkin.TextSteel), -1, -1, 1);
                UIKit.Size(UISkin.Button(card.transform, Loc.T("CHARGER"), () => app.LoadGame(item.path), true, 30, false), -1, 210);
                UIKit.Size(UISkin.Button(card.transform, Loc.T("SUPPRIMER"), () =>
                {
                    SaveSystem.Delete(item.path);
                    app.ShowLoad();
                }, false, 28, false), -1, 200);
            }

            PlaceBottom(UISkin.Button(panel, Loc.T("RETOUR"), app.ShowHub, fontSize: UIMetrics.TextButton), 0, 100, 240);
            return screen.gameObject;
        }

        // ---------------- Tutoriel ----------------

        static readonly (string title, string body)[] TutorialPages =
        {
            ("Bienvenue, Commandant",
                "Votre peuple vient de quitter son monde natal. Votre mission : étendre votre empire à travers la galaxie.\n\n" +
                "La partie se joue en temps réel. Chaque peuple démarre dans une région différente de la carte."),
            ("La carte galactique",
                "• Glissez un doigt pour vous déplacer.\n• Pincez avec deux doigts pour zoomer.\n• Touchez une planète pour voir ses informations.\n\n" +
                "En bas à droite : PAUSE, x1, x2 et x4 règlent la vitesse du jeu."),
            ("Le radar",
                "Le cercle autour de chacune de vos planètes est son radar. Il détecte les planètes proches et les vaisseaux qui y entrent.\n\n" +
                "Radar, Super radar, Hyper radar, Radar quantique : chaque amélioration se recherche (domaine vaisseaux) et agrandit la portée de toutes vos planètes.\n\n" +
                "Au-delà, c'est l'inconnu : vos vaisseaux ont un petit radar pour explorer."),
            ("Les batailles",
                "Quand une de vos flottes rencontre une flotte ennemie, le jeu se met en pause. L'option « Simuler les combats : spatiaux » (MENU > PARAMÈTRES) décide de la suite :\n\n" +
                "• OUI : seul le résultat s'affiche, calculé avec les caractéristiques de tous les vaisseaux.\n" +
                "• NON : vous commandez la bataille. Touchez un de vos gros vaisseaux, puis l'espace pour le déplacer ou un ennemi pour l'attaquer. Vos chasseurs se battent tout seuls.\n\n" +
                "La bataille se termine quand un camp n'a plus de vaisseau. Le vainqueur garde ses survivants."),
            ("Conquérir une planète",
                "Embarquez des blindés (fenêtre FLOTTE, en orbite d'une de vos planètes : destroyers, corvettes et vaisseau amiral ont des soutes), puis envoyez la flotte sur une planète ennemie.\n\n" +
                "Sans défense au sol, elle est à vous. Sinon, vos blindés débarquent : il faut détruire tous les blindés et toutes les stations de défense. L'option « Simuler les combats : terrestres » décide de la suite :\n\n" +
                "• OUI : seul le résultat s'affiche.\n" +
                "• NON : touchez un de vos blindés, puis le sol pour l'y envoyer ou un ennemi pour l'attaquer. Les blindés ennemis vous cherchent tout seuls ; une station tire sur le premier blindé qui entre à sa portée."),
            ("La diplomatie",
                "Dès qu'un peuple est repéré par vos radars, il apparaît dans DIPLOMATIE, en bas à droite. Au départ, vous êtes en guerre avec tous.\n\n" +
                "Chaque peuple a une opinion de vous : les cadeaux la font monter, les combats la font baisser. Assez haute, elle permet de signer :\n\n" +
                "• la paix : plus aucun combat entre vous ;\n" +
                "• un accord commercial : des revenus en plus ;\n" +
                "• une alliance : vous voyez ce que voient les radars de leurs planètes.\n\n" +
                "Un peuple peut aussi vous faire des propositions, ou rompre la paix s'il vous déteste."),
            ("La recherche",
                "Trois domaines : urbain, spatial et terrestre (blindés). Le bouton RECHERCHE, en bas à droite, montre les technologies que vous pouvez découvrir tout de suite.\n\n" +
                "Chaque découverte en ouvre de nouvelles. D'autres demandent davantage de centres R&D du domaine : l'écran vous dit quand en construire un. Avoir plus de centres rend aussi les recherches plus rapides.\n\n" +
                "Une seule recherche à la fois. Son prix est prélevé petit à petit, et une recherche arrêtée garde son avancement."),
            ("Les planètes",
                "Chaque planète a deux statistiques, de 50 % à 210 % :\n\n" +
                "• Fabrication : vitesse de construction des bâtiments et des unités.\n" +
                "• Démographie : vitesse de croissance et nombre maximal d'habitants."),
            ("L'argent",
                "Votre argent de départ dépend de la difficulté ({0} en Moyen).\n\n" +
                "Vos habitants paient des impôts en continu : plus ils sont nombreux, plus vous gagnez. Touchez « i » sur une planète pour régler ses impôts. Vos habitants ont besoin de logement, de nourriture, de santé et de sécurité : construisez les infrastructures, alimentez-les en énergie et donnez-leur des travailleurs. Impôts trop lourds ou besoins manquants font chuter le moral ; sous 20 %, c'est l'émeute et plus aucun impôt n'est perçu.\n\n" +
                "Votre revenu net par minute est affiché en haut de l'écran."),
            ("Coloniser",
                "Sauf en Cauchemar, vous commencez avec un vaisseau colon, embarqué dans votre flotte de départ. Sinon, construisez-en un au chantier spatial.\n\n" +
                "1. Touchez une planète libre.\n2. Touchez COLONISER : le vaisseau colon le plus proche quitte sa flotte et part seul vers la planète.\n\n" +
                "À son arrivée, il fonde une colonie. Une flotte qui transporte un colon ne colonise pas en passant. La partie est sauvegardée automatiquement chaque minute."),
        };

        public static GameObject Tutorial(RectTransform root, GameApp app)
        {
            int page = 0;
            Button prev = null, next = null;
            var screen = UIKit.Stretch(UIKit.NewRect(root, "Tutorial"));
            var panel = ModalPanel(screen, Loc.T("TUTORIEL"));

            var counter = UISkin.Text(panel, "", UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBold, TextAnchor.MiddleRight);
            UIKit.Place(counter.rectTransform, new Vector2(1, 1), new Vector2(-60, -36), new Vector2(200, 40));
            var title = UISkin.Text(panel, "", 38, UISkin.TextWarm, UISkin.FontBold, TextAnchor.MiddleLeft);
            UIKit.Place(title.rectTransform, new Vector2(0, 1), new Vector2(80, -124), new Vector2(1080, 56));
            var body = UISkin.Text(panel, "", UIMetrics.TextBody, UISkin.TextSteel, UISkin.FontBody, TextAnchor.UpperLeft);
            UIKit.Stretch(body.rectTransform, 80, 150, 80, 196);
            body.lineSpacing = 1.1f;

            PlaceBottom(UISkin.Button(panel, Loc.T("RETOUR"), app.ShowHub, fontSize: UIMetrics.TextButton), 0, 100, 240);
            prev = UISkin.Button(panel, Loc.T("PRÉCÉDENT"), () => { page--; Show(); }, fontSize: UIMetrics.TextButton);
            PlaceBottom(prev, 1, -480, 260);
            next = UISkin.Button(panel, Loc.T("SUIVANT"), () =>
            {
                if (page < TutorialPages.Length - 1) { page++; Show(); }
                else app.ShowHub();
            }, primary: true, fontSize: UIMetrics.TextButton);
            PlaceBottom(next, 1, -100, 260);

            void Show()
            {
                title.text = Loc.T(TutorialPages[page].title).ToUpperInvariant();
                // Seul paramètre des pages : l'argent de départ (page « L'argent »).
                body.text = Loc.F(TutorialPages[page].body, GameConfig.Money(GameConfig.StartingMoney));
                counter.text = $"{page + 1} / {TutorialPages.Length}";
                prev.interactable = page > 0;
                UIKit.SetLabel(next, Loc.T(page == TutorialPages.Length - 1 ? "TERMINER" : "SUIVANT"));
            }

            Show();
            return screen.gameObject;
        }
    }
}
