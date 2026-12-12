using UnityEngine;

namespace SnackAndLadder.Core
{
    /// <summary>
    /// Single source of truth for THE SNACK &amp; LADDER 2.5D vinyl-cartoon color palette.
    /// Every UI panel, tile, button, highlight, and particle traces to these tokens.
    /// </summary>
    public static class SnackPalette
    {
        // Brand display title single source of truth
        public const string GameDisplayName = "The Snack & Ladder Multiplayer";
        public const string GameTitleUpper = "THE SNACK & LADDER MULTIPLAYER";
        public const string GameTitleTwoLine = "THE SNACK & LADDER\nMULTIPLAYER";

        // Primary & accent brand colors
        public static readonly Color WarmOrange = Hex("#FF8A2B");
        public static readonly Color WarmOrangeDark = Hex("#D96212");
        public static readonly Color GoldenYellow = Hex("#FFBE2E");
        public static readonly Color GoldenYellowDark = Hex("#D89310");
        public static readonly Color BrightGreen = Hex("#32C766");
        public static readonly Color BrightGreenDark = Hex("#1D9B4A");
        public static readonly Color SkyBlue = Hex("#38B6FF");
        public static readonly Color SkyBlueDark = Hex("#1684CC");
        public static readonly Color CoralRed = Hex("#FF5E57");
        public static readonly Color CoralRedDark = Hex("#D43933");

        // Board & warm tabletop surfaces
        public static readonly Color CreamLight = Hex("#FFF8E7");
        public static readonly Color CreamWarm = Hex("#FFE8BE");
        public static readonly Color PeachTile = Hex("#FFD699");
        public static readonly Color MintTile = Hex("#DFF7E3");
        public static readonly Color SkyTile = Hex("#DCF2FF");
        public static readonly Color StartTile = Hex("#C9F7D4");
        public static readonly Color FinishTile = Hex("#FFE27A");

        // Wood frame & deep comic-ink contrast tones
        public static readonly Color WoodFrame = Hex("#9B5A2E");
        public static readonly Color WoodFrameLight = Hex("#C57B43");
        public static readonly Color WoodFrameDark = Hex("#633517");
        public static readonly Color InkBrown = Hex("#3A1F0D");
        public static readonly Color InkBrownMuted = Hex("#7A5236");
        public static readonly Color OverlayScrim = new Color(0.18f, 0.09f, 0.04f, 0.72f);
        public static readonly Color SoftShadow = new Color(0.22f, 0.11f, 0.04f, 0.28f);
        public static readonly Color PureWhite = Color.white;

        // Distinct playful cartoon snake palettes (5 snakes matched seamlessly to SnakeHead_*.png pigments)
        public static readonly Color[] SnakePrimaryColors =
        {
            Hex("#4FB148"), // Emerald friendly snake
            Hex("#AA66D1"), // Berry lavender snake
            Hex("#EB6D5E"), // Coral strawberry snake
            Hex("#41BFA9"), // Mint-teal snake
            Hex("#F4952B"), // Tangerine candy snake
        };

        public static readonly Color[] SnakeBellyColors =
        {
            Hex("#C9E572"),
            Hex("#DFB8F2"),
            Hex("#F4C09F"),
            Hex("#A8E8DB"),
            Hex("#F7D188"),
        };

        public static Color Hex(string hex)
        {
            if (ColorUtility.TryParseHtmlString(hex, out Color c))
            {
                return c;
            }
            return Color.magenta;
        }
    }
}
