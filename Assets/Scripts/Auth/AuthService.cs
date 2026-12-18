using System;
using System.Text;
using AppleAuth;
using AppleAuth.Enums;
using AppleAuth.Extensions;
using AppleAuth.Interfaces;
using AppleAuth.Native;
using GalacticTactics.Core;
using UnityEngine;

namespace GalacticTactics.Auth
{
    /// <summary>
    /// Connexion du joueur avec « Se connecter avec Apple ».
    /// L'identifiant Apple (stable pour ce développeur) est gardé sur l'appareil ; au lancement, on vérifie
    /// auprès d'Apple qu'il est toujours valide. Il n'existe pas de « déconnexion » côté Apple :
    /// se déconnecter efface simplement l'identifiant local.
    ///
    /// Hors des appareils Apple (éditeur Windows, builds de test), la connexion est simulée
    /// pour pouvoir développer le jeu.
    /// </summary>
    public class AuthService : MonoBehaviour
    {
        const string UserIdKey = "auth.apple.userId";
        const string NameKey = "auth.apple.name";

        public static AuthService Instance { get; private set; }

        /// <summary>Identifiant du joueur connecté (null si personne).</summary>
        public string UserId => PlayerPrefs.GetString(UserIdKey, null) is { Length: > 0 } id ? id : null;
        public string DisplayName => PlayerPrefs.GetString(NameKey, "");
        public bool IsSignedIn => UserId != null;

        /// <summary>Vrai si la vraie connexion Apple est disponible (iPhone, iPad, Mac).</summary>
        public bool IsAppleAvailable => apple != null;

        /// <summary>Appelé quand la connexion est perdue (identifiant révoqué dans les réglages de l'iPhone).</summary>
        public event Action SignedOut;

        /// <summary>Toucher sur le bouton natif d'Apple (message envoyé par le plugin iOS).</summary>
        public event Action AppleButtonPressed;

        // Appelé par UnitySendMessage depuis GTAppleSignInButton.mm : ne pas renommer.
        void OnAppleButtonPressed(string _) => AppleButtonPressed?.Invoke();

        IAppleAuthManager apple;

        public static AuthService Create()
        {
            var go = new GameObject("AuthService");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<AuthService>();
            return Instance;
        }

        void Awake()
        {
            if (!AppleAuthManager.IsCurrentPlatformSupported) return;
            apple = new AppleAuthManager(new PayloadDeserializer());
            // L'utilisateur peut retirer l'accès au jeu depuis Réglages > Identifiant Apple.
            apple.SetCredentialsRevokedCallback(_ => SignOut());
        }

        void Update() => apple?.Update(); // exécute les réponses d'Apple dans la boucle de Unity

        /// <summary>
        /// Vérifie au lancement que l'identifiant enregistré est toujours accepté par Apple.
        /// Sans réseau, Apple répond quand même (état mis en cache) ; en cas d'erreur, on garde le joueur connecté.
        /// </summary>
        public void VerifyStoredCredential(Action<bool> done)
        {
            var id = UserId;
            if (id == null) { done(false); return; }
            if (apple == null) { done(true); return; }

            apple.GetCredentialState(id,
                state =>
                {
                    bool ok = state == CredentialState.Authorized;
                    if (!ok) ClearLocal();
                    done(ok);
                },
                error =>
                {
                    Debug.LogWarning($"Vérification Apple impossible : {error.GetAuthorizationErrorCode()}");
                    done(true);
                });
        }

        /// <summary>Ouvre la fenêtre système « Se connecter avec Apple ». done(succès, message d'erreur).</summary>
        public void SignInWithApple(Action<bool, string> done)
        {
            if (apple == null)
            {
                // Développement (Windows / éditeur) : connexion simulée.
                Store("dev-" + SystemInfo.deviceUniqueIdentifier, "Développeur");
                done(true, null);
                return;
            }

            var args = new AppleAuthLoginArgs(LoginOptions.IncludeFullName);
            apple.LoginWithAppleId(args,
                credential =>
                {
                    if (credential is IAppleIDCredential c)
                    {
                        // Le nom n'est fourni qu'à la toute première connexion : on le garde s'il arrive.
                        string name = c.FullName?.GivenName;
                        Store(c.User, string.IsNullOrEmpty(name) ? DisplayName : name);
                        KeepToken(c);
                        done(true, null);
                    }
                    else done(false, Loc.T("Réponse d'Apple inattendue."));
                },
                error =>
                {
                    var code = error.GetAuthorizationErrorCode();
                    done(false, code == AuthorizationErrorCode.Canceled ? null : Loc.T("La connexion a échoué. Réessayez."));
                });
        }

        /// <summary>Jeton d'identité de la dernière connexion Apple : le serveur en ligne le vérifie (il vit 10 minutes).</summary>
        public string LastIdentityToken { get; private set; }
        float tokenAt = -1000;

        void KeepToken(IAppleIDCredential c)
        {
            if (c.IdentityToken == null) return;
            LastIdentityToken = Encoding.UTF8.GetString(c.IdentityToken);
            tokenAt = Time.realtimeSinceStartup;
        }

        /// <summary>
        /// Un jeton d'identité Apple récent, pour ouvrir un compte en ligne (ou y revenir sur un autre appareil).
        /// Sans jeton récent, demande à Apple une connexion rapide (le compte déjà autorisé, sans rien ressaisir).
        /// done(null) si Apple n'est pas disponible ou refuse.
        /// </summary>
        public void IdentityToken(Action<string> done)
        {
            if (LastIdentityToken != null && Time.realtimeSinceStartup - tokenAt < 8 * 60) { done(LastIdentityToken); return; }
            if (apple == null) { done(null); return; }
            apple.QuickLogin(new AppleAuthQuickLoginArgs(),
                credential =>
                {
                    if (credential is IAppleIDCredential c)
                    {
                        KeepToken(c);
                        if (c.User != UserId) Store(c.User, DisplayName); // autre compte choisi dans la fenêtre d'Apple
                    }
                    done(LastIdentityToken);
                },
                error =>
                {
                    Debug.LogWarning($"Connexion rapide Apple impossible : {error.GetAuthorizationErrorCode()}");
                    done(null);
                });
        }

        public void SignOut()
        {
            GalacticTactics.Net.ServerConnection.ForgetAccount(); // avant d'effacer l'identifiant : la session en dépend
            ClearLocal();
            SignedOut?.Invoke();
        }

        void Store(string userId, string name)
        {
            PlayerPrefs.SetString(UserIdKey, userId);
            PlayerPrefs.SetString(NameKey, name ?? "");
            PlayerPrefs.Save();
        }

        void ClearLocal()
        {
            LastIdentityToken = null;
            PlayerPrefs.DeleteKey(UserIdKey);
            PlayerPrefs.DeleteKey(NameKey);
            PlayerPrefs.Save();
        }
    }
}
