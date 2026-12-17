using System.Collections.Generic;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics.UI
{
    /// <summary>État d'une carte de technologie à l'écran.</summary>
    public enum TechCardState { Disponible, EnCours, Arretee }

    /// <summary>
    /// Visuels de l'écran de recherche (images de Resources/UI rendues par Tools/art/blender_research*.py
    /// et montées par Tools/art/generate_research.py).
    /// </summary>
    public static class ResearchSkin
    {
        /// <summary>Épaisseur du cadre de carte en unités d'écran : garder le contenu à l'intérieur de cette marge.</summary>
        public const float CardPadding = 20f;

        const float CardPixelsPerUnit = 200f;   // l'interface compte 100 pixels de sprite par unité
        const float CardBorder = 72f;           // bordure en pixels de l'image
        static readonly Dictionary<string, Sprite> frames = new();

        /// <summary>
        /// Illustration d'une technologie : Resources/UI/tech_{id}. Carrée, déjà encadrée (fond sombre et
        /// fin cadre de métal compris) : à afficher telle quelle, sans autre cadre autour.
        /// </summary>
        public static Sprite Icon(TechDef t) => UISkin.Sprite("tech_" + t.Id);

        /// <summary>
        /// Cadre de carte, étirable (9-slice, Image.Type.Sliced), selon le domaine et l'état.
        /// Coins de 36 unités : ne pas descendre sous 80 x 80. Le fond sombre est compris dans l'image.
        /// </summary>
        public static Sprite CardFrame(TechCategory c, TechCardState state)
        {
            string name = "recherche_carte_" + Key(c) + state switch
            {
                TechCardState.EnCours => "_encours",
                TechCardState.Arretee => "_arretee",
                _ => "_disponible",
            };
            if (frames.TryGetValue(name, out var frame) && frame != null) return frame;
            var source = UISkin.Sprite(name);
            if (source == null) return null;
            // Image en double résolution (2 pixels par unité d'écran), découpée en 9 ici.
            var tex = source.texture;
            frame = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f),
                CardPixelsPerUnit, 0, SpriteMeshType.FullRect, Vector4.one * CardBorder);
            frame.name = name;
            frames[name] = frame;
            return frame;
        }

        /// <summary>Emblème d'un domaine (onglets) : médaillon rond sur fond transparent.</summary>
        public static Sprite CategoryIcon(TechCategory c) => UISkin.Sprite("recherche_embleme_" + Key(c));

        /// <summary>Couleur d'accent d'un domaine.</summary>
        public static Color Accent(TechCategory c) => c switch
        {
            TechCategory.Urbain => new Color(0.55f, 0.85f, 0.9f),
            TechCategory.Spatial => new Color(0.65f, 0.7f, 1f),
            _ => new Color(1f, 0.65f, 0.5f),
        };

        static string Key(TechCategory c) => c switch
        {
            TechCategory.Urbain => "urbain",
            TechCategory.Spatial => "spatial",
            _ => "terrestre",
        };
    }
}
