using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GalacticTactics.Server;

/// <summary>
/// Qui se connecte : le jeu envoie le jeton de Unity Authentication (connexion anonyme liée à l'appareil, ou au compte Apple).
/// Le serveur vérifie sa signature avec les clés publiques de Unity, sa date, et le projet Unity s'il est configuré.
/// Mode développement (GT_DEV=1) : un jeton « dev:identifiant » suffit, pour tester sans Unity.
/// </summary>
public sealed class Auth
{
    const string KeysUrl = "https://player-auth.services.api.unity.com/.well-known/jwks.json";
    static readonly TimeSpan KeysLife = TimeSpan.FromHours(6);

    readonly bool dev;
    readonly string projectId;
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
    readonly JsonWebTokenHandler handler = new();
    readonly SemaphoreSlim keysLock = new(1, 1);
    IList<SecurityKey> keys;
    DateTime keysAt;

    public Auth(bool dev, string projectId)
    {
        this.dev = dev;
        this.projectId = string.IsNullOrWhiteSpace(projectId) ? null : projectId.Trim();
    }

    /// <summary>Identifiant du joueur, ou null si le jeton n'est pas valable.</summary>
    public async Task<string> PlayerId(string token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        if (token.StartsWith("dev:", StringComparison.Ordinal))
            return dev && token.Length > 4 && token.Length <= 68 ? "dev-" + token[4..] : null;

        var result = await Validate(token, refresh: false);
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
            result = await Validate(token, refresh: true); // Unity a changé de clés
        if (!result.IsValid) return null;

        var jwt = (JsonWebToken)result.SecurityToken;
        if (projectId != null && !jwt.Claims.Any(c => c.Value.Contains(projectId, StringComparison.OrdinalIgnoreCase)))
            return null; // jeton d'un autre projet Unity
        return jwt.Subject;
    }

    async Task<TokenValidationResult> Validate(string token, bool refresh)
    {
        var signing = await Keys(refresh);
        return await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            IssuerSigningKeys = signing,
            ValidateIssuer = false,      // émetteur propre à Unity, vérifié par la signature
            ValidateAudience = false,    // l'audience contient le projet : vérifiée à part (GT_UNITY_PROJECT_ID)
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(2),
        });
    }

    async Task<IList<SecurityKey>> Keys(bool refresh)
    {
        await keysLock.WaitAsync();
        try
        {
            if (keys == null || refresh || DateTime.UtcNow - keysAt > KeysLife)
            {
                var json = await http.GetStringAsync(KeysUrl);
                keys = new JsonWebKeySet(json).GetSigningKeys();
                keysAt = DateTime.UtcNow;
            }
            return keys;
        }
        catch (Exception e)
        {
            Console.WriteLine($"Clés de Unity Authentication indisponibles : {e.Message}");
            return keys ?? new List<SecurityKey>();
        }
        finally { keysLock.Release(); }
    }
}
