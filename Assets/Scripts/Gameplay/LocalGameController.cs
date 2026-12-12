using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using SnackAndLadder.AI;
using SnackAndLadder.Audio;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Dice;
using SnackAndLadder.Players;
using SnackAndLadder.Saving;

namespace SnackAndLadder.Gameplay
{
    /// <summary>
    /// Coordinates offline matches (Local Pass-and-Play Multiplayer &amp; Play Against AI).
    /// Calls pure GameRules for movement resolution, drives DiceManager &amp; PlayerController for presentation,
    /// and auto-saves valid state to SaveManager after every completed turn.
    /// </summary>
    public sealed class LocalGameController : MonoBehaviour, IMatchController
    {
        [SerializeField] private BoardManager boardManager;
        [SerializeField] private SnakeManager snakeManager;
        [SerializeField] private PlayerManager playerManager;
        [SerializeField] private DiceManager diceManager;
        [SerializeField] private TurnManager turnManager;
        [SerializeField] private AIPlayerController aiController;
        [SerializeField] private GameSettingsSO gameSettings;

        private MatchConfig _activeConfig;
        private bool _isPaused;
        private bool _isResolvingTurn;
        private Coroutine _turnRoutine;

        public bool IsMatchActive { get; private set; }
        public bool CanLocalHumanRoll
        {
            get
            {
                if (!IsMatchActive || _isPaused || _isResolvingTurn) return false;
                if (turnManager == null || turnManager.CurrentPhase != TurnPhase.WaitingForRoll) return false;
                PlayerController current = playerManager != null ? playerManager.GetPlayer(turnManager.CurrentTurnIndex) : null;
                return current != null && !current.Setup.IsAI;
            }
        }

        public void SetReferences(
            BoardManager board,
            SnakeManager snakes,
            PlayerManager players,
            DiceManager dice,
            TurnManager turns,
            AIPlayerController ai,
            GameSettingsSO settings)
        {
            boardManager = board;
            snakeManager = snakes;
            playerManager = players;
            diceManager = dice;
            turnManager = turns;
            aiController = ai;
            gameSettings = settings;
        }

        public void BeginMatch(MatchConfig config)
        {
            CleanupMatch();

            _activeConfig = config ?? MatchConfig.CreateQuickDemo(4, withBots: true);
            if (gameSettings == null)
            {
                gameSettings = Resources.Load<GameSettingsSO>("DefaultGameSettings") ?? ScriptableObject.CreateInstance<GameSettingsSO>();
            }

            boardManager.BuildBoard();
            playerManager.SpawnPlayers(_activeConfig, boardManager, snakeManager, gameSettings);

            if (diceManager != null)
            {
                diceManager.OnRollRequested -= RequestDiceRoll;
                diceManager.OnRollRequested += RequestDiceRoll;
            }

            IsMatchActive = true;
            _isPaused = false;
            _isResolvingTurn = false;
            Time.timeScale = 1f;

            // Emit MatchStarted BEFORE TurnManager.Initialize so HUD player cards exist for Frame 1 active highlight
            GameEvents.RaiseMatchStarted(_activeConfig);
            turnManager.Initialize(playerManager.PlayerCount, _activeConfig.InitialTurnIndex, _activeConfig.InitialMoveCount);
            BeginCurrentTurn();
        }

        public void RequestDiceRoll()
        {
            if (!CanLocalHumanRoll) return;
            int diceValue = DiceManager.RollSecureOfflineDice();
            ExecuteTurnWithDice(diceValue);
        }

        /// <summary>
        /// Deterministic entry point useful for PlayMode tests to verify exact dice outcomes.
        /// </summary>
        public void ForceRollForTest(int diceValue)
        {
            if (!IsMatchActive || _isResolvingTurn) return;
            if (turnManager.CurrentPhase != TurnPhase.WaitingForRoll) return;
            aiController?.CancelPendingTurn();
            ExecuteTurnWithDice(Mathf.Clamp(diceValue, 1, 6));
        }

        public void PauseMatch()
        {
            if (!IsMatchActive || _isPaused) return;
            _isPaused = true;
            Time.timeScale = 0f;
            AudioManager.Instance?.SetPauseDucking(true);
            GameEvents.RaisePauseStateChanged(true);
            PersistActiveMatchState();
        }

        public void ResumeMatch()
        {
            if (!_isPaused) return;
            _isPaused = false;
            Time.timeScale = 1f;
            AudioManager.Instance?.SetPauseDucking(false);
            GameEvents.RaisePauseStateChanged(false);
        }

        public void RestartMatch()
        {
            if (_activeConfig == null) return;
            Time.timeScale = 1f;
            var fresh = new MatchConfig
            {
                Mode = _activeConfig.Mode,
                InitialTurnIndex = 0,
                InitialMoveCount = 0,
                IsResumedMatch = false,
                Players = new List<PlayerSetupEntry>(_activeConfig.Players.Count)
            };
            foreach (var p in _activeConfig.Players)
            {
                fresh.Players.Add(new PlayerSetupEntry
                {
                    PlayerIndex = p.PlayerIndex,
                    DisplayName = p.DisplayName,
                    CharacterId = p.CharacterId,
                    IsAI = p.IsAI,
                    Difficulty = p.Difficulty,
                    StartingSquare = 1,
                    Connection = ConnectionState.Local
                });
            }
            SaveManager.Instance?.ClearSavedMatch();
            BeginMatch(fresh);
        }

        public void CleanupMatch()
        {
            IsMatchActive = false;
            _isResolvingTurn = false;
            _isPaused = false;
            Time.timeScale = 1f;
            if (_turnRoutine != null)
            {
                StopCoroutine(_turnRoutine);
                _turnRoutine = null;
            }
            aiController?.CancelPendingTurn();
            if (diceManager != null)
            {
                diceManager.OnRollRequested -= RequestDiceRoll;
            }
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (pauseStatus && IsMatchActive && turnManager != null && turnManager.CurrentPhase != TurnPhase.MatchFinished)
            {
                PersistActiveMatchState();
            }
        }

        private void OnDestroy()
        {
            CleanupMatch();
        }

        private void BeginCurrentTurn()
        {
            if (!IsMatchActive) return;

            int idx = turnManager.CurrentTurnIndex;
            PlayerController active = playerManager.GetPlayer(idx);
            if (active == null) return;

            playerManager.SetActiveTurnVisual(idx);
            AudioManager.Instance?.PlayTurnChime();

            if (active.Setup.IsAI)
            {
                diceManager?.SetInteractable(false, $"{active.Setup.DisplayName} is rolling...");
                aiController.ScheduleAITurn(
                    idx,
                    active.Setup.DisplayName,
                    active.Setup.Difficulty,
                    active.CurrentSquare,
                    boardManager.RuntimeConfig,
                    gameSettings,
                    ExecuteTurnWithDice);
            }
            else
            {
                diceManager?.SetInteractable(true, "Roll the dice and move!");
                GameEvents.RaiseStatusMessage($"{active.Setup.DisplayName}'s Turn — Tap the Dice!");
            }
        }

        private void ExecuteTurnWithDice(int diceValue)
        {
            if (_isResolvingTurn || !IsMatchActive) return;
            _turnRoutine = StartCoroutine(ResolveTurnRoutine(diceValue));
        }

        private IEnumerator ResolveTurnRoutine(int diceValue)
        {
            _isResolvingTurn = true;
            int activeIdx = turnManager.CurrentTurnIndex;
            PlayerController active = playerManager.GetPlayer(activeIdx);

            turnManager.SetPhase(TurnPhase.RollingDice);
            diceManager?.SetInteractable(false, $"{active.Setup.DisplayName} rolling...");
            GameEvents.RaiseDiceRollStarted(activeIdx);

            float rollDuration = gameSettings != null ? gameSettings.DiceRollDuration : 0.62f;
            if (diceManager != null)
            {
                yield return diceManager.PlayRollAnimation(diceValue, rollDuration);
            }

            GameEvents.RaiseDiceRollLanded(activeIdx, diceValue);

            TurnResolutionResult result = GameRules.ResolveMove(
                activeIdx,
                active.CurrentSquare,
                diceValue,
                playerManager.PlayerCount,
                boardManager.RuntimeConfig);

            turnManager.SetPhase(TurnPhase.MovingToken);
            if (result.Overshot)
            {
                GameEvents.RaiseStatusMessage($"{active.Setup.DisplayName} rolled {diceValue} — need exact {100 - result.StartSquare} to win!");
            }
            else
            {
                GameEvents.RaiseStatusMessage($"{active.Setup.DisplayName} rolled {diceValue}!");
            }

            yield return active.AnimateTurnResolution(result, sq => playerManager.RefreshSquareLayout(sq, immediate: false));

            if (result.TriggeredLinkType == LinkType.Ladder)
            {
                GameEvents.RaiseStatusMessage($"Yay! {active.Setup.DisplayName} climbed ladder {result.LandedSquare} -> {result.FinalSquare}!");
            }
            else if (result.TriggeredLinkType == LinkType.Snake)
            {
                GameEvents.RaiseStatusMessage($"Oops! {active.Setup.DisplayName} slid down snake {result.LandedSquare} -> {result.FinalSquare}!");
            }

            GameEvents.RaiseTurnResolved(result);

            if (result.IsWinner)
            {
                turnManager.MarkMatchFinished();
                IsMatchActive = false;
                _isResolvingTurn = false;
                SaveManager.Instance?.ClearSavedMatch();
                RecordProfileStatsOnWin(activeIdx);
                GameEvents.RaiseStatusMessage($"{active.Setup.DisplayName} wins {SnackPalette.GameTitleUpper}!");
                GameEvents.RaiseMatchWon(activeIdx, turnManager.TotalMoves);
                yield break;
            }

            float handoff = gameSettings != null ? gameSettings.TurnHandoffDelay : 0.28f;
            if (AnimationManager.Instance != null) handoff = AnimationManager.Instance.ScaleDuration(handoff);
            yield return new WaitForSeconds(handoff);

            turnManager.AdvanceToTurn(result.NextTurnIndex);
            PersistActiveMatchState();

            _isResolvingTurn = false;
            BeginCurrentTurn();
        }

        private void PersistActiveMatchState()
        {
            if (SaveManager.Instance == null || _activeConfig == null || playerManager == null || turnManager == null) return;
            if (_activeConfig.Mode == GameModeType.OnlineMultiplayer) return;

            var save = new SavedMatchData
            {
                SchemaVersion = SaveManager.CurrentSchemaVersion,
                Mode = (int)_activeConfig.Mode,
                CurrentTurnIndex = turnManager.CurrentTurnIndex,
                TotalMoves = turnManager.TotalMoves,
                LastDiceValue = diceManager != null ? diceManager.LastRollValue : 1,
                IsFinished = turnManager.CurrentPhase == TurnPhase.MatchFinished,
                Players = new List<SavedPlayerRecord>(playerManager.PlayerCount)
            };

            for (int i = 0; i < playerManager.PlayerCount; i++)
            {
                PlayerController p = playerManager.GetPlayer(i);
                save.Players.Add(new SavedPlayerRecord
                {
                    PlayerIndex = i,
                    DisplayName = p.Setup.DisplayName,
                    CharacterId = (int)p.Setup.CharacterId,
                    CurrentSquare = p.CurrentSquare,
                    IsAI = p.Setup.IsAI,
                    AIDifficulty = (int)p.Setup.Difficulty
                });
            }

            SaveManager.Instance.SaveMatch(save);
        }

        private void RecordProfileStatsOnWin(int winnerIndex)
        {
            if (SaveManager.Instance == null || playerManager == null) return;
            PlayerController p0 = playerManager.GetPlayer(0);
            if (p0 == null) return;
            bool humanWon = winnerIndex == 0 && !p0.Setup.IsAI;
            SaveManager.Instance.RecordOfflineMatchStats(humanWon, p0.LaddersClimbed, p0.SnakesHit);
        }
    }
}
