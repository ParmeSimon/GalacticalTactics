using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace GalacticTactics.Core
{
    public class SaveInfo
    {
        public string path;
        public string raceName;
        public string difficultyName;
        public double gameTime;
        public int colonies;
        public DateTime savedAt;
    }

    /// <summary>Une sauvegarde JSON par partie, réécrite à chaque tour.</summary>
    public static class SaveSystem
    {
        static string Dir => Path.Combine(Application.persistentDataPath, "saves");

        public static void Save(GameState s)
        {
            if (s == null || string.IsNullOrEmpty(s.gameId)) return; // état vide : rien à sauvegarder
            if (s.tutorial) return; // partie guidée : à refaire depuis le début, elle n'encombre pas la liste
            if (s.multiplayer) return; // partie en ligne : elle n'existe que tant que les joueurs sont connectés
            Directory.CreateDirectory(Dir);
            s.lastSavedUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            string path = Path.Combine(Dir, $"game_{s.gameId}.json");
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonUtility.ToJson(s));
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public static GameState Load(string path) => JsonUtility.FromJson<GameState>(File.ReadAllText(path));

        public static void Delete(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        public static List<SaveInfo> List()
        {
            var result = new List<SaveInfo>();
            if (!Directory.Exists(Dir)) return result;

            foreach (var path in Directory.GetFiles(Dir, "game_*.json"))
            {
                try
                {
                    var s = Load(path);
                    if (s.version != GameState.CurrentVersion) continue; // anciennes parties au tour par tour
                    if (string.IsNullOrEmpty(s.gameId) || s.Player == null) continue; // sauvegarde vide
                    var player = s.Player;
                    result.Add(new SaveInfo
                    {
                        path = path,
                        raceName = RaceCatalog.Get(player.raceId).NameFr,
                        difficultyName = DifficultyCatalog.Get(s.difficulty).NameFr,
                        gameTime = s.gameTime,
                        colonies = s.stars.Count(st => st.ownerId == player.id),
                        savedAt = DateTime.Parse(s.lastSavedUtc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                    });
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"Sauvegarde illisible ignorée : {path} ({ex.Message})");
                }
            }
            return result.OrderByDescending(i => i.savedAt).ToList();
        }

        public static SaveInfo Latest() => List().FirstOrDefault();
    }
}
