using System;
using System.Collections.Generic;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Messages entre le jeu et le serveur de parties en ligne (dossier Server/), partagés par les deux côtés.
    /// Un seul type d'enveloppe (NetMessage, champ t) : JsonUtility ne sait pas lire des types différents selon le message.
    /// Les messages de contrôle sont du JSON (trames texte) ; l'état de la partie arrive en trames binaires :
    /// le GameState en JSON, compressé en gzip, une fois par seconde (voir Snapshot).
    /// </summary>
    public static class Protocol
    {
        /// <summary>À augmenter à chaque changement incompatible : le serveur refuse les jeux trop anciens.</summary>
        public const int Version = 2;

        /// <summary>Secondes réelles entre deux instantanés de la partie.</summary>
        public const float SnapshotSeconds = 1f;

        /// <summary>Score Elo d'un nouveau commandant.</summary>
        public const int StartElo = 1200;

        /// <summary>Nom de commandant : de 3 à 16 caractères, unique sur le serveur (voir Names).</summary>
        public const int NameMin = 3, NameLength = 16;

        /// <summary>
        /// Préfixes du jeton envoyé dans hello : session (rendue par le serveur à la première connexion, gardée par le jeu),
        /// apple (jeton d'identité de « Se connecter avec Apple », vérifié par le serveur), dev (serveur GT_DEV=1 seulement).
        /// </summary>
        public const string SessionPrefix = "session:", ApplePrefix = "apple:", DevPrefix = "dev:";

        /// <summary>Code d'erreur (champ n) : la session n'est plus valable, il faut se reconnecter avec Apple.</summary>
        public const int SessionExpired = 401;

        // Jeu → serveur
        public const string Hello = "hello", List = "list", Create = "create", Join = "join", Race = "race", Leave = "leave",
            Start = "start", Command = "cmd", MyGames = "mygames", Resume = "resume", Leaderboard = "board", Ping = "ping",
            SetName = "setname", DeleteAccount = "deleteaccount", SignOut = "signout";

        // Serveur → jeu (Start sert aussi : la partie commence, l'instantané suit)
        public const string Welcome = "welcome", Rooms = "rooms", Lobby = "lobby", Games = "games", Board = "board",
            Pong = "pong", Error = "error", Info = "info", Ended = "ended", Presence = "presence", Named = "named", Deleted = "deleted";
    }

    [Serializable]
    public class NetMessage
    {
        public string t;

        // Identification (welcome rend dans token la session à garder)
        public string token, name;
        public int version;
        public List<string> races = new();   // races débloquées par ce joueur (boutique)

        // Salon
        public string roomId, code, raceId, gameId, text;
        public int map, difficulty;
        public bool isPrivate;
        public int empireId = -1;
        public bool online;

        public GameCommand cmd;
        public int n;                         // ping : numéro rendu tel quel

        // Réponses
        public PlayerInfo me;
        public RoomInfo room;
        public List<RoomInfo> rooms = new();
        public List<GameInfo> games = new();
        public List<RankRow> board = new();
        public GameResult result;
    }

    /// <summary>Un commandant et son classement.</summary>
    [Serializable]
    public class PlayerInfo
    {
        public string id, name;
        public int elo = Protocol.StartElo, games, wins, rank;
    }

    [Serializable]
    public class SeatInfo
    {
        public string playerId, name, raceId;
        public int elo;
    }

    /// <summary>Un salon : partie en attente de joueurs.</summary>
    [Serializable]
    public class RoomInfo
    {
        public string id, code, host;
        public int map, difficulty, seats;
        public bool isPrivate;
        public List<SeatInfo> players = new();
    }

    /// <summary>Une partie en cours (Mes parties).</summary>
    [Serializable]
    public class GameInfo
    {
        public string id;
        public int map, difficulty, empires, humans;
        public float minutes;          // durée de jeu
        public string raceId;          // ma race
        public bool running;           // déjà chargée sur le serveur (d'autres y jouent)
        public List<string> commanders = new();
    }

    [Serializable]
    public class RankRow
    {
        public int rank, elo, games, wins;
        public string name;
    }

    /// <summary>Fin de partie : place et score de ce commandant.</summary>
    [Serializable]
    public class GameResult
    {
        public int placement, players, eloBefore, eloAfter;
        public string winner;
        public bool ranked;
    }

    /// <summary>Score Elo d'une partie à plusieurs : chaque paire de commandants compte comme un duel, selon leur place.</summary>
    public static class Elo
    {
        public const double K = 32;

        /// <summary>
        /// Nouveaux scores. placements : 1 pour le vainqueur, 2 pour le dernier éliminé… (deux places égales : match nul).
        /// Le facteur K est partagé entre les adversaires : une partie à 7 ne compte pas 6 fois plus qu'un duel.
        /// </summary>
        public static int[] Update(int[] ratings, int[] placements)
        {
            int n = ratings.Length;
            var result = new int[n];
            if (n < 2) { Array.Copy(ratings, result, n); return result; }
            double k = K / (n - 1);
            for (int i = 0; i < n; i++)
            {
                double delta = 0;
                for (int j = 0; j < n; j++)
                {
                    if (i == j) continue;
                    double expected = 1 / (1 + Math.Pow(10, (ratings[j] - ratings[i]) / 400.0));
                    double score = placements[i] < placements[j] ? 1 : placements[i] == placements[j] ? 0.5 : 0;
                    delta += k * (score - expected);
                }
                result[i] = (int)Math.Round(ratings[i] + delta);
            }
            return result;
        }
    }
}
