using System;
using GalacticTactics.Core;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Fiche de la flotte sélectionnée, en bas à gauche de la galaxie : portrait du vaisseau principal, nom, effectifs,
    /// statut (ou ordre refusé) et boutons FLOTTE / ANNULER. Le détail complet est dans FleetScreen.
    /// </summary>
    public class FleetCard : MonoBehaviour
    {
        // Largeur : « En orbite de Andromède 10 » et la consigne tiennent côte à côte en TextMin.
        const float Width = 680f, Height = 220f, Pad = 18f;
        const float PortraitW = 84f, PortraitH = 72f;
        const float TextLeft = Pad + PortraitW + 12f;      // colonne à droite du portrait
        const float TextRight = Width - Pad;
        const float Line1Top = 12f, Line1Height = 38f;
        const float Line2Top = 54f, Line2Height = 38f;
        const float StatusIcon = 34f, StatusLeft = TextLeft + StatusIcon + 8f;
        const float CounterIcon = 30f;
        const int TitleSize = 30, StatusSize = 28, StatusSizeMin = 20; // sous TextMin : dernier recours, nom très long
        static string Hint => Loc.T("Touchez une destination");

        static readonly Color OrbitColor = new(0.45f, 0.9f, 1f);
        static readonly Color JoinColor = new(0.64f, 0.79f, 1f);
        static readonly Color IdleColor = new(0.68f, 0.74f, 0.82f);

        /// <summary>Effectif : icône et nombre, masqué quand il n'a rien à dire.</summary>
        class Counter
        {
            public Image icon;
            public Text number;
            public string shown = ""; // vide : masqué
        }

        Image portrait, statusIcon;
        Text title, status, side; // side : temps restant ou consigne, à droite du statut
        Counter ships, fighters, tanks;

        // Dernières valeurs affichées : rien n'est recalculé tant qu'elles ne changent pas.
        bool ready;
        UnitType shownType;
        string shownTitle, shownStatus, shownSide, shownWarning;
        FleetState shownState;

        public static FleetCard Create(Transform parent, Action onFleet, Action onCancel)
        {
            // Le fond garde son raycast : un toucher sur la fiche ne donne pas d'ordre sur la carte.
            var back = UIKit.Panel(parent, UIKit.PanelColor, "FleetCard");
            UIKit.Place(back.rectTransform, Vector2.zero, new Vector2(16, 16), new Vector2(Width, Height));
            var frame = UISkin.Sprite("panel_flotte");
            if (frame != null)
            {
                back.sprite = frame;
                back.color = Color.white;
            }
            var card = back.gameObject.AddComponent<FleetCard>();
            card.Build(back.rectTransform, onFleet, onCancel);
            card.Hide();
            return card;
        }

        void Build(RectTransform root, Action onFleet, Action onCancel)
        {
            var box = UIKit.Panel(root, UIKit.CardColor, "Portrait");
            box.raycastTarget = false;
            PlaceTop(box.rectTransform, Pad, 18f, PortraitW, PortraitH);
            portrait = Picture(box.transform, "Vaisseau");
            UIKit.Stretch(portrait.rectTransform, 4, 4, 4, 4);

            title = OneLine(root, TitleSize, UISkin.TextWarm, UISkin.FontTitle);
            ships = NewCounter(root, "fiche_navires");
            fighters = NewCounter(root, "fiche_chasseurs");
            tanks = NewCounter(root, "fiche_blindes");

            statusIcon = Picture(root, "Statut");
            status = OneLine(root, StatusSize, UISkin.TextSteel, UISkin.FontBold);
            side = OneLine(root, UIMetrics.TextMin, UISkin.TextDim, UISkin.FontBody);

            var row = UIKit.NewRect(root, "Boutons");
            UIKit.Place(row, Vector2.zero, new Vector2(Pad, 14), new Vector2(Width - 2 * Pad, UIMetrics.MinTouch));
            UIKit.HLayout(row, UIMetrics.TouchGap);
            UIKit.Size(UISkin.Button(row, Loc.T("FLOTTE"), onFleet, primary: true, fontSize: 28, wings: false), -1, -1, 1);
            UIKit.Size(UISkin.Button(row, Loc.T("ANNULER"), onCancel, fontSize: 28, wings: false), -1, -1, 1);
        }

        public void Hide() => gameObject.SetActive(false);

        /// <summary>Affiche la fiche ; appelée à chaque image. « warning » : ordre refusé, à la place du statut (null si aucun).</summary>
        public void Show(FleetSummary summary, FleetData fleet, string warning)
        {
            if (!gameObject.activeSelf) gameObject.SetActive(true);

            if (!ready || shownType != fleet.type)
            {
                shownType = fleet.type;
                var icon = GameConfig.Units[fleet.type].Icon;
                SetSprite(portrait, icon != null ? "vaisseau_" + icon : null);
            }

            bool changed = SetCounter(ships, summary.Ships > 0 ? summary.Ships.ToString() : "");
            changed |= SetCounter(fighters, summary.Fighters > 0 ? summary.Fighters.ToString() : "");
            changed |= SetCounter(tanks, summary.TankCapacity > 0 ? $"{summary.Tanks}/{summary.TankCapacity}" : "");
            if (!ready || changed || shownTitle != summary.Title)
            {
                shownTitle = summary.Title;
                LayoutTitle();
            }

            bool waiting = summary.State == FleetState.Orbite || summary.State == FleetState.Arret;
            string right = summary.Seconds >= 0 ? GameConfig.Duration(summary.Seconds) : waiting ? Hint : "";
            if (!ready || shownState != summary.State || shownStatus != summary.Status || shownSide != right || shownWarning != warning)
            {
                shownState = summary.State;
                shownStatus = summary.Status;
                shownSide = right;
                shownWarning = warning;
                if (string.IsNullOrEmpty(warning)) LayoutStatus();
                else LayoutWarning();
            }
            ready = true;
        }

        // ---------------- Mise en page ----------------

        /// <summary>Ligne 1 : effectifs calés à droite, le titre prend la place restante.</summary>
        void LayoutTitle()
        {
            float right = TextRight - 14f; // dégage l'ornement du coin du cadre
            foreach (var c in new[] { tanks, fighters, ships }) // de droite à gauche
            {
                if (c.shown == "") continue;
                float w = WidthOf(c.number);
                PlaceTop(c.number.rectTransform, right - w, Line1Top, w, Line1Height);
                right -= w + 5f + CounterIcon;
                PlaceTop(c.icon.rectTransform, right, Line1Top + (Line1Height - CounterIcon) / 2, CounterIcon, CounterIcon);
                right -= 16f;
            }
            title.text = (shownTitle ?? "").ToUpperInvariant();
            float room = right - TextLeft;
            Fit(title, room, TitleSize, StatusSizeMin);
            PlaceTop(title.rectTransform, TextLeft, Line1Top, room, Line1Height);
        }

        /// <summary>Ligne 2 : statut coloré à gauche, temps restant ou consigne à droite.</summary>
        void LayoutStatus()
        {
            var (icon, color) = shownState switch
            {
                FleetState.Orbite => ("statut_orbite", OrbitColor),
                FleetState.Route => ("statut_route", UIKit.Gold),
                FleetState.Jonction => ("statut_jonction", JoinColor),
                _ => ("statut_arret", IdleColor),
            };
            SetSprite(statusIcon, icon);
            PlaceTop(statusIcon.rectTransform, TextLeft, Line2Top + (Line2Height - StatusIcon) / 2, StatusIcon, StatusIcon);

            bool isHint = shownSide == Hint;
            side.text = shownSide;
            side.font = isHint ? UISkin.FontBody : UISkin.FontBold;
            side.fontSize = isHint ? UIMetrics.TextMin : StatusSize;
            side.color = isHint ? UISkin.TextDim : UISkin.TextSteel;
            float sideWidth = shownSide == "" ? 0 : WidthOf(side);

            status.horizontalOverflow = HorizontalWrapMode.Overflow;
            status.lineSpacing = 1f;
            status.color = color;
            status.text = shownStatus ?? "";
            float full = TextRight - StatusLeft;
            float room = sideWidth > 0 ? full - sideWidth - 10f : full;
            if (!Fit(status, room, StatusSize, StatusSizeMin) && isHint)
            {
                // Nom vraiment trop long : le statut passe avant la consigne.
                sideWidth = 0;
                room = full;
                Fit(status, room, StatusSize, StatusSizeMin);
            }
            PlaceTop(status.rectTransform, StatusLeft, Line2Top, room, Line2Height);
            side.gameObject.SetActive(sideWidth > 0);
            if (sideWidth > 0) PlaceTop(side.rectTransform, TextRight - sideWidth, Line2Top, sideWidth, Line2Height);
        }

        /// <summary>Ordre refusé : il prend toute la ligne 2, sur deux lignes de texte au besoin.</summary>
        void LayoutWarning()
        {
            const float top = 49f, height = 58f; // entre le titre et les boutons
            SetSprite(statusIcon, "statut_alerte");
            PlaceTop(statusIcon.rectTransform, TextLeft, top + (height - StatusIcon) / 2, StatusIcon, StatusIcon);
            side.gameObject.SetActive(false);
            status.horizontalOverflow = HorizontalWrapMode.Wrap;
            status.lineSpacing = 0.85f;
            status.fontSize = UIMetrics.TextMin;
            status.color = UIKit.Bad;
            status.text = shownWarning;
            PlaceTop(status.rectTransform, StatusLeft, top, TextRight - StatusLeft, height);
        }

        // ---------------- Petits outils ----------------

        /// <summary>Place un élément depuis le coin haut gauche de la fiche.</summary>
        static void PlaceTop(RectTransform rt, float x, float y, float w, float h) =>
            UIKit.Place(rt, new Vector2(0, 1), new Vector2(x, -y), new Vector2(w, h));

        static float WidthOf(Text t) => Mathf.Ceil(t.preferredWidth) + 2f;

        /// <summary>Réduit le texte jusqu'à ce qu'il tienne sur une ligne ; faux s'il déborde encore à la taille minimale.</summary>
        static bool Fit(Text t, float width, int max, int min)
        {
            t.fontSize = max;
            while (t.preferredWidth > width && t.fontSize > min) t.fontSize--;
            return t.preferredWidth <= width;
        }

        static Text OneLine(Transform parent, int size, Color color, Font font)
        {
            var t = UISkin.Text(parent, "", size, color, font);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            return t;
        }

        static Image Picture(Transform parent, string name)
        {
            var img = UIKit.NewRect(parent, name).gameObject.AddComponent<Image>();
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        /// <summary>Image absente : rien, plutôt qu'un carré blanc.</summary>
        static void SetSprite(Image img, string name)
        {
            img.sprite = name != null ? UISkin.Sprite(name) : null;
            img.enabled = img.sprite != null;
        }

        static Counter NewCounter(Transform parent, string icon)
        {
            var c = new Counter
            {
                icon = Picture(parent, icon),
                number = OneLine(parent, 28, UISkin.TextSteel, UISkin.FontBold),
            };
            SetSprite(c.icon, icon);
            c.icon.gameObject.SetActive(false);
            c.number.gameObject.SetActive(false);
            return c;
        }

        /// <summary>Change la valeur d'un effectif (vide : masqué) ; vrai si la ligne est à replacer.</summary>
        static bool SetCounter(Counter c, string value)
        {
            if (c.shown == value) return false;
            c.shown = value;
            c.number.text = value;
            c.icon.gameObject.SetActive(value != "");
            c.number.gameObject.SetActive(value != "");
            return true;
        }
    }
}
