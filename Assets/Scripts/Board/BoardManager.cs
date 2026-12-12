using System.Collections.Generic;
using TMPro;
using UnityEngine;
using SnackAndLadder.Core;

namespace SnackAndLadder.Board
{
    /// <summary>
    /// Dynamically builds and manages the 10x10 Snakes &amp; Ladders board from 100 individual BoardCell
    /// components using BoardConfigSO and BoardGeometry (never a static board image).
    /// </summary>
    public sealed class BoardManager : MonoBehaviour
    {
        [Header("Configuration")]
        [SerializeField] private BoardConfigSO boardConfig;
        [SerializeField] private BoardCell cellPrefab;
        [SerializeField] private TMP_FontAsset numberFont;

        [Header("Visual Containers")]
        [SerializeField] private Transform cellsContainer;
        [SerializeField] private Transform frameContainer;
        [SerializeField] private Sprite roundedTileSprite;
        [SerializeField] private Sprite roundedFrameSprite;

        [Header("Link Managers")]
        [SerializeField] private LadderManager ladderManager;
        [SerializeField] private SnakeManager snakeManager;

        private readonly Dictionary<int, BoardCell> _cells = new Dictionary<int, BoardCell>(100);
        private BoardConfigData _runtimeConfig;
        private Sprite _fallbackRoundedSprite;

        public BoardConfigSO ConfigAsset => boardConfig;
        public BoardConfigData RuntimeConfig => _runtimeConfig;
        public int CellCount => _cells.Count;
        public float CellSize => boardConfig != null ? boardConfig.CellSize : BoardGeometry.DefaultCellSize;
        public float CellSpacing => boardConfig != null ? boardConfig.CellSpacing : BoardGeometry.DefaultCellSpacing;
        public float FramePadding => boardConfig != null ? boardConfig.FramePadding : BoardGeometry.DefaultFramePadding;

        public void SetReferences(
            BoardConfigSO config,
            BoardCell prefab,
            LadderManager ladders,
            SnakeManager snakes,
            Sprite tileSprite,
            Sprite frameSprite,
            TMP_FontAsset font)
        {
            boardConfig = config;
            cellPrefab = prefab;
            ladderManager = ladders;
            snakeManager = snakes;
            roundedTileSprite = tileSprite;
            roundedFrameSprite = frameSprite;
            numberFont = font;
        }

        public void BuildBoard()
        {
            if (boardConfig == null)
            {
                boardConfig = Resources.Load<BoardConfigSO>("DefaultBoardConfig");
                if (boardConfig == null)
                {
                    boardConfig = ScriptableObject.CreateInstance<BoardConfigSO>();
                    boardConfig.PopulateClassicDefaults();
                }
            }

            _runtimeConfig = boardConfig.ToRuntimeData();
            EnsureContainers();
            ClearExistingBoard();

            Sprite tileSprite = roundedTileSprite != null ? roundedTileSprite : GetOrCreateRoundedSprite();
            Sprite frameSprite = roundedFrameSprite != null ? roundedFrameSprite : tileSprite;
            TMP_FontAsset font = numberFont != null
                ? numberFont
                : (TMP_Settings.instance != null && TMP_Settings.defaultFontAsset != null
                    ? TMP_Settings.defaultFontAsset
                    : Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF"));

            BuildWoodenBoardFrame(frameSprite);

            int total = _runtimeConfig.TotalSquares;
            for (int square = 1; square <= total; square++)
            {
                Vector2Int grid = BoardGeometry.SquareToGrid(square, _runtimeConfig.Columns, _runtimeConfig.Rows);
                Vector3 localPos = BoardGeometry.GetCellLocalCenter(
                    square, _runtimeConfig.Columns, _runtimeConfig.Rows, CellSize, CellSpacing);

                BoardCell cell;
                if (cellPrefab != null)
                {
                    cell = Instantiate(cellPrefab, cellsContainer);
                }
                else
                {
                    var go = new GameObject($"Cell_{square:D3}");
                    go.transform.SetParent(cellsContainer, false);
                    cell = go.AddComponent<BoardCell>();
                }

                cell.transform.localPosition = localPos;
                Color tileColor = boardConfig.GetTileColor(square, grid.y, grid.x);
                cell.Initialize(square, grid, tileColor, CellSize, tileSprite, tileSprite, font);
                _cells[square] = cell;
            }

            // Stamp subtle start/target indicators onto cells that launch ladders/snakes
            foreach (var ladder in _runtimeConfig.Ladders)
            {
                if (_cells.TryGetValue(ladder.StartSquare, out BoardCell cell))
                {
                    cell.SetLinkBadge(LinkType.Ladder, ladder.EndSquare);
                }
            }
            foreach (var snake in _runtimeConfig.Snakes)
            {
                if (_cells.TryGetValue(snake.StartSquare, out BoardCell cell))
                {
                    cell.SetLinkBadge(LinkType.Snake, snake.EndSquare);
                }
            }

            if (ladderManager != null)
            {
                ladderManager.BuildLadders(this, _runtimeConfig.Ladders);
            }

            if (snakeManager != null)
            {
                snakeManager.BuildSnakes(this, _runtimeConfig.Snakes);
            }
        }

        public Vector3 GetCellWorldCenter(int square)
        {
            if (_cells.TryGetValue(square, out BoardCell cell) && cell != null)
            {
                return cell.transform.position;
            }

            Vector3 local = BoardGeometry.GetCellLocalCenter(
                square,
                _runtimeConfig != null ? _runtimeConfig.Columns : BoardGeometry.DefaultColumns,
                _runtimeConfig != null ? _runtimeConfig.Rows : BoardGeometry.DefaultRows,
                CellSize,
                CellSpacing);
            return transform.TransformPoint(local);
        }

        public Vector3 GetTokenSlotWorldPosition(int square, int slotIndex, int occupantCount, out float scaleMultiplier)
        {
            Vector3 center = GetCellWorldCenter(square);
            BoardGeometry.GetTokenSlotLayout(slotIndex, occupantCount, CellSize, out Vector3 offset, out scaleMultiplier);
            return new Vector3(center.x + offset.x, center.y + offset.y, -0.35f - slotIndex * 0.02f);
        }

        public bool TryGetCell(int square, out BoardCell cell) => _cells.TryGetValue(square, out cell);

        public void HighlightCell(int square, Color color, float duration = 0.45f)
        {
            if (_cells.TryGetValue(square, out BoardCell cell) && cell != null)
            {
                cell.PulseHighlight(color, duration);
            }
        }

        public Vector2 GetOuterBoardWorldSize()
        {
            int cols = _runtimeConfig != null ? _runtimeConfig.Columns : BoardGeometry.DefaultColumns;
            int rows = _runtimeConfig != null ? _runtimeConfig.Rows : BoardGeometry.DefaultRows;
            return BoardGeometry.GetOuterFrameDimensions(cols, rows, CellSize, CellSpacing, FramePadding);
        }

        private void BuildWoodenBoardFrame(Sprite sprite)
        {
            Sprite frameSprite = RuntimeSpriteFactory.CreateHighResFrameSprite();
            Vector2 outer = GetOuterBoardWorldSize();
            Vector2 inner = BoardGeometry.GetGridDimensions(
                _runtimeConfig.Columns, _runtimeConfig.Rows, CellSize, CellSpacing);

            // Soft 2.5D tabletop drop shadow
            CreateFrameLayer("BoardDropShadow", frameSprite, SnackPalette.SoftShadow,
                new Vector3(0.18f, -0.24f, 0.30f), new Vector3(outer.x + 0.32f, outer.y + 0.32f, 1f), -4);

            // Deep wood outer bevel
            CreateFrameLayer("BoardFrameDark", frameSprite, SnackPalette.WoodFrameDark,
                new Vector3(0f, -0.07f, 0.25f), new Vector3(outer.x + 0.14f, outer.y + 0.14f, 1f), -3);

            // Warm honey-wood main frame
            CreateFrameLayer("BoardFrameWood", frameSprite, SnackPalette.WoodFrame,
                new Vector3(0f, 0f, 0.20f), new Vector3(outer.x, outer.y, 1f), -2);

            // Creamy inner groove backing behind the 100 tiles
            CreateFrameLayer("BoardInnerGroove", frameSprite, SnackPalette.WoodFrameLight,
                new Vector3(0f, 0f, 0.15f), new Vector3(inner.x + 0.18f, inner.y + 0.18f, 1f), -1);
        }

        private void CreateFrameLayer(string layerName, Sprite sprite, Color color, Vector3 pos, Vector3 scale, int sortingOrder)
        {
            var go = new GameObject(layerName);
            go.transform.SetParent(frameContainer, false);
            go.transform.localPosition = pos;
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.drawMode = SpriteDrawMode.Sliced;
            sr.size = new Vector2(scale.x, scale.y);
            sr.color = color;
            sr.sortingOrder = sortingOrder;
        }

        private void EnsureContainers()
        {
            if (frameContainer == null)
            {
                var go = new GameObject("BoardFrame");
                go.transform.SetParent(transform, false);
                frameContainer = go.transform;
            }
            if (cellsContainer == null)
            {
                var go = new GameObject("BoardCells");
                go.transform.SetParent(transform, false);
                cellsContainer = go.transform;
            }
        }

        private void ClearExistingBoard()
        {
            _cells.Clear();
            ClearChildren(cellsContainer);
            ClearChildren(frameContainer);
        }

        private static void ClearChildren(Transform container)
        {
            if (container == null) return;
            for (int i = container.childCount - 1; i >= 0; i--)
            {
                Transform child = container.GetChild(i);
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
        }

        public Sprite GetOrCreateRoundedSprite()
        {
            if (_fallbackRoundedSprite != null) return _fallbackRoundedSprite;
            _fallbackRoundedSprite = RuntimeSpriteFactory.CreateRoundedSquareSprite(128, 22);
            return _fallbackRoundedSprite;
        }
    }

    /// <summary>
    /// Shared crisp 2D sprite generators for rounded tiles, soft shadows, and wooden rungs
    /// so boards and tokens never fall back to raw sharp rectangles.
    /// </summary>
    public static class RuntimeSpriteFactory
    {
        private static Sprite _roundedSquare;
        private static Sprite _highResFrame;
        private static Sprite _softCircle;
        private static Sprite _ringCircle;
        private static Sprite _capsuleBar;

        public static Sprite CreateHighResFrameSprite()
        {
            if (_highResFrame != null) return _highResFrame;
            const int size = 256;
            const int radius = 44;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - (size - 1) * 0.5f) - (size * 0.5f - radius));
                    float dy = Mathf.Max(0f, Mathf.Abs(y - (size - 1) * 0.5f) - (size * 0.5f - radius));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((radius - dist) * 1.6f);
                    float ny = (float)y / size;
                    float shade = Mathf.Lerp(0.95f, 1.03f, ny);
                    tex.SetPixel(x, y, new Color(shade, shade, shade, alpha));
                }
            }
            tex.Apply();
            _highResFrame = Sprite.Create(
                tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(radius + 4, radius + 4, radius + 4, radius + 4));
            return _highResFrame;
        }

        public static Sprite CreateRoundedSquareSprite(int size = 128, int radius = 22)
        {
            if (_roundedSquare != null) return _roundedSquare;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float r = radius;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0f, Mathf.Abs(x - (size - 1) * 0.5f) - (size * 0.5f - r));
                    float dy = Mathf.Max(0f, Mathf.Abs(y - (size - 1) * 0.5f) - (size * 0.5f - r));
                    float dist = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((r - dist) * 1.4f);

                    // Subtle top highlight & bottom bevel for 2.5D vinyl polish
                    float ny = (float)y / size;
                    float shade = Mathf.Lerp(0.93f, 1.03f, ny);
                    tex.SetPixel(x, y, new Color(shade, shade, shade, alpha));
                }
            }
            tex.Apply();
            _roundedSquare = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return _roundedSquare;
        }

        public static Sprite CreateSoftCircleSprite(int size = 128, float softness = 0.08f)
        {
            if (_softCircle != null) return _softCircle;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                    float alpha = Mathf.Clamp01((1f - d) / Mathf.Max(0.01f, softness));
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }
            tex.Apply();
            _softCircle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return _softCircle;
        }

        public static Sprite CreateRingSprite(int size = 128, float innerRatio = 0.78f)
        {
            if (_ringCircle != null) return _ringCircle;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x, y), new Vector2(half, half)) / half;
                    float outerAlpha = Mathf.Clamp01((1f - d) * 18f);
                    float innerAlpha = Mathf.Clamp01((d - innerRatio) * 18f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, outerAlpha * innerAlpha));
                }
            }
            tex.Apply();
            _ringCircle = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            return _ringCircle;
        }

        public static Sprite CreateCapsuleSprite(int width = 32, int height = 128)
        {
            if (_capsuleBar != null) return _capsuleBar;
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            float rx = width * 0.5f;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float dx = (x + 0.5f) - rx;
                    float cy = Mathf.Clamp(y + 0.5f, rx, height - rx);
                    float dy = (y + 0.5f) - cy;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float alpha = Mathf.Clamp01((rx - d) * 1.5f);
                    // Cylindrical highlight across width for 2.5D wooden look
                    float nx = (float)x / width;
                    float shade = 0.82f + 0.25f * Mathf.Sin(nx * Mathf.PI);
                    tex.SetPixel(x, y, new Color(shade, shade, shade, alpha));
                }
            }
            tex.Apply();
            _capsuleBar = Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), width);
            return _capsuleBar;
        }
    }
}
