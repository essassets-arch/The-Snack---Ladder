using System;
using UnityEngine;

namespace SnackAndLadder.Board
{
    /// <summary>
    /// Single-source-of-truth mathematical geometry for the 10x10 zigzag Snakes &amp; Ladders board.
    /// BoardCells, Ladders, Snakes, and PlayerTokens all read coordinates strictly from this class.
    /// </summary>
    public static class BoardGeometry
    {
        public const int DefaultColumns = 10;
        public const int DefaultRows = 10;
        public const float DefaultCellSize = 1.0f;
        public const float DefaultCellSpacing = 0.05f;
        public const float DefaultFramePadding = 0.42f;

        /// <summary>
        /// Converts 1-based square number (1..100) to 0-based (col, row) using classic zigzag numbering.
        /// Row 0: 1 (col 0) -> 10 (col 9).
        /// Row 1: 11 (col 9) -> 20 (col 0).
        /// ...
        /// Row 9: 91 (col 9) -> 100 (col 0, top-left).
        /// </summary>
        public static Vector2Int SquareToGrid(int square, int columns = DefaultColumns, int rows = DefaultRows)
        {
            int maxSquare = columns * rows;
            if (square < 1 || square > maxSquare)
            {
                throw new ArgumentOutOfRangeException(nameof(square), $"Square {square} must be in [1, {maxSquare}].");
            }

            int zeroBased = square - 1;
            int row = zeroBased / columns;
            int offsetInRow = zeroBased % columns;
            int col = (row % 2 == 0) ? offsetInRow : (columns - 1 - offsetInRow);
            return new Vector2Int(col, row);
        }

        /// <summary>
        /// Inverse mapping from 0-based (col, row) back to 1-based square number.
        /// </summary>
        public static int GridToSquare(int col, int row, int columns = DefaultColumns, int rows = DefaultRows)
        {
            if (col < 0 || col >= columns)
                throw new ArgumentOutOfRangeException(nameof(col));
            if (row < 0 || row >= rows)
                throw new ArgumentOutOfRangeException(nameof(row));

            int offsetInRow = (row % 2 == 0) ? col : (columns - 1 - col);
            return row * columns + offsetInRow + 1;
        }

        public static float GetPitch(float cellSize = DefaultCellSize, float cellSpacing = DefaultCellSpacing)
        {
            return cellSize + cellSpacing;
        }

        public static Vector2 GetGridDimensions(
            int columns = DefaultColumns,
            int rows = DefaultRows,
            float cellSize = DefaultCellSize,
            float cellSpacing = DefaultCellSpacing)
        {
            float width = columns * cellSize + (columns - 1) * cellSpacing;
            float height = rows * cellSize + (rows - 1) * cellSpacing;
            return new Vector2(width, height);
        }

        public static Vector2 GetOuterFrameDimensions(
            int columns = DefaultColumns,
            int rows = DefaultRows,
            float cellSize = DefaultCellSize,
            float cellSpacing = DefaultCellSpacing,
            float framePadding = DefaultFramePadding)
        {
            Vector2 inner = GetGridDimensions(columns, rows, cellSize, cellSpacing);
            return new Vector2(inner.x + framePadding * 2f, inner.y + framePadding * 2f);
        }

        /// <summary>
        /// Returns the centered local-space position of a square relative to the board center (0, 0).
        /// </summary>
        public static Vector3 GetCellLocalCenter(
            int square,
            int columns = DefaultColumns,
            int rows = DefaultRows,
            float cellSize = DefaultCellSize,
            float cellSpacing = DefaultCellSpacing)
        {
            Vector2Int grid = SquareToGrid(square, columns, rows);
            float pitch = GetPitch(cellSize, cellSpacing);
            float originX = -((columns - 1) * pitch) * 0.5f;
            float originY = -((rows - 1) * pitch) * 0.5f;
            return new Vector3(originX + grid.x * pitch, originY + grid.y * pitch, 0f);
        }

        /// <summary>
        /// Computes non-overlapping offset and scale for 1 to 4 tokens occupying the same square.
        /// </summary>
        public static void GetTokenSlotLayout(
            int slotIndex,
            int occupantCount,
            float cellSize,
            out Vector3 localOffset,
            out float scaleMultiplier)
        {
            occupantCount = Mathf.Clamp(occupantCount, 1, 4);
            slotIndex = Mathf.Clamp(slotIndex, 0, occupantCount - 1);

            switch (occupantCount)
            {
                case 1:
                    localOffset = Vector3.zero;
                    scaleMultiplier = 1.0f;
                    return;

                case 2:
                    float dx2 = cellSize * 0.22f;
                    float dy2 = cellSize * 0.05f;
                    localOffset = (slotIndex == 0)
                        ? new Vector3(-dx2, dy2, 0f)
                        : new Vector3(dx2, -dy2, 0f);
                    scaleMultiplier = 0.80f;
                    return;

                case 3:
                    float dx3 = cellSize * 0.22f;
                    float dy3 = cellSize * 0.19f;
                    if (slotIndex == 0) localOffset = new Vector3(-dx3, -dy3, 0f);
                    else if (slotIndex == 1) localOffset = new Vector3(dx3, -dy3, 0f);
                    else localOffset = new Vector3(0f, dy3, 0f);
                    scaleMultiplier = 0.72f;
                    return;

                default: // 4 occupants in clean 2x2 quadrants
                    float dx4 = cellSize * 0.22f;
                    float dy4 = cellSize * 0.20f;
                    switch (slotIndex)
                    {
                        case 0: localOffset = new Vector3(-dx4, dy4, 0f); break;
                        case 1: localOffset = new Vector3(dx4, dy4, 0f); break;
                        case 2: localOffset = new Vector3(-dx4, -dy4, 0f); break;
                        default: localOffset = new Vector3(dx4, -dy4, 0f); break;
                    }
                    scaleMultiplier = 0.68f;
                    return;
            }
        }

        /// <summary>
        /// Evaluates a lush, playful cartoon S-wave slither spline from a snake's head (t=0) to its tail (t=1).
        /// Short/medium snakes form a bold 2-bend S-curve; long snakes (dist >= 3.6) form a 3-bend slither.
        /// Guarantees exact endpoints: EvaluateSnakeCurve(head, tail, 0) == head and (1) == tail.
        /// </summary>
        public static Vector3 EvaluateSnakeCurve(
            Vector3 headPos,
            Vector3 tailPos,
            float t,
            float waveAmplitude = 0.50f,
            float curveDirection = 1f,
            float waveCycles = 0f)
        {
            if (t <= 0f) return headPos;
            if (t >= 1f) return tailPos;

            Vector3 delta = tailPos - headPos;
            float dist = delta.magnitude;
            if (dist < 0.0001f) return headPos;

            Vector3 spinePos = Vector3.Lerp(headPos, tailPos, t);
            Vector3 perp = new Vector3(-delta.y, delta.x, 0f) / dist;

            // Auto-pick expressive cartoon wave count: 2 full half-waves (classic S) for short/mid, 3 for long snakes
            float cycles = waveCycles > 0.1f ? waveCycles : (dist >= 3.6f ? 3.0f : 2.0f);

            // Clamp sin base >= 0 so IEEE-754 float precision near t=1 never feeds a tiny negative value to Mathf.Pow
            float sinArch = Mathf.Max(0f, Mathf.Sin(t * Mathf.PI));
            float envelope = Mathf.Pow(sinArch, 0.28f);
            float lateralOffset = Mathf.Sin(t * Mathf.PI * cycles) * envelope * waveAmplitude * curveDirection;

            return spinePos + perp * lateralOffset;
        }

        /// <summary>
        /// Evaluates tangent vector along the snake S-curve for smooth head/segment orientation.
        /// </summary>
        public static Vector3 EvaluateSnakeTangent(
            Vector3 headPos,
            Vector3 tailPos,
            float t,
            float waveAmplitude = 0.50f,
            float curveDirection = 1f,
            float waveCycles = 0f)
        {
            float eps = 0.01f;
            float t0 = Mathf.Clamp01(t - eps);
            float t1 = Mathf.Clamp01(t + eps);
            Vector3 a = EvaluateSnakeCurve(headPos, tailPos, t0, waveAmplitude, curveDirection, waveCycles);
            Vector3 b = EvaluateSnakeCurve(headPos, tailPos, t1, waveAmplitude, curveDirection, waveCycles);
            Vector3 dir = b - a;
            return dir.sqrMagnitude > 0.00001f ? dir.normalized : (tailPos - headPos).normalized;
        }
    }
}
