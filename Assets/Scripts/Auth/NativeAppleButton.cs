using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace GalacticTactics.Auth
{
    /// <summary>
    /// Affiche le bouton OFFICIEL « Se connecter avec Apple » d'iOS (ASAuthorizationAppleIDButton)
    /// exactement à l'emplacement de ce RectTransform. Le bouton natif est posé par-dessus le jeu :
    /// logo, police, texte traduit et proportions viennent d'Apple (exigé pour l'App Store).
    /// Ailleurs que sur iPhone/iPad, ce composant ne fait rien (l'imitation de développement reste visible).
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public class NativeAppleButton : MonoBehaviour
    {
        public enum Style { Noir = 0, Blanc = 1, BlancContour = 2 }

        public Style style = Style.Noir;
        public float cornerRadius = 10f; // en points iOS
        public event Action Pressed;

        public static bool IsAvailable
        {
            get
            {
#if UNITY_IOS && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

#if UNITY_IOS && !UNITY_EDITOR
        [DllImport("__Internal")] static extern void GT_ShowAppleButton(float x, float y, float w, float h, float screenW, float screenH, int style, float cornerRadius);
        [DllImport("__Internal")] static extern void GT_SetAppleButtonEnabled(int enabled);
        [DllImport("__Internal")] static extern void GT_HideAppleButton();
#else
        static void GT_ShowAppleButton(float x, float y, float w, float h, float screenW, float screenH, int style, float cornerRadius) { }
        static void GT_SetAppleButtonEnabled(int enabled) { }
        static void GT_HideAppleButton() { }
#endif

        readonly Vector3[] corners = new Vector3[4];
        Rect lastRect;
        bool interactable = true;

        public bool Interactable
        {
            get => interactable;
            set { interactable = value; if (IsAvailable) GT_SetAppleButtonEnabled(value ? 1 : 0); }
        }

        void OnEnable()
        {
            lastRect = default;
            if (AuthService.Instance != null) AuthService.Instance.AppleButtonPressed += OnPressed;
        }

        void OnDisable()
        {
            if (AuthService.Instance != null) AuthService.Instance.AppleButtonPressed -= OnPressed;
            if (IsAvailable) GT_HideAppleButton();
        }

        void OnPressed()
        {
            if (interactable) Pressed?.Invoke();
        }

        void LateUpdate()
        {
            if (!IsAvailable) return;
            // Canvas en « Screen Space - Overlay » : les coins sont directement en pixels d'écran.
            ((RectTransform)transform).GetWorldCorners(corners);
            var r = new Rect(corners[0].x, corners[0].y, corners[2].x - corners[0].x, corners[2].y - corners[0].y);
            if (r == lastRect) return; // repositionne seulement si l'écran a changé (rotation…)
            lastRect = r;
            GT_ShowAppleButton(r.x, r.y, r.width, r.height, Screen.width, Screen.height, (int)style, cornerRadius);
            GT_SetAppleButtonEnabled(interactable ? 1 : 0);
        }
    }
}
