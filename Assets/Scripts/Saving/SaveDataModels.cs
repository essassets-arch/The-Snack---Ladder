using System;
using System.Collections.Generic;
using SnackAndLadder.Core;

namespace SnackAndLadder.Saving
{
    [Serializable]
    public sealed class SavedPlayerRecord
    {
        public int PlayerIndex;
        public string DisplayName;
        public int CharacterId;
        public int CurrentSquare;
        public bool IsAI;
        public int AIDifficulty;
    }

    [Serializable]
    public sealed class SavedMatchData
    {
        public int SchemaVersion = 1;
        public int Mode;
        public int CurrentTurnIndex;
        public int TotalMoves;
        public int LastDiceValue = 1;
        public bool IsFinished;
        public long SavedUtcTicks;
        public List<SavedPlayerRecord> Players = new List<SavedPlayerRecord>();
    }

    [Serializable]
    public sealed class PlayerProfileData
    {
        public int SchemaVersion = 1;
        public string DisplayName = "Snack Fan";
        public int FavoriteCharacterId = (int)SnackCharacterId.BurgerBuddy;
        public bool HasCompletedOnboarding;
        public int GamesPlayed;
        public int GamesWon;
        public int TotalLaddersClimbed;
        public int TotalSnakesHit;
    }
}
