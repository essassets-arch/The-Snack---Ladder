using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Players;
using SnackAndLadder.Saving;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Controls Screens 6 &amp; 7 inside CharacterSelection.unity (Portrait):
    /// 6. Character Selection (choose snack mascot with animated preview)
    /// 7. Local Multiplayer &amp; AI Setup (2-4 players, Human/Bot toggles, Easy/Medium/Hard AI, player names)
    /// </summary>
    public sealed class CharacterSetupFlowController : MonoBehaviour
    {
        [SerializeField] private List<CharacterConfigSO> characters = new List<CharacterConfigSO>();

        private GameObject _charSelectPanel;
        private GameObject _localSetupPanel;

        // Character Selection state
        private int _selectedCharIndex;
        private UnityEngine.UI.Image _previewImage;
        private TextMeshProUGUI _previewNameText;
        private TextMeshProUGUI _previewTaglineText;
        private RectTransform _previewBounceTarget;

        // Local Setup state
        private int _playerCount = 2;
        private AIDifficulty _aiDifficulty = AIDifficulty.Medium;
        private GameModeType _mode = GameModeType.LocalMultiplayer;
        private readonly TMP_InputField[] _nameInputs = new TMP_InputField[4];
        private readonly GameObject[] _playerRows = new GameObject[4];
        private readonly TextMeshProUGUI[] _roleLabels = new TextMeshProUGUI[4];
        private readonly bool[] _slotIsAI = new bool[4];
        private TextMeshProUGUI _countHeaderText;
        private TextMeshProUGUI _difficultyValueText;
        private GameObject _difficultyRow;

        public void SetCharacters(List<CharacterConfigSO> list) => characters = list ?? new List<CharacterConfigSO>();

        private void Start()
        {
            GameManager.EnsureExists();
            UIManager.EnsureExists();
            OrientationManager.Instance?.SetPortraitMode();

            LoadFallbackCharacters();
            _mode = GameManager.Instance != null ? GameManager.Instance.PendingSelectedMode : GameModeType.LocalMultiplayer;

            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : new PlayerProfileData();
            _selectedCharIndex = Mathf.Clamp(profile.FavoriteCharacterId, 0, Mathf.Max(0, characters.Count - 1));

            BuildUI();
            ShowCharacterSelectionStep();
        }

        private void Update()
        {
            if (_previewBounceTarget != null && _charSelectPanel != null && _charSelectPanel.activeSelf)
            {
                float y = Mathf.Sin(Time.unscaledTime * 3.8f) * 14f;
                _previewBounceTarget.anchoredPosition = new Vector2(0f, y);
            }
        }

        private void BuildUI()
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

            BuildCharacterSelectionPanel(safeRoot);
            BuildLocalSetupPanel(safeRoot);
        }

        // Screen 6: Character Selection
        private void BuildCharacterSelectionPanel(Transform parent)
        {
            _charSelectPanel = new GameObject("Panel_CharacterSelect", typeof(RectTransform));
            _charSelectPanel.transform.SetParent(parent, false);
            SnackUiFactory.StretchFull(_charSelectPanel.GetComponent<RectTransform>());

            BuildHeader(_charSelectPanel.transform, "PICK YOUR SNACK", () => GameManager.Instance.LoadMainMenu(AppScreenId.ModeSelection));

            var card = SnackUiFactory.CreatePanel(_charSelectPanel.transform, "CharCard", new Color(1f, 0.97f, 0.90f, 0.96f));
            SetAnchored(card, new Vector2(0.06f, 0.08f), new Vector2(0.94f, 0.86f));

            // Animated Preview Stage
            var stage = SnackUiFactory.CreatePanel(card, "PreviewStage", SnackPalette.CreamWarm);
            SetAnchored(stage, new Vector2(0.12f, 0.56f), new Vector2(0.88f, 0.93f));

            var imgGo = new GameObject("PreviewSprite", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            imgGo.transform.SetParent(stage, false);
            _previewBounceTarget = imgGo.GetComponent<RectTransform>();
            _previewBounceTarget.anchorMin = new Vector2(0.5f, 0.56f);
            _previewBounceTarget.anchorMax = new Vector2(0.5f, 0.56f);
            _previewBounceTarget.sizeDelta = new Vector2(310f, 310f);
            _previewImage = imgGo.GetComponent<UnityEngine.UI.Image>();
            _previewImage.preserveAspect = true;
            _previewImage.raycastTarget = false;

            _previewNameText = SnackUiFactory.CreateText(stage, "CharName", "BURGER BUDDY", 42f, SnackPalette.InkBrown);
            SetAnchored(_previewNameText.rectTransform, new Vector2(0.05f, 0.14f), new Vector2(0.95f, 0.27f));

            _previewTaglineText = SnackUiFactory.CreateText(stage, "CharTag", "Sizzling & Unstoppable!", 26f, SnackPalette.InkBrownMuted, TextAlignmentOptions.Center, FontStyles.Italic);
            SetAnchored(_previewTaglineText.rectTransform, new Vector2(0.05f, 0.04f), new Vector2(0.95f, 0.14f));

            // 2x2 Character Grid (Single clean selector — zero duplicate Prev/Next arrows!)
            var grid = new GameObject("CharacterGrid", typeof(RectTransform), typeof(GridLayoutGroup));
            grid.transform.SetParent(card, false);
            SetAnchored(grid.GetComponent<RectTransform>(), new Vector2(0.07f, 0.21f), new Vector2(0.93f, 0.52f));
            var glg = grid.GetComponent<GridLayoutGroup>();
            glg.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
            glg.constraintCount = 2;
            glg.cellSize = new Vector2(360f, 165f);
            glg.spacing = new Vector2(22f, 22f);
            glg.childAlignment = TextAnchor.MiddleCenter;

            string[] labels = { "Burger Buddy", "Donut Dude", "French Fry", "Pizza Pop" };
            Color[] colors = { SnackPalette.CoralRed, SnackPalette.SkyBlue, SnackPalette.GoldenYellow, SnackPalette.BrightGreen };
            Color[] darks = { SnackPalette.CoralRedDark, SnackPalette.SkyBlueDark, SnackPalette.GoldenYellowDark, SnackPalette.BrightGreenDark };

            for (int i = 0; i < 4; i++)
            {
                int idx = i;
                var btn = SnackUiFactory.CreateCartoonButton(grid.transform, $"CharBtn_{i}", labels[i], colors[i], darks[i], Color.white, 30f);
                btn.onClick.AddListener(() => SelectCharacter(idx));
            }

            var nextBtn = SnackUiFactory.CreateCartoonButton(card, "NextToSetupBtn", "NEXT: MATCH SETUP", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 36f);
            SetAnchored(nextBtn.GetComponent<RectTransform>(), new Vector2(0.10f, 0.05f), new Vector2(0.90f, 0.16f));
            nextBtn.onClick.AddListener(ShowLocalSetupStep);
        }

        // Screen 7: Local Multiplayer & AI Setup
        private void BuildLocalSetupPanel(Transform parent)
        {
            _localSetupPanel = new GameObject("Panel_LocalSetup", typeof(RectTransform));
            _localSetupPanel.transform.SetParent(parent, false);
            SnackUiFactory.StretchFull(_localSetupPanel.GetComponent<RectTransform>());

            string header = _mode == GameModeType.PlayAgainstAI ? "VS AI SETUP" : "LOCAL MULTIPLAYER";
            BuildHeader(_localSetupPanel.transform, header, ShowCharacterSelectionStep);

            var card = SnackUiFactory.CreatePanel(_localSetupPanel.transform, "SetupCard", new Color(1f, 0.97f, 0.90f, 0.96f));
            SetAnchored(card, new Vector2(0.06f, 0.06f), new Vector2(0.94f, 0.87f));

            // Player Count Segmented Row (2 / 3 / 4 Players)
            _countHeaderText = SnackUiFactory.CreateText(card, "CountLbl", "PLAYERS: 2", 30f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(_countHeaderText.rectTransform, new Vector2(0.06f, 0.88f), new Vector2(0.44f, 0.95f));

            var countRow = new GameObject("CountRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            countRow.transform.SetParent(card, false);
            SetAnchored(countRow.GetComponent<RectTransform>(), new Vector2(0.45f, 0.88f), new Vector2(0.94f, 0.95f));
            var chlg = countRow.GetComponent<HorizontalLayoutGroup>();
            chlg.spacing = 12f;
            chlg.childControlWidth = true;
            chlg.childControlHeight = true;
            for (int c = 2; c <= 4; c++)
            {
                int captured = c;
                var cBtn = SnackUiFactory.CreateCartoonButton(countRow.transform, $"Count_{c}", $"{c}P", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 28f);
                cBtn.onClick.AddListener(() => SetPlayerCount(captured));
            }

            // AI Difficulty Row (Easy / Medium / Hard)
            _difficultyRow = new GameObject("DifficultyRow", typeof(RectTransform));
            _difficultyRow.transform.SetParent(card, false);
            SetAnchored(_difficultyRow.GetComponent<RectTransform>(), new Vector2(0.06f, 0.78f), new Vector2(0.94f, 0.86f));

            _difficultyValueText = SnackUiFactory.CreateText(_difficultyRow.transform, "DiffLbl", "AI: MEDIUM", 28f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(_difficultyValueText.rectTransform, new Vector2(0f, 0f), new Vector2(0.36f, 1f));

            var diffBtns = new GameObject("DiffButtons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            diffBtns.transform.SetParent(_difficultyRow.transform, false);
            SetAnchored(diffBtns.GetComponent<RectTransform>(), new Vector2(0.38f, 0f), new Vector2(1f, 1f));
            var dhlg = diffBtns.GetComponent<HorizontalLayoutGroup>();
            dhlg.spacing = 10f;
            dhlg.childControlWidth = true;
            dhlg.childControlHeight = true;

            var easyBtn = SnackUiFactory.CreateCartoonButton(diffBtns.transform, "EasyBtn", "EASY", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 24f);
            easyBtn.onClick.AddListener(() => SetDifficulty(AIDifficulty.Easy));
            var medBtn = SnackUiFactory.CreateCartoonButton(diffBtns.transform, "MedBtn", "MED", SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 24f);
            medBtn.onClick.AddListener(() => SetDifficulty(AIDifficulty.Medium));
            var hardBtn = SnackUiFactory.CreateCartoonButton(diffBtns.transform, "HardBtn", "HARD", SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white, 24f);
            hardBtn.onClick.AddListener(() => SetDifficulty(AIDifficulty.Hard));

            // 4 Player Slot Rows
            var slotsRoot = new GameObject("PlayerSlots", typeof(RectTransform), typeof(VerticalLayoutGroup));
            slotsRoot.transform.SetParent(card, false);
            SetAnchored(slotsRoot.GetComponent<RectTransform>(), new Vector2(0.06f, 0.21f), new Vector2(0.94f, 0.75f));
            var svlg = slotsRoot.GetComponent<VerticalLayoutGroup>();
            svlg.spacing = 16f;
            svlg.childControlWidth = true;
            svlg.childControlHeight = true;

            string[] defaultNames = { "Player 1", "Player 2", "Player 3", "Player 4" };
            for (int i = 0; i < 4; i++)
            {
                int slot = i;
                var row = SnackUiFactory.CreatePanel(slotsRoot.transform, $"Slot_{i + 1}", SnackPalette.CreamWarm);
                _playerRows[i] = row.gameObject;

                var numLbl = SnackUiFactory.CreateText(row, "SlotNum", $"P{i + 1}", 30f, SnackPalette.InkBrown);
                SetAnchored(numLbl.rectTransform, new Vector2(0.02f, 0.15f), new Vector2(0.13f, 0.85f));

                _nameInputs[i] = SnackUiFactory.CreateInputField(row, $"NameInput_{i}", defaultNames[i], 28f, 15);
                SetAnchored(_nameInputs[i].GetComponent<RectTransform>(), new Vector2(0.15f, 0.14f), new Vector2(0.68f, 0.86f));

                var roleBtn = SnackUiFactory.CreateCartoonButton(row, $"RoleBtn_{i}", i == 0 ? "HUMAN" : "AI BOT", SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 24f);
                SetAnchored(roleBtn.GetComponent<RectTransform>(), new Vector2(0.71f, 0.14f), new Vector2(0.97f, 0.86f));
                _roleLabels[i] = roleBtn.GetComponentInChildren<TextMeshProUGUI>();
                if (i == 0)
                {
                    roleBtn.interactable = false; // Player 1 is always the human host
                }
                else
                {
                    roleBtn.onClick.AddListener(() => ToggleSlotAI(slot));
                }
            }

            var startBtn = SnackUiFactory.CreateCartoonButton(card, "StartMatchBtn", "START GAME!", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 42f);
            SetAnchored(startBtn.GetComponent<RectTransform>(), new Vector2(0.10f, 0.04f), new Vector2(0.90f, 0.16f));
            startBtn.onClick.AddListener(HandleLaunchLocalMatch);
        }

        private void ShowCharacterSelectionStep()
        {
            if (_charSelectPanel != null) _charSelectPanel.SetActive(true);
            if (_localSetupPanel != null) _localSetupPanel.SetActive(false);
            SelectCharacter(_selectedCharIndex);
        }

        private void ShowLocalSetupStep()
        {
            if (_charSelectPanel != null) _charSelectPanel.SetActive(false);
            if (_localSetupPanel != null) _localSetupPanel.SetActive(true);

            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : null;
            string p1Name = (profile != null && !string.IsNullOrWhiteSpace(profile.DisplayName)) ? profile.DisplayName : "Player 1";

            bool defaultBots = _mode == GameModeType.PlayAgainstAI;
            string[] snackNames = { "Burger Buddy", "Donut Dude", "French Fry", "Pizza Pop" };
            for (int i = 0; i < 4; i++)
            {
                _slotIsAI[i] = defaultBots && i > 0;
                int charIdx = (_selectedCharIndex + i) % 4;
                if (_nameInputs[i] != null)
                {
                    _nameInputs[i].text = i == 0 ? p1Name : (_slotIsAI[i] ? $"{snackNames[charIdx]} (Bot)" : $"Player {i + 1}");
                }
            }

            SetPlayerCount(defaultBots ? 2 : 2);
            SetDifficulty(_aiDifficulty);
            RefreshSlotsUI();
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
                }
                if (_previewNameText != null) _previewNameText.text = cfg.DisplayName.ToUpperInvariant();
                if (_previewTaglineText != null) _previewTaglineText.text = cfg.Tagline;
            }
        }

        private void SetPlayerCount(int count)
        {
            _playerCount = Mathf.Clamp(count, 2, 4);
            if (_countHeaderText != null) _countHeaderText.text = $"PLAYERS: {_playerCount}";
            RefreshSlotsUI();
        }

        private void SetDifficulty(AIDifficulty diff)
        {
            _aiDifficulty = diff;
            if (_difficultyValueText != null) _difficultyValueText.text = $"AI: {diff.ToString().ToUpperInvariant()}";
        }

        private void ToggleSlotAI(int slot)
        {
            _slotIsAI[slot] = !_slotIsAI[slot];
            RefreshSlotsUI();
        }

        private void RefreshSlotsUI()
        {
            bool anyBot = false;
            for (int i = 0; i < 4; i++)
            {
                bool active = i < _playerCount;
                if (_playerRows[i] != null) _playerRows[i].SetActive(active);
                if (active && _slotIsAI[i]) anyBot = true;
                if (_roleLabels[i] != null)
                {
                    _roleLabels[i].text = _slotIsAI[i] ? "AI BOT" : "HUMAN";
                }
            }
            if (_difficultyRow != null)
            {
                _difficultyRow.SetActive(anyBot || _mode == GameModeType.PlayAgainstAI);
            }
        }

        private void HandleLaunchLocalMatch()
        {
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
                string rawName = _nameInputs[i] != null ? _nameInputs[i].text.Trim() : string.Empty;
                if (string.IsNullOrWhiteSpace(rawName)) rawName = $"Player {i + 1}";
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

        private void BuildHeader(Transform parent, string title, System.Action onBack)
        {
            var bar = SnackUiFactory.CreatePanel(parent, "HeaderBar", new Color(0.39f, 0.21f, 0.09f, 0.90f));
            SetAnchored(bar, new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.97f));

            var backBtn = SnackUiFactory.CreateCartoonButton(bar, "BackBtn", "< BACK", SnackPalette.CreamLight, SnackPalette.CreamWarm, SnackPalette.InkBrown, 26f);
            SetAnchored(backBtn.GetComponent<RectTransform>(), new Vector2(0.03f, 0.14f), new Vector2(0.28f, 0.86f));
            backBtn.onClick.AddListener(() => onBack?.Invoke());

            var hdr = SnackUiFactory.CreateText(bar, "HeaderTitle", title, 36f, SnackPalette.CreamLight);
            SetAnchored(hdr.rectTransform, new Vector2(0.30f, 0.10f), new Vector2(0.96f, 0.90f));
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
