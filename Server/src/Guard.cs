namespace GalacticTactics.Server;

/// <summary>
/// Protection contre les abus, par adresse IP : nombre de connexions ouvertes (au total et par adresse), et blocage
/// temporaire d'une adresse qui échoue trop souvent à s'identifier (jetons inventés, sessions volées essayées à la chaîne).
/// Appelée depuis toutes les connexions : protégée par un verrou.
/// </summary>
public sealed class Guard
{
    public const int MaxConnections = 2000;     // au total
    public const int MaxPerAddress = 32;        // une box, un bureau, une antenne 4G partagée (CGNAT)…
    public const int MaxFailures = 10;          // identifications ratées avant blocage
    public static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);

    readonly object gate = new();
    readonly Dictionary<string, int> open = new();
    readonly Dictionary<string, (int count, DateTime first)> failures = new();
    int total;

    /// <summary>Vrai si cette adresse peut ouvrir une connexion de plus (à refermer par Leave).</summary>
    public bool TryEnter(string address)
    {
        lock (gate)
        {
            if (total >= MaxConnections) return false;
            open.TryGetValue(address, out int n);
            if (n >= MaxPerAddress) return false;
            open[address] = n + 1;
            total++;
            return true;
        }
    }

    public void Leave(string address)
    {
        lock (gate)
        {
            if (!open.TryGetValue(address, out int n)) return;
            if (n <= 1) open.Remove(address);
            else open[address] = n - 1;
            total--;
        }
    }

    /// <summary>Vrai si l'adresse a trop échoué récemment : on ne vérifie même pas son jeton.</summary>
    public bool Blocked(string address)
    {
        lock (gate)
        {
            if (!failures.TryGetValue(address, out var f)) return false;
            if (DateTime.UtcNow - f.first > FailureWindow) { failures.Remove(address); return false; }
            return f.count >= MaxFailures;
        }
    }

    public void Failed(string address)
    {
        lock (gate)
        {
            var now = DateTime.UtcNow;
            if (failures.Count > 50_000) // jamais de croissance sans fin : on oublie les anciennes adresses
                foreach (var old in failures.Where(x => now - x.Value.first > FailureWindow).Select(x => x.Key).ToList())
                    failures.Remove(old);
            failures[address] = failures.TryGetValue(address, out var f) && now - f.first <= FailureWindow
                ? (f.count + 1, f.first)
                : (1, now);
            if (failures[address].count == MaxFailures) Console.WriteLine($"Adresse {address} bloquée {FailureWindow.TotalMinutes:0} min (identifications refusées).");
        }
    }

    public void Succeeded(string address)
    {
        lock (gate) failures.Remove(address);
    }
}
