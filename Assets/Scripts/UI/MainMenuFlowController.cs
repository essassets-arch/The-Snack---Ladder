using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Players;
using SnackAndLadder.Saving;
using SnackAndLadder.Settings;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Controls Screens 2, 3, 4, 5, 14, and 15 inside MainMenu.unity (Portrait):
    /// 2. Welcome Screen | 3. Guest Login | 4. Main Lobby (Hero PLAY CTA + Resume)
    /// 5. Game Mode Selection | 14. Player Profile | 15. Settings
    /// </summary>
    public sealed class MainMenuFlowController : MonoBehaviour
    {
        [Header("Art References")]
        [SerializeField] private Sprite backdropSprite;
        [SerializeField] private Sprite logoSprite;
        [SerializeField] private List<CharacterConfigSO> characters = new List<CharacterConfigSO>();

        private readonly Dictionary<AppScreenId, GameObject> _panels = new Dictionary<AppScreenId, GameObject>();
        private AppScreenId _currentScreen = AppScreenId.MainLobby;

        // Live dynamic UI bindings
        private UnityEngine.UI.Button _resumeMatchBtn;
        private TextMeshProUGUI _lobbyGreetingText;
        private UnityEngine.UI.Image _lobbyAvatarImage;
        private TMP_InputField _guestNameInput;
        private TMP_InputField _profileNameInput;
        private TextMeshProUGUI _profileStatsText;
        private UnityEngine.UI.Image _profileAvatarPreview;
        private UnityEngine.UI.Slider _musicSlider;
        private UnityEngine.UI.Slider _sfxSlider;
        private TextMeshProUGUI _musicToggleLabel;
        private TextMeshProUGUI _sfxToggleLabel;
        private TextMeshProUGUI _hapticsToggleLabel;
        private TextMeshProUGUI _speedToggleLabel;
        private TextMeshProUGUI _welcomePromptText;
        private int _selectedProfileAvatarIndex;

        public AppScreenId CurrentScreen => _currentScreen;

        public void SetArtReferences(Sprite backdrop, Sprite logo, List<CharacterConfigSO> charCatalog)
        {
            backdropSprite = backdrop;
            logoSprite = logo;
            characters = charCatalog ?? new List<CharacterConfigSO>();
        }

        private void Start()
        {
            GameManager.EnsureExists();
            UIManager.EnsureExists();
            OrientationManager.Instance?.SetPortraitMode();

            LoadFallbackArtIfNeeded();
            BuildAllMenuPanels();

            AppScreenId target = GameManager.Instance != null ? GameManager.Instance.InitialMainMenuScreen : AppScreenId.MainLobby;
            ShowScreen(target);
        }

        private void Update()
        {
            if (_currentScreen == AppScreenId.Welcome && _welcomePromptText != null)
            {
                float alpha = 0.65f + Mathf.Sin(Time.unscaledTime * 3.2f) * 0.35f;
                Color c = _welcomePromptText.color;
                c.a = alpha;
                _welcomePromptText.color = c;
            }
        }

        public void ShowScreen(AppScreenId screenId)
        {
            _currentScreen = screenId;
            foreach (var kv in _panels)
            {
                if (kv.Value != null) kv.Value.SetActive(kv.Key == screenId);
            }

            if (screenId == AppScreenId.MainLobby) RefreshLobbyState();
            else if (screenId == AppScreenId.PlayerProfile) RefreshProfileState();
            else if (screenId == AppScreenId.Settings) RefreshSettingsState();
            else if (screenId == AppScreenId.GuestLogin) RefreshGuestInput();
        }

        private void BuildAllMenuPanels()
        {
            var canvas = GetComponentInParent<Canvas>();
            if (canvas == null) return;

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
            _panels.Clear();

            BuildWelcomePanel(safeRoot);
            BuildGuestLoginPanel(safeRoot);
            BuildMainLobbyPanel(safeRoot);
            BuildModeSelectionPanel(safeRoot);
            BuildProfilePanel(safeRoot);
            BuildSettingsPanel(safeRoot);
        }

        // Screen 2: Welcome Screen
        private void BuildWelcomePanel(Transform parent)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_Welcome", AppScreenId.Welcome);

            var card = SnackUiFactory.CreatePanel(panel, "WelcomeCard", new Color(1f, 0.97f, 0.90f, 0.95f));
            card.anchorMin = new Vector2(0.08f, 0.14f);
            card.anchorMax = new Vector2(0.92f, 0.88f);
            card.offsetMin = Vector2.zero;
            card.offsetMax = Vector2.zero;

            var logo = CreateLogoImage(card, new Vector2(0.5f, 0.72f), new Vector2(360f, 360f));
            var title = SnackUiFactory.CreateText(card, "Title", "THE SNACK & LADDER", 56f, SnackPalette.InkBrown);
            SetAnchored(title.rectTransform, new Vector2(0.08f, 0.43f), new Vector2(0.92f, 0.54f));

            var sub = SnackUiFactory.CreateText(card, "Subtitle", "Roll the dice, climb crisp ladders,\nand race your favorite snacks to 100!", 30f, SnackPalette.InkBrownMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            SetAnchored(sub.rectTransform, new Vector2(0.08f, 0.30f), new Vector2(0.92f, 0.43f));

            var guestBtn = SnackUiFactory.CreateCartoonButton(card, "ContinueGuestBtn", "PLAY AS GUEST", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 38f);
            SetAnchored(guestBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.15f), new Vector2(0.88f, 0.255f));
            guestBtn.onClick.AddListener(() => ShowScreen(AppScreenId.GuestLogin));

            var skipBtn = SnackUiFactory.CreateCartoonButton(card, "SkipToLobbyBtn", "JUMP STRAIGHT IN", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 30f);
            SetAnchored(skipBtn.GetComponent<RectTransform>(), new Vector2(0.18f, 0.05f), new Vector2(0.82f, 0.125f));
            skipBtn.onClick.AddListener(() =>
            {
                MarkOnboardingDone(null);
                ShowScreen(AppScreenId.MainLobby);
            });

            _welcomePromptText = SnackUiFactory.CreateText(panel, "TapHint", "NO ACCOUNT NEEDED FOR LOCAL PLAY", 24f, SnackPalette.CreamLight);
            SetAnchored(_welcomePromptText.rectTransform, new Vector2(0.1f, 0.05f), new Vector2(0.9f, 0.11f));
        }

        // Screen 3: Guest Login (Optional Nickname & Favorite Snack — zero forced signup)
        private void BuildGuestLoginPanel(Transform parent)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_GuestLogin", AppScreenId.GuestLogin);
            BuildTopHeader(panel, "GUEST PLAYER", () => ShowScreen(AppScreenId.Welcome));

            var card = SnackUiFactory.CreatePanel(panel, "GuestCard", new Color(1f, 0.97f, 0.90f, 0.96f));
            SetAnchored(card, new Vector2(0.08f, 0.22f), new Vector2(0.92f, 0.80f));

            var info = SnackUiFactory.CreateText(card, "Info", "Pick your player name.\nYou can change it anytime!", 32f, SnackPalette.InkBrown);
            SetAnchored(info.rectTransform, new Vector2(0.08f, 0.72f), new Vector2(0.92f, 0.90f));

            _guestNameInput = SnackUiFactory.CreateInputField(card, "GuestNameInput", "Enter nickname (e.g. Chef Alex)", 34f, 16);
            SetAnchored(_guestNameInput.GetComponent<RectTransform>(), new Vector2(0.10f, 0.50f), new Vector2(0.90f, 0.64f));

            var confirmBtn = SnackUiFactory.CreateCartoonButton(card, "ConfirmGuestBtn", "LET'S PLAY!", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 40f);
            SetAnchored(confirmBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.26f), new Vector2(0.88f, 0.40f));
            confirmBtn.onClick.AddListener(() =>
            {
                string entered = _guestNameInput != null ? _guestNameInput.text.Trim() : string.Empty;
                MarkOnboardingDone(string.IsNullOrWhiteSpace(entered) ? "Snack Fan" : entered);
                ShowScreen(AppScreenId.MainLobby);
            });

            var note = SnackUiFactory.CreateText(card, "PrivacyNote", "Saved safely on your device.\nOffline matches never require internet.", 24f, SnackPalette.InkBrownMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            SetAnchored(note.rectTransform, new Vector2(0.08f, 0.08f), new Vector2(0.92f, 0.20f));
        }

        // Screen 4: Main Lobby (ONE large, obvious Hero PLAY CTA + Profile & Settings top bar + Resume Saved Match)
        private void BuildMainLobbyPanel(Transform parent)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_MainLobby", AppScreenId.MainLobby);

            // Top Profile & Settings Bar
            var topBar = SnackUiFactory.CreatePanel(panel, "TopBar", new Color(0.39f, 0.21f, 0.09f, 0.88f));
            SetAnchored(topBar, new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.97f));

            var profileBtn = SnackUiFactory.CreateCartoonButton(topBar, "ProfileBtn", "", SnackPalette.CreamLight, SnackPalette.CreamWarm, SnackPalette.InkBrown, 26f);
            SetAnchored(profileBtn.GetComponent<RectTransform>(), new Vector2(0.02f, 0.12f), new Vector2(0.66f, 0.88f));
            profileBtn.onClick.AddListener(() => ShowScreen(AppScreenId.PlayerProfile));

            var avatarGo = new GameObject("Avatar", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            avatarGo.transform.SetParent(profileBtn.transform, false);
            var avRt = avatarGo.GetComponent<RectTransform>();
            avRt.anchorMin = new Vector2(0.03f, 0.15f);
            avRt.anchorMax = new Vector2(0.20f, 0.85f);
            avRt.offsetMin = Vector2.zero;
            avRt.offsetMax = Vector2.zero;
            _lobbyAvatarImage = avatarGo.GetComponent<UnityEngine.UI.Image>();
            _lobbyAvatarImage.preserveAspect = true;
            _lobbyAvatarImage.raycastTarget = false;

            _lobbyGreetingText = SnackUiFactory.CreateText(profileBtn.transform, "Greeting", "Hi, Snack Fan!", 28f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(_lobbyGreetingText.rectTransform, new Vector2(0.23f, 0.15f), new Vector2(0.96f, 0.85f));

            var settingsBtn = SnackUiFactory.CreateCartoonButton(topBar, "SettingsBtn", "SETTINGS", SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 26f);
            SetAnchored(settingsBtn.GetComponent<RectTransform>(), new Vector2(0.69f, 0.12f), new Vector2(0.98f, 0.88f));
            settingsBtn.onClick.AddListener(() => ShowScreen(AppScreenId.Settings));

            // Hero Center Stage (Emblem + Title + 4 Snack Mascots preview)
            CreateLogoImage(panel, new Vector2(0.5f, 0.70f), new Vector2(400f, 400f));

            var titleBanner = SnackUiFactory.CreatePanel(panel, "TitleBanner", SnackPalette.WoodFrame);
            SetAnchored(titleBanner, new Vector2(0.08f, 0.49f), new Vector2(0.92f, 0.58f));
            var titleTxt = SnackUiFactory.CreateText(titleBanner, "GameTitle", "THE SNACK & LADDER", 50f, SnackPalette.CreamLight);
            SnackUiFactory.StretchFull(titleTxt.rectTransform, 10f);

            // Showcase row of the 4 snack characters
            var parade = new GameObject("SnackParade", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            parade.transform.SetParent(panel, false);
            SetAnchored(parade.GetComponent<RectTransform>(), new Vector2(0.10f, 0.36f), new Vector2(0.90f, 0.47f));
            var hlg = parade.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 18f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            for (int i = 0; i < 4; i++)
            {
                var badge = SnackUiFactory.CreatePanel(parade.transform, $"Mascot_{i}", SnackPalette.CreamLight);
                var imgGo = new GameObject("Img", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                imgGo.transform.SetParent(badge, false);
                SnackUiFactory.StretchFull(imgGo.GetComponent<RectTransform>(), 10f);
                var img = imgGo.GetComponent<UnityEngine.UI.Image>();
                img.preserveAspect = true;
                img.raycastTarget = false;
                if (i < characters.Count && characters[i] != null)
                {
                    img.sprite = characters[i].TokenSprite != null ? characters[i].TokenSprite : characters[i].PortraitSprite;
                }
            }

            // ONE Dominant Hero PLAY Button (Law 2 & Section 10)
            var playBtn = SnackUiFactory.CreateCartoonButton(panel, "HeroPlayButton", "PLAY", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 62f);
            SetAnchored(playBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.19f), new Vector2(0.88f, 0.32f));
            playBtn.onClick.AddListener(() => ShowScreen(AppScreenId.ModeSelection));

            // Conditional Resume Saved Game Button (only shown when a valid unfinished offline match exists)
            _resumeMatchBtn = SnackUiFactory.CreateCartoonButton(panel, "ResumeSavedBtn", "RESUME SAVED MATCH", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 32f);
            SetAnchored(_resumeMatchBtn.GetComponent<RectTransform>(), new Vector2(0.16f, 0.08f), new Vector2(0.84f, 0.16f));
            _resumeMatchBtn.onClick.AddListener(HandleResumeSavedMatch);
        }

        // Screen 5: Game Mode Selection (Local Multiplayer, Play vs AI, Online Multiplayer)
        private void BuildModeSelectionPanel(Transform parent)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_ModeSelection", AppScreenId.ModeSelection);
            BuildTopHeader(panel, "CHOOSE MODE", () => ShowScreen(AppScreenId.MainLobby));

            var stack = new GameObject("ModeCards", typeof(RectTransform), typeof(VerticalLayoutGroup));
            stack.transform.SetParent(panel, false);
            SetAnchored(stack.GetComponent<RectTransform>(), new Vector2(0.08f, 0.14f), new Vector2(0.92f, 0.84f));
            var vlg = stack.GetComponent<VerticalLayoutGroup>();
            vlg.spacing = 28f;
            vlg.childControlWidth = true;
            vlg.childControlHeight = true;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = true;

            CreateModeCard(stack.transform, "LOCAL MULTIPLAYER", "2-4 Players on One Device\nNo Internet Needed",
                SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark,
                () => GameManager.Instance.LoadCharacterSelection(GameModeType.LocalMultiplayer));

            CreateModeCard(stack.transform, "PLAY AGAINST AI", "Challenge Easy, Medium or Hard\nSnack Bots Offline",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark,
                () => GameManager.Instance.LoadCharacterSelection(GameModeType.PlayAgainstAI));

            CreateModeCard(stack.transform, "ONLINE MULTIPLAYER", "Private Room Code, Invite Friends\nor Quick Random Match",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark,
                () => GameManager.Instance.LoadOnlineLobby());
        }

        // Screen 14: Player Profile
        private void BuildProfilePanel(Transform parent)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_Profile", AppScreenId.PlayerProfile);
            BuildTopHeader(panel, "PLAYER PROFILE", () => ShowScreen(AppScreenId.MainLobby));

            var card = SnackUiFactory.CreatePanel(panel, "ProfileCard", new Color(1f, 0.97f, 0.90f, 0.96f));
            SetAnchored(card, new Vector2(0.07f, 0.10f), new Vector2(0.93f, 0.85f));

            var avatarHolder = SnackUiFactory.CreatePanel(card, "AvatarHolder", SnackPalette.CreamWarm);
            SetAnchored(avatarHolder, new Vector2(0.32f, 0.72f), new Vector2(0.68f, 0.94f));
            var avGo = new GameObject("AvatarImg", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            avGo.transform.SetParent(avatarHolder, false);
            SnackUiFactory.StretchFull(avGo.GetComponent<RectTransform>(), 12f);
            _profileAvatarPreview = avGo.GetComponent<UnityEngine.UI.Image>();
            _profileAvatarPreview.preserveAspect = true;
            _profileAvatarPreview.raycastTarget = false;

            // Favorite Snack Picker Row (4 clean segmented buttons — zero duplicates!)
            var picker = new GameObject("AvatarPicker", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            picker.transform.SetParent(card, false);
            SetAnchored(picker.GetComponent<RectTransform>(), new Vector2(0.06f, 0.59f), new Vector2(0.94f, 0.69f));
            var phlg = picker.GetComponent<HorizontalLayoutGroup>();
            phlg.spacing = 12f;
            phlg.childControlWidth = true;
            phlg.childControlHeight = true;
            string[] shortNames = { "Burger", "Donut", "Fries", "Pizza" };
            Color[] colors = { SnackPalette.CoralRed, SnackPalette.SkyBlue, SnackPalette.GoldenYellow, SnackPalette.BrightGreen };
            Color[] darks = { SnackPalette.CoralRedDark, SnackPalette.SkyBlueDark, SnackPalette.GoldenYellowDark, SnackPalette.BrightGreenDark };
            for (int i = 0; i < 4; i++)
            {
                int captured = i;
                var pickBtn = SnackUiFactory.CreateCartoonButton(picker.transform, $"Pick_{shortNames[i]}", shortNames[i], colors[i], darks[i], Color.white, 24f);
                pickBtn.onClick.AddListener(() =>
                {
                    _selectedProfileAvatarIndex = captured;
                    UpdateProfileAvatarPreview();
                });
            }

            _profileNameInput = SnackUiFactory.CreateInputField(card, "ProfileNameInput", "Your Nickname", 32f, 16);
            SetAnchored(_profileNameInput.GetComponent<RectTransform>(), new Vector2(0.08f, 0.45f), new Vector2(0.92f, 0.55f));

            var statsPanel = SnackUiFactory.CreatePanel(card, "StatsBox", SnackPalette.CreamWarm);
            SetAnchored(statsPanel, new Vector2(0.08f, 0.21f), new Vector2(0.92f, 0.41f));
            _profileStatsText = SnackUiFactory.CreateText(statsPanel, "StatsLabel", "Matches Played: 0\nWins: 0\nLadders Climbed: 0", 28f, SnackPalette.InkBrown);
            SnackUiFactory.StretchFull(_profileStatsText.rectTransform, 18f);

            var saveBtn = SnackUiFactory.CreateCartoonButton(card, "SaveProfileBtn", "SAVE PROFILE", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 36f);
            SetAnchored(saveBtn.GetComponent<RectTransform>(), new Vector2(0.14f, 0.05f), new Vector2(0.86f, 0.16f));
            saveBtn.onClick.AddListener(HandleSaveProfile);
        }

        // Screen 15: Settings
        private void BuildSettingsPanel(Transform parent)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_Settings", AppScreenId.Settings);
            BuildTopHeader(panel, "SETTINGS", () => ShowScreen(AppScreenId.MainLobby));

            var card = SnackUiFactory.CreatePanel(panel, "SettingsCard", new Color(1f, 0.97f, 0.90f, 0.96f));
            SetAnchored(card, new Vector2(0.07f, 0.10f), new Vector2(0.93f, 0.85f));

            // Music Slider + Mute Toggle
            var musicLbl = SnackUiFactory.CreateText(card, "MusicLbl", "MUSIC VOLUME", 28f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(musicLbl.rectTransform, new Vector2(0.08f, 0.84f), new Vector2(0.60f, 0.91f));
            var musicMuteBtn = SnackUiFactory.CreateCartoonButton(card, "MusicMuteBtn", "ON", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 24f);
            SetAnchored(musicMuteBtn.GetComponent<RectTransform>(), new Vector2(0.68f, 0.84f), new Vector2(0.92f, 0.91f));
            _musicToggleLabel = musicMuteBtn.GetComponentInChildren<TextMeshProUGUI>();
            musicMuteBtn.onClick.AddListener(() =>
            {
                if (SettingsManager.Instance == null) return;
                SettingsManager.Instance.SetMusicMuted(!SettingsManager.Instance.MusicMuted);
                RefreshSettingsState();
            });

            _musicSlider = SnackUiFactory.CreateSlider(card, "MusicSlider", SnackPalette.WarmOrange);
            SetAnchored(_musicSlider.GetComponent<RectTransform>(), new Vector2(0.08f, 0.76f), new Vector2(0.92f, 0.82f));
            _musicSlider.onValueChanged.AddListener(v => SettingsManager.Instance?.SetMusicVolume(v));

            // SFX Slider + Mute Toggle
            var sfxLbl = SnackUiFactory.CreateText(card, "SfxLbl", "SOUND EFFECTS", 28f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(sfxLbl.rectTransform, new Vector2(0.08f, 0.64f), new Vector2(0.60f, 0.71f));
            var sfxMuteBtn = SnackUiFactory.CreateCartoonButton(card, "SfxMuteBtn", "ON", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 24f);
            SetAnchored(sfxMuteBtn.GetComponent<RectTransform>(), new Vector2(0.68f, 0.64f), new Vector2(0.92f, 0.71f));
            _sfxToggleLabel = sfxMuteBtn.GetComponentInChildren<TextMeshProUGUI>();
            sfxMuteBtn.onClick.AddListener(() =>
            {
                if (SettingsManager.Instance == null) return;
                SettingsManager.Instance.SetSfxMuted(!SettingsManager.Instance.SfxMuted);
                RefreshSettingsState();
            });

            _sfxSlider = SnackUiFactory.CreateSlider(card, "SfxSlider", SnackPalette.SkyBlue);
            SetAnchored(_sfxSlider.GetComponent<RectTransform>(), new Vector2(0.08f, 0.56f), new Vector2(0.92f, 0.62f));
            _sfxSlider.onValueChanged.AddListener(v => SettingsManager.Instance?.SetSfxVolume(v));

            // Haptics Toggle
            var hapLbl = SnackUiFactory.CreateText(card, "HapLbl", "VIBRATION", 28f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(hapLbl.rectTransform, new Vector2(0.08f, 0.42f), new Vector2(0.60f, 0.50f));
            var hapBtn = SnackUiFactory.CreateCartoonButton(card, "HapBtn", "ON", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 26f);
            SetAnchored(hapBtn.GetComponent<RectTransform>(), new Vector2(0.64f, 0.42f), new Vector2(0.92f, 0.50f));
            _hapticsToggleLabel = hapBtn.GetComponentInChildren<TextMeshProUGUI>();
            hapBtn.onClick.AddListener(() =>
            {
                if (SettingsManager.Instance == null) return;
                SettingsManager.Instance.SetHapticsEnabled(!SettingsManager.Instance.HapticsEnabled);
                RefreshSettingsState();
            });

            // Animation Speed Toggle
            var spdLbl = SnackUiFactory.CreateText(card, "SpdLbl", "GAME SPEED", 28f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(spdLbl.rectTransform, new Vector2(0.08f, 0.28f), new Vector2(0.60f, 0.36f));
            var spdBtn = SnackUiFactory.CreateCartoonButton(card, "SpdBtn", "NORMAL", SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 26f);
            SetAnchored(spdBtn.GetComponent<RectTransform>(), new Vector2(0.64f, 0.28f), new Vector2(0.92f, 0.36f));
            _speedToggleLabel = spdBtn.GetComponentInChildren<TextMeshProUGUI>();
            spdBtn.onClick.AddListener(() =>
            {
                if (SettingsManager.Instance == null) return;
                SettingsManager.Instance.SetFastAnimations(!SettingsManager.Instance.FastAnimations);
                RefreshSettingsState();
            });

            // Clear Saved Match Button
            var clearSaveBtn = SnackUiFactory.CreateCartoonButton(card, "ClearSaveBtn", "CLEAR SAVED MATCH", SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white, 28f);
            SetAnchored(clearSaveBtn.GetComponent<RectTransform>(), new Vector2(0.14f, 0.08f), new Vector2(0.86f, 0.18f));
            clearSaveBtn.onClick.AddListener(() =>
            {
                SaveManager.Instance?.ClearSavedMatch();
                UIManager.Instance?.ShowToast("Saved match cleared!");
            });
        }

        private void CreateModeCard(Transform parent, string title, string desc, Color fill, Color dark, Action onClick)
        {
            var btn = SnackUiFactory.CreateCartoonButton(parent, $"Mode_{title}", "", fill, dark, Color.white, 34f);
            var label = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null) label.text = string.Empty;

            Transform face = btn.transform.Find("Face");
            var titleTxt = SnackUiFactory.CreateText(face, "CardTitle", title, 40f, Color.white);
            SetAnchored(titleTxt.rectTransform, new Vector2(0.06f, 0.50f), new Vector2(0.94f, 0.88f));
            var descTxt = SnackUiFactory.CreateText(face, "CardDesc", desc, 26f, SnackPalette.CreamLight, TextAlignmentOptions.Center, FontStyles.Normal);
            SetAnchored(descTxt.rectTransform, new Vector2(0.06f, 0.12f), new Vector2(0.94f, 0.50f));
            btn.onClick.AddListener(() => onClick?.Invoke());
        }

        private void BuildTopHeader(Transform parent, string title, Action onBack)
        {
            var bar = SnackUiFactory.CreatePanel(parent, "HeaderBar", new Color(0.39f, 0.21f, 0.09f, 0.90f));
            SetAnchored(bar, new Vector2(0.05f, 0.89f), new Vector2(0.95f, 0.97f));

            var backBtn = SnackUiFactory.CreateCartoonButton(bar, "BackBtn", "< BACK", SnackPalette.CreamLight, SnackPalette.CreamWarm, SnackPalette.InkBrown, 26f);
            SetAnchored(backBtn.GetComponent<RectTransform>(), new Vector2(0.03f, 0.14f), new Vector2(0.28f, 0.86f));
            backBtn.onClick.AddListener(() => onBack?.Invoke());

            var hdr = SnackUiFactory.CreateText(bar, "HeaderTitle", title, 36f, SnackPalette.CreamLight);
            SetAnchored(hdr.rectTransform, new Vector2(0.30f, 0.10f), new Vector2(0.96f, 0.90f));
        }

        private RectTransform CreateFullScreenContainer(Transform parent, string name, AppScreenId screenId)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            SnackUiFactory.StretchFull(rt);
            _panels[screenId] = go;
            return rt;
        }

        private UnityEngine.UI.Image CreateLogoImage(Transform parent, Vector2 anchorPos, Vector2 size)
        {
            var go = new GameObject("LogoEmblem", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorPos;
            rt.anchorMax = anchorPos;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = size;
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = logoSprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        private void RefreshLobbyState()
        {
            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : new PlayerProfileData();
            if (_lobbyGreetingText != null) _lobbyGreetingText.text = $"Hi, {profile.DisplayName}!";
            if (_lobbyAvatarImage != null && characters.Count > 0)
            {
                int idx = Mathf.Clamp(profile.FavoriteCharacterId, 0, characters.Count - 1);
                _lobbyAvatarImage.sprite = characters[idx].TokenSprite != null ? characters[idx].TokenSprite : characters[idx].PortraitSprite;
            }
            if (_resumeMatchBtn != null)
            {
                bool hasSave = SaveManager.Instance != null && SaveManager.Instance.HasValidSavedMatch();
                _resumeMatchBtn.gameObject.SetActive(hasSave);
            }
        }

        private void RefreshGuestInput()
        {
            if (_guestNameInput == null) return;
            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : null;
            _guestNameInput.text = profile != null && profile.HasCompletedOnboarding ? profile.DisplayName : string.Empty;
        }

        private void RefreshProfileState()
        {
            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : new PlayerProfileData();
            _selectedProfileAvatarIndex = Mathf.Clamp(profile.FavoriteCharacterId, 0, 3);
            if (_profileNameInput != null) _profileNameInput.text = profile.DisplayName;
            if (_profileStatsText != null)
            {
                _profileStatsText.text =
                    $"Matches Played: {profile.GamesPlayed}\n" +
                    $"Victories: {profile.GamesWon}\n" +
                    $"Ladders Climbed: {profile.TotalLaddersClimbed}   |   Snakes Slid: {profile.TotalSnakesHit}";
            }
            UpdateProfileAvatarPreview();
        }

        private void UpdateProfileAvatarPreview()
        {
            if (_profileAvatarPreview == null || characters.Count == 0) return;
            int idx = Mathf.Clamp(_selectedProfileAvatarIndex, 0, characters.Count - 1);
            _profileAvatarPreview.sprite = characters[idx].TokenSprite != null ? characters[idx].TokenSprite : characters[idx].PortraitSprite;
        }

        private void RefreshSettingsState()
        {
            SettingsManager sm = SettingsManager.Instance;
            if (sm == null) return;
            if (_musicSlider != null) _musicSlider.SetValueWithoutNotify(sm.MusicVolume);
            if (_sfxSlider != null) _sfxSlider.SetValueWithoutNotify(sm.SfxVolume);
            if (_musicToggleLabel != null) _musicToggleLabel.text = sm.MusicMuted ? "OFF" : "ON";
            if (_sfxToggleLabel != null) _sfxToggleLabel.text = sm.SfxMuted ? "OFF" : "ON";
            if (_hapticsToggleLabel != null) _hapticsToggleLabel.text = sm.HapticsEnabled ? "ON" : "OFF";
            if (_speedToggleLabel != null) _speedToggleLabel.text = sm.FastAnimations ? "FAST" : "NORMAL";
        }

        private void HandleSaveProfile()
        {
            if (SaveManager.Instance == null) return;
            PlayerProfileData profile = SaveManager.Instance.LoadProfile();
            string typed = _profileNameInput != null ? _profileNameInput.text.Trim() : profile.DisplayName;
            if (!string.IsNullOrWhiteSpace(typed)) profile.DisplayName = typed;
            profile.FavoriteCharacterId = Mathf.Clamp(_selectedProfileAvatarIndex, 0, 3);
            profile.HasCompletedOnboarding = true;
            SaveManager.Instance.SaveProfile(profile);
            if (GameManager.Instance != null)
            {
                GameManager.Instance.SelectedPrimaryCharacter = (SnackCharacterId)profile.FavoriteCharacterId;
            }
            UIManager.Instance?.ShowToast("Profile saved!");
            ShowScreen(AppScreenId.MainLobby);
        }

        private void HandleResumeSavedMatch()
        {
            if (SaveManager.Instance == null || !SaveManager.Instance.TryLoadSavedMatch(out SavedMatchData saved))
            {
                UIManager.Instance?.ShowToast("No saved match found.");
                RefreshLobbyState();
                return;
            }
            MatchConfig cfg = SaveManager.Instance.BuildMatchConfigFromSave(saved);
            GameManager.Instance.StartMatchAndLoadGameplay(cfg);
        }

        private void MarkOnboardingDone(string optionalName)
        {
            if (SaveManager.Instance == null) return;
            PlayerProfileData profile = SaveManager.Instance.LoadProfile();
            if (!string.IsNullOrWhiteSpace(optionalName)) profile.DisplayName = optionalName;
            profile.HasCompletedOnboarding = true;
            SaveManager.Instance.SaveProfile(profile);
        }

        private void LoadFallbackArtIfNeeded()
        {
            if (characters == null || characters.Count == 0)
            {
                CharacterConfigSO[] loaded = Resources.LoadAll<CharacterConfigSO>("Characters");
                if (loaded != null && loaded.Length > 0)
                {
                    characters = new List<CharacterConfigSO>(loaded);
                    characters.Sort((a, b) => a.CharacterId.CompareTo(b.CharacterId));
                }
            }
            if (logoSprite == null) logoSprite = Resources.Load<Sprite>("UI/AppLogoEmblem");
            if (backdropSprite == null) backdropSprite = Resources.Load<Sprite>("Backgrounds/SnackTabletopBackdrop");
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
