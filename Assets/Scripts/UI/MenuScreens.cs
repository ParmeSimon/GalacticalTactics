using System.Collections.Generic;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>Écrans du hub : accueil, chargement (nouvelle partie et tutoriel : NewGameScreen, guide en partie : TutorialGuide).</summary>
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
            UIKit.Place(frame.rectTransform, new Vector2(0, 0), new Vector2(60 + (titleW - 540) / 2, 24), new Vector2(540, 500));
            UIKit.VLayout(frame, UIMetrics.TouchGap, 0, TextAnchor.MiddleCenter);
            var pad = frame.GetComponent<VerticalLayoutGroup>();
            pad.padding = new RectOffset(50, 50, 26, 26);

            var latest = SaveSystem.Latest();
            var cont = UISkin.Button(frame.transform, latest != null
                    ? Loc.T("CONTINUER") + $"\n<size=24><color=#{UIKit.Hex(UISkin.TextDim)}>{Loc.T(latest.raceName)} — {GameConfig.Duration(latest.gameTime)}</color></size>"
                    : Loc.T("CONTINUER"),
                () => app.LoadGame(latest.path), fontSize: UIMetrics.TextButton);
            cont.interactable = latest != null;
            UIKit.Size(cont, 100);

            UIKit.Size(UISkin.Button(frame.transform, Loc.T("NOUVELLE PARTIE"), app.ShowModes, primary: true, fontSize: 36), 100);
            UIKit.Size(UISkin.Button(frame.transform, Loc.T("CHARGER UNE PARTIE"), app.ShowLoad, fontSize: UIMetrics.TextButton), 100);

            // Paramètres et déconnexion côte à côte : le menu tient sous le titre sur l'écran le plus bas.
            var auth = Auth.AuthService.Instance;
            bool signedIn = auth != null && auth.IsSignedIn;
            var account = UIKit.Row(frame.transform, UIMetrics.MinTouch, UIMetrics.TouchGap);
            account.GetComponent<HorizontalLayoutGroup>().childForceExpandWidth = true;
            UIKit.Size(UISkin.Button(account, Loc.T("PARAMÈTRES"), () => SettingsScreen.Open(screen), fontSize: 26, wings: false), -1, -1, 1);
            if (signedIn) UIKit.Size(UISkin.Button(account, Loc.T("DÉCONNEXION"), auth.SignOut, fontSize: 26, wings: false), -1, -1, 1);

            var version = UISkin.Text(screen, UIKit.VersionText, 24, UISkin.TextDim, UISkin.FontBody, TextAnchor.LowerRight);
            UIKit.Place(version.rectTransform, new Vector2(1, 0), new Vector2(-30, 20), new Vector2(300, 34));

            ShopScreen.HubPanel(screen, app);

            // En haut à droite : le compte Apple connecté et le titre équipé (l'identité du joueur pour le multijoueur).
            // Le nom de commandant choisi pour le jeu en ligne, sinon le prénom du compte Apple.
            if (signedIn)
            {
                string shown = Net.ServerConnection.KnownName;
                if (string.IsNullOrEmpty(shown)) shown = string.IsNullOrEmpty(auth.DisplayName) ? Loc.T("Commandant") : auth.DisplayName;
                PlayerBadge(screen, shown);
            }
            return screen.gameObject;
        }

        /// <summary>Logo Apple, nom du joueur et titre équipé, dans une plaque en haut à droite.</summary>
        static void PlayerBadge(RectTransform screen, string playerName)
        {
            var frame = UIKit.NewRect(screen, "PlayerBadge").gameObject.AddComponent<Image>();
            frame.sprite = UISkin.Sprite("btn_normal");
            frame.type = Image.Type.Sliced;
            frame.raycastTarget = false;
            UIKit.Place(frame.rectTransform, new Vector2(1, 1), new Vector2(-30, -20), new Vector2(0, 104));
            var h = UIKit.HLayout(frame, 14, 0, TextAnchor.MiddleRight);
            h.padding = new RectOffset(24, 30, 10, 10);
            h.childForceExpandHeight = false;
            frame.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            AppleLogo(frame.transform);

            var lines = UIKit.NewRect(frame.transform, "Lines");
            UIKit.VLayout(lines, 0, 0, TextAnchor.MiddleLeft);
            var name = UISkin.Text(lines, playerName, 32, UISkin.TextWarm, UISkin.FontBold);
            name.horizontalOverflow = HorizontalWrapMode.Overflow;
            UIKit.Size(name, 38);
            var commanderTitle = Profile.Equipped(CosmeticCategory.Title);
            if (commanderTitle != null)
                UIKit.Size(UISkin.Text(lines, commanderTitle.Name, UIMetrics.TextMin, commanderTitle.Primary, UISkin.FontBody), 30);
        }

        /// <summary>
        /// Logo Apple : l'image officielle d'Apple si elle a été ajoutée (Resources/UI/apple_logo), sinon le symbole
        /// des polices système d'iOS (U+F8FF, absent des autres plateformes : rien n'est affiché dans l'éditeur Windows).
        /// </summary>
        static void AppleLogo(Transform parent)
        {
            var sprite = Resources.Load<Sprite>("UI/apple_logo");
            if (sprite != null)
            {
                var img = UIKit.NewRect(parent, "AppleLogo").gameObject.AddComponent<Image>();
                img.sprite = sprite;
                img.preserveAspect = true;
                img.raycastTarget = false;
                UIKit.Size(img, 56, 48);
                return;
            }
#if UNITY_IOS && !UNITY_EDITOR
            var font = Font.CreateDynamicFontFromOSFont(new[] { "Helvetica Neue", "Helvetica" }, 52);
            var glyph = UISkin.Text(parent, "\uF8FF", 52, Color.white, font, TextAnchor.MiddleCenter);
            UIKit.Size(glyph, 64, 52);
#endif
        }
        // ---------------- Modes de jeu ----------------

        /// <summary>Nouvelle partie : trois cartes, tutoriel, solo et multijoueur.</summary>
        public static GameObject Modes(RectTransform root, GameApp app)
        {
            var screen = UIKit.Stretch(UIKit.NewRect(root, "Modes"));
            UIKit.Overlay(screen, new Color(0, 0, 0, 0.35f)).raycastTarget = false;

            var header = UISkin.Text(screen, Loc.T("NOUVELLE PARTIE"), 48, StoneText, UISkin.FontTitle, TextAnchor.MiddleCenter);
            UIKit.Place(header.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -14), new Vector2(700, 64));
            var divider = UIKit.NewRect(screen, "Divider").gameObject.AddComponent<Image>();
            divider.sprite = UISkin.Sprite("divider");
            divider.raycastTarget = false;
            UIKit.Place(divider.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -80), new Vector2(500, 24));
            var back = UISkin.Button(screen, Loc.T("RETOUR"), app.ShowHub, fontSize: UIMetrics.TextButton);
            UIKit.Place((RectTransform)back.transform, new Vector2(0, 1), new Vector2(76, -8), new Vector2(210, UIMetrics.MinTouch));

            // Trois cartes de 420 × 560 : 1300 de large, l'écran le plus étroit en fait 1440.
            var row = UIKit.NewRect(screen, "Cards");
            UIKit.Place(row, new Vector2(0.5f, 0.5f), new Vector2(0, -40), new Vector2(1300, 560));
            var h = UIKit.HLayout(row, 20, 0, TextAnchor.MiddleCenter);
            h.childForceExpandWidth = true;
            ModeCard(row, "vaisseau_colon", Loc.T("TUTORIEL"),
                Loc.T("Apprenez à jouer dans une petite galaxie, étape par étape."), app.ShowTutorial);
            ModeCard(row, "vaisseau_amiral", Loc.T("SOLO"),
                Loc.T("Affrontez jusqu'à 6 empires rivaux dirigés par l'ordinateur."), app.ShowNewGame);
            ModeCard(row, "vaisseau_destroyer", Loc.T("MULTIJOUEUR"),
                Loc.T("Affrontez d'autres commandants en ligne."), app.ShowMultiplayer);
            return screen.gameObject;
        }

        /// <summary>Carte de mode : vaisseau, nom et description. Sans action : verrouillée (« bientôt »).</summary>
        static void ModeCard(Transform parent, string sprite, string title, string description, System.Action onClick)
        {
            bool open = onClick != null;
            var frame = UISkin.Panel(parent, "ModeCard");
            UIKit.Size(frame, -1, -1, 1);
            var button = frame.gameObject.AddComponent<Button>();
            button.targetGraphic = frame;
            button.interactable = open;
            if (open) button.onClick.AddListener(() => onClick());
            var v = UIKit.VLayout(frame, 12, 0, TextAnchor.UpperCenter);
            v.padding = new RectOffset(34, 34, 40, 40);

            var ship = UIKit.NewRect(frame.transform, "Ship").gameObject.AddComponent<Image>();
            ship.sprite = UISkin.Sprite(sprite);
            ship.preserveAspect = true;
            ship.raycastTarget = false;
            ship.color = open ? Color.white : new Color(0.45f, 0.45f, 0.5f, 0.8f);
            UIKit.Size(ship, 260);

            UIKit.Size(UISkin.Text(frame.transform, title, 44, open ? UISkin.TextWarm : UISkin.TextDim, UISkin.FontTitle, TextAnchor.MiddleCenter), 56);
            var line = UIKit.NewRect(frame.transform, "Divider").gameObject.AddComponent<Image>();
            line.sprite = UISkin.Sprite("divider");
            line.preserveAspect = true;
            line.raycastTarget = false;
            UIKit.Size(line, 18);
            var text = UISkin.Text(frame.transform, open ? description : description + "\n" + Loc.T("Bientôt disponible"),
                UIMetrics.TextMin, open ? UISkin.TextSteel : UISkin.TextDim, UISkin.FontBody, TextAnchor.UpperCenter);
            UIKit.Size(text, 100);

            if (!open)
            {
                var lockIcon = UIKit.NewRect(ship.transform, "Lock").gameObject.AddComponent<Image>();
                lockIcon.sprite = UISkin.Sprite("lock");
                lockIcon.raycastTarget = false;
                UIKit.Place(lockIcon.rectTransform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(96, 96));
            }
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
    }
}
