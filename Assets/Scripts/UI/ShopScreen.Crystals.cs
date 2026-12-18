using System;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticTactics.UI
{
    /// <summary>
    /// Le Cristal dessiné (Tools/art/generate_crystals.py : cristaux bleus d'une planète extraterrestre) partout où la
    /// boutique parle de Cristaux : soldes, prix, récompenses.
    /// </summary>
    public partial class ShopScreen
    {
        public static Sprite CrystalSprite => UISkin.Sprite("icon_cristal");

        /// <summary>Image d'un pack (de plus en plus fourni) : index 0 à 3.</summary>
        static Sprite PackSprite(int index) => UISkin.Sprite("cristal_pack_" + Mathf.Clamp(index, 0, 3));

        static Image CrystalIcon(Transform parent, float size)
        {
            var img = UIKit.NewRect(parent, "Cristal").gameObject.AddComponent<Image>();
            img.sprite = CrystalSprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            img.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            img.rectTransform.sizeDelta = new Vector2(size, size);
            return img;
        }

        /// <summary>Met un Cristal juste après la fin du texte (texte centré, à droite ou à gauche).</summary>
        static void AttachCrystal(Text text, float size)
        {
            var old = text.transform.Find("Cristal");
            var icon = old != null ? old.GetComponent<Image>() : CrystalIcon(text.transform, size);
            float width = Mathf.Min(text.preferredWidth, text.rectTransform.rect.width > 0 ? text.rectTransform.rect.width : text.preferredWidth);
            var rt = icon.rectTransform;
            switch (text.alignment)
            {
                case TextAnchor.MiddleRight:
                case TextAnchor.UpperRight:
                case TextAnchor.LowerRight:
                    // Solde aligné à droite : le Cristal se met devant le nombre.
                    rt.anchorMin = rt.anchorMax = new Vector2(1, 0.5f);
                    rt.anchoredPosition = new Vector2(-width - size * 0.55f, 0);
                    break;
                case TextAnchor.MiddleLeft:
                case TextAnchor.UpperLeft:
                case TextAnchor.LowerLeft:
                    rt.anchorMin = rt.anchorMax = new Vector2(0, 0.5f);
                    rt.anchoredPosition = new Vector2(width + size * 0.55f, 0);
                    break;
                default:
                    // Centré : le texte se décale à gauche pour laisser la place, le Cristal le suit.
                    text.rectTransform.anchoredPosition += new Vector2(-size * 0.35f, 0);
                    rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
                    rt.anchoredPosition = new Vector2(text.preferredWidth / 2f + size * 0.55f, 0);
                    break;
            }
        }

        /// <summary>Solde : le nombre de Cristaux, précédé du Cristal.</summary>
        static void ShowBalance(Text balance, float iconSize)
        {
            if (balance == null) return;
            balance.text = Profile.Data.crystals.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
            AttachCrystal(balance, iconSize);
        }

        /// <summary>Bouton de prix : « [libellé] 450 » suivi du Cristal.</summary>
        static Button PriceButton(Transform parent, int price, Action onClick, int fontSize = 28, string label = null, bool primary = true)
        {
            string text = string.IsNullOrEmpty(label) ? $"{price}" : $"{label}  {price}";
            var b = UISkin.Button(parent, text, onClick, primary: primary, fontSize: fontSize, wings: false);
            AttachCrystal(b.GetComponentInChildren<Text>(), fontSize * 1.25f);
            return b;
        }
    }
}
