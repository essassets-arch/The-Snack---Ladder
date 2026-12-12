using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;
using SnackAndLadder.Core;
using SnackAndLadder.Saving;

namespace SnackAndLadder.Tests.EditMode
{
    public sealed class SaveManagerTests
    {
        private string _tempDir;
        private GameObject _holder;
        private SaveManager _saveManager;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "SnackLadderSaveTests_" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
            _holder = new GameObject("TestSaveManager");
            _saveManager = _holder.AddComponent<SaveManager>();
            _saveManager.SetCustomDirectoryForTests(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            if (_holder != null) Object.DestroyImmediate(_holder);
            if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
        }

        [Test]
        public void SaveAndLoadMatch_RoundTripsExactState()
        {
            var data = new SavedMatchData
            {
                SchemaVersion = 1,
                Mode = (int)GameModeType.PlayAgainstAI,
                CurrentTurnIndex = 1,
                TotalMoves = 14,
                LastDiceValue = 5,
                IsFinished = false,
                Players = new List<SavedPlayerRecord>
                {
                    new SavedPlayerRecord { PlayerIndex = 0, DisplayName = "Alex", CharacterId = 0, CurrentSquare = 42, IsAI = false },
                    new SavedPlayerRecord { PlayerIndex = 1, DisplayName = "Donut Bot", CharacterId = 1, CurrentSquare = 34, IsAI = true, AIDifficulty = (int)AIDifficulty.Hard }
                }
            };

            Assert.IsTrue(_saveManager.SaveMatch(data));
            Assert.IsTrue(_saveManager.HasValidSavedMatch());
            Assert.IsTrue(_saveManager.TryLoadSavedMatch(out SavedMatchData loaded));
            Assert.AreEqual(1, loaded.CurrentTurnIndex);
            Assert.AreEqual(14, loaded.TotalMoves);
            Assert.AreEqual(42, loaded.Players[0].CurrentSquare);
            Assert.AreEqual(34, loaded.Players[1].CurrentSquare);
            Assert.AreEqual((int)AIDifficulty.Hard, loaded.Players[1].AIDifficulty);
        }

        [Test]
        public void CorruptedOrTamperedSave_IsSafelyRejected()
        {
            File.WriteAllText(_saveManager.MatchSavePath, "{ invalid json !!!");
            Assert.IsFalse(_saveManager.TryLoadSavedMatch(out _));

            // Tampered out-of-range square 150
            var invalid = new SavedMatchData
            {
                SchemaVersion = 1,
                Mode = (int)GameModeType.LocalMultiplayer,
                CurrentTurnIndex = 0,
                LastDiceValue = 3,
                Players = new List<SavedPlayerRecord>
                {
                    new SavedPlayerRecord { PlayerIndex = 0, DisplayName = "A", CharacterId = 0, CurrentSquare = 150 },
                    new SavedPlayerRecord { PlayerIndex = 1, DisplayName = "B", CharacterId = 1, CurrentSquare = 1 }
                }
            };
            Assert.IsFalse(SaveManager.ValidateMatchData(invalid, out _));
            Assert.IsFalse(_saveManager.SaveMatch(invalid));
        }
    }
}
