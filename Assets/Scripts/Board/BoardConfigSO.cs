using System;
using System.Collections.Generic;
using UnityEngine;
using SnackAndLadder.Core;

namespace SnackAndLadder.Board
{
    [Serializable]
    public struct BoardLinkData
    {
        [Range(2, 99)] public int StartSquare;
        [Range(1, 99)] public int EndSquare;
        public LinkType Type;
        public Color TintColor;

        public BoardLinkData(int startSquare, int endSquare, LinkType type, Color tintColor)
        {
            StartSquare = startSquare;
            EndSquare = endSquare;
            Type = type;
            TintColor = tintColor;
        }
    }

    /// <summary>
    /// Pure runtime data snapshot of board links so EditMode tests and ServerMatchAuthority
    /// can evaluate rules without requiring a ScriptableObject reference.
    /// </summary>
    [Serializable]
    public sealed class BoardConfigData
    {
        public int Rows = 10;
        public int Columns = 10;
        public int TotalSquares => Rows * Columns;
        public List<BoardLinkData> Ladders = new List<BoardLinkData>();
        public List<BoardLinkData> Snakes = new List<BoardLinkData>();

        public static BoardConfigData CreateClassicDefault()
        {
            var data = new BoardConfigData
            {
                Rows = 10,
                Columns = 10
            };

            // 9 balanced ladders across all 4 quadrants (preserving all 5 classic Section 5 ladders + 4 new ladders)
            data.Ladders.Add(new BoardLinkData(4, 18, LinkType.Ladder, SnackPalette.WoodFrameLight));
            data.Ladders.Add(new BoardLinkData(9, 31, LinkType.Ladder, SnackPalette.GoldenYellow));
            data.Ladders.Add(new BoardLinkData(21, 42, LinkType.Ladder, SnackPalette.WarmOrange));
            data.Ladders.Add(new BoardLinkData(25, 57, LinkType.Ladder, SnackPalette.GoldenYellow));
            data.Ladders.Add(new BoardLinkData(38, 59, LinkType.Ladder, SnackPalette.WoodFrameLight));
            data.Ladders.Add(new BoardLinkData(51, 72, LinkType.Ladder, SnackPalette.WarmOrange));
            data.Ladders.Add(new BoardLinkData(64, 85, LinkType.Ladder, SnackPalette.WoodFrameLight));
            data.Ladders.Add(new BoardLinkData(71, 91, LinkType.Ladder, SnackPalette.GoldenYellow));
            data.Ladders.Add(new BoardLinkData(80, 99, LinkType.Ladder, SnackPalette.WarmOrange));

            // 9 color-separated snakes across all 4 quadrants (preserving all 5 classic Section 5 snakes + 4 new snakes)
            // Ordered so no two adjacent snakes on the board share the same head/body color (index % 5)
            data.Snakes.Add(new BoardLinkData(17, 7, LinkType.Snake, SnackPalette.SnakePrimaryColors[0]));  // Emerald (bottom-center)
            data.Snakes.Add(new BoardLinkData(54, 34, LinkType.Snake, SnackPalette.SnakePrimaryColors[1])); // Purple (mid-right)
            data.Snakes.Add(new BoardLinkData(62, 19, LinkType.Snake, SnackPalette.SnakePrimaryColors[2])); // Coral (long left)
            data.Snakes.Add(new BoardLinkData(87, 49, LinkType.Snake, SnackPalette.SnakePrimaryColors[3])); // Teal (upper-right diagonal)
            data.Snakes.Add(new BoardLinkData(95, 75, LinkType.Snake, SnackPalette.SnakePrimaryColors[4])); // Orange (top-center)
            data.Snakes.Add(new BoardLinkData(98, 78, LinkType.Snake, SnackPalette.SnakePrimaryColors[0])); // Emerald (top-left near finish)
            data.Snakes.Add(new BoardLinkData(93, 73, LinkType.Snake, SnackPalette.SnakePrimaryColors[1])); // Purple (top-right)
            data.Snakes.Add(new BoardLinkData(33, 14, LinkType.Snake, SnackPalette.SnakePrimaryColors[2])); // Coral (bottom-right)
            data.Snakes.Add(new BoardLinkData(46, 26, LinkType.Snake, SnackPalette.SnakePrimaryColors[3])); // Teal (lower-center)

            return data;
        }

        public bool TryGetLinkAt(int square, out BoardLinkData link, out int linkIndex)
        {
            for (int i = 0; i < Ladders.Count; i++)
            {
                if (Ladders[i].StartSquare == square)
                {
                    link = Ladders[i];
                    linkIndex = i;
                    return true;
                }
            }

            for (int i = 0; i < Snakes.Count; i++)
            {
                if (Snakes[i].StartSquare == square)
                {
                    link = Snakes[i];
                    linkIndex = i;
                    return true;
                }
            }

            link = default;
            linkIndex = -1;
            return false;
        }
    }

    [CreateAssetMenu(fileName = "DefaultBoardConfig", menuName = "Snack & Ladder/Board Config")]
    public sealed class BoardConfigSO : ScriptableObject
    {
        [Header("Grid Dimensions")]
        [Min(2)] public int Rows = 10;
        [Min(2)] public int Columns = 10;
        public float CellSize = 1.0f;
        public float CellSpacing = 0.05f;
        public float FramePadding = 0.42f;

        [Header("Alternating Warm Tile Palette")]
        public Color EvenTileColor = new Color(1.0f, 0.973f, 0.906f, 1f);    // Cream #FFF8E7
        public Color OddTileColor = new Color(1.0f, 0.910f, 0.745f, 1f);     // Warm Cream #FFE8BE
        public Color AccentRowTileColor = new Color(1.0f, 0.839f, 0.600f, 1f); // Soft Peach #FFD699
        public Color StartTileColor = new Color(0.788f, 0.969f, 0.831f, 1f); // Mint Start
        public Color FinishTileColor = new Color(1.0f, 0.886f, 0.478f, 1f);  // Golden Finish

        [Header("Ladders & Snakes (Configurable — Never Hardcoded)")]
        public List<BoardLinkData> Ladders = new List<BoardLinkData>();
        public List<BoardLinkData> Snakes = new List<BoardLinkData>();

        public int TotalSquares => Rows * Columns;

        public void PopulateClassicDefaults()
        {
            BoardConfigData defaults = BoardConfigData.CreateClassicDefault();
            Rows = defaults.Rows;
            Columns = defaults.Columns;
            CellSize = 1.0f;
            CellSpacing = 0.05f;
            FramePadding = 0.42f;
            EvenTileColor = SnackPalette.CreamLight;
            OddTileColor = SnackPalette.CreamWarm;
            AccentRowTileColor = SnackPalette.PeachTile;
            StartTileColor = SnackPalette.StartTile;
            FinishTileColor = SnackPalette.FinishTile;
            Ladders = new List<BoardLinkData>(defaults.Ladders);
            Snakes = new List<BoardLinkData>(defaults.Snakes);
        }

        public BoardConfigData ToRuntimeData()
        {
            if ((Ladders == null || Ladders.Count == 0) && (Snakes == null || Snakes.Count == 0))
            {
                return BoardConfigData.CreateClassicDefault();
            }

            return new BoardConfigData
            {
                Rows = Rows,
                Columns = Columns,
                Ladders = new List<BoardLinkData>(Ladders),
                Snakes = new List<BoardLinkData>(Snakes)
            };
        }

        public Color GetTileColor(int square, int row, int col)
        {
            if (square == 1) return StartTileColor;
            if (square == TotalSquares) return FinishTileColor;

            // Gentle warm 3-tone rhythm for unmistakable readability without harsh checkerboard glare
            int pattern = (row + col) % 2;
            if (pattern == 0)
            {
                return EvenTileColor;
            }
            return (row % 2 == 0) ? OddTileColor : AccentRowTileColor;
        }
    }
}
