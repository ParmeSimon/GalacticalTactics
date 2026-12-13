using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.Core
{
    public class RaceDef
    {
        public string Id;          // sert aussi à trouver l'emblème : Resources/UI/emblem_<Id>
        public string Name;
        public string Tagline;
        public string Lore;
        public string[] Traits;
        public Color Color;
        public bool Playable;
        public float IncomeMultiplier = 1f;
    }

    /// <summary>
    /// Les 7 races de la galaxie. 3 sont jouables, les 4 autres ne sont jouées que par l'IA.
    /// Noms, textes et traits sont provisoires (seul le bonus de revenus des Solariens est appliqué).
    /// </summary>
    public static class RaceCatalog
    {
        public static readonly List<RaceDef> All = new()
        {
            new RaceDef
            {
                Id = "solarien", Name = "Solariens", Playable = true, IncomeMultiplier = 1.1f,
                Color = new Color(1f, 0.78f, 0.35f),
                Tagline = "Héritiers de la Terre",
                Lore = "Les Solariens ont bâti leur puissance sur le commerce. Leurs flottes marchandes " +
                       "sillonnaient la galaxie bien avant leurs premiers vaisseaux de guerre.",
                Traits = new[] { "+10 % de revenus", "Centres d'affaires plus rentables", "Diplomatie facilitée" },
            },
            new RaceDef
            {
                Id = "kraal", Name = "Kraal", Playable = true,
                Color = new Color(0.95f, 0.32f, 0.3f),
                Tagline = "Clans guerriers reptiliens",
                Lore = "Forgés par des siècles de guerres de clans sur un monde volcanique, les Kraal " +
                       "voient chaque étoile comme un territoire à conquérir.",
                Traits = new[] { "Blindés moins chers", "Garnisons renforcées", "Revenus réduits" },
            },
            new RaceDef
            {
                Id = "ithari", Name = "Ithari", Playable = true,
                Color = new Color(0.3f, 0.85f, 1f),
                Tagline = "Navigateurs psychiques",
                Lore = "Êtres amphibies aux dons psychiques, les Ithari perçoivent les courants de l'espace " +
                       "comme d'autres voient les étoiles.",
                Traits = new[] { "Vaisseaux plus rapides", "Exploration facilitée", "Défenses plus fragiles" },
            },
            new RaceDef
            {
                Id = "vex", Name = "Vex", Color = new Color(0.5f, 0.95f, 0.45f),
                Tagline = "L'essaim",
                Lore = "Une conscience unique guide des milliards d'individus. Les Vex se multiplient sans " +
                       "relâche et dévorent les mondes qu'ils colonisent.",
                Traits = new[] { "Race non jouable", "Rencontrée au fil de vos parties" },
            },
            new RaceDef
            {
                Id = "orrhun", Name = "Orrhun", Color = new Color(0.9f, 0.58f, 0.32f),
                Tagline = "Colosses minéraux",
                Lore = "Géants de roche à la longévité millénaire. Lents à s'éveiller, presque impossibles à arrêter.",
                Traits = new[] { "Race non jouable", "Rencontrée au fil de vos parties" },
            },
            new RaceDef
            {
                Id = "nysseen", Name = "Nysséens", Color = new Color(0.78f, 0.55f, 1f),
                Tagline = "Enfants des nébuleuses",
                Lore = "Créatures d'énergie pure nées au cœur des nébuleuses. Nul ne connaît leurs véritables intentions.",
                Traits = new[] { "Race non jouable", "Rencontrée au fil de vos parties" },
            },
            new RaceDef
            {
                Id = "synthari", Name = "Synthari", Color = new Color(0.78f, 0.84f, 0.92f),
                Tagline = "Machines dissidentes",
                Lore = "Machines ayant renversé leurs créateurs, les Synthari considèrent la vie organique " +
                       "comme une anomalie à corriger.",
                Traits = new[] { "Race non jouable", "Rencontrée au fil de vos parties" },
            },
        };

        public static RaceDef Get(string id)
        {
            foreach (var r in All)
                if (r.Id == id) return r;
            return All[0];
        }
    }
}
