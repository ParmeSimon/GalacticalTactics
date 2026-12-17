using UnityEditor;

namespace GalacticTactics.EditorTools
{
    /// <summary>
    /// Scripts modifiés pendant une partie : Unity attend l'arrêt du jeu pour les recharger.
    /// Sans cela, le rechargement vide la mémoire de la partie en cours (plus aucun clic ne répond).
    /// </summary>
    [InitializeOnLoad]
    static class PlayModeReloadGuard
    {
        static bool locked;

        static PlayModeReloadGuard() => EditorApplication.playModeStateChanged += OnChange;

        static void OnChange(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && !locked)
            {
                locked = true;
                EditorApplication.LockReloadAssemblies();
            }
            else if (change == PlayModeStateChange.EnteredEditMode && locked)
            {
                locked = false;
                EditorApplication.UnlockReloadAssemblies();
            }
        }
    }
}
