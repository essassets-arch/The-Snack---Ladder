using System;
using System.Collections;
using UnityEngine;
using SnackAndLadder.Audio;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Gameplay;

namespace SnackAndLadder.Players
{
    /// <summary>
    /// Owns one player's runtime state and drives all visual movement animations
    /// (tile-by-tile hops, overshoot bounce, ladder climb, snake Bezier slide) via AnimationManager.
    /// Zero game-rule logic lives here — moves are computed exclusively by GameRules or ServerMatchAuthority.
    /// </summary>
    public sealed class PlayerController : MonoBehaviour
    {
        public PlayerSetupEntry Setup { get; private set; }
        public PlayerToken Token { get; private set; }
        public int CurrentSquare { get; private set; } = 1;
        public int LaddersClimbed { get; private set; }
        public int SnakesHit { get; private set; }
        public int TurnsTaken { get; private set; }

        private BoardManager _board;
        private SnakeManager _snakes;
        private GameSettingsSO _settings;

        public void Initialize(
            PlayerSetupEntry setup,
            PlayerToken token,
            BoardManager board,
            SnakeManager snakes,
            GameSettingsSO settings)
        {
            Setup = setup ?? throw new ArgumentNullException(nameof(setup));
            Token = token ?? throw new ArgumentNullException(nameof(token));
            _board = board;
            _snakes = snakes;
            _settings = settings;
            CurrentSquare = Mathf.Clamp(setup.StartingSquare, 1, 100);
        }

        public void SetSquareImmediate(int square, Vector3 worldPosition, float scaleMultiplier)
        {
            CurrentSquare = Mathf.Clamp(square, 1, 100);
            if (Token != null)
            {
                Token.transform.position = worldPosition;
                Token.SetBaseScale(scaleMultiplier);
            }
        }

        public IEnumerator AnimateSlotAdjust(Vector3 targetPos, float targetScale, float duration = 0.16f)
        {
            if (Token == null) yield break;
            Vector3 startPos = Token.transform.position;
            Vector3 startScale = Token.transform.localScale;
            Token.SetBaseScale(targetScale);
            Vector3 endScale = Token.GetBaseScale();

            float elapsed = 0f;
            float scaledDuration = AnimationManager.Instance != null ? AnimationManager.Instance.ScaleDuration(duration) : duration;
            while (elapsed < scaledDuration)
            {
                elapsed += Time.deltaTime;
                float t = AnimationManager.EaseInOutQuad(Mathf.Clamp01(elapsed / Mathf.Max(0.01f, scaledDuration)));
                Token.transform.position = Vector3.Lerp(startPos, targetPos, t);
                Token.transform.localScale = Vector3.Lerp(startScale, endScale, t);
                yield return null;
            }
            Token.transform.position = targetPos;
            Token.transform.localScale = endScale;
        }

        public IEnumerator AnimateTurnResolution(
            TurnResolutionResult result,
            Action<int> onSquareRelayoutNeeded)
        {
            TurnsTaken++;
            if (Token == null || _board == null)
            {
                CurrentSquare = result.FinalSquare;
                yield break;
            }

            Token.SetMovingState(true);
            float hopDuration = _settings != null ? _settings.StepHopDuration : 0.20f;
            float hopHeight = _settings != null ? _settings.StepHopArcHeight : 0.38f;
            float ladderDuration = _settings != null ? _settings.LadderClimbDuration : 0.72f;
            float snakeDuration = _settings != null ? _settings.SnakeSlideDuration : 0.80f;

            // Overshoot bounce-in-place feedback
            if (result.Overshot)
            {
                AudioManager.Instance?.PlayOvershoot();
                Vector3 pos = Token.transform.position;
                if (AnimationManager.Instance != null)
                {
                    yield return AnimationManager.Instance.AnimateParabolicHop(
                        Token.transform, pos, pos, 0.30f, 0.45f, Token.GetBaseScale());
                }
                _board.HighlightCell(CurrentSquare, SnackPalette.CoralRed, 0.4f);
                Token.SetMovingState(false);
                yield break;
            }

            // Step-by-step tile hopping from StartSquare -> LandedSquare
            int stepFrom = result.StartSquare;
            for (int nextSquare = result.StartSquare + 1; nextSquare <= result.LandedSquare; nextSquare++)
            {
                Vector3 fromPos = Token.transform.position;
                Vector3 toPos = _board.GetCellWorldCenter(nextSquare) + new Vector3(0f, 0f, -0.45f);
                CurrentSquare = nextSquare;

                if (nextSquare == result.StartSquare + 1)
                {
                    onSquareRelayoutNeeded?.Invoke(result.StartSquare);
                }

                AudioManager.Instance?.PlayTokenHop();
                if (AnimationManager.Instance != null)
                {
                    yield return AnimationManager.Instance.AnimateParabolicHop(
                        Token.transform, fromPos, toPos, hopDuration, hopHeight, Token.GetBaseScale());
                    AnimationManager.Instance.SpawnHopDust(toPos);
                }
                else
                {
                    Token.transform.position = toPos;
                }

                _board.HighlightCell(nextSquare, Token.CharacterConfig != null ? Token.CharacterConfig.PrimaryColor : SnackPalette.GoldenYellow, 0.35f);
                GameEvents.RaisePlayerStepped(Setup.PlayerIndex, stepFrom, nextSquare);
                stepFrom = nextSquare;
            }

            // Optional ladder climb or snake slide (at most one per turn)
            if (result.TriggeredLinkType == LinkType.Ladder)
            {
                LaddersClimbed++;
                GameEvents.RaiseLinkTraversalStarted(Setup.PlayerIndex, LinkType.Ladder, result.LandedSquare, result.FinalSquare);
                AudioManager.Instance?.PlayLadderClimb();
                AnimationManager.Instance?.SpawnLadderSparkles(_board.GetCellWorldCenter(result.LandedSquare));
                yield return AnimateLadderClimb(result.LandedSquare, result.FinalSquare, ladderDuration);
                CurrentSquare = result.FinalSquare;
                AnimationManager.Instance?.SpawnLadderSparkles(_board.GetCellWorldCenter(result.FinalSquare));
                _board.HighlightCell(result.FinalSquare, SnackPalette.BrightGreen, 0.55f);
            }
            else if (result.TriggeredLinkType == LinkType.Snake)
            {
                SnakesHit++;
                GameEvents.RaiseLinkTraversalStarted(Setup.PlayerIndex, LinkType.Snake, result.LandedSquare, result.FinalSquare);
                AudioManager.Instance?.PlaySnakeSlide();
                AnimationManager.Instance?.SpawnSnakeSwirl(_board.GetCellWorldCenter(result.LandedSquare));
                yield return AnimateSnakeSlide(result.LinkIndex, result.LandedSquare, result.FinalSquare, snakeDuration);
                CurrentSquare = result.FinalSquare;
                AnimationManager.Instance?.SpawnSnakeSwirl(_board.GetCellWorldCenter(result.FinalSquare));
                _board.HighlightCell(result.FinalSquare, SnackPalette.CoralRed, 0.55f);
            }

            Token.SetMovingState(false);
            onSquareRelayoutNeeded?.Invoke(CurrentSquare);

            if (result.IsWinner)
            {
                Token.StartWinCelebration();
                AnimationManager.Instance?.SpawnWinConfetti(_board.GetCellWorldCenter(CurrentSquare));
                AudioManager.Instance?.PlayWinFanfare();
            }
        }

        private IEnumerator AnimateLadderClimb(int fromSquare, int toSquare, float baseDuration)
        {
            Vector3 fromPos = _board.GetCellWorldCenter(fromSquare) + new Vector3(0f, 0f, -0.50f);
            Vector3 toPos = _board.GetCellWorldCenter(toSquare) + new Vector3(0f, 0f, -0.50f);
            float duration = AnimationManager.Instance != null ? AnimationManager.Instance.ScaleDuration(baseDuration) : baseDuration;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
                float eased = AnimationManager.EaseInOutQuad(t);
                Vector3 pos = Vector3.Lerp(fromPos, toPos, eased);
                // Joyful rung-climbing side-to-side wobble
                float wobble = Mathf.Sin(t * Mathf.PI * 6f) * 0.08f;
                pos.x += wobble;
                Token.transform.position = pos;
                Token.transform.localRotation = Quaternion.Euler(0f, 0f, -wobble * 90f);
                yield return null;
            }

            Token.transform.position = toPos;
            Token.transform.localRotation = Quaternion.identity;
        }

        private IEnumerator AnimateSnakeSlide(int snakeIndex, int headSquare, int tailSquare, float baseDuration)
        {
            Vector3 fallbackHead = _board.GetCellWorldCenter(headSquare);
            Vector3 fallbackTail = _board.GetCellWorldCenter(tailSquare);
            float duration = AnimationManager.Instance != null ? AnimationManager.Instance.ScaleDuration(baseDuration) : baseDuration;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
                float eased = AnimationManager.EaseInOutQuad(t);
                Vector3 pt = (_snakes != null && snakeIndex >= 0 && snakeIndex < _snakes.SnakeCount)
                    ? _snakes.EvaluateSnakeWorldPoint(snakeIndex, eased)
                    : BoardGeometry.EvaluateSnakeCurve(fallbackHead, fallbackTail, eased);
                pt.z = -0.50f;
                Token.transform.position = pt;
                Token.transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * Mathf.PI * 5f) * 18f);
                yield return null;
            }

            Token.transform.position = fallbackTail + new Vector3(0f, 0f, -0.50f);
            Token.transform.localRotation = Quaternion.identity;
        }
    }
}
