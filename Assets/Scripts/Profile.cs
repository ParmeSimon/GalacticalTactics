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

        /// <summary>Enregistre sans prévenir les écrans (pendant qu'ils se construisent).</summary>
        public static void SaveQuiet() => File.WriteAllText(FilePath, JsonUtility.ToJson(Data));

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
            if (d.season != null && d.season.premium) spent += Seasons.PremiumPrice;
            d.races.Clear();
            d.owned.Clear();
            d.equipped.Clear();
            d.season = new SeasonProgress(); // le pass repart de zéro (premium rendu avec les autres achats)
            d.crystals = refund ? d.crystals + spent : 0;
            Save();
            return spent;
        }

        /// <summary>Outil de test : le pack de bienvenue, le premier achat doublé et les récompenses du jour redeviennent disponibles.</summary>
        public static void ResetOffers()
        {
            var d = Data;
            d.welcomeBought = false;
            d.welcomeSeen = null;
            d.firstPackDone = false;
            d.daily = new DailyProgress();
            Save();
        }

        /// <summary>Outil de test : ajoute de l'expérience de saison.</summary>
        public static void AddSeasonXp(int xp)
        {
            Data.AddSeasonXp(xp, DateTime.UtcNow);
            Save();
        }

        /// <summary>Outil de test : ajoute des Cristaux.</summary>
        public static void AddCrystals(int amount)
        {
            Data.crystals += amount;
            Save();
        }
    }
}
