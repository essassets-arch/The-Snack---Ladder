using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Players;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Compact, jewel-like 2.5D player card displayed on the left gameplay rail:
    /// framed snack character medallion, bold player name, square pill + 1..100 progress bar,
    /// crisp status badge pill (YOUR TURN / AI TURN / WAITING), active pulsing golden glow,
    /// and online connection indicator.
    /// </summary>
    public sealed class PlayerCardView : MonoBehaviour
    {
        [SerializeField] private UnityEngine.UI.Image cardBackground;
        [SerializeField] private UnityEngine.UI.Image highlightBorder;
        [SerializeField] private UnityEngine.UI.Image accentStripe;
        [SerializeField] private UnityEngine.UI.Image avatarDisc;
        [SerializeField] private UnityEngine.UI.Image avatarImage;
        [SerializeField] private UnityEngine.UI.Image connectionDot;
        [SerializeField] private UnityEngine.UI.Image statusPillBg;
        [SerializeField] private UnityEngine.UI.Image progressFill;
        [SerializeField] private TextMeshProUGUI nameLabel;
        [SerializeField] private TextMeshProUGUI squareLabel;
        [SerializeField] private TextMeshProUGUI statusLabel;

        private Color _characterColor = SnackPalette.WarmOrange;
        private Color _characterDark = SnackPalette.WarmOrangeDark;
        private bool _isActiveTurn;
        private RectTransform _avatarIconRt;

        public int PlayerIndex { get; private set; }

        public void BindReferences(
            UnityEngine.UI.Image bg,
            UnityEngine.UI.Image border,
            UnityEngine.UI.Image stripe,
            UnityEngine.UI.Image disc,
            UnityEngine.UI.Image avatar,
            UnityEngine.UI.Image connDot,
            UnityEngine.UI.Image statusBg,
            UnityEngine.UI.Image progFill,
            TextMeshProUGUI nameText,
            TextMeshProUGUI squareText,
            TextMeshProUGUI statusText)
        {
            cardBackground = bg;
            highlightBorder = border;
            accentStripe = stripe;
            avatarDisc = disc;
            avatarImage = avatar;
            connectionDot = connDot;
            statusPillBg = statusBg;
            progressFill = progFill;
            nameLabel = nameText;
            squareLabel = squareText;
            statusLabel = statusText;
            _avatarIconRt = avatar != null ? avatar.rectTransform : null;
        }

        public void Setup(PlayerSetupEntry entry, CharacterConfigSO charConfig)
        {
            PlayerIndex = entry.PlayerIndex;
            _characterColor = charConfig != null ? charConfig.PrimaryColor : SnackPalette.WarmOrange;
            _characterDark = charConfig != null ? charConfig.AccentColor : SnackPalette.WarmOrangeDark;

            if (accentStripe != null) accentStripe.color = _characterColor;
            if (avatarDisc != null) avatarDisc.color = Color.Lerp(_characterColor, Color.white, 0.25f);
            if (progressFill != null) progressFill.color = _characterColor;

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
            int clamped = Mathf.Clamp(square, 1, 100);
            if (squareLabel != null)
            {
                squareLabel.text = $"SQ {clamped}";
            }
            if (progressFill != null)
            {
                float ratio = Mathf.Clamp(clamped / 100f, 0.10f, 1f);
                RectTransform fillRt = progressFill.rectTransform;
                fillRt.anchorMin = Vector2.zero;
                fillRt.anchorMax = new Vector2(ratio, 1f);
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
                    ? Color.Lerp(Color.white, _characterColor, 0.14f)
                    : new Color(SnackPalette.CreamLight.r, SnackPalette.CreamLight.g, SnackPalette.CreamLight.b, 0.96f);
            }
            if (statusLabel != null && statusPillBg != null)
            {
                if (active)
                {
                    statusLabel.text = isAI ? "AI TURN" : "YOUR TURN!";
                    statusLabel.color = Color.white;
                    statusPillBg.color = isAI ? SnackPalette.SkyBlue : SnackPalette.BrightGreen;
                }
                else
                {
                    statusLabel.text = isAI ? "AI Bot" : "Waiting";
                    statusLabel.color = SnackPalette.InkBrownMuted;
                    statusPillBg.color = SnackPalette.CreamWarm;
                }
            }
            if (_avatarIconRt != null && !active)
            {
                _avatarIconRt.localScale = Vector3.one;
            }
            transform.localScale = active ? Vector3.one * 1.03f : Vector3.one;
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
            if (!_isActiveTurn) return;
            float t = Time.unscaledTime;
            if (highlightBorder != null)
            {
                float pulse = 0.72f + Mathf.Sin(t * 5.2f) * 0.28f;
                highlightBorder.color = new Color(SnackPalette.GoldenYellow.r, SnackPalette.GoldenYellow.g, SnackPalette.GoldenYellow.b, pulse);
            }
            if (_avatarIconRt != null)
            {
                float s = 1.0f + Mathf.Sin(t * 4.5f) * 0.055f;
                _avatarIconRt.localScale = Vector3.one * s;
            }
        }
    }
}
