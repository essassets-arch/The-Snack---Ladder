using System;
using SnackAndLadder.Board;
using SnackAndLadder.Core;

namespace SnackAndLadder.Gameplay
{
    /// <summary>
    /// Pure, deterministic traditional Snakes &amp; Ladders rule resolver (Section 7).
    /// Zero Unity scene, animation, or UI coupling — 100% EditMode &amp; server testable.
    /// </summary>
    public static class GameRules
    {
        public const int MinDiceValue = 1;
        public const int MaxDiceValue = 6;
        public const int StartSquare = 1;
        public const int MinPlayers = 2;
        public const int MaxPlayers = 4;

        /// <summary>
        /// Resolves a single player's turn according to classic rules:
        /// - Exact landing on FinalSquare (100) wins immediately.
        /// - Overshooting FinalSquare leaves the player on their current square.
        /// - At most ONE ladder or snake link is resolved per turn.
        /// - No automatic extra turn for rolling a 6.
        /// </summary>
        public static TurnResolutionResult ResolveMove(
            int playerIndex,
            int currentSquare,
            int diceValue,
            int playerCount,
            BoardConfigData boardConfig)
        {
            if (boardConfig == null)
                throw new ArgumentNullException(nameof(boardConfig));

            if (playerCount < MinPlayers || playerCount > MaxPlayers)
                throw new ArgumentOutOfRangeException(nameof(playerCount), $"Player count must be between {MinPlayers} and {MaxPlayers}.");

            if (playerIndex < 0 || playerIndex >= playerCount)
                throw new ArgumentOutOfRangeException(nameof(playerIndex));

            if (diceValue < MinDiceValue || diceValue > MaxDiceValue)
                throw new ArgumentOutOfRangeException(nameof(diceValue), $"Dice value must be between {MinDiceValue} and {MaxDiceValue}.");

            int finishSquare = boardConfig.TotalSquares;
            if (currentSquare < StartSquare || currentSquare > finishSquare)
                throw new ArgumentOutOfRangeException(nameof(currentSquare));

            int nextTurn = (playerIndex + 1) % playerCount;

            // Already won (guard against duplicate invocations)
            if (currentSquare == finishSquare)
            {
                return new TurnResolutionResult(
                    playerIndex, diceValue, currentSquare, currentSquare, currentSquare,
                    overshot: false, LinkType.None, -1, isWinner: true, nextTurnIndex: playerIndex);
            }

            int targetSquare = currentSquare + diceValue;

            // Rule: Exact landing on 100 required; overshooting stays put
            if (targetSquare > finishSquare)
            {
                return new TurnResolutionResult(
                    playerIndex, diceValue, currentSquare, currentSquare, currentSquare,
                    overshot: true, LinkType.None, -1, isWinner: false, nextTurnIndex: nextTurn);
            }

            // Rule: Exact landing on 100 wins
            if (targetSquare == finishSquare)
            {
                return new TurnResolutionResult(
                    playerIndex, diceValue, currentSquare, targetSquare, finishSquare,
                    overshot: false, LinkType.None, -1, isWinner: true, nextTurnIndex: playerIndex);
            }

            // Rule: Resolve at most ONE snake or ladder effect per turn
            if (boardConfig.TryGetLinkAt(targetSquare, out BoardLinkData link, out int linkIndex))
            {
                int finalSquare = link.EndSquare;
                bool isWinnerAfterLink = finalSquare == finishSquare;
                return new TurnResolutionResult(
                    playerIndex, diceValue, currentSquare, targetSquare, finalSquare,
                    overshot: false, link.Type, linkIndex,
                    isWinner: isWinnerAfterLink,
                    nextTurnIndex: isWinnerAfterLink ? playerIndex : nextTurn);
            }

            return new TurnResolutionResult(
                playerIndex, diceValue, currentSquare, targetSquare, targetSquare,
                overshot: false, LinkType.None, -1, isWinner: false, nextTurnIndex: nextTurn);
        }

        /// <summary>
        /// Validates that a board configuration has zero invalid, overlapping, or chained snake/ladder links.
        /// </summary>
        public static bool ValidateBoardConfig(BoardConfigData config, out string error)
        {
            if (config == null)
            {
                error = "BoardConfigData is null.";
                return false;
            }

            int maxSquare = config.TotalSquares;
            if (maxSquare != 100)
            {
                error = $"Expected 100 squares, got {maxSquare}.";
                return false;
            }

            var usedStarts = new System.Collections.Generic.HashSet<int>();
            var usedEnds = new System.Collections.Generic.HashSet<int>();

            foreach (var ladder in config.Ladders)
            {
                if (ladder.Type != LinkType.Ladder)
                {
                    error = $"Ladder entry {ladder.StartSquare}->{ladder.EndSquare} has wrong LinkType {ladder.Type}.";
                    return false;
                }
                if (ladder.StartSquare <= StartSquare || ladder.StartSquare >= maxSquare)
                {
                    error = $"Ladder start {ladder.StartSquare} out of valid range (2..99).";
                    return false;
                }
                if (ladder.EndSquare <= ladder.StartSquare || ladder.EndSquare > maxSquare)
                {
                    error = $"Ladder {ladder.StartSquare}->{ladder.EndSquare} must ascend within board bounds.";
                    return false;
                }
                if (!usedStarts.Add(ladder.StartSquare))
                {
                    error = $"Duplicate link start at square {ladder.StartSquare}.";
                    return false;
                }
                usedEnds.Add(ladder.EndSquare);
            }

            foreach (var snake in config.Snakes)
            {
                if (snake.Type != LinkType.Snake)
                {
                    error = $"Snake entry {snake.StartSquare}->{snake.EndSquare} has wrong LinkType {snake.Type}.";
                    return false;
                }
                if (snake.StartSquare <= StartSquare || snake.StartSquare >= maxSquare)
                {
                    error = $"Snake head {snake.StartSquare} out of valid range (2..99).";
                    return false;
                }
                if (snake.EndSquare >= snake.StartSquare || snake.EndSquare < StartSquare)
                {
                    error = $"Snake {snake.StartSquare}->{snake.EndSquare} must descend within board bounds.";
                    return false;
                }
                if (!usedStarts.Add(snake.StartSquare))
                {
                    error = $"Duplicate link start at square {snake.StartSquare}.";
                    return false;
                }
                usedEnds.Add(snake.EndSquare);
            }

            // Ensure no link ends on another link's start (keeps single-effect-per-turn crystal clear)
            foreach (int end in usedEnds)
            {
                if (usedStarts.Contains(end))
                {
                    error = $"Chained link detected: an endpoint lands on another link's start at square {end}.";
                    return false;
                }
            }

            error = null;
            return true;
        }
    }
}
