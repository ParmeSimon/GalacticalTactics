using System;
using System.IO;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics
{
    /// <summary>
    /// Profil du joueur (Cristaux, cosmétiques), enregistré sur l'appareil. Sans serveur, il n'est pas protégé
    /// contre la triche : à valider côté serveur avant une sortie publique.
    /// </summary>
    public static class Profile
    {
        static CosmeticProfile data;
        static string FilePath => Path.Combine(Application.persistentDataPath, "profile.json");

        /// <summary>Après chaque achat ou changement d'équipement.</summary>
        public static event Action Changed;

        public static CosmeticProfile Data
        {
            get
            {
                if (data != null) return data;
                try { data = File.Exists(FilePath) ? JsonUtility.FromJson<CosmeticProfile>(File.ReadAllText(FilePath)) : null; }
                catch (Exception e) { Debug.LogError($"Profil illisible : {e.Message}"); }
                return data ??= new CosmeticProfile();
            }
        }

        public static void Save()
        {
            File.WriteAllText(FilePath, JsonUtility.ToJson(Data));
            Changed?.Invoke();
        }

        public static CosmeticDef Equipped(CosmeticCategory c) => Data.Equipped(c);
    }
}
