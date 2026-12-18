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

        /// <summary>
        /// Outil de test (menu Galactical Tactics > Achats) : retire les peuples et cosmétiques achetés.
        /// refund : rend les Cristaux dépensés ; sinon les Cristaux repartent aussi de zéro.
        /// Les achats App Store déjà crédités restent notés, pour ne pas être recrédités.
        /// </summary>
        public static int ResetPurchases(bool refund)
        {
            var d = Data;
            int spent = 0;
            foreach (var id in d.races) spent += RaceCatalog.Get(id)?.Price ?? 0;
            foreach (var id in d.owned) spent += Cosmetics.Get(id)?.Price ?? 0;
            d.races.Clear();
            d.owned.Clear();
            d.equipped.Clear();
            d.crystals = refund ? d.crystals + spent : 0;
            Save();
            return spent;
        }

        /// <summary>Outil de test : ajoute des Cristaux.</summary>
        public static void AddCrystals(int amount)
        {
            Data.crystals += amount;
            Save();
        }
    }
}
