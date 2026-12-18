using GalacticTactics.Core;

namespace GalacticTactics.Server;

/// <summary>
/// Données de test (GT_FAKES=1, actif par défaut avec GT_DEV=1) : de faux commandants dans le classement et
/// quelques salons publics déjà occupés par eux, qu'on peut rejoindre et lancer seul.
/// Dans une partie lancée, les faux commandants sont joués par l'IA. Sans GT_FAKES, ils sont retirés du classement.
/// </summary>
public static class Fakes
{
    public const string Prefix = "bot:";
    const int OpenRooms = 4;

    static readonly string[] Names =
    {
        "Amiral Kessan", "Nova_Rider", "Vyra", "Commandant Orel", "StarHawk", "Thaelis", "Mordak", "Lunaria",
        "Captain Rook", "Seren Vale", "Dax-7", "Ixora", "Brakk", "Elowen", "Tarsus", "Quill", "Nébula", "Korvan",
        "Zephyr", "Iriel", "Grimbold", "Sylas", "Astra Nox", "Vortan",
    };

    static readonly MapSize[] Maps = { MapSize.Duel, MapSize.Petite, MapSize.Moyenne, MapSize.Grande };

    static string Id(int i) => Prefix + i.ToString("00");

    /// <summary>Faux commandants du classement : des scores étalés, de 950 à 1750.</summary>
    public static IEnumerable<PlayerInfo> Players()
    {
        var random = new Random(42); // toujours les mêmes
        for (int i = 0; i < Names.Length; i++)
        {
            int elo = 1750 - i * 33 + random.Next(-12, 13);
            int games = random.Next(4, 90);
            int wins = (int)(games * Math.Clamp((elo - 900) / 1100.0, 0.05, 0.85));
            yield return new PlayerInfo { id = Id(i), name = Names[i], elo = elo, games = games, wins = wins };
        }
    }

    public static void Seed(Database db)
    {
        var fakes = Players().ToList();
        db.SeedFakes(fakes);
        Console.WriteLine($"Données de test : {fakes.Count} faux commandants, {OpenRooms} salons ouverts.");
    }

    /// <summary>Garde OpenRooms faux salons ouverts (un salon lancé ou rempli est remplacé).</summary>
    public static void KeepRooms(Dictionary<string, Room> rooms, Random random)
    {
        var busy = rooms.Values.SelectMany(r => r.Members).Select(m => m.PlayerId).ToHashSet();
        int open = rooms.Values.Count(r => r.Fake && !r.Started && r.Members.Count < r.Seats);
        var players = Players().Where(p => !busy.Contains(p.id)).OrderBy(_ => random.Next()).ToList();
        var races = RaceCatalog.All.Where(r => r.Playable || r.Price > 0).ToList();
        for (; open < OpenRooms; open++)
        {
            var map = Maps[random.Next(Maps.Length)];
            int seats = MapSizeCatalog.Get(map).Empires;
            int count = Math.Min(random.Next(1, seats), players.Count); // au moins une place libre
            if (count == 0) return;
            var room = new Room
            {
                Id = Guid.NewGuid().ToString("N")[..12], Code = "TEST" + (char)('A' + random.Next(26)), Map = map,
                Difficulty = Difficulty.Moyen, Fake = true,
            };
            for (int i = 0; i < count; i++)
            {
                var p = players[0];
                players.RemoveAt(0);
                room.Members.Add(new Member { PlayerId = p.id, Name = p.name, Elo = p.elo, RaceId = races[random.Next(races.Count)].Id });
            }
            room.HostId = room.Members[0].PlayerId;
            rooms[room.Id] = room;
        }
    }
}
