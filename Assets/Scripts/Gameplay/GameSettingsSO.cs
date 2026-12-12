using UnityEngine;

namespace SnackAndLadder.Gameplay
{
    [CreateAssetMenu(fileName = "DefaultGameSettings", menuName = "Snack & Ladder/Game Settings")]
    public sealed class GameSettingsSO : ScriptableObject
    {
        [Header("Animation Timings (Normal Speed)")]
        [Range(0.25f, 1.2f)] public float DiceRollDuration = 0.62f;
        [Range(0.10f, 0.45f)] public float StepHopDuration = 0.20f;
        [Range(0.15f, 0.65f)] public float StepHopArcHeight = 0.38f;
        [Range(0.35f, 1.4f)] public float LadderClimbDuration = 0.72f;
        [Range(0.40f, 1.5f)] public float SnakeSlideDuration = 0.80f;
        [Range(0.15f, 0.8f)] public float TurnHandoffDelay = 0.28f;
        [Range(1.2f, 2.5f)] public float FastModeMultiplier = 1.65f;

        [Header("AI Turn Cadence (Seconds)")]
        public Vector2 EasyThinkRange = new Vector2(1.1f, 1.55f);
        public Vector2 MediumThinkRange = new Vector2(0.75f, 1.1f);
        public Vector2 HardThinkRange = new Vector2(0.45f, 0.75f);

        [Header("Bounded Offline AI Luck Shaping (Offline vs AI Only)")]
        [Tooltip("Easy AI mildly favors neutral/safe moves less often so beginners win more comfortably.")]
        [Range(0f, 0.5f)] public float EasyLadderPenalty = 0.30f;
        [Range(0f, 0.5f)] public float EasySnakeBoost = 0.25f;

        [Tooltip("Hard AI mildly favors ladders/exact-100 while staying 100% valid 1-6 and beatable.")]
        [Range(0f, 0.6f)] public float HardLadderBoost = 0.38f;
        [Range(0f, 0.5f)] public float HardSnakeAvoid = 0.30f;

        [Header("Online Turn & Reconnect Policy")]
        [Range(10f, 60f)] public float OnlineTurnTimeoutSeconds = 30f;
        [Range(15f, 90f)] public float DisconnectGraceSeconds = 45f;
        [Range(0.15f, 1.5f)] public float RollRateLimitSeconds = 0.40f;
    }
}
