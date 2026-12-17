using GalacticTactics.DebugTools;
using UnityEditor;

namespace GalacticTactics.EditorTools
{
    /// <summary>
    /// Debug : montre l'écran de diplomatie avec tous les peuples étrangers, sans lancer de partie.
    /// Hors Play Mode, le menu démarre d'abord le jeu. Le relancer remet les situations de départ.
    /// </summary>
    [InitializeOnLoad]
    public static class DiplomacyPreviewMenu
    {
        const string MenuPath = "Galactical Tactics/Debug/Voir la diplomatie";
        const string PendingKey = "GalacticTactics.DiplomacyPreview";

        static DiplomacyPreviewMenu() => EditorApplication.playModeStateChanged += OnPlayMode;

        [MenuItem(MenuPath)]
        static void Show()
        {
            if (EditorApplication.isPlaying) { DiplomacyPreview.Open(); return; }
            SessionState.SetBool(PendingKey, true); // survit au rechargement du code à l'entrée en Play Mode
            EditorApplication.isPlaying = true;
        }

        static void OnPlayMode(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredEditMode) SessionState.EraseBool(PendingKey);
            if (change != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(PendingKey, false)) return;
            SessionState.EraseBool(PendingKey);
            EditorApplication.delayCall += () => DiplomacyPreview.Open(); // après le démarrage du jeu
        }
    }
}
