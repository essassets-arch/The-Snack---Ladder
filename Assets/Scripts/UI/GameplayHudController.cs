using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Analytics;
using SnackAndLadder.Audio;
using SnackAndLadder.Core;
using SnackAndLadder.Dice;
using SnackAndLadder.Monetization;
using SnackAndLadder.Players;
using SnackAndLadder.Settings;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Controls Screens 11, 12, and 13 inside Gameplay.unity (Landscape Mobile):
    /// 11. Gameplay HUD (Wood-framed Left Player Rail with compact non-stretched PlayerCards,
    ///     Top Wood Header Bar, Center Safe Board Viewport, Tactile Right Dice Dock)
    /// 12. Pause Menu Overlay (Layered Wood Plaque: Resume, Restart, Save &amp; Main Menu)
    /// 13. Winner Screen Overlay (Golden Celebration Plaque, bouncing mascot, stats, Play Again &amp; Lobby)
    /// Zero board overlap guaranteed via responsive anchors &amp; BoardCameraFitter.
    /// </summary>
    public sealed class GameplayHudController : MonoBehaviour
    {
        [Header("Core References")]
        [SerializeField] private PlayerManager playerManager;
        [SerializeField] private DiceManager diceManager;
        [SerializeField] private BoardCameraFitter cameraFitter;
        [SerializeField] private Sprite[] diceFaceSprites = new Sprite[6];

        private IMatchController _matchController;
        private readonly List<PlayerCardView> _playerCards = new List<PlayerCardView>(4);

        // Exposed layout anchors for PlayMode layout-verification assertions
        public RectTransform BoardViewportRect { get; private set; }
        public RectTransform LeftRailRect { get; private set; }
        public RectTransform RightDockRect { get; private set; }
        public RectTransform TopBarRect { get; private set; }

        // Dynamic UI Elements
        private TextMeshProUGUI _topStatusLabel;
        private TextMeshProUGUI _soundBtnLabel;
        private TextMeshProUGUI _instructionText;
        private TextMeshProUGUI _diceValueText;
        private UnityEngine.UI.Button _diceButton;
        private UnityEngine.UI.Image _diceFaceImg;
        private UnityEngine.UI.Image _diceGlowRing;
        private UnityEngine.UI.Image _tapBadgeImage;
        private TextMeshProUGUI _tapBadgeLabel;
        private Transform _playerListContainer;
        private RectTransform _playerListRect;
        private VerticalLayoutGroup _playerListLayout;
        private float _lastPlayerListHeight = -1f;
        private bool _canHumanRollNow;

        // Pause & Winner Overlays
        private GameObject _pauseOverlay;
        private GameObject _winnerOverlay;
        private UnityEngine.UI.Image _winnerAvatar;
        private TextMeshProUGUI _winnerTitleText;
        private TextMeshProUGUI _winnerStatsText;
        private TextMeshProUGUI _winnerAdFreeLabel;
        private RectTransform _winnerAvatarBounce;
        private bool _hasMatchFinished;
        private bool _isExitingMatch;

        public bool IsPauseVisible => _pauseOverlay != null && _pauseOverlay.activeSelf;
        public bool IsWinnerVisible => _winnerOverlay != null && _winnerOverlay.activeSelf;

        public void Initialize(
            PlayerManager players,
            DiceManager dice,
            BoardCameraFitter fitter,
            IMatchController controller,
            Sprite[] diceSprites)
        {
            playerManager = players;
            diceManager = dice;
            cameraFitter = fitter;
            _matchController = controller;
            if (diceSprites != null && diceSprites.Length == 6)
            {
                diceFaceSprites = diceSprites;
            }

            BuildLandscapeHud();
            SubscribeEvents();
            RefreshSoundButtonLabel();
        }

        private void OnDestroy()
        {
            UnsubscribeEvents();
        }

        private void Update()
        {
            if (_winnerAvatarBounce != null && IsWinnerVisible)
            {
                float y = Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5.5f)) * 22f;
                _winnerAvatarBounce.anchoredPosition = new Vector2(0f, y);
            }

            if (_diceGlowRing != null)
            {
                _diceGlowRing.enabled = _canHumanRollNow;
                if (_canHumanRollNow)
                {
                    float pulse = 0.50f + Mathf.Sin(Time.unscaledTime * 5.0f) * 0.40f;
                    _diceGlowRing.color = new Color(SnackPalette.GoldenYellow.r, SnackPalette.GoldenYellow.g, SnackPalette.GoldenYellow.b, pulse);
                }
            }

            if (_playerListRect != null && _playerCards.Count > 0)
            {
                float h = _playerListRect.rect.height;
                if (h > 64f && Mathf.Abs(h - _lastPlayerListHeight) > 1.5f)
                {
                    UpdateResponsivePlayerCardHeights();
                }
            }
        }

        public void BuildLandscapeHud()
        {
            // Belt-and-suspenders: guarantee Gameplay CanvasScaler uses Expand mode so 20:9/21:9/22:9
            // notched phones never shrink logical height below 1080 and never clip 4P PlayerCards.
            CanvasScaler scaler = GetComponentInParent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1920f, 1080f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }
            Transform safeRoot = transform.Find("SafeAreaRoot");
            if (safeRoot == null)
            {
                var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(SafeAreaFitter));
                safeGo.transform.SetParent(transform, false);
                SnackUiFactory.StretchFull(safeGo.GetComponent<RectTransform>());
                safeRoot = safeGo.transform;
            }

            for (int i = safeRoot.childCount - 1; i >= 0; i--)
            {
                Destroy(safeRoot.GetChild(i).gameObject);
            }
            _playerCards.Clear();

            // 1. TOP WOOD HEADER BAR (Sound toggle, Golden Status Pill, Pause button) — Top 10%
            var topPlaque = SnackUiFactory.CreateWoodPlaque(safeRoot, "TopBar", new Color(0.45f, 0.24f, 0.11f, 0.96f), 5f, darkWoodFrame: true);
            TopBarRect = topPlaque.root;
            SetAnchored(TopBarRect, new Vector2(0.015f, 0.888f), new Vector2(0.985f, 0.985f));
            SnackUiFactory.AddGlossStrip(topPlaque.face, 0.10f);

            var soundBtn = SnackUiFactory.CreateCartoonButton(topPlaque.face, "SoundToggleBtn", "SFX: ON", SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 22f);
            SetAnchored(soundBtn.GetComponent<RectTransform>(), new Vector2(0.010f, 0.13f), new Vector2(0.135f, 0.87f));
            _soundBtnLabel = soundBtn.GetComponentInChildren<TextMeshProUGUI>();
            soundBtn.onClick.AddListener(HandleSoundToggle);

            var statusPill = SnackUiFactory.CreatePill(topPlaque.face, "StatusPill", new Color(0.28f, 0.14f, 0.06f, 0.78f));
            SetAnchored(statusPill, new Vector2(0.155f, 0.13f), new Vector2(0.845f, 0.87f));
            _topStatusLabel = SnackUiFactory.CreateText(statusPill, "GameStatusBanner", $"{SnackPalette.GameTitleUpper} — Roll the dice!", 26f, SnackPalette.CreamLight);
            SnackUiFactory.StretchFull(_topStatusLabel.rectTransform, 14f);

            var pauseBtn = SnackUiFactory.CreateCartoonButton(topPlaque.face, "PauseBtn", "PAUSE", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 22f);
            SetAnchored(pauseBtn.GetComponent<RectTransform>(), new Vector2(0.865f, 0.13f), new Vector2(0.990f, 0.87f));
            pauseBtn.onClick.AddListener(HandlePauseClicked);

            // 2. LEFT RAIL (Wood-framed Players Tray with compact non-stretched cards!) — Left 21%
            var leftPlaque = SnackUiFactory.CreateWoodPlaque(safeRoot, "LeftPlayerRail", new Color(0.42f, 0.23f, 0.11f, 0.86f), 6f, darkWoodFrame: true);
            LeftRailRect = leftPlaque.root;
            SetAnchored(LeftRailRect, new Vector2(0.015f, 0.025f), new Vector2(0.225f, 0.870f));

            var playersRibbon = SnackUiFactory.CreateHeaderRibbon(leftPlaque.face, "PlayersRibbon", "PLAYERS",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 22f);
            SetAnchored(playersRibbon, new Vector2(0.08f, 0.905f), new Vector2(0.92f, 0.980f));

            // Compact VerticalLayoutGroup: childForceExpandHeight = FALSE prevents 2P cards from stretching to 400px!
            var listGo = new GameObject("PlayerCardList", typeof(RectTransform), typeof(VerticalLayoutGroup));
            listGo.transform.SetParent(leftPlaque.face, false);
            _playerListRect = listGo.GetComponent<RectTransform>();
            SetAnchored(_playerListRect, new Vector2(0.035f, 0.105f), new Vector2(0.965f, 0.888f));
            var vlg = listGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 10f;
            vlg.padding = new RectOffset(4, 4, 4, 4);
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;
            _playerListLayout = vlg;
            _playerListContainer = listGo.transform;
            _lastPlayerListHeight = -1f;

            // Subtle classic goal legend pill pinned cleanly at bottom of left tray
            var legendPill = SnackUiFactory.CreatePill(leftPlaque.face, "BoardGoalPill", new Color(0.26f, 0.13f, 0.05f, 0.82f));
            SetAnchored(legendPill, new Vector2(0.06f, 0.020f), new Vector2(0.94f, 0.088f));
            var legendTxt = SnackUiFactory.CreateText(legendPill, "GoalText", "EXACT 100 TO WIN!", 17f, SnackPalette.GoldenYellow);
            SnackUiFactory.StretchFull(legendTxt.rectTransform, 6f);

            // 3. CENTER SAFE BOARD VIEWPORT (Transparent framing reference for BoardCameraFitter — ZERO UI overlap!)
            var centerGo = new GameObject("CenterBoardViewport", typeof(RectTransform));
            centerGo.transform.SetParent(safeRoot, false);
            BoardViewportRect = centerGo.GetComponent<RectTransform>();
            SetAnchored(BoardViewportRect, new Vector2(0.235f, 0.025f), new Vector2(0.765f, 0.870f));

            // 4. RIGHT DICE DOCK (Wood-framed Dice Station, Glow Ring, Tap Badge, Last Roll Counter) — Right 21%
            var rightPlaque = SnackUiFactory.CreateWoodPlaque(safeRoot, "RightDiceDock", new Color(0.42f, 0.23f, 0.11f, 0.88f), 6f, darkWoodFrame: true);
            RightDockRect = rightPlaque.root;
            SetAnchored(RightDockRect, new Vector2(0.775f, 0.025f), new Vector2(0.985f, 0.870f));

            var diceRibbon = SnackUiFactory.CreateHeaderRibbon(rightPlaque.face, "DiceRibbon", "DICE STATION",
                SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 21f);
            SetAnchored(diceRibbon, new Vector2(0.08f, 0.905f), new Vector2(0.92f, 0.980f));

            var instrPlaque = SnackUiFactory.CreateWoodPlaque(rightPlaque.face, "InstructionCard", SnackPalette.CreamLight, 4f);
            SetAnchored(instrPlaque.root, new Vector2(0.05f, 0.725f), new Vector2(0.95f, 0.885f));
            _instructionText = SnackUiFactory.CreateText(instrPlaque.face, "InstructionText", "Roll the dice and move!", 22f, SnackPalette.InkBrown);
            SnackUiFactory.StretchFull(_instructionText.rectTransform, 10f);

            // Large Easy-to-Tap Tactile Dice Button
            var diceBase = SnackUiFactory.CreatePanel(rightPlaque.face, "DicePlate", SnackPalette.WoodFrameDark, raycast: true);
            SetAnchored(diceBase, new Vector2(0.06f, 0.245f), new Vector2(0.94f, 0.700f));

            var diceInner = SnackUiFactory.CreatePanel(diceBase, "DiceInnerFace", SnackPalette.CreamWarm, raycast: false);
            diceInner.anchorMin = Vector2.zero;
            diceInner.anchorMax = Vector2.one;
            diceInner.offsetMin = new Vector2(6f, 10f);
            diceInner.offsetMax = new Vector2(-6f, -6f);
            SnackUiFactory.AddGlossStrip(diceInner, 0.20f);

            _diceButton = diceBase.gameObject.AddComponent<UnityEngine.UI.Button>();
            _diceButton.targetGraphic = diceInner.GetComponent<UnityEngine.UI.Image>();
            var diceBtnColors = _diceButton.colors;
            diceBtnColors.normalColor = Color.white;
            diceBtnColors.highlightedColor = new Color(1.03f, 1.03f, 1.03f, 1f);
            diceBtnColors.pressedColor = new Color(0.93f, 0.93f, 0.93f, 1f);
            diceBtnColors.disabledColor = new Color(0.96f, 0.93f, 0.88f, 0.95f);
            _diceButton.colors = diceBtnColors;
            diceBase.gameObject.AddComponent<UiButtonFeedback>();

            // Pulsing Golden Turn Glow Ring behind dice face
            var glowGo = new GameObject("DiceGlowRing", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(AspectRatioFitter));
            glowGo.transform.SetParent(diceInner, false);
            SetAnchored(glowGo.GetComponent<RectTransform>(), new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.94f));
            var glowArf = glowGo.GetComponent<AspectRatioFitter>();
            glowArf.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            glowArf.aspectRatio = 1f;
            _diceGlowRing = glowGo.GetComponent<UnityEngine.UI.Image>();
            _diceGlowRing.sprite = SnackUiFactory.GetRingSprite();
            _diceGlowRing.color = SnackPalette.GoldenYellow;
            _diceGlowRing.raycastTarget = false;

            var diceImgGo = new GameObject("DiceFaceImage", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            diceImgGo.transform.SetParent(diceInner, false);
            SetAnchored(diceImgGo.GetComponent<RectTransform>(), new Vector2(0.14f, 0.28f), new Vector2(0.86f, 0.90f));
            _diceFaceImg = diceImgGo.GetComponent<UnityEngine.UI.Image>();
            _diceFaceImg.preserveAspect = true;
            _diceFaceImg.raycastTarget = false;

            var tapBadge = SnackUiFactory.CreatePill(diceInner, "TapBadge", SnackPalette.BrightGreen);
            SetAnchored(tapBadge, new Vector2(0.07f, 0.045f), new Vector2(0.93f, 0.215f));
            SnackUiFactory.AddGlossStrip(tapBadge, 0.22f);
            _tapBadgeImage = tapBadge.GetComponent<UnityEngine.UI.Image>();
            _tapBadgeLabel = SnackUiFactory.CreateText(tapBadge, "TapLabel", "TAP TO ROLL", 22f, Color.white);
            SnackUiFactory.StretchFull(_tapBadgeLabel.rectTransform, 6f);

            // Last Roll Counter Plaque
            var resultPlaque = SnackUiFactory.CreateWoodPlaque(rightPlaque.face, "DiceResultBadge", SnackPalette.GoldenYellow, 5f);
            SetAnchored(resultPlaque.root, new Vector2(0.11f, 0.030f), new Vector2(0.89f, 0.215f));
            SnackUiFactory.AddGlossStrip(resultPlaque.face, 0.22f);
            var resTitle = SnackUiFactory.CreateText(resultPlaque.face, "ResTitle", "LAST ROLL", 17f, SnackPalette.InkBrown);
            SetAnchored(resTitle.rectTransform, new Vector2(0.06f, 0.60f), new Vector2(0.94f, 0.94f));
            _diceValueText = SnackUiFactory.CreateText(resultPlaque.face, "ResValue", "-", 46f, SnackPalette.InkBrown);
            SetAnchored(_diceValueText.rectTransform, new Vector2(0.06f, 0.04f), new Vector2(0.94f, 0.64f));

            if (diceManager != null)
            {
                diceManager.BindUI(_diceButton, _diceFaceImg, _diceValueText, _instructionText, diceFaceSprites);
            }

            // 5. Screen 12: Pause Menu Overlay
            BuildPauseOverlay(safeRoot);

            // 6. Screen 13: Winner Screen Overlay
            BuildWinnerOverlay(safeRoot);

            if (cameraFitter != null)
            {
                cameraFitter.Bind(FindFirstObjectByType<Board.BoardManager>(), BoardViewportRect, GetComponentInParent<Canvas>());
            }
        }

        private void BuildPauseOverlay(Transform parent)
        {
            var scrim = new GameObject("Overlay_Pause", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            scrim.transform.SetParent(parent, false);
            SnackUiFactory.StretchFull(scrim.GetComponent<RectTransform>());
            var img = scrim.GetComponent<UnityEngine.UI.Image>();
            img.color = SnackPalette.OverlayScrim;
            img.raycastTarget = true;
            _pauseOverlay = scrim;

            var plaque = SnackUiFactory.CreateWoodPlaque(scrim.transform, "PauseCard", SnackPalette.CreamLight, 10f);
            SetAnchored(plaque.root, new Vector2(0.28f, 0.14f), new Vector2(0.72f, 0.86f));

            var ribbon = SnackUiFactory.CreateHeaderRibbon(plaque.face, "PauseRibbon", "GAME PAUSED",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 38f);
            SetAnchored(ribbon, new Vector2(0.10f, 0.79f), new Vector2(0.90f, 0.93f));

            var resumeBtn = SnackUiFactory.CreateCartoonButton(plaque.face, "ResumeBtn", "RESUME MATCH", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 32f);
            SetAnchored(resumeBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.56f), new Vector2(0.88f, 0.71f));
            resumeBtn.onClick.AddListener(HandleResumeClicked);

            var restartBtn = SnackUiFactory.CreateCartoonButton(plaque.face, "RestartBtn", "RESTART MATCH", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 30f);
            SetAnchored(restartBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.36f), new Vector2(0.88f, 0.51f));
            restartBtn.onClick.AddListener(HandleRestartClicked);

            var menuBtn = SnackUiFactory.CreateCartoonButton(plaque.face, "QuitLobbyBtn", "SAVE & MAIN MENU", SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white, 28f);
            SetAnchored(menuBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.15f), new Vector2(0.88f, 0.30f));
            menuBtn.onClick.AddListener(HandleQuitToLobby);

            _pauseOverlay.SetActive(false);
        }

        private void BuildWinnerOverlay(Transform parent)
        {
            var scrim = new GameObject("Overlay_Winner", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            scrim.transform.SetParent(parent, false);
            SnackUiFactory.StretchFull(scrim.GetComponent<RectTransform>());
            var img = scrim.GetComponent<UnityEngine.UI.Image>();
            img.color = SnackPalette.OverlayScrim;
            img.raycastTarget = true;
            _winnerOverlay = scrim;

            var plaque = SnackUiFactory.CreateWoodPlaque(scrim.transform, "WinnerCard", SnackPalette.CreamLight, 10f);
            // Clean centered Victory Popup (zero bottom Native Overlay clutter; optional 30M Ad-Free Rewarded CTA inside)
            SetAnchored(plaque.root, new Vector2(0.18f, 0.12f), new Vector2(0.82f, 0.90f));

            var crownBanner = SnackUiFactory.CreateHeaderRibbon(plaque.face, "CrownBanner", "WINNER!",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 40f);
            SetAnchored(crownBanner, new Vector2(0.08f, 0.80f), new Vector2(0.92f, 0.94f));
            _winnerTitleText = crownBanner.GetComponentInChildren<TextMeshProUGUI>();

            var stage = SnackUiFactory.CreatePanel(plaque.face, "WinnerAvatarStage", SnackPalette.CreamWarm);
            SetAnchored(stage, new Vector2(0.24f, 0.42f), new Vector2(0.76f, 0.77f));

            var glowRing = new GameObject("WinnerGlow", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(AspectRatioFitter));
            glowRing.transform.SetParent(stage, false);
            SnackUiFactory.StretchFull(glowRing.GetComponent<RectTransform>(), 14f);
            glowRing.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            var gImg = glowRing.GetComponent<UnityEngine.UI.Image>();
            gImg.sprite = SnackUiFactory.GetCircleSprite();
            gImg.color = new Color(SnackPalette.GoldenYellow.r, SnackPalette.GoldenYellow.g, SnackPalette.GoldenYellow.b, 0.35f);
            gImg.raycastTarget = false;

            var avGo = new GameObject("WinnerAvatar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            avGo.transform.SetParent(stage, false);
            _winnerAvatarBounce = avGo.GetComponent<RectTransform>();
            _winnerAvatarBounce.anchorMin = new Vector2(0.5f, 0.5f);
            _winnerAvatarBounce.anchorMax = new Vector2(0.5f, 0.5f);
            _winnerAvatarBounce.sizeDelta = new Vector2(200f, 200f);
            _winnerAvatar = avGo.GetComponent<UnityEngine.UI.Image>();
            _winnerAvatar.preserveAspect = true;
            _winnerAvatar.raycastTarget = false;

            _winnerStatsText = SnackUiFactory.CreateText(plaque.face, "WinnerStats", "Finished on Square 100!", 24f, SnackPalette.InkBrownMuted);
            SetAnchored(_winnerStatsText.rectTransform, new Vector2(0.08f, 0.24f), new Vector2(0.92f, 0.40f));

            var rematchBtn = SnackUiFactory.CreateCartoonButton(plaque.face, "RematchBtn", "PLAY AGAIN", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 26f);
            SetAnchored(rematchBtn.GetComponent<RectTransform>(), new Vector2(0.04f, 0.06f), new Vector2(0.34f, 0.20f));
            rematchBtn.onClick.AddListener(HandleRestartClicked);

            var adFreeBtn = SnackUiFactory.CreateCartoonButton(plaque.face, "WinnerAdFreeBtn", "30M AD-FREE", SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 24f);
            SetAnchored(adFreeBtn.GetComponent<RectTransform>(), new Vector2(0.36f, 0.06f), new Vector2(0.64f, 0.20f));
            _winnerAdFreeLabel = adFreeBtn.GetComponentInChildren<TextMeshProUGUI>();
            adFreeBtn.onClick.AddListener(HandleWinnerAdFreeClicked);

            var lobbyBtn = SnackUiFactory.CreateCartoonButton(plaque.face, "WinnerLobbyBtn", "MAIN LOBBY", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 26f);
            SetAnchored(lobbyBtn.GetComponent<RectTransform>(), new Vector2(0.66f, 0.06f), new Vector2(0.96f, 0.20f));
            lobbyBtn.onClick.AddListener(HandleQuitToLobby);

            _winnerOverlay.SetActive(false);
        }

        private void RebuildPlayerCards(MatchConfig config)
        {
            if (_playerListContainer == null || playerManager == null) return;
            for (int i = _playerListContainer.childCount - 1; i >= 0; i--)
            {
                Destroy(_playerListContainer.GetChild(i).gameObject);
            }
            _playerCards.Clear();

            for (int i = 0; i < playerManager.PlayerCount; i++)
            {
                PlayerController pc = playerManager.GetPlayer(i);
                CharacterConfigSO charCfg = playerManager.GetCharacterConfig(pc.Setup.CharacterId);
                PlayerCardView card = CreatePlayerCardWidget(_playerListContainer);
                card.Setup(pc.Setup, charCfg);
                card.UpdateSquare(pc.CurrentSquare);
                _playerCards.Add(card);
            }

            _lastPlayerListHeight = -1f;
            UpdateResponsivePlayerCardHeights();
        }

        private void UpdateResponsivePlayerCardHeights()
        {
            if (_playerListRect == null || _playerCards.Count == 0) return;

            Canvas.ForceUpdateCanvases();
            float availHeight = _playerListRect.rect.height;
            int count = _playerCards.Count;
            float spacing = count >= 4 ? 8f : 12f;
            if (_playerListLayout != null)
            {
                _playerListLayout.spacing = spacing;
            }

            float cardHeight;
            if (availHeight > 120f)
            {
                _lastPlayerListHeight = availHeight;
                float padV = _playerListLayout != null ? (_playerListLayout.padding.top + _playerListLayout.padding.bottom) : 8f;
                float rawPerCard = (availHeight - padV - spacing * (count - 1)) / count;
                cardHeight = Mathf.Clamp(rawPerCard, 84f, 152f);
            }
            else
            {
                cardHeight = count >= 4 ? 136f : 152f;
            }

            for (int i = 0; i < _playerCards.Count; i++)
            {
                if (_playerCards[i] == null) continue;
                LayoutElement le = _playerCards[i].GetComponent<LayoutElement>();
                if (le != null)
                {
                    le.minHeight = Mathf.Min(84f, cardHeight);
                    le.preferredHeight = cardHeight;
                    le.flexibleHeight = 0f;
                }
            }

            LayoutRebuilder.MarkLayoutForRebuild(_playerListRect);
        }

        private static PlayerCardView CreatePlayerCardWidget(Transform parent)
        {
            // Compact responsive card so 2P/3P/4P matches ALWAYS look rich & never overflow tall notched screens!
            var rootGo = new GameObject("PlayerCard", typeof(RectTransform), typeof(LayoutElement));
            rootGo.transform.SetParent(parent, false);
            var le = rootGo.GetComponent<LayoutElement>();
            le.minHeight = 84f;
            le.preferredHeight = 148f;
            le.flexibleHeight = 0f;

            var view = rootGo.AddComponent<PlayerCardView>();

            // Pulsing golden active-turn outer halo border
            RectTransform borderRt = SnackUiFactory.CreatePanel(rootGo.transform, "HighlightBorder", SnackPalette.GoldenYellow);
            SnackUiFactory.StretchFull(borderRt, -5f);
            var borderImg = borderRt.GetComponent<UnityEngine.UI.Image>();
            borderImg.enabled = false;

            // Soft drop shadow + warm wood outer rim
            RectTransform rimRt = SnackUiFactory.CreatePanel(rootGo.transform, "CardRim", SnackPalette.WoodFrameDark);
            SnackUiFactory.StretchFull(rimRt);

            // Inner glossy card face
            RectTransform innerFace = SnackUiFactory.CreatePanel(rimRt, "InnerFace", SnackPalette.CreamLight);
            innerFace.anchorMin = Vector2.zero;
            innerFace.anchorMax = Vector2.one;
            innerFace.offsetMin = new Vector2(4f, 6f);
            innerFace.offsetMax = new Vector2(-4f, -3f);
            SnackUiFactory.AddGlossStrip(innerFace, 0.16f);

            // Left vertical character accent stripe
            var stripeRt = SnackUiFactory.CreatePanel(innerFace, "AccentStripe", SnackPalette.WarmOrange);
            SetAnchored(stripeRt, new Vector2(0.018f, 0.12f), new Vector2(0.040f, 0.88f));
            var stripeImg = stripeRt.GetComponent<UnityEngine.UI.Image>();

            // Left circular framed snack character medallion
            var medallionSlot = new GameObject("MedallionSlot", typeof(RectTransform));
            medallionSlot.transform.SetParent(innerFace, false);
            SetAnchored(medallionSlot.GetComponent<RectTransform>(), new Vector2(0.055f, 0.12f), new Vector2(0.355f, 0.88f));
            var medallion = SnackUiFactory.CreateAvatarMedallion(medallionSlot.transform, "AvatarMedallion", SnackPalette.WarmOrange);
            SnackUiFactory.StretchFull(medallion.root);

            // Online connection status dot (top-right corner)
            var connGo = new GameObject("ConnDot", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            connGo.transform.SetParent(innerFace, false);
            var connRt = connGo.GetComponent<RectTransform>();
            connRt.anchorMin = new Vector2(0.90f, 0.78f);
            connRt.anchorMax = new Vector2(0.96f, 0.91f);
            connRt.offsetMin = Vector2.zero;
            connRt.offsetMax = Vector2.zero;
            var connImg = connGo.GetComponent<UnityEngine.UI.Image>();
            connImg.sprite = SnackUiFactory.GetCircleSprite();
            connImg.raycastTarget = false;

            // Top row: Bold player display name
            var nameTxt = SnackUiFactory.CreateText(innerFace, "Name", "Player", 23f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(nameTxt.rectTransform, new Vector2(0.385f, 0.66f), new Vector2(0.90f, 0.93f));

            // Middle row: High-contrast SQ pill + 1..100 race progress bar
            var sqPill = SnackUiFactory.CreateBadgePill(innerFace, "SquarePill", "SQ 1", SnackPalette.WarmOrange, Color.white, 16f);
            SetAnchored(sqPill.root, new Vector2(0.385f, 0.38f), new Vector2(0.625f, 0.61f));

            var progress = SnackUiFactory.CreateProgressBar(innerFace, "RaceProgress", new Color(0.84f, 0.72f, 0.56f, 0.90f), SnackPalette.WarmOrange);
            SetAnchored(progress.root, new Vector2(0.648f, 0.43f), new Vector2(0.958f, 0.56f));

            // Bottom row: Crisp turn status pill badge
            var statusPill = SnackUiFactory.CreateBadgePill(innerFace, "StatusPill", "Waiting", SnackPalette.CreamWarm, SnackPalette.InkBrownMuted, 17f);
            SetAnchored(statusPill.root, new Vector2(0.385f, 0.08f), new Vector2(0.955f, 0.33f));

            view.BindReferences(
                innerFace.GetComponent<UnityEngine.UI.Image>(),
                borderImg,
                stripeImg,
                medallion.discImg,
                medallion.iconImg,
                connImg,
                statusPill.pillImg,
                progress.fillImg,
                nameTxt,
                sqPill.label,
                statusPill.label);
            return view;
        }

        private void SubscribeEvents()
        {
            UnsubscribeEvents();
            GameEvents.OnMatchStarted += HandleMatchStarted;
            GameEvents.OnTurnChanged += HandleTurnChanged;
            GameEvents.OnPlayerStepped += HandlePlayerStepped;
            GameEvents.OnTurnResolved += HandleTurnResolved;
            GameEvents.OnStatusMessageChanged += HandleStatusMessage;
            GameEvents.OnMatchWon += HandleMatchWon;
            GameEvents.OnPlayerConnectionChanged += HandleConnectionChanged;
            GameEvents.OnPauseStateChanged += HandlePauseChanged;
            if (AdMobManager.Instance != null)
            {
                AdMobManager.Instance.OnAdFreeStateChanged += RefreshWinnerAdFreeLabel;
            }
        }

        private void UnsubscribeEvents()
        {
            GameEvents.OnMatchStarted -= HandleMatchStarted;
            GameEvents.OnTurnChanged -= HandleTurnChanged;
            GameEvents.OnPlayerStepped -= HandlePlayerStepped;
            GameEvents.OnTurnResolved -= HandleTurnResolved;
            GameEvents.OnStatusMessageChanged -= HandleStatusMessage;
            GameEvents.OnMatchWon -= HandleMatchWon;
            GameEvents.OnPlayerConnectionChanged -= HandleConnectionChanged;
            GameEvents.OnPauseStateChanged -= HandlePauseChanged;
            if (AdMobManager.Instance != null)
            {
                AdMobManager.Instance.OnAdFreeStateChanged -= RefreshWinnerAdFreeLabel;
            }
        }

        private void HandleMatchStarted(MatchConfig config)
        {
            _hasMatchFinished = false;
            _isExitingMatch = false;
            if (_pauseOverlay != null) _pauseOverlay.SetActive(false);
            if (_winnerOverlay != null) _winnerOverlay.SetActive(false);
            AdMobManager.Instance?.SetSurface(AdPlacementSurface.ActiveGameplay);
            RebuildPlayerCards(config);
            cameraFitter?.FitBoard();
        }

        private void HandleTurnChanged(int activeIndex, TurnPhase phase)
        {
            for (int i = 0; i < _playerCards.Count; i++)
            {
                PlayerController pc = playerManager != null ? playerManager.GetPlayer(i) : null;
                bool isAI = pc != null && pc.Setup.IsAI;
                _playerCards[i].SetActiveTurn(i == activeIndex, isAI);
            }

            PlayerController active = playerManager != null ? playerManager.GetPlayer(activeIndex) : null;
            bool canRoll = _matchController != null && _matchController.CanLocalHumanRoll && phase == TurnPhase.WaitingForRoll;
            _canHumanRollNow = canRoll;

            if (_tapBadgeImage != null && _tapBadgeLabel != null)
            {
                if (phase == TurnPhase.RollingDice || phase == TurnPhase.MovingToken)
                {
                    _tapBadgeImage.color = SnackPalette.WarmOrange;
                    _tapBadgeLabel.text = "ROLLING...";
                }
                else if (active != null && active.Setup.IsAI)
                {
                    _tapBadgeImage.color = SnackPalette.SkyBlue;
                    _tapBadgeLabel.text = "AI TURN";
                }
                else if (canRoll)
                {
                    _tapBadgeImage.color = SnackPalette.BrightGreen;
                    _tapBadgeLabel.text = "TAP TO ROLL";
                }
                else
                {
                    _tapBadgeImage.color = SnackPalette.GoldenYellowDark;
                    _tapBadgeLabel.text = "WAIT TURN";
                }
            }
        }

        private void HandlePlayerStepped(int playerIndex, int fromSq, int toSq)
        {
            if (playerIndex >= 0 && playerIndex < _playerCards.Count)
            {
                _playerCards[playerIndex].UpdateSquare(toSq);
            }
        }

        private void HandleTurnResolved(TurnResolutionResult result)
        {
            if (result.PlayerIndex >= 0 && result.PlayerIndex < _playerCards.Count)
            {
                _playerCards[result.PlayerIndex].UpdateSquare(result.FinalSquare);
            }
        }

        private void HandleStatusMessage(string msg)
        {
            if (_topStatusLabel != null) _topStatusLabel.text = msg;
        }

        private void HandleConnectionChanged(int playerIndex, ConnectionState state)
        {
            if (playerIndex >= 0 && playerIndex < _playerCards.Count)
            {
                _playerCards[playerIndex].UpdateConnection(state);
            }
        }

        private void HandlePauseChanged(bool paused)
        {
            if (_pauseOverlay != null) _pauseOverlay.SetActive(paused);
            if (!_hasMatchFinished)
            {
                AdMobManager.Instance?.SetSurface(paused ? AdPlacementSurface.PauseOverlay : AdPlacementSurface.ActiveGameplay);
            }
        }

        private void HandleMatchWon(int winnerIndex, int totalMoves)
        {
            _canHumanRollNow = false;
            _hasMatchFinished = true;
            if (_winnerOverlay == null) return;
            PlayerController winner = playerManager != null ? playerManager.GetPlayer(winnerIndex) : null;
            if (winner != null)
            {
                CharacterConfigSO charCfg = playerManager.GetCharacterConfig(winner.Setup.CharacterId);
                if (_winnerTitleText != null) _winnerTitleText.text = $"{winner.Setup.DisplayName.ToUpperInvariant()} WINS!";
                if (_winnerAvatar != null && charCfg != null)
                {
                    _winnerAvatar.sprite = charCfg.TokenSprite != null ? charCfg.TokenSprite : charCfg.PortraitSprite;
                }
                if (_winnerStatsText != null)
                {
                    _winnerStatsText.text =
                        $"Landed on Square 100 in {totalMoves} moves!\n" +
                        $"Ladders Climbed: {winner.LaddersClimbed}   |   Snakes Slid: {winner.SnakesHit}";
                }
            }
            RefreshWinnerAdFreeLabel();
            _winnerOverlay.SetActive(true);
            AdMobManager.Instance?.SetSurface(AdPlacementSurface.WinnerOverlay);
            AnalyticsManager.Instance?.TrackScreenView("WinnerOverlay");
        }

        private void RefreshWinnerAdFreeLabel()
        {
            if (_winnerAdFreeLabel == null) return;
            AdMobManager ads = AdMobManager.Instance;
            if (ads != null && ads.RemainingAdFreeMinutes > 0)
            {
                _winnerAdFreeLabel.text = $"AD-FREE ({ads.RemainingAdFreeMinutes}M)";
            }
            else
            {
                _winnerAdFreeLabel.text = "30M AD-FREE";
            }
        }

        private void HandleWinnerAdFreeClicked()
        {
            AdMobManager.Instance?.ShowRewardedAdForAdFreePass(_ => RefreshWinnerAdFreeLabel());
        }

        private void HandleSoundToggle()
        {
            SettingsManager.Instance?.ToggleAllAudio();
            RefreshSoundButtonLabel();
        }

        private void RefreshSoundButtonLabel()
        {
            if (_soundBtnLabel == null) return;
            bool muted = AudioManager.Instance != null && AudioManager.Instance.IsAllMuted;
            _soundBtnLabel.text = muted ? "SFX: OFF" : "SFX: ON";
        }

        private void HandlePauseClicked() => _matchController?.PauseMatch();
        private void HandleResumeClicked() => _matchController?.ResumeMatch();

        private void HandleRestartClicked()
        {
            if (_isExitingMatch) return;
            if (_pauseOverlay != null) _pauseOverlay.SetActive(false);
            if (_winnerOverlay != null) _winnerOverlay.SetActive(false);
            AdMobManager.Instance?.HideAllOverlaysImmediate();

            if (_hasMatchFinished && AdMobManager.Instance != null)
            {
                _isExitingMatch = true;
                AdMobManager.Instance.HandlePostMatchExit(isQuickRematch: true, () =>
                {
                    _isExitingMatch = false;
                    _matchController?.RestartMatch();
                });
                return;
            }

            _matchController?.RestartMatch();
        }

        private void HandleQuitToLobby()
        {
            if (_isExitingMatch) return;
            AdMobManager.Instance?.HideAllOverlaysImmediate();

            if (_hasMatchFinished && AdMobManager.Instance != null)
            {
                _isExitingMatch = true;
                AdMobManager.Instance.HandlePostMatchExit(isQuickRematch: false, () =>
                {
                    _isExitingMatch = false;
                    _matchController?.CleanupMatch();
                    GameManager.Instance.LoadMainMenu(AppScreenId.MainLobby);
                });
                return;
            }

            _matchController?.CleanupMatch();
            GameManager.Instance.LoadMainMenu(AppScreenId.MainLobby);
        }

        private static void SetAnchored(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
