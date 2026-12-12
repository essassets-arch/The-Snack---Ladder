using System;

namespace SnackAndLadder.Core
{
    /// <summary>
    /// Decoupled event hub connecting GameRules/MatchControllers to UI, Audio, and VFX
    /// without creating circular dependencies between managers.
    /// </summary>
    public static class GameEvents
    {
        public static event Action<MatchConfig> OnMatchStarted;
        public static event Action<int, TurnPhase> OnTurnChanged;
        public static event Action<int> OnDiceRollStarted;
        public static event Action<int, int> OnDiceRollLanded;
        public static event Action<TurnResolutionResult> OnTurnResolved;
        public static event Action<int, int, int> OnPlayerStepped;
        public static event Action<int, LinkType, int, int> OnLinkTraversalStarted;
        public static event Action<int, int> OnMatchWon;
        public static event Action<string> OnStatusMessageChanged;
        public static event Action<int, ConnectionState> OnPlayerConnectionChanged;
        public static event Action<bool> OnPauseStateChanged;

        public static void RaiseMatchStarted(MatchConfig config) => OnMatchStarted?.Invoke(config);
        public static void RaiseTurnChanged(int playerIndex, TurnPhase phase) => OnTurnChanged?.Invoke(playerIndex, phase);
        public static void RaiseDiceRollStarted(int playerIndex) => OnDiceRollStarted?.Invoke(playerIndex);
        public static void RaiseDiceRollLanded(int playerIndex, int diceValue) => OnDiceRollLanded?.Invoke(playerIndex, diceValue);
        public static void RaiseTurnResolved(TurnResolutionResult result) => OnTurnResolved?.Invoke(result);
        public static void RaisePlayerStepped(int playerIndex, int fromSquare, int toSquare) => OnPlayerStepped?.Invoke(playerIndex, fromSquare, toSquare);
        public static void RaiseLinkTraversalStarted(int playerIndex, LinkType linkType, int fromSquare, int toSquare) => OnLinkTraversalStarted?.Invoke(playerIndex, linkType, fromSquare, toSquare);
        public static void RaiseMatchWon(int winnerIndex, int totalMoves) => OnMatchWon?.Invoke(winnerIndex, totalMoves);
        public static void RaiseStatusMessage(string message) => OnStatusMessageChanged?.Invoke(message);
        public static void RaisePlayerConnectionChanged(int playerIndex, ConnectionState state) => OnPlayerConnectionChanged?.Invoke(playerIndex, state);
        public static void RaisePauseStateChanged(bool isPaused) => OnPauseStateChanged?.Invoke(isPaused);

        public static void ClearAllSubscribers()
        {
            OnMatchStarted = null;
            OnTurnChanged = null;
            OnDiceRollStarted = null;
            OnDiceRollLanded = null;
            OnTurnResolved = null;
            OnPlayerStepped = null;
            OnLinkTraversalStarted = null;
            OnMatchWon = null;
            OnStatusMessageChanged = null;
            OnPlayerConnectionChanged = null;
            OnPauseStateChanged = null;
        }
    }
}
