using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Taille de la galaxie, choisie à la création de partie. Grande = 0 : les sauvegardes d'avant ce choix.</summary>
    public enum MapSize { Grande, Moyenne, Petite, Duel }

    public class MapSizeDef
    {
        public MapSize Size;
        string name, duration;
        public string Name { get => Loc.T(name); set => name = value; }
        /// <summary>Empires en jeu, joueur compris : les rivaux sont tirés au hasard parmi les autres races.</summary>
        public int Empires;
        /// <summary>Environ 18 planètes par empire, à la même densité sur toutes les tailles.</summary>
        public int Stars;
        public Vector2 Dimensions;
        /// <summary>Durée indicative d'une partie en vitesse x1 (temps réel).</summary>
        public string Duration { get => Loc.T(duration); set => duration = value; }
        /// <summary>Part de la trêve de début de partie (difficulté) conservée : plus courte sur une petite carte.</summary>
        public float TruceFactor;
    }

    public static class MapSizeCatalog
    {
        public static readonly MapSizeDef[] All =
        {
            new() { Size = MapSize.Duel, Name = "Duel", Empires = 2, Stars = 34, Dimensions = new Vector2(139, 78), Duration = "≈ 15 min", TruceFactor = 0.35f },
            new() { Size = MapSize.Petite, Name = "Petite", Empires = 4, Stars = 64, Dimensions = new Vector2(191, 107), Duration = "≈ 30 min", TruceFactor = 0.6f },
            new() { Size = MapSize.Moyenne, Name = "Moyenne", Empires = 5, Stars = 90, Dimensions = new Vector2(228, 127), Duration = "≈ 1 h", TruceFactor = 0.8f },
            new() { Size = MapSize.Grande, Name = "Grande", Empires = 7, Stars = 130, Dimensions = new Vector2(272, 152), Duration = "≈ 1 h 30 et plus", TruceFactor = 1f },
        };

        public static MapSizeDef Get(MapSize size) => System.Array.Find(All, x => x.Size == size);
    }
}
