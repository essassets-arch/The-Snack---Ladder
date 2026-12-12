using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Players;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Individual player card displayed on the left gameplay rail showing character portrait,
    /// player name, current square, active turn glow highlight, and online connection status.
    /// </summary>
    public sealed class PlayerCardView : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Image cardBackground;
        [SerializeField] private UnityEngine.UI.Image highlightBorder;
        [SerializeField] private UnityEngine.UI.Image avatarImage;
        [SerializeField] private UnityEngine.UI.Image connectionDot;
        [SerializeField] private TextMeshProUGUI nameLabel;
        [SerializeField] private TextMeshProUGUI squareLabel;
        [SerializeField] private TextMeshProUGUI statusLabel;

        private Color _characterColor = SnackPalette.WarmOrange;
        private bool _isActiveTurn;

        public int PlayerIndex { get; private set; }

        public void BindReferences(
            UnityEngine.UI.Image bg,
            UnityEngine.UI.Image border,
            UnityEngine.UI.Image avatar,
            UnityEngine.UI.Image connDot,
            TextMeshProUGUI nameText,
            TextMeshProUGUI squareText,
            TextMeshProUGUI statusText)
        {
            cardBackground = bg;
            highlightBorder = border;
            avatarImage = avatar;
            connectionDot = connDot;
            nameLabel = nameText;
            squareLabel = squareText;
            statusLabel = statusText;
        }

        public void Setup(PlayerSetupEntry entry, CharacterConfigSO charConfig)
        {
            PlayerIndex = entry.PlayerIndex;
            _characterColor = charConfig != null ? charConfig.PrimaryColor : SnackPalette.WarmOrange;

            if (nameLabel != null) nameLabel.text = entry.DisplayName;
            if (avatarImage != null && charConfig != null)
            {
                Sprite art = charConfig.TokenSprite != null ? charConfig.TokenSprite : charConfig.PortraitSprite;
                if (art != null)
                {
                    avatarImage.sprite = art;
                    avatarImage.preserveAspect = true;
                    avatarImage.color = Color.white;
                }
            }

            UpdateSquare(entry.StartingSquare);
            UpdateConnection(entry.Connection);
            SetActiveTurn(false, entry.IsAI);
        }

        public void UpdateSquare(int square)
        {
            if (squareLabel != null)
            {
                squareLabel.text = $"SQ {square}";
            }
        }

        public void SetActiveTurn(bool active, bool isAI)
        {
            _isActiveTurn = active;
            if (highlightBorder != null)
            {
                highlightBorder.enabled = active;
                highlightBorder.color = SnackPalette.GoldenYellow;
            }
            if (cardBackground != null)
            {
                cardBackground.color = active
                    ? Color.Lerp(SnackPalette.CreamLight, _characterColor, 0.24f)
                    : new Color(SnackPalette.CreamLight.r, SnackPalette.CreamLight.g, SnackPalette.CreamLight.b, 0.92f);
            }
            if (statusLabel != null)
            {
                if (active)
                {
                    statusLabel.text = isAI ? "AI TURN" : "YOUR TURN!";
                    statusLabel.color = isAI ? SnackPalette.SkyBlueDark : SnackPalette.BrightGreenDark;
                }
                else
                {
                    statusLabel.text = isAI ? "Bot" : "Waiting";
                    statusLabel.color = SnackPalette.InkBrownMuted;
                }
            }
            transform.localScale = active ? Vector3.one * 1.04f : Vector3.one;
        }

        public void UpdateConnection(ConnectionState state)
        {
            if (connectionDot == null) return;
            if (state == ConnectionState.Local)
            {
                connectionDot.gameObject.SetActive(false);
                return;
            }

            connectionDot.gameObject.SetActive(true);
            switch (state)
            {
                case ConnectionState.Connected:
                    connectionDot.color = SnackPalette.BrightGreen;
                    break;
                case ConnectionState.Reconnecting:
                    connectionDot.color = SnackPalette.GoldenYellow;
                    break;
                default:
                    connectionDot.color = SnackPalette.CoralRed;
                    break;
            }
        }

        private void Update()
        {
            if (!_isActiveTurn || highlightBorder == null) return;
            float pulse = 0.72f + Mathf.Sin(Time.unscaledTime * 5f) * 0.28f;
            highlightBorder.color = new Color(SnackPalette.GoldenYellow.r, SnackPalette.GoldenYellow.g, SnackPalette.GoldenYellow.b, pulse);
        }
    }
}
