using System.Collections.Generic;
using UnityEngine;
using SnackAndLadder.Core;

namespace SnackAndLadder.Board
{
    /// <summary>
    /// Builds 5 friendly, animated 2.5D cartoon snakes following BoardGeometry cubic Bezier paths,
    /// with properly tile-normalized smiling head sprites, seamless plump striped bodies,
    /// soft drop shadows, and gentle idle head sway.
    /// </summary>
    public sealed class SnakeManager : MonoBehaviour
    {
        [SerializeField] private Sprite snakeHeadSprite;
        [SerializeField] private int bodySegments = 64;
        [SerializeField] private float targetHeadWorldWidth = 0.84f;

        private readonly List<SnakeVisualRig> _rigs = new List<SnakeVisualRig>();
        private float _idleTimer;

        public int SnakeCount => _rigs.Count;

        private sealed class SnakeVisualRig
        {
            public Transform Root;
            public Transform Head;
            public Vector3 HeadWorldPos;
            public Vector3 TailWorldPos;
            public float WaveAmplitude;
            public float CurveDirection;
            public float PhaseOffset;
            public Quaternion BaseHeadRotation;
        }

        public void SetSnakeHeadSprite(Sprite sprite) => snakeHeadSprite = sprite;

        public void BuildSnakes(BoardManager board, IReadOnlyList<BoardLinkData> snakes)
        {
            ClearSnakes();
            if (board == null || snakes == null) return;

            Sprite dotSprite = RuntimeSpriteFactory.CreateSoftCircleSprite(64, 0.08f);
            for (int i = 0; i < snakes.Count; i++)
            {
                BoardLinkData data = snakes[i];
                Vector3 headPos = board.GetCellWorldCenter(data.StartSquare);
                Vector3 tailPos = board.GetCellWorldCenter(data.EndSquare);
                CreateSnakeVisual(i, data, headPos, tailPos, dotSprite);
            }
        }

        public Vector3 EvaluateSnakeWorldPoint(int snakeIndex, float t)
        {
            if (snakeIndex < 0 || snakeIndex >= _rigs.Count) return Vector3.zero;
            SnakeVisualRig rig = _rigs[snakeIndex];
            return BoardGeometry.EvaluateSnakeCurve(rig.HeadWorldPos, rig.TailWorldPos, t, rig.WaveAmplitude, rig.CurveDirection);
        }

        private void Update()
        {
            if (!Application.isPlaying || _rigs.Count == 0) return;
            _idleTimer += Time.deltaTime;
            for (int i = 0; i < _rigs.Count; i++)
            {
                SnakeVisualRig rig = _rigs[i];
                if (rig.Head == null) continue;
                float sway = Mathf.Sin(_idleTimer * 2.4f + rig.PhaseOffset) * 6.0f;
                rig.Head.localRotation = rig.BaseHeadRotation * Quaternion.Euler(0f, 0f, sway);
            }
        }

        private void CreateSnakeVisual(int index, BoardLinkData data, Vector3 headPos, Vector3 tailPos, Sprite dotSprite)
        {
            float dist = Vector3.Distance(headPos, tailPos);
            float waveAmp = Mathf.Clamp(dist * 0.20f, 0.42f, 1.05f);
            float direction = (index % 2 == 0) ? 1f : -1f;

            Color primary = SnackPalette.SnakePrimaryColors[index % SnackPalette.SnakePrimaryColors.Length];
            Color stripe = SnackPalette.SnakeBellyColors[index % SnackPalette.SnakeBellyColors.Length];
            Color outline = Color.Lerp(primary, SnackPalette.InkBrown, 0.58f);

            var root = new GameObject($"Snake_{index + 1}_{data.StartSquare}_to_{data.EndSquare}");
            root.transform.SetParent(transform, false);

            // Smooth, seamless plump 2.5D vinyl body (64 overlapping discs from tail to neck)
            int segments = Mathf.Max(48, bodySegments);
            for (int s = segments; s >= 2; s--)
            {
                float t = (float)s / segments;
                Vector3 pt = BoardGeometry.EvaluateSnakeCurve(headPos, tailPos, t, waveAmp, direction);
                // Smooth organic taper: plump neck (0.34) -> slender cute tail tip (0.11)
                float diameter = Mathf.Lerp(0.36f, 0.11f, Mathf.Pow(t, 1.25f));

                // Ground drop shadow
                CreateCircle(root.transform, $"Sh_{s}", dotSprite, SnackPalette.SoftShadow,
                    pt + new Vector3(0.06f, -0.07f, -0.05f), diameter * 1.18f, 14);

                // Dark cartoon outline rim
                CreateCircle(root.transform, $"Out_{s}", dotSprite, outline,
                    pt + new Vector3(0f, 0f, -0.10f), diameter * 1.22f, 15);

                // Alternating soft candy-striped cartoon body (smooth bands every 6 segments)
                bool isStripeBand = ((s / 5) % 2 == 0);
                Color bodyColor = isStripeBand ? Color.Lerp(primary, stripe, 0.45f) : primary;
                CreateCircle(root.transform, $"Body_{s}", dotSprite, bodyColor,
                    pt + new Vector3(0f, 0f, -0.12f), diameter, 16);

                // Top-left vinyl specular gloss
                if (s % 2 == 0 && diameter > 0.16f)
                {
                    CreateCircle(root.transform, $"Gl_{s}", dotSprite, new Color(1f, 1f, 1f, 0.28f),
                        pt + new Vector3(-diameter * 0.16f, diameter * 0.16f, -0.13f), diameter * 0.36f, 17);
                }
            }

            // Friendly Smiling Cartoon Head — normalized cleanly to ~0.84 world units so it sits neatly on its square!
            Vector3 bodyDir = (tailPos - headPos).normalized;
            float gentleTilt = Mathf.Clamp(bodyDir.x * -24f, -24f, 24f);
            Quaternion baseRot = Quaternion.Euler(0f, 0f, gentleTilt);

            var headGo = new GameObject("SnakeHead");
            headGo.transform.SetParent(root.transform, false);
            headGo.transform.position = headPos + new Vector3(0f, 0.06f, -0.18f);
            headGo.transform.localRotation = baseRot;

            if (snakeHeadSprite != null)
            {
                Vector2 spriteBounds = snakeHeadSprite.bounds.size;
                float maxAxis = Mathf.Max(0.01f, Mathf.Max(spriteBounds.x, spriteBounds.y));
                float normalizedScale = targetHeadWorldWidth / maxAxis;

                // Soft shadow under snake head
                var headShadowGo = new GameObject("HeadShadow");
                headShadowGo.transform.SetParent(headGo.transform, false);
                headShadowGo.transform.localPosition = new Vector3(0.05f, -0.07f, 0.02f);
                headShadowGo.transform.localScale = Vector3.one * (normalizedScale * 1.03f);
                var shSr = headShadowGo.AddComponent<SpriteRenderer>();
                shSr.sprite = snakeHeadSprite;
                shSr.color = new Color(0.18f, 0.08f, 0.03f, 0.30f);
                shSr.sortingOrder = 19;

                // Smiling vinyl snake head tinted harmoniously to match its body
                var headArtGo = new GameObject("HeadArt");
                headArtGo.transform.SetParent(headGo.transform, false);
                headArtGo.transform.localPosition = Vector3.zero;
                headArtGo.transform.localScale = Vector3.one * normalizedScale;
                var headSr = headArtGo.AddComponent<SpriteRenderer>();
                headSr.sprite = snakeHeadSprite;
                headSr.color = index == 0 ? Color.white : Color.Lerp(Color.white, primary, 0.38f);
                headSr.sortingOrder = 22;
            }
            else
            {
                BuildFallbackCartoonHead(headGo.transform, dotSprite, primary, outline);
            }

            _rigs.Add(new SnakeVisualRig
            {
                Root = root.transform,
                Head = headGo.transform,
                HeadWorldPos = headPos,
                TailWorldPos = tailPos,
                WaveAmplitude = waveAmp,
                CurveDirection = direction,
                PhaseOffset = index * 1.3f,
                BaseHeadRotation = baseRot
            });
        }

        private static void BuildFallbackCartoonHead(Transform headParent, Sprite dotSprite, Color primary, Color outline)
        {
            CreateCircle(headParent, "HeadShadow", dotSprite, SnackPalette.SoftShadow, new Vector3(0.05f, -0.06f, 0.04f), 0.56f, 20);
            CreateCircle(headParent, "HeadOutline", dotSprite, outline, Vector3.zero, 0.54f, 21);
            CreateCircle(headParent, "HeadBase", dotSprite, primary, Vector3.zero, 0.47f, 22);
            CreateCircle(headParent, "EyeWhiteL", dotSprite, Color.white, new Vector3(-0.12f, 0.12f, -0.02f), 0.15f, 24);
            CreateCircle(headParent, "EyeWhiteR", dotSprite, Color.white, new Vector3(0.12f, 0.12f, -0.02f), 0.15f, 24);
            CreateCircle(headParent, "PupilL", dotSprite, SnackPalette.InkBrown, new Vector3(-0.12f, 0.14f, -0.03f), 0.08f, 25);
            CreateCircle(headParent, "PupilR", dotSprite, SnackPalette.InkBrown, new Vector3(0.12f, 0.14f, -0.03f), 0.08f, 25);
        }

        private static void CreateCircle(Transform parent, string name, Sprite sprite, Color color, Vector3 pos, float scale, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = Vector3.one * scale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = sortingOrder;
        }

        private void ClearSnakes()
        {
            _rigs.Clear();
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
        }
    }
}
