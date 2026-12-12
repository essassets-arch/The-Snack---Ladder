using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Audio;
using SnackAndLadder.Core;
using SnackAndLadder.Dice;
using SnackAndLadder.Players;
using SnackAndLadder.Settings;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Controls Screens 11, 12, and 13 inside Gameplay.unity (Landscape Mobile):
    /// 11. Gameplay HUD (Left Player Rail, Top Bar Sound/Pause/Status, Center Safe Board Viewport, Right Dice Dock &amp; Instructions)
    /// 12. Pause Menu Overlay (Resume, Restart, Sound/Music toggles, Main Menu)
    /// 13. Winner Screen (Celebration banner, winner character, stats, Rematch &amp; Lobby)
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
        private UnityEngine.UI.Image _tapBadgeImage;
        private TextMeshProUGUI _tapBadgeLabel;
        private Transform _playerListContainer;

        // Pause & Winner Overlays
        private GameObject _pauseOverlay;
        private GameObject _winnerOverlay;
        private UnityEngine.UI.Image _winnerAvatar;
        private TextMeshProUGUI _winnerTitleText;
        private TextMeshProUGUI _winnerStatsText;
        private RectTransform _winnerAvatarBounce;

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
        }

        public void BuildLandscapeHud()
        {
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

            // 1. TOP BAR (Sound toggle, Game Status Banner, Pause button) — Top 11%
            TopBarRect = SnackUiFactory.CreatePanel(safeRoot, "TopBar", new Color(0.39f, 0.21f, 0.09f, 0.92f));
            SetAnchored(TopBarRect, new Vector2(0.015f, 0.885f), new Vector2(0.985f, 0.985f));

            var soundBtn = SnackUiFactory.CreateCartoonButton(TopBarRect, "SoundToggleBtn", "SFX: ON", SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 24f);
            SetAnchored(soundBtn.GetComponent<RectTransform>(), new Vector2(0.01f, 0.14f), new Vector2(0.14f, 0.86f));
            _soundBtnLabel = soundBtn.GetComponentInChildren<TextMeshProUGUI>();
            soundBtn.onClick.AddListener(HandleSoundToggle);

            _topStatusLabel = SnackUiFactory.CreateText(TopBarRect, "GameStatusBanner", "THE SNACK & LADDER — Roll the dice and move!", 30f, SnackPalette.CreamLight);
            SetAnchored(_topStatusLabel.rectTransform, new Vector2(0.16f, 0.10f), new Vector2(0.84f, 0.90f));

            var pauseBtn = SnackUiFactory.CreateCartoonButton(TopBarRect, "PauseBtn", "PAUSE", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 24f);
            SetAnchored(pauseBtn.GetComponent<RectTransform>(), new Vector2(0.86f, 0.14f), new Vector2(0.99f, 0.86f));
            pauseBtn.onClick.AddListener(HandlePauseClicked);

            // 2. LEFT RAIL (Player character icons, names, current highlight, turn & connection status) — Left 21%
            LeftRailRect = SnackUiFactory.CreatePanel(safeRoot, "LeftPlayerRail", new Color(0.39f, 0.21f, 0.09f, 0.78f));
            SetAnchored(LeftRailRect, new Vector2(0.015f, 0.025f), new Vector2(0.225f, 0.865f));

            var playersHeader = SnackUiFactory.CreateText(LeftRailRect, "PlayersHeader", "PLAYERS", 24f, SnackPalette.GoldenYellow);
            SetAnchored(playersHeader.rectTransform, new Vector2(0.06f, 0.91f), new Vector2(0.94f, 0.98f));

            var listGo = new GameObject("PlayerCardList", typeof(RectTransform), typeof(VerticalLayoutGroup));
            listGo.transform.SetParent(LeftRailRect, false);
            SetAnchored(listGo.GetComponent<RectTransform>(), new Vector2(0.05f, 0.03f), new Vector2(0.95f, 0.89f));
            var vlg = listGo.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 14f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;
            _playerListContainer = listGo.transform;

            // 3. CENTER SAFE BOARD VIEWPORT (Transparent framing reference for BoardCameraFitter — guarantees ZERO UI overlap!)
            var centerGo = new GameObject("CenterBoardViewport", typeof(RectTransform));
            centerGo.transform.SetParent(safeRoot, false);
            BoardViewportRect = centerGo.GetComponent<RectTransform>();
            SetAnchored(BoardViewportRect, new Vector2(0.235f, 0.025f), new Vector2(0.765f, 0.865f));

            // 4. RIGHT DICE DOCK (Large Dice Button, Result Badge, Instruction Pill) — Right 21%
            RightDockRect = SnackUiFactory.CreatePanel(safeRoot, "RightDiceDock", new Color(0.39f, 0.21f, 0.09f, 0.82f));
            SetAnchored(RightDockRect, new Vector2(0.775f, 0.025f), new Vector2(0.985f, 0.865f));

            var instrCard = SnackUiFactory.CreatePanel(RightDockRect, "InstructionCard", SnackPalette.CreamLight);
            SetAnchored(instrCard, new Vector2(0.07f, 0.76f), new Vector2(0.93f, 0.95f));
            _instructionText = SnackUiFactory.CreateText(instrCard, "InstructionText", "Roll the dice and move!", 24f, SnackPalette.InkBrown);
            SnackUiFactory.StretchFull(_instructionText.rectTransform, 12f);

            // Large Easy-to-Tap Dice Button (keeps clean warm face even while non-interactable)
            var dicePlate = SnackUiFactory.CreatePanel(RightDockRect, "DicePlate", SnackPalette.CreamWarm, raycast: true);
            SetAnchored(dicePlate, new Vector2(0.08f, 0.28f), new Vector2(0.92f, 0.72f));
            _diceButton = dicePlate.gameObject.AddComponent<UnityEngine.UI.Button>();
            var diceBtnColors = _diceButton.colors;
            diceBtnColors.normalColor = Color.white;
            diceBtnColors.highlightedColor = new Color(1.03f, 1.03f, 1.03f, 1f);
            diceBtnColors.pressedColor = new Color(0.94f, 0.94f, 0.94f, 1f);
            diceBtnColors.disabledColor = new Color(0.96f, 0.93f, 0.88f, 0.95f);
            _diceButton.colors = diceBtnColors;
            dicePlate.gameObject.AddComponent<UiButtonFeedback>();

            var diceImgGo = new GameObject("DiceFaceImage", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            diceImgGo.transform.SetParent(dicePlate, false);
            SetAnchored(diceImgGo.GetComponent<RectTransform>(), new Vector2(0.12f, 0.24f), new Vector2(0.88f, 0.92f));
            _diceFaceImg = diceImgGo.GetComponent<UnityEngine.UI.Image>();
            _diceFaceImg.preserveAspect = true;
            _diceFaceImg.raycastTarget = false;

            var tapBadge = SnackUiFactory.CreatePanel(dicePlate, "TapBadge", SnackPalette.BrightGreen);
            SetAnchored(tapBadge, new Vector2(0.08f, 0.05f), new Vector2(0.92f, 0.22f));
            _tapBadgeImage = tapBadge.GetComponent<UnityEngine.UI.Image>();
            _tapBadgeLabel = SnackUiFactory.CreateText(tapBadge, "TapLabel", "TAP TO ROLL", 24f, Color.white);
            SnackUiFactory.StretchFull(_tapBadgeLabel.rectTransform, 4f);

            var resultCard = SnackUiFactory.CreatePanel(RightDockRect, "DiceResultBadge", SnackPalette.GoldenYellow);
            SetAnchored(resultCard, new Vector2(0.14f, 0.06f), new Vector2(0.86f, 0.23f));
            var resTitle = SnackUiFactory.CreateText(resultCard, "ResTitle", "LAST ROLL", 18f, SnackPalette.InkBrown);
            SetAnchored(resTitle.rectTransform, new Vector2(0.05f, 0.62f), new Vector2(0.95f, 0.94f));
            _diceValueText = SnackUiFactory.CreateText(resultCard, "ResValue", "-", 44f, SnackPalette.InkBrown);
            SetAnchored(_diceValueText.rectTransform, new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.66f));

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

            var card = SnackUiFactory.CreatePanel(scrim.transform, "PauseCard", SnackPalette.CreamLight);
            SetAnchored(card, new Vector2(0.28f, 0.14f), new Vector2(0.72f, 0.86f));

            var title = SnackUiFactory.CreateText(card, "PauseTitle", "GAME PAUSED", 46f, SnackPalette.InkBrown);
            SetAnchored(title.rectTransform, new Vector2(0.08f, 0.78f), new Vector2(0.92f, 0.92f));

            var resumeBtn = SnackUiFactory.CreateCartoonButton(card, "ResumeBtn", "RESUME", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 34f);
            SetAnchored(resumeBtn.GetComponent<RectTransform>(), new Vector2(0.14f, 0.57f), new Vector2(0.86f, 0.72f));
            resumeBtn.onClick.AddListener(HandleResumeClicked);

            var restartBtn = SnackUiFactory.CreateCartoonButton(card, "RestartBtn", "RESTART MATCH", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 30f);
            SetAnchored(restartBtn.GetComponent<RectTransform>(), new Vector2(0.14f, 0.39f), new Vector2(0.86f, 0.53f));
            restartBtn.onClick.AddListener(HandleRestartClicked);

            var menuBtn = SnackUiFactory.CreateCartoonButton(card, "QuitLobbyBtn", "SAVE & MAIN MENU", SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white, 28f);
            SetAnchored(menuBtn.GetComponent<RectTransform>(), new Vector2(0.14f, 0.19f), new Vector2(0.86f, 0.34f));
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

            var card = SnackUiFactory.CreatePanel(scrim.transform, "WinnerCard", SnackPalette.CreamLight);
            SetAnchored(card, new Vector2(0.22f, 0.08f), new Vector2(0.78f, 0.92f));

            var crownBanner = SnackUiFactory.CreatePanel(card, "CrownBanner", SnackPalette.GoldenYellow);
            SetAnchored(crownBanner, new Vector2(0.10f, 0.80f), new Vector2(0.90f, 0.94f));
            _winnerTitleText = SnackUiFactory.CreateText(crownBanner, "WinnerTitle", "WINNER!", 42f, SnackPalette.InkBrown);
            SnackUiFactory.StretchFull(_winnerTitleText.rectTransform, 8f);

            var stage = new GameObject("WinnerAvatarStage", typeof(RectTransform));
            stage.transform.SetParent(card, false);
            SetAnchored(stage.GetComponent<RectTransform>(), new Vector2(0.32f, 0.42f), new Vector2(0.68f, 0.77f));

            var avGo = new GameObject("WinnerAvatar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            avGo.transform.SetParent(stage.transform, false);
            _winnerAvatarBounce = avGo.GetComponent<RectTransform>();
            _winnerAvatarBounce.anchorMin = new Vector2(0.5f, 0.5f);
            _winnerAvatarBounce.anchorMax = new Vector2(0.5f, 0.5f);
            _winnerAvatarBounce.sizeDelta = new Vector2(240f, 240f);
            _winnerAvatar = avGo.GetComponent<UnityEngine.UI.Image>();
            _winnerAvatar.preserveAspect = true;
            _winnerAvatar.raycastTarget = false;

            _winnerStatsText = SnackUiFactory.CreateText(card, "WinnerStats", "Finished on Square 100!", 28f, SnackPalette.InkBrownMuted);
            SetAnchored(_winnerStatsText.rectTransform, new Vector2(0.08f, 0.25f), new Vector2(0.92f, 0.40f));

            var rematchBtn = SnackUiFactory.CreateCartoonButton(card, "RematchBtn", "PLAY AGAIN", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 34f);
            SetAnchored(rematchBtn.GetComponent<RectTransform>(), new Vector2(0.08f, 0.06f), new Vector2(0.48f, 0.20f));
            rematchBtn.onClick.AddListener(HandleRestartClicked);

            var lobbyBtn = SnackUiFactory.CreateCartoonButton(card, "WinnerLobbyBtn", "MAIN LOBBY", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 34f);
            SetAnchored(lobbyBtn.GetComponent<RectTransform>(), new Vector2(0.52f, 0.06f), new Vector2(0.92f, 0.20f));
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
        }

        private static PlayerCardView CreatePlayerCardWidget(Transform parent)
        {
            RectTransform root = SnackUiFactory.CreatePanel(parent, "PlayerCard", SnackPalette.CreamLight);
            var view = root.gameObject.AddComponent<PlayerCardView>();

            // Highlight Border Frame
            RectTransform borderRt = SnackUiFactory.CreatePanel(root, "HighlightBorder", SnackPalette.GoldenYellow);
            SnackUiFactory.StretchFull(borderRt, -4f);
            borderRt.SetAsFirstSibling();
            var borderImg = borderRt.GetComponent<UnityEngine.UI.Image>();
            borderImg.enabled = false;

            var innerFace = SnackUiFactory.CreatePanel(root, "InnerFace", SnackPalette.CreamLight);
            SnackUiFactory.StretchFull(innerFace, 4f);

            var avGo = new GameObject("Avatar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            avGo.transform.SetParent(innerFace, false);
            SetAnchored(avGo.GetComponent<RectTransform>(), new Vector2(0.04f, 0.14f), new Vector2(0.32f, 0.86f));
            var avImg = avGo.GetComponent<UnityEngine.UI.Image>();
            avImg.preserveAspect = true;
            avImg.raycastTarget = false;

            var connGo = new GameObject("ConnDot", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            connGo.transform.SetParent(innerFace, false);
            var connRt = connGo.GetComponent<RectTransform>();
            connRt.anchorMin = new Vector2(0.90f, 0.78f);
            connRt.anchorMax = new Vector2(0.97f, 0.92f);
            connRt.offsetMin = Vector2.zero;
            connRt.offsetMax = Vector2.zero;
            var connImg = connGo.GetComponent<UnityEngine.UI.Image>();
            connImg.sprite = SnackUiFactory.GetCircleSprite();
            connImg.raycastTarget = false;

            var nameTxt = SnackUiFactory.CreateText(innerFace, "Name", "Player", 23f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(nameTxt.rectTransform, new Vector2(0.35f, 0.54f), new Vector2(0.90f, 0.90f));

            var sqTxt = SnackUiFactory.CreateText(innerFace, "Square", "SQ 1", 22f, SnackPalette.WarmOrangeDark, TextAlignmentOptions.MidlineLeft);
            SetAnchored(sqTxt.rectTransform, new Vector2(0.35f, 0.24f), new Vector2(0.68f, 0.56f));

            var stTxt = SnackUiFactory.CreateText(innerFace, "Status", "Waiting", 19f, SnackPalette.InkBrownMuted, TextAlignmentOptions.MidlineLeft);
            SetAnchored(stTxt.rectTransform, new Vector2(0.35f, 0.04f), new Vector2(0.95f, 0.30f));

            view.BindReferences(innerFace.GetComponent<UnityEngine.UI.Image>(), borderImg, avImg, connImg, nameTxt, sqTxt, stTxt);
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
        }

        private void HandleMatchStarted(MatchConfig config)
        {
            if (_pauseOverlay != null) _pauseOverlay.SetActive(false);
            if (_winnerOverlay != null) _winnerOverlay.SetActive(false);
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

            if (_tapBadgeImage != null && _tapBadgeLabel != null)
            {
                PlayerController active = playerManager != null ? playerManager.GetPlayer(activeIndex) : null;
                bool canRoll = _matchController != null && _matchController.CanLocalHumanRoll && phase == TurnPhase.WaitingForRoll;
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
        }

        private void HandleMatchWon(int winnerIndex, int totalMoves)
        {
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
            _winnerOverlay.SetActive(true);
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
            if (_pauseOverlay != null) _pauseOverlay.SetActive(false);
            if (_winnerOverlay != null) _winnerOverlay.SetActive(false);
            _matchController?.RestartMatch();
        }

        private void HandleQuitToLobby()
        {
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
