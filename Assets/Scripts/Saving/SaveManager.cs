using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using SnackAndLadder.Core;
using SnackAndLadder.Gameplay;

namespace SnackAndLadder.Saving
{
    /// <summary>
    /// Atomic JSON persistence for unfinished offline matches and local player profiles (Section 14).
    /// Strictly validates every field before restoring so corrupted/tampered files never crash the game.
    /// </summary>
    public sealed class SaveManager : MonoBehaviour
    {
        public static SaveManager Instance { get; private set; }

        public const int CurrentSchemaVersion = 1;

        private string _customRootDirectory;

        public string SaveDirectory => string.IsNullOrEmpty(_customRootDirectory)
            ? Path.Combine(Application.persistentDataPath, "saves")
            : _customRootDirectory;

        public string MatchSavePath => Path.Combine(SaveDirectory, "active_match.json");
        public string ProfileSavePath => Path.Combine(SaveDirectory, "player_profile.json");

        public PlayerProfileData CurrentProfile { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            CurrentProfile = LoadProfile();
        }

        public void SetCustomDirectoryForTests(string directory)
        {
            _customRootDirectory = directory;
            CurrentProfile = LoadProfile();
        }

        public bool HasValidSavedMatch()
        {
            return TryLoadSavedMatch(out _);
        }

        public bool SaveMatch(SavedMatchData data)
        {
            if (!ValidateMatchData(data, out string error))
            {
                Debug.LogWarning($"[SaveManager] Refused to save invalid match state: {error}");
                return false;
            }

            data.SchemaVersion = CurrentSchemaVersion;
            data.SavedUtcTicks = DateTime.UtcNow.Ticks;
            return WriteJsonAtomic(MatchSavePath, JsonUtility.ToJson(data, true));
        }

        public bool TryLoadSavedMatch(out SavedMatchData data)
        {
            data = null;
            if (!File.Exists(MatchSavePath)) return false;

            try
            {
                string json = File.ReadAllText(MatchSavePath);
                if (string.IsNullOrWhiteSpace(json)) return false;
                SavedMatchData parsed = JsonUtility.FromJson<SavedMatchData>(json);
                if (!ValidateMatchData(parsed, out string error))
                {
                    Debug.LogWarning($"[SaveManager] Saved match rejected by validator: {error}");
                    return false;
                }
                if (parsed.IsFinished) return false;
                data = parsed;
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Failed reading saved match: {ex.Message}");
                return false;
            }
        }

        public void ClearSavedMatch()
        {
            try
            {
                if (File.Exists(MatchSavePath)) File.Delete(MatchSavePath);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Could not delete saved match: {ex.Message}");
            }
        }

        public MatchConfig BuildMatchConfigFromSave(SavedMatchData saved)
        {
            var cfg = new MatchConfig
            {
                Mode = (GameModeType)saved.Mode,
                InitialTurnIndex = saved.CurrentTurnIndex,
                InitialMoveCount = saved.TotalMoves,
                IsResumedMatch = true,
                Players = new List<PlayerSetupEntry>(saved.Players.Count)
            };

            for (int i = 0; i < saved.Players.Count; i++)
            {
                SavedPlayerRecord rec = saved.Players[i];
                cfg.Players.Add(new PlayerSetupEntry
                {
                    PlayerIndex = i,
                    DisplayName = string.IsNullOrWhiteSpace(rec.DisplayName) ? $"Player {i + 1}" : rec.DisplayName.Trim(),
                    CharacterId = (SnackCharacterId)Mathf.Clamp(rec.CharacterId, 0, 3),
                    IsAI = rec.IsAI,
                    Difficulty = (AIDifficulty)Mathf.Clamp(rec.AIDifficulty, 0, 2),
                    StartingSquare = Mathf.Clamp(rec.CurrentSquare, 1, 100),
                    Connection = ConnectionState.Local
                });
            }

            return cfg;
        }

        public PlayerProfileData LoadProfile()
        {
            if (File.Exists(ProfileSavePath))
            {
                try
                {
                    string json = File.ReadAllText(ProfileSavePath);
                    PlayerProfileData loaded = JsonUtility.FromJson<PlayerProfileData>(json);
                    if (loaded != null && loaded.SchemaVersion == CurrentSchemaVersion)
                    {
                        SanitizeProfile(loaded);
                        CurrentProfile = loaded;
                        return loaded;
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[SaveManager] Profile file invalid, creating fresh profile: {ex.Message}");
                }
            }

            CurrentProfile = new PlayerProfileData();
            return CurrentProfile;
        }

        public bool SaveProfile(PlayerProfileData profile)
        {
            if (profile == null) return false;
            SanitizeProfile(profile);
            profile.SchemaVersion = CurrentSchemaVersion;
            CurrentProfile = profile;
            return WriteJsonAtomic(ProfileSavePath, JsonUtility.ToJson(profile, true));
        }

        public void RecordOfflineMatchStats(bool localPlayerWon, int laddersClimbed, int snakesHit)
        {
            PlayerProfileData profile = CurrentProfile ?? LoadProfile();
            profile.GamesPlayed++;
            if (localPlayerWon) profile.GamesWon++;
            profile.TotalLaddersClimbed += Mathf.Max(0, laddersClimbed);
            profile.TotalSnakesHit += Mathf.Max(0, snakesHit);
            SaveProfile(profile);
        }

        public static bool ValidateMatchData(SavedMatchData data, out string error)
        {
            if (data == null)
            {
                error = "Null SavedMatchData.";
                return false;
            }
            if (data.SchemaVersion != CurrentSchemaVersion)
            {
                error = $"Unsupported schema version {data.SchemaVersion}.";
                return false;
            }
            if (data.Mode != (int)GameModeType.LocalMultiplayer && data.Mode != (int)GameModeType.PlayAgainstAI)
            {
                error = $"Unsupported offline save mode {data.Mode}.";
                return false;
            }
            if (data.Players == null || data.Players.Count < GameRules.MinPlayers || data.Players.Count > GameRules.MaxPlayers)
            {
                error = "Player count must be 2..4.";
                return false;
            }
            if (data.CurrentTurnIndex < 0 || data.CurrentTurnIndex >= data.Players.Count)
            {
                error = $"Invalid CurrentTurnIndex {data.CurrentTurnIndex}.";
                return false;
            }
            if (data.LastDiceValue < 1 || data.LastDiceValue > 6)
            {
                error = $"Invalid LastDiceValue {data.LastDiceValue}.";
                return false;
            }

            for (int i = 0; i < data.Players.Count; i++)
            {
                SavedPlayerRecord p = data.Players[i];
                if (p == null)
                {
                    error = $"Null player at index {i}.";
                    return false;
                }
                if (p.CurrentSquare < 1 || p.CurrentSquare > 100)
                {
                    error = $"Player {i} square {p.CurrentSquare} out of range 1..100.";
                    return false;
                }
                if (p.CharacterId < 0 || p.CharacterId > 3)
                {
                    error = $"Player {i} characterId {p.CharacterId} out of range 0..3.";
                    return false;
                }
            }

            error = null;
            return true;
        }

        private static void SanitizeProfile(PlayerProfileData profile)
        {
            if (string.IsNullOrWhiteSpace(profile.DisplayName))
            {
                profile.DisplayName = "Snack Fan";
            }
            else if (profile.DisplayName.Length > 18)
            {
                profile.DisplayName = profile.DisplayName.Substring(0, 18);
            }
            profile.FavoriteCharacterId = Mathf.Clamp(profile.FavoriteCharacterId, 0, 3);
            profile.GamesPlayed = Mathf.Max(0, profile.GamesPlayed);
            profile.GamesWon = Mathf.Clamp(profile.GamesWon, 0, profile.GamesPlayed);
            profile.TotalLaddersClimbed = Mathf.Max(0, profile.TotalLaddersClimbed);
            profile.TotalSnakesHit = Mathf.Max(0, profile.TotalSnakesHit);
        }

        private bool WriteJsonAtomic(string targetPath, string json)
        {
            try
            {
                Directory.CreateDirectory(SaveDirectory);
                string tmpPath = targetPath + ".tmp";
                File.WriteAllText(tmpPath, json);
                if (File.Exists(targetPath))
                {
                    File.Delete(targetPath);
                }
                File.Move(tmpPath, targetPath);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SaveManager] Atomic write failed for {targetPath}: {ex.Message}");
                return false;
            }
        }
    }
}
