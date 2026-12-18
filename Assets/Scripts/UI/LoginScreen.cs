using GalacticTactics.Auth;
using GalacticTactics.Core;
using GalacticTactics.View;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Écran de connexion affiché au lancement : titre en pierre + bouton « Se connecter avec Apple ».
    /// Le bouton suit les règles d'Apple : fond blanc, texte noir, logo Apple officiel à gauche.
    /// </summary>
    public static class LoginScreen
    {
        public static GameObject Create(RectTransform root, GameApp app)
        {
            var screen = UIKit.Stretch(UIKit.NewRect(root, "Login"));
            var auth = AuthService.Instance;

            // Fond : léger voile sombre + halo froid centré derrière le titre.
            UIKit.Overlay(screen, new Color(0, 0, 0, 0.35f)).raycastTarget = false;
            var halo = UIKit.NewRect(screen, "Halo").gameObject.AddComponent<Image>();
            halo.sprite = ProceduralArt.Glow;
            halo.color = new Color(0.42f, 0.5f, 0.9f, 0.28f);
            halo.raycastTarget = false;
            UIKit.Place(halo.rectTransform, new Vector2(0.5f, 1), new Vector2(0, 60), new Vector2(1300, 640));

            // Titre gravé, centré en haut.
            var titleSprite = UISkin.Sprite("title");
            var title = UIKit.NewRect(screen, "Title").gameObject.AddComponent<Image>();
            title.sprite = titleSprite;
            title.preserveAspect = true;
            title.raycastTarget = false;
            const float titleW = 700f;
            float titleH = titleSprite != null ? titleW * titleSprite.rect.height / titleSprite.rect.width : 300f;
            UIKit.Place(title.rectTransform, new Vector2(0.5f, 1), new Vector2(0, -24), new Vector2(titleW, titleH));

            // Cadre de connexion centré sous le titre.
            var frame = UISkin.Panel(screen, "LoginFrame");
            UIKit.Place(frame.rectTransform, new Vector2(0.5f, 0), new Vector2(0, 40), new Vector2(720, 450));
            var v = UIKit.VLayout(frame, 14, 0, TextAnchor.MiddleCenter);
            v.padding = new RectOffset(80, 80, 40, 36);

            UIKit.Size(UISkin.Text(frame.transform, Loc.T("BIENVENUE, COMMANDANT"), 38, new Color(0.78f, 0.74f, 0.67f), UISkin.FontTitle, TextAnchor.MiddleCenter), 54);
            var d = UIKit.NewRect(frame.transform, "Divider").gameObject.AddComponent<Image>();
            d.sprite = UISkin.Sprite("divider");
            d.preserveAspect = true;
            d.raycastTarget = false;
            UIKit.Size(d, 22);
            UIKit.Size(UISkin.Text(frame.transform, Loc.T("Connectez-vous avec votre compte Apple\npour prendre le commandement de votre empire."),
                28, UISkin.TextSteel, UISkin.FontBody, TextAnchor.MiddleCenter), 92);
            UIKit.Spacer(frame.transform, 4);
            Text error = null;
            Button devButton = null;
            NativeAppleButton nativeButton = null;
            void SetInteractable(bool on)
            {
                if (devButton != null) devButton.interactable = on;
                if (nativeButton != null) nativeButton.Interactable = on;
            }
            void SignIn()
            {
                SetInteractable(false);
                error.text = "";
                auth.SignInWithApple((ok, message) =>
                {
                    if (ok) { app.ShowHub(); return; }
                    SetInteractable(true);
                    if (error != null) error.text = message ?? "";
                });
            }

            if (NativeAppleButton.IsAvailable)
            {
                // iPhone / iPad : bouton OFFICIEL d'Apple, posé par iOS à cet emplacement.
                var slot = UIKit.NewRect(frame.transform, "SignInWithApple");
                UIKit.Size(slot, 100);
                nativeButton = slot.gameObject.AddComponent<NativeAppleButton>();
                nativeButton.style = NativeAppleButton.Style.Blanc; // Apple : style blanc sur fond sombre
                nativeButton.Pressed += SignIn;
            }
            else
            {
                // Éditeur / Windows : imitation pour le développement (jamais livrée sur l'App Store).
                devButton = AppleButton(frame.transform, SignIn);
            }

            error = UISkin.Text(frame.transform, "", UIMetrics.TextMin, UIKit.Bad, UISkin.FontBody, TextAnchor.MiddleCenter);
            UIKit.Size(error, 34);

            // Hors iPhone : discrète mention en bas de l'écran.
            if (!auth.IsAppleAvailable)
            {
                var dev = UISkin.Text(screen, Loc.T("Mode développement : connexion simulée"), UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody, TextAnchor.LowerLeft);
                UIKit.Place(dev.rectTransform, new Vector2(0, 0), new Vector2(30, 20), new Vector2(600, 34));
            }

            var version = UISkin.Text(screen, UIKit.VersionText, 24, UISkin.TextDim, UISkin.FontBody, TextAnchor.LowerRight);
            UIKit.Place(version.rectTransform, new Vector2(1, 0), new Vector2(-30, 20), new Vector2(300, 34));
            return screen.gameObject;
        }

        /// <summary>
        /// IMITATION pour l'éditeur et Windows uniquement (sur iPhone, c'est le bouton natif d'Apple qui s'affiche,
        /// voir NativeAppleButton). Style blanc, comme le bouton natif sur fond sombre.
        ///  - Logo : à télécharger sur developer.apple.com/design/resources (Sign in with Apple),
        ///    version BLANCHE, à déposer dans Assets/Resources/UI/apple_logo.png.
        ///  - Police : SF Pro (developer.apple.com/fonts), fichier SF-Pro-Text-Medium à déposer
        ///    dans Assets/Resources/Fonts/. Sans elle, la police du jeu est utilisée.
        /// </summary>
        static Button AppleButton(Transform parent, System.Action onClick)
        {
            var holder = UIKit.NewRect(parent, "SignInWithApple");
            UIKit.Size(holder, 100);

            // Fin liseré gris : le bouton noir reste lisible sur le fond sombre du cadre.
            var outline = holder.gameObject.AddComponent<Image>();
            outline.sprite = ProceduralArt.Rounded;
            outline.type = Image.Type.Sliced;
            outline.pixelsPerUnitMultiplier = 0.7f;
            outline.color = new Color(1f, 1f, 1f, 0f);

            var rt = UIKit.Stretch(UIKit.NewRect(holder, "Button"), 2, 2, 2, 2);
            var bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = ProceduralArt.Rounded;
            bg.type = Image.Type.Sliced;
            bg.pixelsPerUnitMultiplier = 0.7f;
            bg.color = Color.white;
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = bg;
            var colors = b.colors;
            colors.highlightedColor = new Color(0.94f, 0.94f, 0.94f);
            colors.pressedColor = new Color(0.75f, 0.75f, 0.75f);
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f);
            b.colors = colors;
            b.onClick.AddListener(() => onClick());

            var row = UIKit.NewRect(rt, "Content");
            UIKit.Stretch(row);
            var h = row.gameObject.AddComponent<HorizontalLayoutGroup>();
            h.childAlignment = TextAnchor.MiddleCenter;
            h.spacing = 12;
            h.childControlWidth = h.childControlHeight = true;
            h.childForceExpandWidth = h.childForceExpandHeight = false;

            var logo = Resources.Load<Sprite>("UI/apple_logo");
            if (logo != null)
            {
                var img = UIKit.NewRect(row, "Logo").gameObject.AddComponent<Image>();
                img.sprite = logo;
                img.preserveAspect = true;
                img.raycastTarget = false;
                var le = img.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = 34;
                le.preferredHeight = 40;
            }

            // SF Pro n'a pas de caractères coréens.
            var font = Loc.Current == Language.Korean ? UISkin.FontBody : Resources.Load<Font>("Fonts/SF-Pro-Text-Medium") ?? UISkin.FontBody;
            var label = UISkin.Text(row, Loc.T("Se connecter avec Apple"), 34, Color.black, font, TextAnchor.MiddleCenter);
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            var lle = label.gameObject.AddComponent<LayoutElement>();
            lle.preferredWidth = 340;
            lle.preferredHeight = 60;
            return b;
        }    }
}
