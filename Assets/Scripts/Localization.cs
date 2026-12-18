using System;
using System.Collections.Generic;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics
{
    /// <summary>
    /// Charge les traductions de Resources/Localization : chaque fichier JSON liste des entrées { fr, en, ko }.
    /// Le texte français est celui du code (clé) ; une traduction vide garde le français.
    /// </summary>
    public static class Localization
    {
        [Serializable]
        class Entry { public string fr, en, ko; }

        [Serializable]
        class Table { public List<Entry> entries; }

        public static void Load()
        {
            Loc.Clear();
            foreach (var asset in Resources.LoadAll<TextAsset>("Localization"))
            {
                var table = JsonUtility.FromJson<Table>(asset.text);
                if (table?.entries == null)
                {
                    Debug.LogWarning($"Traductions illisibles : {asset.name}");
                    continue;
                }
                foreach (var e in table.entries)
                {
                    Loc.Add(Language.English, e.fr, e.en);
                    Loc.Add(Language.Korean, e.fr, e.ko);
                }
            }
        }
    }
}
