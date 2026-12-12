using System.Collections.Generic;
using UnityEngine;
using SnackAndLadder.Core;

namespace SnackAndLadder.Board
{
    /// <summary>
    /// Dynamically builds crisp 2.5D modular wooden/colorful ladders aligned strictly
    /// to BoardManager cell centers, with soft drop shadows and climb highlight shimmer.
    /// </summary>
    public sealed class LadderManager : MonoBehaviour
    {
        [SerializeField] private Sprite ladderSprite;
        [SerializeField] private float railSpacing = 0.36f;
        [SerializeField] private float railThickness = 0.11f;
        [SerializeField] private float rungSpacing = 0.44f;

        private readonly List<Transform> _ladderRoots = new List<Transform>();

        public int LadderCount => _ladderRoots.Count;

        public void SetLadderSprite(Sprite sprite) => ladderSprite = sprite;

        public void BuildLadders(BoardManager board, IReadOnlyList<BoardLinkData> ladders)
        {
            ClearLadders();
            if (board == null || ladders == null) return;

            Sprite barSprite = RuntimeSpriteFactory.CreateCapsuleSprite();
            for (int i = 0; i < ladders.Count; i++)
            {
                BoardLinkData data = ladders[i];
                Vector3 startPos = board.GetCellWorldCenter(data.StartSquare);
                Vector3 endPos = board.GetCellWorldCenter(data.EndSquare);
                CreateLadderVisual(i, data, startPos, endPos, barSprite);
            }
        }

        private void CreateLadderVisual(int index, BoardLinkData data, Vector3 startPos, Vector3 endPos, Sprite barSprite)
        {
            Vector3 delta = endPos - startPos;
            float length = delta.magnitude;
            float angleDeg = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg - 90f;

            var root = new GameObject($"Ladder_{index + 1}_{data.StartSquare}_to_{data.EndSquare}");
            root.transform.SetParent(transform, false);
            root.transform.position = (startPos + endPos) * 0.5f + new Vector3(0f, 0f, -0.08f);
            root.transform.rotation = Quaternion.Euler(0f, 0f, angleDeg);
            _ladderRoots.Add(root.transform);

            if (ladderSprite != null)
            {
                Vector2 spriteSize = ladderSprite.bounds.size;
                float ladderWidth = 0.56f;
                float sx = ladderWidth / Mathf.Max(0.01f, spriteSize.x);
                float sy = (length + 0.18f) / Mathf.Max(0.01f, spriteSize.y);

                // Soft grounded shadow behind painted 2.5D wooden ladder
                var shadowGo = new GameObject("LadderShadow");
                shadowGo.transform.SetParent(root.transform, false);
                shadowGo.transform.localPosition = new Vector3(0.09f, -0.09f, 0.04f);
                shadowGo.transform.localScale = new Vector3(sx * 1.03f, sy * 1.01f, 1f);
                var shadowSr = shadowGo.AddComponent<SpriteRenderer>();
                shadowSr.sprite = ladderSprite;
                shadowSr.color = new Color(0.18f, 0.08f, 0.03f, 0.30f);
                shadowSr.sortingOrder = 8;

                // Painted 2.5D wooden ladder art with gentle warm tint variety
                var artGo = new GameObject("LadderArt");
                artGo.transform.SetParent(root.transform, false);
                artGo.transform.localPosition = Vector3.zero;
                artGo.transform.localScale = new Vector3(sx, sy, 1f);
                var artSr = artGo.AddComponent<SpriteRenderer>();
                artSr.sprite = ladderSprite;
                artSr.color = Color.Lerp(Color.white, data.TintColor.a > 0.01f ? data.TintColor : Color.white, 0.16f);
                artSr.sortingOrder = 12;
                return;
            }

            Color railColor = data.TintColor.a > 0.01f ? data.TintColor : SnackPalette.WoodFrameLight;
            Color rungColor = Color.Lerp(railColor, SnackPalette.GoldenYellow, 0.35f);
            Color outlineColor = SnackPalette.WoodFrameDark;

            float halfRail = railSpacing * 0.5f;
            float railLength = length + 0.16f;

            // Grounded 2.5D shadow behind ladder
            CreatePart(root.transform, "LeftShadow", barSprite, SnackPalette.SoftShadow,
                new Vector3(-halfRail + 0.08f, -0.08f, 0.04f), new Vector3(railThickness * 1.15f, railLength / 4f, 1f), 7);
            CreatePart(root.transform, "RightShadow", barSprite, SnackPalette.SoftShadow,
                new Vector3(halfRail + 0.08f, -0.08f, 0.04f), new Vector3(railThickness * 1.15f, railLength / 4f, 1f), 7);

            // Rungs first (between the side rails)
            int rungCount = Mathf.Max(3, Mathf.RoundToInt(length / rungSpacing));
            for (int r = 1; r <= rungCount; r++)
            {
                float t = (float)r / (rungCount + 1);
                float y = Mathf.Lerp(-length * 0.45f, length * 0.45f, t);

                var rungShadow = CreatePart(root.transform, $"RungShadow_{r}", barSprite, SnackPalette.SoftShadow,
                    new Vector3(0.06f, y - 0.06f, 0.03f), new Vector3(railThickness * 0.85f, railSpacing / 4f, 1f), 8);
                rungShadow.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

                var rungOutline = CreatePart(root.transform, $"RungOutline_{r}", barSprite, outlineColor,
                    new Vector3(0f, y, 0.02f), new Vector3(railThickness * 0.92f, (railSpacing + 0.04f) / 4f, 1f), 9);
                rungOutline.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);

                var rung = CreatePart(root.transform, $"Rung_{r}", barSprite, rungColor,
                    new Vector3(0f, y, 0.01f), new Vector3(railThickness * 0.72f, railSpacing / 4f, 1f), 10);
                rung.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            }

            CreatePart(root.transform, "LeftRailOutline", barSprite, outlineColor,
                new Vector3(-halfRail, 0f, 0.01f), new Vector3(railThickness * 1.28f, (railLength + 0.05f) / 4f, 1f), 11);
            CreatePart(root.transform, "RightRailOutline", barSprite, outlineColor,
                new Vector3(halfRail, 0f, 0.01f), new Vector3(railThickness * 1.28f, (railLength + 0.05f) / 4f, 1f), 11);

            CreatePart(root.transform, "LeftRail", barSprite, railColor,
                new Vector3(-halfRail, 0f, 0f), new Vector3(railThickness, railLength / 4f, 1f), 12);
            CreatePart(root.transform, "RightRail", barSprite, railColor,
                new Vector3(halfRail, 0f, 0f), new Vector3(railThickness, railLength / 4f, 1f), 12);
        }

        private static GameObject CreatePart(Transform parent, string name, Sprite sprite, Color color, Vector3 localPos, Vector3 localScale, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = color;
            sr.sortingOrder = sortingOrder;
            return go;
        }

        private void ClearLadders()
        {
            _ladderRoots.Clear();
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
        }
    }
}
