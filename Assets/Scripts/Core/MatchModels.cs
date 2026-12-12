using System;
using System.Collections.Generic;
using UnityEngine;

namespace SnackAndLadder.Core
{
    public enum GameModeType
    {
        LocalMultiplayer = 0,
        PlayAgainstAI = 1,
        OnlineMultiplayer = 2
    }

    public enum AIDifficulty
    {
        Easy = 0,
        Medium = 1,
        Hard = 2
    }

    public enum SnackCharacterId
    {
        BurgerBuddy = 0,
        DonutDude = 1,
        FrenchFry = 2,
        PizzaPop = 3
    }

    public enum TurnPhase
    {
        Idle = 0,
        WaitingForRoll = 1,
        RollingDice = 2,
        MovingToken = 3,
        ResolvingLink = 4,
        MatchFinished = 5
    }

    public enum LinkType
    {
        None = 0,
        Ladder = 1,
        Snake = 2
    }

    public enum ConnectionState
    {
        Local = 0,
        Connected = 1,
        Reconnecting = 2,
        Disconnected = 3
    }

    public enum AppScreenId
    {
        Splash = 0,
        Welcome = 1,
        GuestLogin = 2,
        MainLobby = 3,
        ModeSelection = 4,
        CharacterSelection = 5,
        LocalSetup = 6,
        CreateRoom = 7,
        JoinRoom = 8,
        WaitingLobby = 9,
        Gameplay = 10,
        PauseMenu = 11,
        Winner = 12,
        PlayerProfile = 13,
        Settings = 14
    }

    [Serializable]
    public sealed class PlayerSetupEntry
    {
        public int PlayerIndex;
        public string DisplayName;
        public SnackCharacterId CharacterId;
        public bool IsAI;
        public AIDifficulty Difficulty = AIDifficulty.Medium;
        public int StartingSquare = 1;
        public ulong NetworkClientId;
        public string CloudPlayerId = string.Empty;
        public ConnectionState Connection = ConnectionState.Local;
    }

    [Serializable]
    public sealed class MatchConfig
    {
        public GameModeType Mode = GameModeType.LocalMultiplayer;
        public List<PlayerSetupEntry> Players = new List<PlayerSetupEntry>();
        public int InitialTurnIndex = 0;
        public int InitialMoveCount = 0;
        public bool IsResumedMatch = false;
        public string OnlineRoomCode = string.Empty;
        public bool IsOnlineHost = false;

        public static MatchConfig CreateQuickDemo(int playerCount = 4, bool withBots = false, AIDifficulty botDifficulty = AIDifficulty.Medium)
        {
            playerCount = Mathf.Clamp(playerCount, 2, 4);
            var cfg = new MatchConfig
            {
                Mode = withBots ? GameModeType.PlayAgainstAI : GameModeType.LocalMultiplayer,
                InitialTurnIndex = 0,
                InitialMoveCount = 0,
                IsResumedMatch = false
            };

            string[] defaultNames = { "Burger Buddy", "Donut Dude", "French Fry", "Pizza Pop" };
            for (int i = 0; i < playerCount; i++)
            {
                bool ai = withBots && i > 0;
                cfg.Players.Add(new PlayerSetupEntry
                {
                    PlayerIndex = i,
                    DisplayName = ai ? $"{defaultNames[i]} (Bot)" : defaultNames[i],
                    CharacterId = (SnackCharacterId)i,
                    IsAI = ai,
                    Difficulty = botDifficulty,
                    StartingSquare = 1,
                    Connection = ConnectionState.Local
                });
            }
            return cfg;
        }
    }

    public readonly struct TurnResolutionResult
    {
        public readonly int PlayerIndex;
        public readonly int DiceValue;
        public readonly int StartSquare;
        public readonly int LandedSquare;
        public readonly int FinalSquare;
        public readonly bool Overshot;
        public readonly LinkType TriggeredLinkType;
        public readonly int LinkIndex;
        public readonly bool IsWinner;
        public readonly int NextTurnIndex;

        public TurnResolutionResult(
            int playerIndex,
            int diceValue,
            int startSquare,
            int landedSquare,
            int finalSquare,
            bool overshot,
            LinkType triggeredLinkType,
            int linkIndex,
            bool isWinner,
            int nextTurnIndex)
        {
            PlayerIndex = playerIndex;
            DiceValue = diceValue;
            StartSquare = startSquare;
            LandedSquare = landedSquare;
            FinalSquare = finalSquare;
            Overshot = overshot;
            TriggeredLinkType = triggeredLinkType;
            LinkIndex = linkIndex;
            IsWinner = isWinner;
            NextTurnIndex = nextTurnIndex;
        }
    }

    public interface IMatchController
    {
        bool IsMatchActive { get; }
        bool CanLocalHumanRoll { get; }
        void BeginMatch(MatchConfig config);
        void RequestDiceRoll();
        void PauseMatch();
        void ResumeMatch();
        void RestartMatch();
        void CleanupMatch();
    }
}
