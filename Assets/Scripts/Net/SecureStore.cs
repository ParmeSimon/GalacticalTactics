using System.Runtime.InteropServices;
using UnityEngine;

namespace GalacticTactics.Net
{
    /// <summary>
    /// Secrets du jeu (session du serveur en ligne). Sur iPhone : le trousseau d'iOS (Plugins/iOS/GTKeychain.mm), chiffré,
    /// propre à l'appareil et hors des sauvegardes. Ailleurs (éditeur, tests) : PlayerPrefs.
    /// Une valeur restée dans PlayerPrefs par une ancienne version est déplacée dans le trousseau à la première lecture.
    /// </summary>
    public static class SecureStore
    {
#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern int GT_KeychainSet(string key, string value);
        [DllImport("__Internal")] static extern string GT_KeychainGet(string key);
        [DllImport("__Internal")] static extern void GT_KeychainDelete(string key);

        public static string Get(string key)
        {
            var value = GT_KeychainGet(key);
            if (!string.IsNullOrEmpty(value)) return value;
            if (!PlayerPrefs.HasKey(key)) return "";
            value = PlayerPrefs.GetString(key, ""); // ancienne version : on la range dans le trousseau
            if (!string.IsNullOrEmpty(value) && GT_KeychainSet(key, value) == 1)
            {
                PlayerPrefs.DeleteKey(key);
                PlayerPrefs.Save();
            }
            return value;
        }

        public static void Set(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) { Delete(key); return; }
            if (GT_KeychainSet(key, value) == 1)
            {
                if (PlayerPrefs.HasKey(key)) { PlayerPrefs.DeleteKey(key); PlayerPrefs.Save(); }
                return;
            }
            Debug.LogWarning("Trousseau indisponible : session gardée dans les préférences.");
            PlayerPrefs.SetString(key, value);
            PlayerPrefs.Save();
        }

        public static void Delete(string key)
        {
            GT_KeychainDelete(key);
            if (PlayerPrefs.HasKey(key)) { PlayerPrefs.DeleteKey(key); PlayerPrefs.Save(); }
        }
#else
        public static string Get(string key) => PlayerPrefs.GetString(key, "");

        public static void Set(string key, string value)
        {
            if (string.IsNullOrEmpty(value)) { Delete(key); return; }
            PlayerPrefs.SetString(key, value);
            PlayerPrefs.Save();
        }

        public static void Delete(string key)
        {
            PlayerPrefs.DeleteKey(key);
            PlayerPrefs.Save();
        }
#endif
    }
}
