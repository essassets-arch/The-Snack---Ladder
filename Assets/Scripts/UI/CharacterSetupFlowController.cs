using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Monetization;
using SnackAndLadder.Players;
using SnackAndLadder.Saving;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Controls Screens 6 &amp; 7 inside CharacterSelection.unity with full responsive Portrait + Landscape layouts:
    /// 6. Character Selection (Wood-framed Hero Mascot Pedestal + Illustrated 2x2 Snack Portrait Cards with Selected Glow &amp; Pill)
    /// 7. Local Multiplayer &amp; AI Setup (2-4 players with live character medallions, segmented Player Count &amp; AI Difficulty pills)
    /// Zero fixed-pixel GridLayoutGroup overflow; dynamically adapts if screen orientation/aspect changes.
    /// </summary>
    public sealed class CharacterSetupFlowController : MonoBehaviour
    {
        [SerializeField] private List<CharacterConfigSO> characters = new List<CharacterConfigSO>();

        private GameObject _charSelectPanel;
        private GameObject _localSetupPanel;
        private bool _showingLocalSetup;
        private bool _lastBuiltLandscape;
        private bool _hasBuiltOnce;

        // Character Selection UI state
        private int _selectedCharIndex;
        private UnityEngine.UI.Image _previewImage;
        private UnityEngine.UI.Image _previewHaloDisc;
        private UnityEngine.UI.Image _previewNameRibbonBg;
        private TextMeshProUGUI _previewNameText;
        private TextMeshProUGUI _previewTaglineText;
        private RectTransform _previewBounceTarget;
        private readonly UnityEngine.UI.Image[] _cardGlowBorders = new UnityEngine.UI.Image[4];
        private readonly GameObject[] _cardSelectedBadges = new GameObject[4];
        private readonly RectTransform[] _cardTransforms = new RectTransform[4];

        // Local Setup UI state
        private int _playerCount = 2;
        private AIDifficulty _aiDifficulty = AIDifficulty.Medium;
        private GameModeType _mode = GameModeType.LocalMultiplayer;
        private readonly string[] _cachedNames = { "", "", "", "" };
        private readonly TMP_InputField[] _nameInputs = new TMP_InputField[4];
        private readonly GameObject[] _playerRows = new GameObject[4];
        private readonly UnityEngine.UI.Image[] _slotAvatarIcons = new UnityEngine.UI.Image[4];
        private readonly UnityEngine.UI.Image[] _slotAvatarDiscs = new UnityEngine.UI.Image[4];
        private readonly TextMeshProUGUI[] _roleLabels = new TextMeshProUGUI[4];
        private readonly UnityEngine.UI.Image[] _roleFaceImages = new UnityEngine.UI.Image[4];
        private readonly UnityEngine.UI.Image[] _roleShadowImages = new UnityEngine.UI.Image[4];
        private readonly bool[] _slotIsAI = new bool[4];
        private readonly UnityEngine.UI.Image[] _countGlows = new UnityEngine.UI.Image[3];
        private readonly UnityEngine.UI.Image[] _diffGlows = new UnityEngine.UI.Image[3];
        private TextMeshProUGUI _countHeaderText;
        private TextMeshProUGUI _difficultyValueText;
        private GameObject _difficultyRow;

        public void SetCharacters(List<CharacterConfigSO> list) => characters = list ?? new List<CharacterConfigSO>();

        private void Start()
        {
            GameManager.EnsureExists();
            UIManager.EnsureExists();
            OrientationManager.Instance?.SetPortraitMode();
            AdMobManager.Instance?.SetSurface(AdPlacementSurface.CharacterSelection);

            LoadFallbackCharacters();
            _mode = GameManager.Instance != null ? GameManager.Instance.PendingSelectedMode : GameModeType.LocalMultiplayer;

            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : new PlayerProfileData();
            _selectedCharIndex = Mathf.Clamp(profile.FavoriteCharacterId, 0, Mathf.Max(0, characters.Count - 1));

            bool defaultBots = _mode == GameModeType.PlayAgainstAI;
            for (int i = 0; i < 4; i++)
            {
                _slotIsAI[i] = defaultBots && i > 0;
            }
            SeedDefaultPlayerNames();

            RebuildResponsiveUI(IsLandscapeNow());
            ShowCharacterSelectionStep();
        }

        private void Update()
        {
            bool isLandscape = IsLandscapeNow();
            if (_hasBuiltOnce && isLandscape != _lastBuiltLandscape)
            {
                CaptureTypedNames();
                RebuildResponsiveUI(isLandscape);
                if (_showingLocalSetup)
                {
                    if (_charSelectPanel != null) _charSelectPanel.SetActive(false);
                    if (_localSetupPanel != null) _localSetupPanel.SetActive(true);
                    ApplyCachedNamesToInputs();
                    RefreshSlotsUI();
                    RefreshSegmentedGlows();
                }
                else
                {
                    ShowCharacterSelectionStep();
                }
            }

            if (_previewBounceTarget != null && _charSelectPanel != null && _charSelectPanel.activeSelf)
            {
                float t = Time.unscaledTime;
                float y = Mathf.Sin(t * 3.8f) * 10f;
                _previewBounceTarget.anchoredPosition = new Vector2(0f, y);

                if (_selectedCharIndex >= 0 && _selectedCharIndex < _cardGlowBorders.Length && _cardGlowBorders[_selectedCharIndex] != null)
                {
                    float pulse = 0.72f + Mathf.Sin(t * 5.0f) * 0.28f;
                    _cardGlowBorders[_selectedCharIndex].color = new Color(
                        SnackPalette.GoldenYellow.r,
                        SnackPalette.GoldenYellow.g,
                        SnackPalette.GoldenYellow.b,
                        pulse);
                }
            }
        }

        private bool IsLandscapeNow() => Screen.width > Screen.height;

        private void RebuildResponsiveUI(bool landscape)
        {
            _lastBuiltLandscape = landscape;
            _hasBuiltOnce = true;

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

            BuildCharacterSelectionPanel(safeRoot, landscape);
            BuildLocalSetupPanel(safeRoot, landscape);
        }

        // Screen 6: Character Selection (Illustrated 2.5D Cards + Spotlight Hero Pedestal)
        private void BuildCharacterSelectionPanel(Transform parent, bool landscape)
        {
            _charSelectPanel = new GameObject("Panel_CharacterSelect", typeof(RectTransform));
            _charSelectPanel.transform.SetParent(parent, false);
            SnackUiFactory.StretchFull(_charSelectPanel.GetComponent<RectTransform>());

            BuildHeader(_charSelectPanel.transform, "PICK YOUR SNACK", landscape,
                () => GameManager.Instance.LoadMainMenu(AppScreenId.ModeSelection));

            var mainPlaque = SnackUiFactory.CreateWoodPlaque(_charSelectPanel.transform, "CharPlaque", SnackPalette.CreamLight, 10f);
            SetAnchored(mainPlaque.root,
                landscape ? new Vector2(0.04f, 0.115f) : new Vector2(0.04f, 0.115f),
                landscape ? new Vector2(0.96f, 0.875f) : new Vector2(0.96f, 0.880f));

            RectTransform cardFace = mainPlaque.face;

            // --- HERO SPOTLIGHT PEDESTAL ---
            var stagePlaque = SnackUiFactory.CreateWoodPlaque(cardFace, "PreviewStage", SnackPalette.CreamWarm, 6f);
            SetAnchored(stagePlaque.root,
                landscape ? new Vector2(0.025f, 0.045f) : new Vector2(0.04f, 0.565f),
                landscape ? new Vector2(0.435f, 0.955f) : new Vector2(0.96f, 0.965f));
            SnackUiFactory.AddGlossStrip(stagePlaque.face, 0.14f);

            // Spotlight glowing circle behind mascot
            var spotlightSlot = new GameObject("SpotlightArea", typeof(RectTransform));
            spotlightSlot.transform.SetParent(stagePlaque.face, false);
            SetAnchored(spotlightSlot.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.10f, 0.34f) : new Vector2(0.18f, 0.36f),
                landscape ? new Vector2(0.90f, 0.93f) : new Vector2(0.82f, 0.94f));

            var haloGo = new GameObject("HeroHaloDisc", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(AspectRatioFitter));
            haloGo.transform.SetParent(spotlightSlot.transform, false);
            SnackUiFactory.StretchFull(haloGo.GetComponent<RectTransform>(), 8f);
            haloGo.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            _previewHaloDisc = haloGo.GetComponent<UnityEngine.UI.Image>();
            _previewHaloDisc.sprite = SnackUiFactory.GetCircleSprite();
            _previewHaloDisc.color = new Color(SnackPalette.CoralRed.r, SnackPalette.CoralRed.g, SnackPalette.CoralRed.b, 0.24f);
            _previewHaloDisc.raycastTarget = false;

            var haloRingGo = new GameObject("HeroGoldenRing", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(AspectRatioFitter));
            haloRingGo.transform.SetParent(spotlightSlot.transform, false);
            SnackUiFactory.StretchFull(haloRingGo.GetComponent<RectTransform>(), 4f);
            haloRingGo.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            var ringImg = haloRingGo.GetComponent<UnityEngine.UI.Image>();
            ringImg.sprite = SnackUiFactory.GetRingSprite();
            ringImg.color = new Color(SnackPalette.GoldenYellow.r, SnackPalette.GoldenYellow.g, SnackPalette.GoldenYellow.b, 0.72f);
            ringImg.raycastTarget = false;

            // Animated Mascot Image (Aspect-fit inside spotlight, never clips!)
            var mascotContainer = new GameObject("MascotBounceHolder", typeof(RectTransform));
            mascotContainer.transform.SetParent(spotlightSlot.transform, false);
            SnackUiFactory.StretchFull(mascotContainer.GetComponent<RectTransform>(), 14f);
            _previewBounceTarget = mascotContainer.GetComponent<RectTransform>();

            var imgGo = new GameObject("PreviewSprite", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            imgGo.transform.SetParent(mascotContainer.transform, false);
            SnackUiFactory.StretchFull(imgGo.GetComponent<RectTransform>());
            _previewImage = imgGo.GetComponent<UnityEngine.UI.Image>();
            _previewImage.preserveAspect = true;
            _previewImage.raycastTarget = false;

            // Colored Name Ribbon + Tagline Pill
            var nameRibbon = SnackUiFactory.CreatePill(stagePlaque.face, "NameRibbon", SnackPalette.CoralRed);
            SetAnchored(nameRibbon, new Vector2(0.08f, 0.165f), new Vector2(0.92f, 0.305f));
            SnackUiFactory.AddGlossStrip(nameRibbon, 0.22f);
            _previewNameRibbonBg = nameRibbon.GetComponent<UnityEngine.UI.Image>();
            _previewNameText = SnackUiFactory.CreateText(nameRibbon, "CharName", "BURGER BUDDY", landscape ? 30f : 34f, Color.white);
            SnackUiFactory.StretchFull(_previewNameText.rectTransform, 8f);

            var tagPill = SnackUiFactory.CreatePill(stagePlaque.face, "TaglinePill", new Color(1f, 0.98f, 0.93f, 0.90f));
            SetAnchored(tagPill, new Vector2(0.08f, 0.045f), new Vector2(0.92f, 0.145f));
            _previewTaglineText = SnackUiFactory.CreateText(tagPill, "CharTag", "Sizzling & Unstoppable!", landscape ? 20f : 23f, SnackPalette.InkBrownMuted, TextAlignmentOptions.Center, FontStyles.Italic);
            SnackUiFactory.StretchFull(_previewTaglineText.rectTransform, 6f);

            // --- RIGHT / MIDDLE SELECTION DECK (2x2 Illustrated Portrait Cards — PURE RELATIVE ANCHORS!) ---
            var deckGo = new GameObject("CharacterSelectionDeck", typeof(RectTransform));
            deckGo.transform.SetParent(cardFace, false);
            RectTransform deckRt = deckGo.GetComponent<RectTransform>();
            SetAnchored(deckRt,
                landscape ? new Vector2(0.460f, 0.045f) : new Vector2(0.04f, 0.035f),
                landscape ? new Vector2(0.975f, 0.955f) : new Vector2(0.96f, 0.545f));

            if (landscape)
            {
                var deckTitle = SnackUiFactory.CreateHeaderRibbon(deckRt, "RosterRibbon", "CHOOSE YOUR HERO",
                    SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 22f);
                SetAnchored(deckTitle, new Vector2(0.10f, 0.885f), new Vector2(0.90f, 0.990f));
            }

            // 2x2 Cards Container
            var gridContainer = new GameObject("CharacterGrid", typeof(RectTransform));
            gridContainer.transform.SetParent(deckRt, false);
            RectTransform gridRt = gridContainer.GetComponent<RectTransform>();
            SetAnchored(gridRt,
                landscape ? new Vector2(0.00f, 0.195f) : new Vector2(0.00f, 0.215f),
                landscape ? new Vector2(1.00f, 0.855f) : new Vector2(1.00f, 0.990f));

            string[] labels = { "Burger Buddy", "Donut Dude", "French Fry", "Pizza Pop" };
            Color[] fills = { SnackPalette.CoralRed, SnackPalette.SkyBlue, SnackPalette.GoldenYellow, SnackPalette.BrightGreen };
            Color[] darks = { SnackPalette.CoralRedDark, SnackPalette.SkyBlueDark, SnackPalette.GoldenYellowDark, SnackPalette.BrightGreenDark };

            // Normalized 2x2 grid slots: mathematically guaranteed zero overlap on EVERY resolution!
            Vector2[] slotMins =
            {
                new Vector2(0.00f, 0.525f), new Vector2(0.515f, 0.525f),
                new Vector2(0.00f, 0.00f),  new Vector2(0.515f, 0.00f)
            };
            Vector2[] slotMaxs =
            {
                new Vector2(0.485f, 1.00f), new Vector2(1.00f, 1.00f),
                new Vector2(0.485f, 0.475f), new Vector2(1.00f, 0.475f)
            };

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                Sprite art = (i < characters.Count && characters[i] != null)
                    ? (characters[i].TokenSprite != null ? characters[i].TokenSprite : characters[i].PortraitSprite)
                    : null;
                Color primary = (i < characters.Count && characters[i] != null) ? characters[i].PrimaryColor : fills[i];
                Color dark = (i < characters.Count && characters[i] != null) ? characters[i].AccentColor : darks[i];
                string dispName = (i < characters.Count && characters[i] != null) ? characters[i].DisplayName : labels[i];

                BuildIllustratedCharacterCard(gridRt, idx, dispName, primary, dark, art, slotMins[i], slotMaxs[i]);
            }

            // Primary CTA Button cleanly anchored below the 2x2 grid with generous breathing gap!
            var nextBtn = SnackUiFactory.CreateCartoonButton(deckRt, "NextToSetupBtn", "NEXT: MATCH SETUP  >",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, landscape ? 30f : 34f);
            SetAnchored(nextBtn.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.04f, 0.015f) : new Vector2(0.04f, 0.015f),
                landscape ? new Vector2(0.96f, 0.155f) : new Vector2(0.96f, 0.175f));
            nextBtn.onClick.AddListener(ShowLocalSetupStep);
        }

        private void BuildIllustratedCharacterCard(
            Transform parent,
            int idx,
            string displayName,
            Color primaryColor,
            Color darkColor,
            Sprite artSprite,
            Vector2 anchorMin,
            Vector2 anchorMax)
        {
            var cardGo = new GameObject($"CharBtn_{idx}", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button), typeof(UiButtonFeedback));
            cardGo.transform.SetParent(parent, false);
            var cardRt = cardGo.GetComponent<RectTransform>();
            SetAnchored(cardRt, anchorMin, anchorMax);
            _cardTransforms[idx] = cardRt;

            // Golden Selection Glow Frame (behind base)
            var glowRt = SnackUiFactory.CreatePanel(cardRt, "SelectedGlow", SnackPalette.GoldenYellow);
            SnackUiFactory.StretchFull(glowRt, -6f);
            var glowImg = glowRt.GetComponent<UnityEngine.UI.Image>();
            glowImg.enabled = false;
            _cardGlowBorders[idx] = glowImg;

            // Chunky 2.5D card bottom bevel
            var baseImg = cardGo.GetComponent<UnityEngine.UI.Image>();
            baseImg.sprite = SnackUiFactory.GetRoundedPanelSprite();
            baseImg.type = UnityEngine.UI.Image.Type.Sliced;
            baseImg.color = darkColor;
            baseImg.raycastTarget = true;

            // Raised colored body
            var face = SnackUiFactory.CreatePanel(cardRt, "Face", primaryColor);
            face.anchorMin = Vector2.zero;
            face.anchorMax = Vector2.one;
            face.offsetMin = new Vector2(0f, 8f);
            face.offsetMax = Vector2.zero;
            SnackUiFactory.AddGlossStrip(face, 0.24f);

            // Warm cream alcove holding the snack figurine medallion
            var alcove = SnackUiFactory.CreatePanel(face, "ArtAlcove", new Color(1f, 0.98f, 0.92f, 0.95f));
            SetAnchored(alcove, new Vector2(0.06f, 0.29f), new Vector2(0.94f, 0.93f));

            var medallionSlot = new GameObject("MedallionSlot", typeof(RectTransform));
            medallionSlot.transform.SetParent(alcove, false);
            SetAnchored(medallionSlot.GetComponent<RectTransform>(), new Vector2(0.08f, 0.05f), new Vector2(0.92f, 0.95f));
            var med = SnackUiFactory.CreateAvatarMedallion(medallionSlot.transform, "Medallion", Color.Lerp(primaryColor, Color.white, 0.35f));
            SnackUiFactory.StretchFull(med.root);
            if (artSprite != null)
            {
                med.iconImg.sprite = artSprite;
                med.iconImg.color = Color.white;
            }

            // Crisp bold character name plate across the bottom band
            Color labelColor = (idx == 2) ? SnackPalette.InkBrown : Color.white; // High contrast on Golden Yellow
            var nameTxt = SnackUiFactory.CreateText(face, "CharName", displayName, 22f, labelColor);
            SetAnchored(nameTxt.rectTransform, new Vector2(0.06f, 0.03f), new Vector2(0.94f, 0.27f));

            // "SELECTED" badge pill tucked cleanly in top-right corner without touching the medallion
            var selPill = SnackUiFactory.CreateBadgePill(face, "SelectedBadge", "SELECTED", SnackPalette.BrightGreen, Color.white, 13f);
            SetAnchored(selPill.root, new Vector2(0.62f, 0.78f), new Vector2(0.955f, 0.945f));
            selPill.root.gameObject.SetActive(false);
            _cardSelectedBadges[idx] = selPill.root.gameObject;

            var btn = cardGo.GetComponent<UnityEngine.UI.Button>();
            btn.targetGraphic = face.GetComponent<UnityEngine.UI.Image>();
            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.04f, 1.04f, 1.04f, 1f);
            colors.pressedColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            btn.colors = colors;
            btn.onClick.AddListener(() => SelectCharacter(idx));
        }

        // Screen 7: Local Multiplayer & AI Setup (Responsive Landscape 2-col & Portrait stacked)
        private void BuildLocalSetupPanel(Transform parent, bool landscape)
        {
            _localSetupPanel = new GameObject("Panel_LocalSetup", typeof(RectTransform));
            _localSetupPanel.transform.SetParent(parent, false);
            SnackUiFactory.StretchFull(_localSetupPanel.GetComponent<RectTransform>());

            string header = _mode == GameModeType.PlayAgainstAI ? "VS AI SETUP" : "LOCAL MULTIPLAYER";
            BuildHeader(_localSetupPanel.transform, header, landscape, ShowCharacterSelectionStep);

            var mainPlaque = SnackUiFactory.CreateWoodPlaque(_localSetupPanel.transform, "SetupPlaque", SnackPalette.CreamLight, 10f);
            SetAnchored(mainPlaque.root,
                landscape ? new Vector2(0.04f, 0.115f) : new Vector2(0.04f, 0.115f),
                landscape ? new Vector2(0.96f, 0.875f) : new Vector2(0.96f, 0.880f));
            RectTransform card = mainPlaque.face;

            // --- OPTIONS PANE (Player Count + AI Difficulty) ---
            var optionsPane = SnackUiFactory.CreatePanel(card, "OptionsPane", SnackPalette.CreamWarm);
            SetAnchored(optionsPane,
                landscape ? new Vector2(0.025f, 0.045f) : new Vector2(0.04f, 0.745f),
                landscape ? new Vector2(0.365f, 0.955f) : new Vector2(0.96f, 0.965f));

            // Player Count Section
            _countHeaderText = SnackUiFactory.CreateText(optionsPane, "CountLbl", "PLAYERS: 2", landscape ? 24f : 26f, SnackPalette.InkBrown,
                landscape ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
            SetAnchored(_countHeaderText.rectTransform,
                landscape ? new Vector2(0.06f, 0.82f) : new Vector2(0.04f, 0.56f),
                landscape ? new Vector2(0.94f, 0.94f) : new Vector2(0.42f, 0.92f));

            var countRow = new GameObject("CountRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            countRow.transform.SetParent(optionsPane, false);
            SetAnchored(countRow.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.06f, 0.65f) : new Vector2(0.44f, 0.56f),
                landscape ? new Vector2(0.94f, 0.79f) : new Vector2(0.96f, 0.92f));
            var chlg = countRow.GetComponent<HorizontalLayoutGroup>();
            chlg.spacing = 10f;
            chlg.childControlWidth = true;
            chlg.childControlHeight = true;
            for (int c = 2; c <= 4; c++)
            {
                int captured = c;
                var cBtn = SnackUiFactory.CreateCartoonButton(countRow.transform, $"Count_{c}", $"{c}P",
                    SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 24f);
                var glow = SnackUiFactory.CreatePanel(cBtn.transform, "SelGlow", SnackPalette.GoldenYellow);
                SnackUiFactory.StretchFull(glow, -4f);
                glow.SetAsFirstSibling();
                _countGlows[c - 2] = glow.GetComponent<UnityEngine.UI.Image>();
                cBtn.onClick.AddListener(() => SetPlayerCount(captured));
            }

            // AI Difficulty Section
            _difficultyRow = new GameObject("DifficultyRow", typeof(RectTransform));
            _difficultyRow.transform.SetParent(optionsPane, false);
            SetAnchored(_difficultyRow.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.06f, 0.30f) : new Vector2(0.04f, 0.08f),
                landscape ? new Vector2(0.94f, 0.58f) : new Vector2(0.96f, 0.46f));

            _difficultyValueText = SnackUiFactory.CreateText(_difficultyRow.transform, "DiffLbl", "AI: MEDIUM", landscape ? 22f : 24f, SnackPalette.InkBrown,
                landscape ? TextAlignmentOptions.Center : TextAlignmentOptions.MidlineLeft);
            SetAnchored(_difficultyValueText.rectTransform,
                landscape ? new Vector2(0f, 0.62f) : new Vector2(0f, 0f),
                landscape ? new Vector2(1f, 0.98f) : new Vector2(0.36f, 1f));

            var diffBtns = new GameObject("DiffButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            diffBtns.transform.SetParent(_difficultyRow.transform, false);
            SetAnchored(diffBtns.GetComponent<RectTransform>(),
                landscape ? new Vector2(0f, 0.08f) : new Vector2(0.38f, 0f),
                landscape ? new Vector2(1f, 0.56f) : new Vector2(1f, 1f));
            var dhlg = diffBtns.GetComponent<HorizontalLayoutGroup>();
            dhlg.spacing = 8f;
            dhlg.childControlWidth = true;
            dhlg.childControlHeight = true;

            (string label, AIDifficulty diff, Color fill, Color dark, Color txt)[] diffs =
            {
                ("EASY", AIDifficulty.Easy, SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white),
                ("MED", AIDifficulty.Medium, SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown),
                ("HARD", AIDifficulty.Hard, SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white)
            };
            for (int d = 0; d < diffs.Length; d++)
            {
                int dIdx = d;
                var dBtn = SnackUiFactory.CreateCartoonButton(diffBtns.transform, $"Diff_{diffs[d].label}", diffs[d].label,
                    diffs[d].fill, diffs[d].dark, diffs[d].txt, 21f);
                var glow = SnackUiFactory.CreatePanel(dBtn.transform, "SelGlow", SnackPalette.InkBrown);
                SnackUiFactory.StretchFull(glow, -4f);
                glow.SetAsFirstSibling();
                _diffGlows[dIdx] = glow.GetComponent<UnityEngine.UI.Image>();
                dBtn.onClick.AddListener(() => SetDifficulty(diffs[dIdx].diff));
            }

            if (landscape)
            {
                var tipBox = SnackUiFactory.CreatePanel(optionsPane, "QuickRulesTip", new Color(1f, 0.98f, 0.92f, 0.92f));
                SetAnchored(tipBox, new Vector2(0.06f, 0.05f), new Vector2(0.94f, 0.24f));
                var tipTxt = SnackUiFactory.CreateText(tipBox, "TipTxt", "Classic 10x10 Board\nExact 100 wins the race!", 18f, SnackPalette.InkBrownMuted);
                SnackUiFactory.StretchFull(tipTxt.rectTransform, 8f);
            }

            // --- PLAYER SLOTS + START BUTTON ---
            var slotsHost = new GameObject("SlotsAndStartHost", typeof(RectTransform));
            slotsHost.transform.SetParent(card, false);
            SetAnchored(slotsHost.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.390f, 0.045f) : new Vector2(0.04f, 0.035f),
                landscape ? new Vector2(0.975f, 0.955f) : new Vector2(0.96f, 0.725f));

            var slotsRoot = new GameObject("PlayerSlots", typeof(RectTransform), typeof(VerticalLayoutGroup));
            slotsRoot.transform.SetParent(slotsHost.transform, false);
            SetAnchored(slotsRoot.GetComponent<RectTransform>(), new Vector2(0f, 0.21f), new Vector2(1f, 1.00f));
            var svlg = slotsRoot.GetComponent<VerticalLayoutGroup>();
            svlg.spacing = 12f;
            svlg.childAlignment = TextAnchor.UpperCenter;
            svlg.childControlWidth = true;
            svlg.childControlHeight = true;
            svlg.childForceExpandWidth = true;
            svlg.childForceExpandHeight = false;

            string[] defaultNames = { "Player 1", "Player 2", "Player 3", "Player 4" };
            for (int i = 0; i < 4; i++)
            {
                int slot = i;
                var row = SnackUiFactory.CreatePanel(slotsRoot.transform, $"Slot_{i + 1}", SnackPalette.CreamWarm);
                var rowLe = row.gameObject.AddComponent<LayoutElement>();
                rowLe.minHeight = landscape ? 82f : 112f;
                rowLe.preferredHeight = landscape ? 98f : 132f;
                rowLe.flexibleHeight = 0f;
                _playerRows[i] = row.gameObject;

                // Live Character Medallion on the left of each player slot
                var avSlot = new GameObject("SlotAvatar", typeof(RectTransform));
                avSlot.transform.SetParent(row, false);
                SetAnchored(avSlot.GetComponent<RectTransform>(), new Vector2(0.02f, 0.10f), new Vector2(0.145f, 0.90f));
                var med = SnackUiFactory.CreateAvatarMedallion(avSlot.transform, "Med", SnackPalette.WarmOrange);
                SnackUiFactory.StretchFull(med.root);
                _slotAvatarDiscs[i] = med.discImg;
                _slotAvatarIcons[i] = med.iconImg;

                _nameInputs[i] = SnackUiFactory.CreateInputField(row, $"NameInput_{i}", defaultNames[i], landscape ? 24f : 26f, 15);
                SetAnchored(_nameInputs[i].GetComponent<RectTransform>(), new Vector2(0.165f, 0.14f), new Vector2(0.695f, 0.86f));
                _nameInputs[i].onValueChanged.AddListener(val => _cachedNames[slot] = val);

                var roleBtn = SnackUiFactory.CreateCartoonButton(row, $"RoleBtn_{i}", i == 0 ? "HUMAN" : "AI BOT",
                    i == 0 ? SnackPalette.BrightGreen : SnackPalette.SkyBlue,
                    i == 0 ? SnackPalette.BrightGreenDark : SnackPalette.SkyBlueDark,
                    Color.white, 21f);
                SetAnchored(roleBtn.GetComponent<RectTransform>(), new Vector2(0.72f, 0.14f), new Vector2(0.975f, 0.86f));
                _roleLabels[i] = roleBtn.GetComponentInChildren<TextMeshProUGUI>();
                Transform rExtrude = roleBtn.transform.Find("ExtrudeBase");
                _roleShadowImages[i] = rExtrude != null ? rExtrude.GetComponent<UnityEngine.UI.Image>() : roleBtn.GetComponent<UnityEngine.UI.Image>();
                Transform rFace = roleBtn.transform.Find("Face");
                _roleFaceImages[i] = rFace != null ? rFace.GetComponent<UnityEngine.UI.Image>() : null;
                if (i == 0)
                {
                    roleBtn.interactable = false;
                }
                else
                {
                    roleBtn.onClick.AddListener(() => ToggleSlotAI(slot));
                }
            }

            var startBtn = SnackUiFactory.CreateCartoonButton(slotsHost.transform, "StartMatchBtn", "START GAME!",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, landscape ? 36f : 40f);
            SetAnchored(startBtn.GetComponent<RectTransform>(), new Vector2(0.04f, 0.01f), new Vector2(0.96f, 0.165f));
            startBtn.onClick.AddListener(HandleLaunchLocalMatch);
        }

        private void ShowCharacterSelectionStep()
        {
            _showingLocalSetup = false;
            if (_charSelectPanel != null) _charSelectPanel.SetActive(true);
            if (_localSetupPanel != null) _localSetupPanel.SetActive(false);
            SelectCharacter(_selectedCharIndex);
        }

        private void ShowLocalSetupStep()
        {
            _showingLocalSetup = true;
            if (_charSelectPanel != null) _charSelectPanel.SetActive(false);
            if (_localSetupPanel != null) _localSetupPanel.SetActive(true);

            SeedDefaultPlayerNames();
            ApplyCachedNamesToInputs();
            SetPlayerCount(_playerCount);
            SetDifficulty(_aiDifficulty);
            RefreshSlotsUI();
            RefreshSegmentedGlows();
        }

        private void SeedDefaultPlayerNames()
        {
            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : null;
            string p1Name = (profile != null && !string.IsNullOrWhiteSpace(profile.DisplayName)) ? profile.DisplayName : "Player 1";
            string[] snackNames = { "Burger Buddy", "Donut Dude", "French Fry", "Pizza Pop" };

            for (int i = 0; i < 4; i++)
            {
                int charIdx = (_selectedCharIndex + i) % 4;
                _cachedNames[i] = i == 0 ? p1Name : (_slotIsAI[i] ? $"{snackNames[charIdx]} (Bot)" : $"Player {i + 1}");
            }
        }

        private void CaptureTypedNames()
        {
            for (int i = 0; i < 4; i++)
            {
                if (_nameInputs[i] != null && !string.IsNullOrWhiteSpace(_nameInputs[i].text))
                {
                    _cachedNames[i] = _nameInputs[i].text;
                }
            }
        }

        private void ApplyCachedNamesToInputs()
        {
            for (int i = 0; i < 4; i++)
            {
                if (_nameInputs[i] != null) _nameInputs[i].SetTextWithoutNotify(_cachedNames[i]);
            }
        }

        private void SelectCharacter(int index)
        {
            _selectedCharIndex = Mathf.Clamp(index, 0, Mathf.Max(0, characters.Count - 1));
            if (GameManager.Instance != null)
            {
                GameManager.Instance.SelectedPrimaryCharacter = (SnackCharacterId)_selectedCharIndex;
            }
            if (characters.Count > _selectedCharIndex && characters[_selectedCharIndex] != null)
            {
                CharacterConfigSO cfg = characters[_selectedCharIndex];
                if (_previewImage != null)
                {
                    _previewImage.sprite = cfg.TokenSprite != null ? cfg.TokenSprite : cfg.PortraitSprite;
                    _previewImage.color = Color.white;
                }
                if (_previewHaloDisc != null)
                {
                    _previewHaloDisc.color = new Color(cfg.PrimaryColor.r, cfg.PrimaryColor.g, cfg.PrimaryColor.b, 0.25f);
                }
                if (_previewNameRibbonBg != null)
                {
                    _previewNameRibbonBg.color = cfg.PrimaryColor;
                }
                if (_previewNameText != null)
                {
                    _previewNameText.text = cfg.DisplayName.ToUpperInvariant();
                    _previewNameText.color = (_selectedCharIndex == 2) ? SnackPalette.InkBrown : Color.white;
                }
                if (_previewTaglineText != null) _previewTaglineText.text = cfg.Tagline;
            }

            // Update card selection highlight borders, badges & gentle pop scale
            for (int i = 0; i < 4; i++)
            {
                bool sel = i == _selectedCharIndex;
                if (_cardGlowBorders[i] != null) _cardGlowBorders[i].enabled = sel;
                if (_cardSelectedBadges[i] != null) _cardSelectedBadges[i].SetActive(sel);
                if (_cardTransforms[i] != null) _cardTransforms[i].localScale = sel ? Vector3.one * 1.035f : Vector3.one;
            }
        }

        private void SetPlayerCount(int count)
        {
            _playerCount = Mathf.Clamp(count, 2, 4);
            if (_countHeaderText != null) _countHeaderText.text = $"PLAYERS: {_playerCount}";
            RefreshSlotsUI();
            RefreshSegmentedGlows();
        }

        private void SetDifficulty(AIDifficulty diff)
        {
            _aiDifficulty = diff;
            if (_difficultyValueText != null) _difficultyValueText.text = $"AI: {diff.ToString().ToUpperInvariant()}";
            RefreshSegmentedGlows();
        }

        private void ToggleSlotAI(int slot)
        {
            _slotIsAI[slot] = !_slotIsAI[slot];
            string[] snackNames = { "Burger Buddy", "Donut Dude", "French Fry", "Pizza Pop" };
            int charIdx = (_selectedCharIndex + slot) % 4;
            _cachedNames[slot] = _slotIsAI[slot] ? $"{snackNames[charIdx]} (Bot)" : $"Player {slot + 1}";
            if (_nameInputs[slot] != null) _nameInputs[slot].SetTextWithoutNotify(_cachedNames[slot]);
            RefreshSlotsUI();
        }

        private void RefreshSegmentedGlows()
        {
            for (int i = 0; i < _countGlows.Length; i++)
            {
                if (_countGlows[i] != null) _countGlows[i].enabled = (_playerCount == i + 2);
            }
            for (int i = 0; i < _diffGlows.Length; i++)
            {
                if (_diffGlows[i] != null) _diffGlows[i].enabled = ((int)_aiDifficulty == i);
            }
        }

        private void RefreshSlotsUI()
        {
            bool anyBot = false;
            for (int i = 0; i < 4; i++)
            {
                bool active = i < _playerCount;
                if (_playerRows[i] != null) _playerRows[i].SetActive(active);
                if (active && _slotIsAI[i]) anyBot = true;

                if (_roleLabels[i] != null) _roleLabels[i].text = _slotIsAI[i] ? "AI BOT" : "HUMAN";
                if (_roleFaceImages[i] != null)
                {
                    _roleFaceImages[i].color = _slotIsAI[i] ? SnackPalette.SkyBlue : SnackPalette.BrightGreen;
                }
                if (_roleShadowImages[i] != null)
                {
                    _roleShadowImages[i].color = _slotIsAI[i] ? SnackPalette.SkyBlueDark : SnackPalette.BrightGreenDark;
                }

                int charIdx = (_selectedCharIndex + i) % Mathf.Max(1, characters.Count);
                if (charIdx < characters.Count && characters[charIdx] != null)
                {
                    CharacterConfigSO cfg = characters[charIdx];
                    if (_slotAvatarDiscs[i] != null) _slotAvatarDiscs[i].color = Color.Lerp(cfg.PrimaryColor, Color.white, 0.28f);
                    if (_slotAvatarIcons[i] != null)
                    {
                        _slotAvatarIcons[i].sprite = cfg.TokenSprite != null ? cfg.TokenSprite : cfg.PortraitSprite;
                        _slotAvatarIcons[i].color = Color.white;
                    }
                }
            }
            if (_difficultyRow != null)
            {
                _difficultyRow.SetActive(anyBot || _mode == GameModeType.PlayAgainstAI);
            }
        }

        private void HandleLaunchLocalMatch()
        {
            CaptureTypedNames();
            bool anyAI = false;
            var config = new MatchConfig
            {
                InitialTurnIndex = 0,
                InitialMoveCount = 0,
                IsResumedMatch = false,
                Players = new List<PlayerSetupEntry>(_playerCount)
            };

            for (int i = 0; i < _playerCount; i++)
            {
                SnackCharacterId charId = (SnackCharacterId)((_selectedCharIndex + i) % 4);
                string rawName = !string.IsNullOrWhiteSpace(_cachedNames[i]) ? _cachedNames[i].Trim() : $"Player {i + 1}";
                bool isAI = i > 0 && _slotIsAI[i];
                if (isAI) anyAI = true;

                config.Players.Add(new PlayerSetupEntry
                {
                    PlayerIndex = i,
                    DisplayName = rawName,
                    CharacterId = charId,
                    IsAI = isAI,
                    Difficulty = _aiDifficulty,
                    StartingSquare = 1,
                    Connection = ConnectionState.Local
                });
            }

            config.Mode = anyAI ? GameModeType.PlayAgainstAI : GameModeType.LocalMultiplayer;
            GameManager.Instance.StartMatchAndLoadGameplay(config);
        }

        private void BuildHeader(Transform parent, string title, bool landscape, System.Action onBack)
        {
            var barPlaque = SnackUiFactory.CreateWoodPlaque(parent, "HeaderBar", new Color(0.45f, 0.24f, 0.11f, 0.96f), 5f, darkWoodFrame: true);
            SetAnchored(barPlaque.root,
                landscape ? new Vector2(0.04f, 0.89f) : new Vector2(0.04f, 0.895f),
                landscape ? new Vector2(0.96f, 0.975f) : new Vector2(0.96f, 0.975f));
            SnackUiFactory.AddGlossStrip(barPlaque.face, 0.12f);

            var backBtn = SnackUiFactory.CreateCartoonButton(barPlaque.face, "BackBtn", "< BACK",
                SnackPalette.CreamLight, SnackPalette.CreamWarm, SnackPalette.InkBrown, landscape ? 22f : 24f);
            SetAnchored(backBtn.GetComponent<RectTransform>(),
                new Vector2(0.015f, 0.13f),
                new Vector2(landscape ? 0.17f : 0.28f, 0.87f));
            backBtn.onClick.AddListener(() => onBack?.Invoke());

            var hdr = SnackUiFactory.CreateText(barPlaque.face, "HeaderTitle", title, landscape ? 32f : 34f, SnackPalette.GoldenYellow);
            SetAnchored(hdr.rectTransform,
                new Vector2(landscape ? 0.20f : 0.30f, 0.08f),
                new Vector2(landscape ? 0.80f : 0.96f, 0.92f));
        }

        private void LoadFallbackCharacters()
        {
            if (characters != null && characters.Count > 0) return;
            CharacterConfigSO[] loaded = Resources.LoadAll<CharacterConfigSO>("Characters");
            if (loaded != null && loaded.Length > 0)
            {
                characters = new List<CharacterConfigSO>(loaded);
                characters.Sort((a, b) => a.CharacterId.CompareTo(b.CharacterId));
            }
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
