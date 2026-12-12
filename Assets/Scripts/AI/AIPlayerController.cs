using System;
using System.Collections;
using System.Security.Cryptography;
using UnityEngine;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Gameplay;

namespace SnackAndLadder.AI
{
    /// <summary>
    /// Rule-based offline AI opponent supporting Easy, Medium, and Hard difficulty.
    /// Medium uses pure uniform 1..6 dice; Easy &amp; Hard apply bounded transparent offline-only
    /// outcome weights + distinct turn cadences so each difficulty feels meaningfully different.
    /// Never used for Local PvP or Online Multiplayer.
    /// </summary>
    public sealed class AIPlayerController : MonoBehaviour
    {
        private Coroutine _activeThinkRoutine;

        public bool IsThinking => _activeThinkRoutine != null;

        public void ScheduleAITurn(
            int playerIndex,
            string displayName,
            AIDifficulty difficulty,
            int currentSquare,
            BoardConfigData boardConfig,
            GameSettingsSO settings,
            Action<int> onDiceChosen)
        {
            CancelPendingTurn();
            _activeThinkRoutine = StartCoroutine(ThinkAndRollRoutine(
                playerIndex, displayName, difficulty, currentSquare, boardConfig, settings, onDiceChosen));
        }

        public void CancelPendingTurn()
        {
            if (_activeThinkRoutine != null)
            {
                StopCoroutine(_activeThinkRoutine);
                _activeThinkRoutine = null;
            }
        }

        private IEnumerator ThinkAndRollRoutine(
            int playerIndex,
            string displayName,
            AIDifficulty difficulty,
            int currentSquare,
            BoardConfigData boardConfig,
            GameSettingsSO settings,
            Action<int> onDiceChosen)
        {
            string badge = difficulty.ToString();
            GameEvents.RaiseStatusMessage($"{displayName} ({badge} AI) is thinking...");

            Vector2 range = GetThinkDelayRange(difficulty, settings);
            float delay = UnityEngine.Random.Range(range.x, range.y);
            if (AnimationManager.Instance != null)
            {
                delay = AnimationManager.Instance.ScaleDuration(delay);
            }
            yield return new WaitForSeconds(delay);

            int diceValue = ComputeAIDiceRoll(currentSquare, difficulty, boardConfig, settings);
            _activeThinkRoutine = null;
            onDiceChosen?.Invoke(diceValue);
        }

        /// <summary>
        /// Pure, testable dice generator for offline AI difficulty levels.
        /// Guarantees every face 1..6 always retains positive probability and valid rules.
        /// </summary>
        public static int ComputeAIDiceRoll(
            int currentSquare,
            AIDifficulty difficulty,
            BoardConfigData boardConfig,
            GameSettingsSO settings = null,
            Func<double> uniformUnitRandom = null)
        {
            double u = uniformUnitRandom != null ? uniformUnitRandom() : NextSecureUnitDouble();

            // Medium AI is strictly pure uniform 1..6
            if (difficulty == AIDifficulty.Medium || boardConfig == null)
            {
                return Mathf.Clamp((int)(u * 6.0) + 1, 1, 6);
            }

            float easyLadderPenalty = settings != null ? settings.EasyLadderPenalty : 0.30f;
            float easySnakeBoost = settings != null ? settings.EasySnakeBoost : 0.25f;
            float hardLadderBoost = settings != null ? settings.HardLadderBoost : 0.38f;
            float hardSnakeAvoid = settings != null ? settings.HardSnakeAvoid : 0.30f;

            int finish = boardConfig.TotalSquares;
            double[] weights = new double[6];
            double sum = 0.0;

            for (int face = 1; face <= 6; face++)
            {
                double w = 1.0;
                int target = currentSquare + face;

                if (target == finish)
                {
                    w = difficulty == AIDifficulty.Hard ? 1.0 + hardLadderBoost : 1.0 - easyLadderPenalty * 0.6;
                }
                else if (target > finish)
                {
                    w = difficulty == AIDifficulty.Hard ? 1.0 - hardSnakeAvoid * 0.5 : 1.0 + easySnakeBoost * 0.4;
                }
                else if (boardConfig.TryGetLinkAt(target, out BoardLinkData link, out _))
                {
                    if (link.Type == LinkType.Ladder)
                    {
                        w = difficulty == AIDifficulty.Hard
                            ? 1.0 + hardLadderBoost
                            : Math.Max(0.35, 1.0 - easyLadderPenalty);
                    }
                    else if (link.Type == LinkType.Snake)
                    {
                        w = difficulty == AIDifficulty.Hard
                            ? Math.Max(0.35, 1.0 - hardSnakeAvoid)
                            : 1.0 + easySnakeBoost;
                    }
                }

                weights[face - 1] = Math.Max(0.20, w);
                sum += weights[face - 1];
            }

            double pick = u * sum;
            double cumulative = 0.0;
            for (int i = 0; i < 6; i++)
            {
                cumulative += weights[i];
                if (pick <= cumulative)
                {
                    return i + 1;
                }
            }
            return 6;
        }

        private static Vector2 GetThinkDelayRange(AIDifficulty difficulty, GameSettingsSO settings)
        {
            if (settings == null)
            {
                switch (difficulty)
                {
                    case AIDifficulty.Easy: return new Vector2(1.1f, 1.55f);
                    case AIDifficulty.Hard: return new Vector2(0.45f, 0.75f);
                    default: return new Vector2(0.75f, 1.1f);
                }
            }

            switch (difficulty)
            {
                case AIDifficulty.Easy: return settings.EasyThinkRange;
                case AIDifficulty.Hard: return settings.HardThinkRange;
                default: return settings.MediumThinkRange;
            }
        }

        private static double NextSecureUnitDouble()
        {
            int val = RandomNumberGenerator.GetInt32(0, 1_000_000);
            return val / 1_000_000.0;
        }
    }
}
