using System.Collections;
using TMPro;
using UnityEngine;
using SnackAndLadder.Core;

namespace SnackAndLadder.Board
{
    /// <summary>
    /// Individual reusable tile prefab representing one square (1..100) on the 10x10 board.
    /// </summary>
    public sealed class BoardCell : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer tileRenderer;
        [SerializeField] private SpriteRenderer borderRenderer;
        [SerializeField] private SpriteRenderer highlightRenderer;
        [SerializeField] private TextMeshPro numberText;
        [SerializeField] private TextMeshPro badgeText;

        public int SquareNumber { get; private set; }
        public Vector2Int GridPosition { get; private set; }
        public Color BaseColor { get; private set; }

        private Coroutine _pulseRoutine;

        public void Initialize(
            int squareNumber,
            Vector2Int gridPosition,
            Color tileColor,
            float cellSize,
            Sprite tileSprite,
            Sprite borderSprite,
            TMP_FontAsset fontAsset)
        {
            SquareNumber = squareNumber;
            GridPosition = gridPosition;
            BaseColor = tileColor;
            name = $"Cell_{squareNumber:D3}";

            EnsureVisualHierarchy(tileSprite, borderSprite, fontAsset);

            if (tileRenderer != null)
            {
                tileRenderer.color = tileColor;
                tileRenderer.transform.localScale = new Vector3(cellSize * 0.94f, cellSize * 0.94f, 1f);
            }

            if (borderRenderer != null)
            {
                borderRenderer.color = new Color(SnackPalette.WoodFrameDark.r, SnackPalette.WoodFrameDark.g, SnackPalette.WoodFrameDark.b, 0.25f);
                borderRenderer.transform.localScale = new Vector3(cellSize, cellSize, 1f);
            }

            if (highlightRenderer != null)
            {
                highlightRenderer.color = new Color(SnackPalette.GoldenYellow.r, SnackPalette.GoldenYellow.g, SnackPalette.GoldenYellow.b, 0f);
                highlightRenderer.transform.localScale = new Vector3(cellSize * 0.98f, cellSize * 0.98f, 1f);
            }

            if (numberText != null)
            {
                numberText.text = squareNumber.ToString();
                numberText.color = squareNumber == 100 ? SnackPalette.CoralRedDark : SnackPalette.InkBrown;
                numberText.fontSize = squareNumber == 100 ? 3.1f : 2.85f;
                numberText.transform.localPosition = new Vector3(-cellSize * 0.27f, cellSize * 0.28f, -0.05f);
            }

            if (badgeText != null)
            {
                if (squareNumber == 1)
                {
                    badgeText.gameObject.SetActive(true);
                    badgeText.text = "START";
                    badgeText.color = SnackPalette.BrightGreenDark;
                }
                else if (squareNumber == 100)
                {
                    badgeText.gameObject.SetActive(true);
                    badgeText.text = "WIN!";
                    badgeText.color = SnackPalette.CoralRedDark;
                }
                else
                {
                    badgeText.gameObject.SetActive(false);
                }
                badgeText.transform.localPosition = new Vector3(0f, -cellSize * 0.27f, -0.05f);
            }
        }

        public void SetLinkBadge(LinkType type, int targetSquare)
        {
            if (badgeText == null || SquareNumber == 1 || SquareNumber == 100) return;

            if (type == LinkType.Ladder)
            {
                badgeText.gameObject.SetActive(true);
                badgeText.text = $"^{targetSquare}";
                badgeText.color = SnackPalette.BrightGreenDark;
            }
            else if (type == LinkType.Snake)
            {
                badgeText.gameObject.SetActive(true);
                badgeText.text = $"v{targetSquare}";
                badgeText.color = SnackPalette.CoralRedDark;
            }
        }

        public void PulseHighlight(Color pulseColor, float duration = 0.45f)
        {
            if (highlightRenderer == null || !gameObject.activeInHierarchy) return;
            if (_pulseRoutine != null) StopCoroutine(_pulseRoutine);
            _pulseRoutine = StartCoroutine(PulseRoutine(pulseColor, duration));
        }

        private IEnumerator PulseRoutine(Color pulseColor, float duration)
        {
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, duration));
                float alpha = Mathf.Sin(t * Mathf.PI) * 0.55f;
                highlightRenderer.color = new Color(pulseColor.r, pulseColor.g, pulseColor.b, alpha);
                yield return null;
            }
            highlightRenderer.color = new Color(pulseColor.r, pulseColor.g, pulseColor.b, 0f);
            _pulseRoutine = null;
        }

        private void EnsureVisualHierarchy(Sprite tileSprite, Sprite borderSprite, TMP_FontAsset fontAsset)
        {
            if (borderRenderer == null)
            {
                var borderGo = new GameObject("TileShadow");
                borderGo.transform.SetParent(transform, false);
                borderGo.transform.localPosition = new Vector3(0.02f, -0.03f, 0.02f);
                borderRenderer = borderGo.AddComponent<SpriteRenderer>();
                borderRenderer.sortingOrder = 1;
            }
            if (borderSprite != null) borderRenderer.sprite = borderSprite;

            if (tileRenderer == null)
            {
                var tileGo = new GameObject("TileFace");
                tileGo.transform.SetParent(transform, false);
                tileRenderer = tileGo.AddComponent<SpriteRenderer>();
                tileRenderer.sortingOrder = 2;
            }
            if (tileSprite != null) tileRenderer.sprite = tileSprite;

            if (highlightRenderer == null)
            {
                var hiGo = new GameObject("TileHighlight");
                hiGo.transform.SetParent(transform, false);
                highlightRenderer = hiGo.AddComponent<SpriteRenderer>();
                highlightRenderer.sortingOrder = 3;
            }
            if (tileSprite != null) highlightRenderer.sprite = tileSprite;

            if (numberText == null)
            {
                var numGo = new GameObject("NumberLabel");
                numGo.transform.SetParent(transform, false);
                numberText = numGo.AddComponent<TextMeshPro>();
                numberText.alignment = TextAlignmentOptions.TopLeft;
                numberText.fontStyle = FontStyles.Bold;
                numberText.textWrappingMode = TextWrappingModes.NoWrap;
                numberText.sortingOrder = 5;
                var rt = numberText.rectTransform;
                rt.sizeDelta = new Vector2(0.85f, 0.45f);
                rt.pivot = new Vector2(0.15f, 0.85f);
            }
            if (fontAsset != null) numberText.font = fontAsset;

            if (badgeText == null)
            {
                var badgeGo = new GameObject("BadgeLabel");
                badgeGo.transform.SetParent(transform, false);
                badgeText = badgeGo.AddComponent<TextMeshPro>();
                badgeText.alignment = TextAlignmentOptions.Center;
                badgeText.fontStyle = FontStyles.Bold;
                badgeText.fontSize = 1.85f;
                badgeText.textWrappingMode = TextWrappingModes.NoWrap;
                badgeText.sortingOrder = 5;
                badgeText.rectTransform.sizeDelta = new Vector2(0.9f, 0.3f);
            }
            if (fontAsset != null) badgeText.font = fontAsset;
        }
    }
}
