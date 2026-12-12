using System;
using UnityEngine;
using SnackAndLadder.Core;

namespace SnackAndLadder.Gameplay
{
    /// <summary>
    /// Tracks active turn index, turn phase FSM, and optional online turn countdown.
    /// Raises decoupled GameEvents whenever turn state transitions.
    /// </summary>
    public sealed class TurnManager : MonoBehaviour
    {
        public int CurrentTurnIndex { get; private set; }
        public int PlayerCount { get; private set; } = 2;
        public int TotalMoves { get; private set; }
        public TurnPhase CurrentPhase { get; private set; } = TurnPhase.Idle;
        public float TurnTimerRemaining { get; private set; }
        public bool IsTimerRunning { get; private set; }

        public event Action<int> OnTurnTimeout;

        public void Initialize(int playerCount, int startingTurnIndex = 0, int initialMoves = 0)
        {
            PlayerCount = Mathf.Clamp(playerCount, GameRules.MinPlayers, GameRules.MaxPlayers);
            CurrentTurnIndex = Mathf.Clamp(startingTurnIndex, 0, PlayerCount - 1);
            TotalMoves = Mathf.Max(0, initialMoves);
            IsTimerRunning = false;
            SetPhase(TurnPhase.WaitingForRoll);
        }

        public void SetPhase(TurnPhase phase)
        {
            CurrentPhase = phase;
            if (phase != TurnPhase.WaitingForRoll)
            {
                IsTimerRunning = false;
            }
            GameEvents.RaiseTurnChanged(CurrentTurnIndex, CurrentPhase);
        }

        public void StartTurnCountdown(float seconds)
        {
            TurnTimerRemaining = Mathf.Max(1f, seconds);
            IsTimerRunning = true;
        }

        public void AdvanceToTurn(int nextTurnIndex, bool incrementMoves = true)
        {
            if (incrementMoves) TotalMoves++;
            CurrentTurnIndex = Mathf.Clamp(nextTurnIndex, 0, PlayerCount - 1);
            SetPhase(TurnPhase.WaitingForRoll);
        }

        public void MarkMatchFinished()
        {
            TotalMoves++;
            IsTimerRunning = false;
            SetPhase(TurnPhase.MatchFinished);
        }

        private void Update()
        {
            if (!IsTimerRunning || CurrentPhase != TurnPhase.WaitingForRoll) return;
            TurnTimerRemaining -= Time.deltaTime;
            if (TurnTimerRemaining <= 0f)
            {
                TurnTimerRemaining = 0f;
                IsTimerRunning = false;
                OnTurnTimeout?.Invoke(CurrentTurnIndex);
            }
        }
    }
}
