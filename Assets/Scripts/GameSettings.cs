using UnityEngine;

namespace GalacticTactics
{
    /// <summary>Préférences du joueur, gardées sur l'appareil (PlayerPrefs), communes à toutes les parties.</summary>
    public static class GameSettings
    {
        const string SimulateKey = "settings.simulateBattles"; // combats spatiaux (nom d'origine, gardé pour les réglages déjà faits)
        const string SimulateGroundKey = "settings.simulateGroundBattles";
        const string MasterKey = "settings.volume.master";
        const string MusicKey = "settings.volume.music";
        const string EffectsKey = "settings.volume.effects";
        const string MutedKey = "settings.muted";

        /// <summary>Combats spatiaux. Oui : une rencontre se règle d'elle-même et seul le bilan s'affiche. Non : le joueur commande la bataille.</summary>
        public static bool SimulateSpaceBattles
        {
            get => PlayerPrefs.GetInt(SimulateKey, 1) == 1;
            set => PlayerPrefs.SetInt(SimulateKey, value ? 1 : 0);
        }

        /// <summary>Combats terrestres (débarquement sur une planète défendue). Oui : bilan seul. Non : le joueur commande ses blindés.</summary>
        public static bool SimulateGroundBattles
        {
            get => PlayerPrefs.GetInt(SimulateGroundKey, 1) == 1;
            set => PlayerPrefs.SetInt(SimulateGroundKey, value ? 1 : 0);
        }

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat(MasterKey, 1f);
            set { PlayerPrefs.SetFloat(MasterKey, value); ApplyVolume(); }
        }

        /// <summary>Volume à donner aux sources de musique (AudioSource.volume) ; le volume général s'y ajoute.</summary>
        public static float MusicVolume
        {
            get => PlayerPrefs.GetFloat(MusicKey, 1f);
            set => PlayerPrefs.SetFloat(MusicKey, value);
        }

        /// <summary>Volume à donner aux sources d'effets sonores (AudioSource.volume) ; le volume général s'y ajoute.</summary>
        public static float EffectsVolume
        {
            get => PlayerPrefs.GetFloat(EffectsKey, 1f);
            set => PlayerPrefs.SetFloat(EffectsKey, value);
        }

        public static bool Muted
        {
            get => PlayerPrefs.GetInt(MutedKey, 0) == 1;
            set { PlayerPrefs.SetInt(MutedKey, value ? 1 : 0); ApplyVolume(); }
        }

        /// <summary>Applique le volume général et la coupure du son à tout le jeu.</summary>
        public static void ApplyVolume() => AudioListener.volume = Muted ? 0f : MasterVolume;
    }
}
