using GalacticTactics.Core;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace GalacticTactics.Server;

/// <summary>
/// Qui se connecte. Le jeu envoie dans hello un de ces jetons :
/// - « apple:… » : le jeton d'identité de « Se connecter avec Apple ». Le serveur vérifie sa signature avec les clés
///   publiques d'Apple, l'émetteur, sa date et l'application (GT_APPLE_BUNDLE_ID). Le commandant est alors le compte Apple :
///   le même sur tous les appareils, et après une réinstallation. Le serveur rend une session à garder.
/// - « session:… » : la session rendue à la première connexion (valable tant qu'elle sert, au plus SessionDays sans venir).
/// - « dev:… » : mode développement seulement (GT_DEV=1), pour tester sans iPhone.
/// </summary>
public sealed class Auth
{
    const string AppleKeysUrl = "https://appleid.apple.com/auth/keys";
    const string AppleIssuer = "https://appleid.apple.com";
    static readonly TimeSpan KeysLife = TimeSpan.FromHours(6);
    // Un jeton signé par une clé inconnue fait relire les clés d'Apple, mais pas plus d'une fois par RefreshGap :
    // des jetons inventés à la chaîne ne transforment pas le serveur en canon à requêtes vers Apple.
    static readonly TimeSpan RefreshGap = TimeSpan.FromMinutes(5);

    readonly bool dev;
    readonly string bundleId;
    readonly Database db;
    readonly HttpClient http = new() { Timeout = TimeSpan.FromSeconds(10) };
    readonly JsonWebTokenHandler handler = new();
    readonly SemaphoreSlim keysLock = new(1, 1);
    IList<SecurityKey> keys;
    DateTime keysAt;

    public Auth(bool dev, string bundleId, Database db)
    {
        this.dev = dev;
        this.bundleId = string.IsNullOrWhiteSpace(bundleId) ? null : bundleId.Trim();
        this.db = db;
        if (this.bundleId == null && !dev)
            Console.WriteLine("Attention : GT_APPLE_BUNDLE_ID n'est pas réglé, les jetons Apple d'autres applications seraient acceptés.");
    }

    /// <summary>Résultat d'une identification : le commandant, la session à rendre au jeu, ou la raison du refus.</summary>
    public sealed record Result(string PlayerId, string Session, bool Expired = false);

    public async Task<Result> Identify(string token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096) return new Result(null, null);

        if (token.StartsWith(Protocol.SessionPrefix, StringComparison.Ordinal))
        {
            var id = db.SessionPlayer(token[Protocol.SessionPrefix.Length..]);
            return id == null ? new Result(null, null, Expired: true) : new Result(id, null);
        }

        if (token.StartsWith(Protocol.DevPrefix, StringComparison.Ordinal))
        {
            var devId = token[Protocol.DevPrefix.Length..];
            if (!dev || devId.Length == 0 || devId.Length > 64) return new Result(null, null);
            return NewSession("dev-" + devId);
        }

        if (token.StartsWith(Protocol.ApplePrefix, StringComparison.Ordinal))
        {
            var subject = await AppleSubject(token[Protocol.ApplePrefix.Length..]);
            return subject == null ? new Result(null, null) : NewSession("apple:" + subject);
        }
        return new Result(null, null);
    }

    Result NewSession(string playerId)
    {
        db.Create(playerId);
        return new Result(playerId, db.NewSession(playerId));
    }

    /// <summary>Le compte Apple (claim sub) si le jeton d'identité est authentique et récent, sinon null.</summary>
    async Task<string> AppleSubject(string jwt)
    {
        var result = await Validate(jwt, refresh: false);
        if (!result.IsValid && result.Exception is SecurityTokenSignatureKeyNotFoundException)
            result = await Validate(jwt, refresh: true); // Apple a changé de clés
        if (!result.IsValid)
        {
            Console.WriteLine($"Jeton Apple refusé : {result.Exception?.Message}");
            return null;
        }
        var subject = ((JsonWebToken)result.SecurityToken).Subject;
        return string.IsNullOrEmpty(subject) || subject.Length > 128 ? null : subject;
    }

    async Task<TokenValidationResult> Validate(string jwt, bool refresh) =>
        await handler.ValidateTokenAsync(jwt, new TokenValidationParameters
        {
            IssuerSigningKeys = await Keys(refresh),
            ValidIssuer = AppleIssuer,
            ValidateAudience = bundleId != null,
            ValidAudience = bundleId,
            ValidateLifetime = true, // un jeton d'identité Apple vit 10 minutes
            ClockSkew = TimeSpan.FromMinutes(2),
        });

    async Task<IList<SecurityKey>> Keys(bool refresh)
    {
        await keysLock.WaitAsync();
        try
        {
            var age = DateTime.UtcNow - keysAt;
            if (keys == null || (refresh && age > RefreshGap) || age > KeysLife)
            {
                var json = await http.GetStringAsync(AppleKeysUrl);
                keys = new JsonWebKeySet(json).GetSigningKeys();
                keysAt = DateTime.UtcNow;
            }
            return keys;
        }
        catch (Exception e)
        {
            Console.WriteLine($"Clés d'Apple indisponibles : {e.Message}");
            return keys ?? new List<SecurityKey>();
        }
        finally { keysLock.Release(); }
    }
}
