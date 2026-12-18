using UnityEditor;
using UnityEngine;

namespace GalacticTactics.EditorTools
{
    /// <summary>
    /// Outils de test des achats (profil enregistré sur cette machine, en Play Mode comme hors Play Mode).
    /// Hors Play Mode, l'écran ouvert ne se met pas à jour : rouvrez-le après la remise à zéro.
    /// </summary>
    public static class PurchasesMenu
    {
        const string Root = "Galactical Tactics/Achats/";

        [MenuItem(Root + "Réinitialiser mes achats (rendre les Cristaux)")]
        static void ResetRefund()
        {
            if (!EditorUtility.DisplayDialog("Réinitialiser les achats",
                    "Retirer les peuples et cosmétiques achetés et rendre les Cristaux dépensés ?", "Réinitialiser", "Annuler")) return;
            int spent = Profile.ResetPurchases(refund: true);
            Debug.Log($"Achats réinitialisés : {spent} Cristaux rendus, solde {Profile.Data.crystals}.");
        }

        [MenuItem(Root + "Tout effacer (achats et Cristaux)")]
        static void ResetAll()
        {
            if (!EditorUtility.DisplayDialog("Tout effacer",
                    "Retirer les peuples et cosmétiques achetés et remettre les Cristaux à 0 ?", "Tout effacer", "Annuler")) return;
            Profile.ResetPurchases(refund: false);
            Debug.Log("Achats et Cristaux remis à zéro.");
        }

        [MenuItem(Root + "Ajouter 5000 Cristaux")]
        static void Add()
        {
            Profile.AddCrystals(5000);
            Debug.Log($"+5000 Cristaux, solde {Profile.Data.crystals}.");
        }

        [MenuItem(Root + "Ouvrir le dossier du profil")]
        static void Reveal() => EditorUtility.RevealInFinder(Application.persistentDataPath + "/profile.json");
    }
}
