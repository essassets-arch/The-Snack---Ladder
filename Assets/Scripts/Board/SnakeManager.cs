using System.Collections.Generic;
using UnityEngine;
using SnackAndLadder.Core;

namespace SnackAndLadder.Board
{
    /// <summary>
    /// Builds 5 friendly, animated 2.5D cartoon snakes following BoardGeometry cubic Bezier paths,
    /// using 5 color-matched neck-free smiling vinyl-toy snake heads (zero muddy tinting),
    /// seamless plump striped bodies tucked cleanly behind each head, soft drop shadows,
    /// and gentle playful idle head sway &amp; bob.
    /// </summary>
    public sealed class SnakeManager : MonoBehaviour
    {
        [SerializeField] private Sprite[] snakeHeadSprites = new Sprite[5];
        [SerializeField] private Sprite snakeHeadSprite; // Legacy fallback
        [SerializeField] private int bodySegments = 96;
        [SerializeField] private float targetHeadWorldWidth = 0.72f;

        // Per-snake curve directions tuned so neighboring snakes bow cleanly away from adjacent ladders & snakes
        private static readonly float[] SnakeCurveDirections =
        {
            1f,  // 0: 17->7  (bottom-center)
            1f,  // 1: 54->34 (mid-right)
            1f,  // 2: 62->19 (long left 3-bend slither)
           -1f,  // 3: 87->49 (upper-right diagonal 3-bend slither)
           -1f,  // 4: 95->75 (top-center, bows left away from 87)
            1f,  // 5: 98->78 (top-left, bows right away from ladder 80->99)
            1f,  // 6: 93->73 (top-right, bows right away from 87)
            1f,  // 7: 33->14 (bottom-right)
           -1f,  // 8: 46->26 (lower-center, bows left away from 54->34)
        };

        private readonly List<SnakeVisualRig> _rigs = new List<SnakeVisualRig>();
        private float _idleTimer;

        public int SnakeCount => _rigs.Count;

        private sealed class SnakeVisualRig
        {
            public Transform Root;
            public Transform Head;
            public Vector3 HeadBaseLocalPos;
            public Vector3 HeadWorldPos;
            public Vector3 TailWorldPos;
            public float WaveAmplitude;
            public float CurveDirection;
            public float PhaseOffset;
            public Quaternion BaseHeadRotation;
        }

        public void SetSnakeHeadSprite(Sprite sprite) => snakeHeadSprite = sprite;

        public void SetSnakeHeadSprites(Sprite[] sprites)
        {
            snakeHeadSprites = sprites ?? new Sprite[0];
            if (snakeHeadSprites.Length > 0 && snakeHeadSprites[0] != null)
            {
                snakeHeadSprite = snakeHeadSprites[0];
            }
        }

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
                float sway = Mathf.Sin(_idleTimer * 2.3f + rig.PhaseOffset) * 5.2f;
                float bob = Mathf.Sin(_idleTimer * 3.1f + rig.PhaseOffset) * 0.022f;
                rig.Head.localRotation = rig.BaseHeadRotation * Quaternion.Euler(0f, 0f, sway);
                rig.Head.localPosition = rig.HeadBaseLocalPos + new Vector3(0f, bob, 0f);
            }
        }

        private Sprite GetHeadSpriteForIndex(int index)
        {
            if (snakeHeadSprites != null && snakeHeadSprites.Length > 0)
            {
                Sprite candidate = snakeHeadSprites[index % snakeHeadSprites.Length];
                if (candidate != null) return candidate;
            }
            return snakeHeadSprite;
        }

        private void CreateSnakeVisual(int index, BoardLinkData data, Vector3 headPos, Vector3 tailPos, Sprite dotSprite)
        {
            float dist = Vector3.Distance(headPos, tailPos);
            // Expressive cartoon S-wave amplitude: ~0.46-0.52 tiles for 2-row snakes, ~0.58-0.64 tiles for long snakes
            float waveAmp = dist >= 3.6f
                ? Mathf.Clamp(dist * 0.135f, 0.56f, 0.66f)
                : Mathf.Clamp(dist * 0.22f, 0.44f, 0.54f);
            float direction = SnakeCurveDirections[index % SnakeCurveDirections.Length];

            Color primary = SnackPalette.SnakePrimaryColors[index % SnackPalette.SnakePrimaryColors.Length];
            Color stripe = SnackPalette.SnakeBellyColors[index % SnackPalette.SnakeBellyColors.Length];
            Color outline = Color.Lerp(primary, SnackPalette.InkBrown, 0.56f);

            var root = new GameObject($"Snake_{index + 1}_{data.StartSquare}_to_{data.EndSquare}");
            root.transform.SetParent(transform, false);

            // Nudge visual head slightly bottom-right of cell center so top-left square numbers stay 100% legible
            Vector3 visualHeadPos = headPos + new Vector3(0.07f, -0.06f, 0f);

            // Smooth, seamless plump 2.5D vinyl body running all the way from tail (s=segments) to head center (s=0)
            // Tucking s=0..2 directly behind the neck-free head guarantees zero visible gap at any curve angle!
            int segments = Mathf.Max(84, bodySegments);
            for (int s = segments; s >= 0; s--)
            {
                float t = (float)s / segments;
                Vector3 pt = BoardGeometry.EvaluateSnakeCurve(visualHeadPos, tailPos, t, waveAmp, direction);
                // Organic smooth taper: plush neck (0.36) -> playful slender tail tip (0.09)
                float diameter = Mathf.Lerp(0.36f, 0.09f, Mathf.Pow(t, 1.25f));

                // Ground drop shadow
                CreateCircle(root.transform, $"Sh_{s}", dotSprite, SnackPalette.SoftShadow,
                    pt + new Vector3(0.06f, -0.07f, -0.05f), diameter * 1.18f, 14);

                // Dark cartoon outline rim
                CreateCircle(root.transform, $"Out_{s}", dotSprite, outline,
                    pt + new Vector3(0f, 0f, -0.10f), diameter * 1.21f, 15);

                // Alternating playful candy-striped cartoon body (smooth rounded bands)
                float bandWave = Mathf.Sin(t * Mathf.PI * 12f);
                Color bodyColor = bandWave > 0.25f
                    ? Color.Lerp(primary, stripe, 0.52f)
                    : primary;
                CreateCircle(root.transform, $"Body_{s}", dotSprite, bodyColor,
                    pt + new Vector3(0f, 0f, -0.12f), diameter, 16);

                // Soft belly sheen + top-left vinyl specular gloss
                if (s % 2 == 0 && diameter > 0.16f)
                {
                    CreateCircle(root.transform, $"Gl_{s}", dotSprite, new Color(1f, 1f, 1f, 0.30f),
                        pt + new Vector3(-diameter * 0.16f, diameter * 0.17f, -0.13f), diameter * 0.34f, 17);
                }
            }

            // Friendly Smiling Neck-Free Cartoon Head — playful upright tilt harmonizing with the neck curve!
            Vector3 neckDir = BoardGeometry.EvaluateSnakeTangent(visualHeadPos, tailPos, 0.04f, waveAmp, direction);
            float gentleTilt = Mathf.Clamp(neckDir.x * -18f, -18f, 18f);
            Quaternion baseRot = Quaternion.Euler(0f, 0f, gentleTilt);

            var headGo = new GameObject("SnakeHead");
            headGo.transform.SetParent(root.transform, false);
            Vector3 headLocalPos = visualHeadPos + new Vector3(0f, 0.01f, -0.18f);
            headGo.transform.localPosition = headLocalPos;
            headGo.transform.localRotation = baseRot;

            Sprite chosenHead = GetHeadSpriteForIndex(index);
            if (chosenHead != null)
            {
                Vector2 spriteBounds = chosenHead.bounds.size;
                float maxAxis = Mathf.Max(0.01f, Mathf.Max(spriteBounds.x, spriteBounds.y));
                float normalizedScale = targetHeadWorldWidth / maxAxis;

                // Soft grounded shadow under the snake head
                var headShadowGo = new GameObject("HeadShadow");
                headShadowGo.transform.SetParent(headGo.transform, false);
                headShadowGo.transform.localPosition = new Vector3(0.05f, -0.07f, 0.02f);
                headShadowGo.transform.localScale = Vector3.one * (normalizedScale * 1.03f);
                var shSr = headShadowGo.AddComponent<SpriteRenderer>();
                shSr.sprite = chosenHead;
                shSr.color = new Color(0.18f, 0.08f, 0.03f, 0.32f);
                shSr.sortingOrder = 19;

                // Vibrant color-matched smiling snake head (pure Color.white = zero muddy color shift!)
                var headArtGo = new GameObject("HeadArt");
                headArtGo.transform.SetParent(headGo.transform, false);
                headArtGo.transform.localPosition = Vector3.zero;
                headArtGo.transform.localScale = Vector3.one * normalizedScale;
                var headSr = headArtGo.AddComponent<SpriteRenderer>();
                headSr.sprite = chosenHead;
                headSr.color = Color.white;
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
                HeadBaseLocalPos = headLocalPos,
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
