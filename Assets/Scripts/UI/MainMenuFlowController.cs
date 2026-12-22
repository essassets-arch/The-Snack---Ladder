using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Analytics;
using SnackAndLadder.Core;
using SnackAndLadder.Monetization;
using SnackAndLadder.Notifications;
using SnackAndLadder.Players;
using SnackAndLadder.Saving;
using SnackAndLadder.Settings;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Controls Screens 2, 3, 4, 5, 14, and 15 inside MainMenu.unity with responsive Portrait + Landscape 2.5D tabletop craft:
    /// 2. Welcome Screen | 3. Guest Login | 4. Main Lobby (Hero PLAY CTA + Resume)
    /// 5. Game Mode Selection (Illustrated Mascot Mode Cards) | 14. Player Profile | 15. Settings
    /// </summary>
    public sealed class MainMenuFlowController : MonoBehaviour
    {
        [Header("Art References")]
        [SerializeField] private Sprite backdropSprite;
        [SerializeField] private Sprite logoSprite;
        [SerializeField] private Sprite titleLogoSprite;
        [SerializeField] private List<CharacterConfigSO> characters = new List<CharacterConfigSO>();

        private readonly Dictionary<AppScreenId, GameObject> _panels = new Dictionary<AppScreenId, GameObject>();
        private AppScreenId _currentScreen = AppScreenId.MainLobby;
        private bool _lastBuiltLandscape;
        private bool _hasBuiltOnce;

        // Live dynamic UI bindings
        private UnityEngine.UI.Button _resumeMatchBtn;
        private UnityEngine.UI.Button _lobbyAdFreeBtn;
        private TextMeshProUGUI _lobbyAdFreeLabel;
        private TextMeshProUGUI _lobbyGreetingText;
        private UnityEngine.UI.Image _lobbyAvatarImage;
        private UnityEngine.UI.Image _lobbyAvatarDisc;
        private TMP_InputField _guestNameInput;
        private TMP_InputField _profileNameInput;
        private TextMeshProUGUI _profileStatsText;
        private UnityEngine.UI.Image _profileAvatarPreview;
        private UnityEngine.UI.Image _profileAvatarDisc;
        private readonly UnityEngine.UI.Image[] _profilePickGlows = new UnityEngine.UI.Image[4];
        private UnityEngine.UI.Slider _musicSlider;
        private UnityEngine.UI.Slider _sfxSlider;
        private TextMeshProUGUI _musicToggleLabel;
        private TextMeshProUGUI _sfxToggleLabel;
        private TextMeshProUGUI _hapticsToggleLabel;
        private TextMeshProUGUI _speedToggleLabel;
        private TextMeshProUGUI _notificationsToggleLabel;
        private TextMeshProUGUI _welcomePromptText;
        private int _selectedProfileAvatarIndex;

        public AppScreenId CurrentScreen => _currentScreen;

        public void SetArtReferences(Sprite backdrop, Sprite logo, List<CharacterConfigSO> charCatalog, Sprite titleWordmark = null)
        {
            backdropSprite = backdrop;
            logoSprite = logo;
            titleLogoSprite = titleWordmark;
            characters = charCatalog ?? new List<CharacterConfigSO>();
        }

        private void Start()
        {
            GameManager.EnsureExists();
            UIManager.EnsureExists();
            OrientationManager.Instance?.SetPortraitMode();

            if (AdMobManager.Instance != null)
            {
                AdMobManager.Instance.OnAdFreeStateChanged += RefreshLobbyAdFreeButton;
            }
            if (FirebaseNotificationManager.Instance != null)
            {
                FirebaseNotificationManager.Instance.OnNotificationStateChanged += RefreshSettingsState;
            }

            LoadFallbackArtIfNeeded();
            BuildAllMenuPanels(IsLandscapeNow());

            AppScreenId target = GameManager.Instance != null ? GameManager.Instance.InitialMainMenuScreen : AppScreenId.MainLobby;
            ShowScreen(target);
        }

        private void OnDestroy()
        {
            if (AdMobManager.Instance != null)
            {
                AdMobManager.Instance.OnAdFreeStateChanged -= RefreshLobbyAdFreeButton;
            }
            if (FirebaseNotificationManager.Instance != null)
            {
                FirebaseNotificationManager.Instance.OnNotificationStateChanged -= RefreshSettingsState;
            }
        }

        private void Update()
        {
            bool landscape = IsLandscapeNow();
            if (_hasBuiltOnce && landscape != _lastBuiltLandscape)
            {
                AppScreenId keep = _currentScreen;
                BuildAllMenuPanels(landscape);
                ShowScreen(keep);
            }

            if (_currentScreen == AppScreenId.Welcome && _welcomePromptText != null)
            {
                float alpha = 0.65f + Mathf.Sin(Time.unscaledTime * 3.2f) * 0.35f;
                Color c = _welcomePromptText.color;
                c.a = alpha;
                _welcomePromptText.color = c;
            }
        }

        private static bool IsLandscapeNow() => Screen.width > Screen.height;

        public void ShowScreen(AppScreenId screenId)
        {
            _currentScreen = screenId;
            foreach (var kv in _panels)
            {
                if (kv.Value != null) kv.Value.SetActive(kv.Key == screenId);
            }

            AdMobManager.Instance?.SetSurface(MapMenuSurface(screenId));
            AnalyticsManager.Instance?.TrackScreenView(screenId.ToString());

            if (screenId == AppScreenId.MainLobby)
            {
                RefreshLobbyState();
                FirebaseNotificationManager.Instance?.TryPromptJustInTimeInLobby();
            }
            else if (screenId == AppScreenId.PlayerProfile) RefreshProfileState();
            else if (screenId == AppScreenId.Settings) RefreshSettingsState();
            else if (screenId == AppScreenId.GuestLogin) RefreshGuestInput();
        }

        private static AdPlacementSurface MapMenuSurface(AppScreenId screenId) => screenId switch
        {
            AppScreenId.Welcome => AdPlacementSurface.Welcome,
            AppScreenId.GuestLogin => AdPlacementSurface.GuestLogin,
            AppScreenId.MainLobby => AdPlacementSurface.MainLobby,
            AppScreenId.ModeSelection => AdPlacementSurface.ModeSelection,
            AppScreenId.PlayerProfile => AdPlacementSurface.Profile,
            AppScreenId.Settings => AdPlacementSurface.Settings,
            _ => AdPlacementSurface.MainLobby
        };

        private void BuildAllMenuPanels(bool landscape)
        {
            _lastBuiltLandscape = landscape;
            _hasBuiltOnce = true;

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

            BuildWelcomePanel(safeRoot, landscape);
            BuildGuestLoginPanel(safeRoot, landscape);
            BuildMainLobbyPanel(safeRoot, landscape);
            BuildModeSelectionPanel(safeRoot, landscape);
            BuildProfilePanel(safeRoot, landscape);
            BuildSettingsPanel(safeRoot, landscape);
        }

        // Screen 2: Welcome Screen
        private void BuildWelcomePanel(Transform parent, bool landscape)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_Welcome", AppScreenId.Welcome);

            var plaque = SnackUiFactory.CreateWoodPlaque(panel, "WelcomeCard", SnackPalette.CreamLight, 10f);
            SetAnchored(plaque.root,
                landscape ? new Vector2(0.16f, 0.10f) : new Vector2(0.06f, 0.12f),
                landscape ? new Vector2(0.84f, 0.90f) : new Vector2(0.94f, 0.89f));
            RectTransform card = plaque.face;

            CreateResponsiveLogo(card,
                landscape ? new Vector2(0.05f, 0.18f) : new Vector2(0.22f, 0.62f),
                landscape ? new Vector2(0.43f, 0.86f) : new Vector2(0.78f, 0.94f));

            CreateTitleWordmark(card,
                landscape ? new Vector2(0.44f, 0.59f) : new Vector2(0.05f, 0.40f),
                landscape ? new Vector2(0.97f, 0.92f) : new Vector2(0.95f, 0.62f));

            var sub = SnackUiFactory.CreateText(card, "Subtitle",
                "Roll the dice, climb crisp ladders,\nand race your favorite snacks to 100!",
                landscape ? 22f : 25f, SnackPalette.InkBrownMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            SetAnchored(sub.rectTransform,
                landscape ? new Vector2(0.46f, 0.43f) : new Vector2(0.08f, 0.29f),
                landscape ? new Vector2(0.95f, 0.59f) : new Vector2(0.92f, 0.40f));

            var guestBtn = SnackUiFactory.CreateCartoonButton(card, "ContinueGuestBtn", "PLAY AS GUEST",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, landscape ? 32f : 36f);
            SetAnchored(guestBtn.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.48f, 0.25f) : new Vector2(0.10f, 0.16f),
                landscape ? new Vector2(0.93f, 0.41f) : new Vector2(0.90f, 0.27f));
            guestBtn.onClick.AddListener(() => ShowScreen(AppScreenId.GuestLogin));

            var skipBtn = SnackUiFactory.CreateCartoonButton(card, "SkipToLobbyBtn", "JUMP STRAIGHT IN",
                SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, landscape ? 26f : 28f);
            SetAnchored(skipBtn.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.52f, 0.09f) : new Vector2(0.16f, 0.05f),
                landscape ? new Vector2(0.89f, 0.21f) : new Vector2(0.84f, 0.135f));
            skipBtn.onClick.AddListener(() =>
            {
                MarkOnboardingDone(null);
                ShowScreen(AppScreenId.MainLobby);
            });

            var hintPill = SnackUiFactory.CreatePill(panel, "TapHintPill", new Color(0.28f, 0.14f, 0.06f, 0.86f));
            SetAnchored(hintPill,
                landscape ? new Vector2(0.28f, 0.020f) : new Vector2(0.12f, 0.025f),
                landscape ? new Vector2(0.72f, 0.082f) : new Vector2(0.88f, 0.088f));
            _welcomePromptText = SnackUiFactory.CreateText(hintPill, "TapHint", "NO ACCOUNT NEEDED FOR LOCAL PLAY", 20f, SnackPalette.CreamLight);
            SnackUiFactory.StretchFull(_welcomePromptText.rectTransform, 8f);
        }

        // Screen 3: Guest Login
        private void BuildGuestLoginPanel(Transform parent, bool landscape)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_GuestLogin", AppScreenId.GuestLogin);
            BuildTopHeader(panel, "GUEST PLAYER", landscape, () => ShowScreen(AppScreenId.Welcome));

            var plaque = SnackUiFactory.CreateWoodPlaque(panel, "GuestCard", SnackPalette.CreamLight, 10f);
            SetAnchored(plaque.root,
                landscape ? new Vector2(0.22f, 0.14f) : new Vector2(0.06f, 0.20f),
                landscape ? new Vector2(0.78f, 0.82f) : new Vector2(0.94f, 0.82f));
            RectTransform card = plaque.face;

            var info = SnackUiFactory.CreateText(card, "Info", "Pick your player name.\nYou can change it anytime!", 30f, SnackPalette.InkBrown);
            SetAnchored(info.rectTransform, new Vector2(0.08f, 0.70f), new Vector2(0.92f, 0.90f));

            _guestNameInput = SnackUiFactory.CreateInputField(card, "GuestNameInput", "Enter nickname (e.g. Chef Alex)", 30f, 16);
            SetAnchored(_guestNameInput.GetComponent<RectTransform>(), new Vector2(0.10f, 0.48f), new Vector2(0.90f, 0.64f));

            var confirmBtn = SnackUiFactory.CreateCartoonButton(card, "ConfirmGuestBtn", "LET'S PLAY!",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 36f);
            SetAnchored(confirmBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.24f), new Vector2(0.88f, 0.40f));
            confirmBtn.onClick.AddListener(() =>
            {
                string entered = _guestNameInput != null ? _guestNameInput.text.Trim() : string.Empty;
                MarkOnboardingDone(string.IsNullOrWhiteSpace(entered) ? "Snack Fan" : entered);
                ShowScreen(AppScreenId.MainLobby);
            });

            var note = SnackUiFactory.CreateText(card, "PrivacyNote", "Saved safely on your device.\nOffline matches never require internet.", 22f, SnackPalette.InkBrownMuted, TextAlignmentOptions.Center, FontStyles.Normal);
            SetAnchored(note.rectTransform, new Vector2(0.08f, 0.06f), new Vector2(0.92f, 0.19f));
        }

        // Screen 4: Main Lobby (ONE Dominant Hero PLAY CTA + Profile Medallion + Settings + Resume)
        private void BuildMainLobbyPanel(Transform parent, bool landscape)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_MainLobby", AppScreenId.MainLobby);

            // Top Profile & Settings Wood Bar
            var topPlaque = SnackUiFactory.CreateWoodPlaque(panel, "TopBar", new Color(0.45f, 0.24f, 0.11f, 0.96f), 5f, darkWoodFrame: true);
            SetAnchored(topPlaque.root, new Vector2(0.04f, 0.89f), new Vector2(0.96f, 0.975f));
            SnackUiFactory.AddGlossStrip(topPlaque.face, 0.12f);

            var profileBtn = SnackUiFactory.CreateCartoonButton(topPlaque.face, "ProfileBtn", "",
                SnackPalette.CreamLight, SnackPalette.CreamWarm, SnackPalette.InkBrown, 24f);
            SetAnchored(profileBtn.GetComponent<RectTransform>(),
                new Vector2(0.015f, 0.12f),
                new Vector2(landscape ? 0.42f : 0.65f, 0.88f));
            profileBtn.onClick.AddListener(() => ShowScreen(AppScreenId.PlayerProfile));

            var avSlot = new GameObject("AvatarSlot", typeof(RectTransform));
            avSlot.transform.SetParent(profileBtn.transform, false);
            SetAnchored(avSlot.GetComponent<RectTransform>(), new Vector2(0.03f, 0.10f), new Vector2(0.22f, 0.90f));
            var lobbyMed = SnackUiFactory.CreateAvatarMedallion(avSlot.transform, "LobbyMed", SnackPalette.WarmOrange);
            SnackUiFactory.StretchFull(lobbyMed.root);
            _lobbyAvatarDisc = lobbyMed.discImg;
            _lobbyAvatarImage = lobbyMed.iconImg;

            _lobbyGreetingText = SnackUiFactory.CreateText(profileBtn.transform, "Greeting", "Hi, Snack Fan!", 26f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(_lobbyGreetingText.rectTransform, new Vector2(0.25f, 0.14f), new Vector2(0.96f, 0.88f));

            var settingsBtn = SnackUiFactory.CreateCartoonButton(topPlaque.face, "SettingsBtn", "SETTINGS",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 24f);
            SetAnchored(settingsBtn.GetComponent<RectTransform>(),
                new Vector2(landscape ? 0.80f : 0.68f, 0.12f),
                new Vector2(0.985f, 0.88f));
            settingsBtn.onClick.AddListener(() => ShowScreen(AppScreenId.Settings));

            if (landscape)
            {
                // Left Showcase Column: Logo + Bespoke 2.5D Game Title Wordmark + 4 Mascot Medallions (clear above bottom banner)
                CreateResponsiveLogo(panel, new Vector2(0.09f, 0.49f), new Vector2(0.43f, 0.875f));

                CreateTitleWordmark(panel, new Vector2(0.025f, 0.27f), new Vector2(0.495f, 0.495f));

                BuildMascotParade(panel, new Vector2(0.05f, 0.125f), new Vector2(0.47f, 0.260f));

                // Right Action Plaque: ONE Hero PLAY Button + Conditional Resume + Optional 30M Ad-Free Reward
                var actionPlaque = SnackUiFactory.CreateWoodPlaque(panel, "HeroActionPlaque", SnackPalette.CreamLight, 10f);
                SetAnchored(actionPlaque.root, new Vector2(0.51f, 0.125f), new Vector2(0.96f, 0.855f));

                var tagline = SnackUiFactory.CreateText(actionPlaque.face, "HeroTagline",
                    "Classic 10x10 Snakes & Ladders\nLocal, AI & Online Multiplayer!",
                    24f, SnackPalette.InkBrown);
                SetAnchored(tagline.rectTransform, new Vector2(0.08f, 0.74f), new Vector2(0.92f, 0.94f));

                var playBtn = SnackUiFactory.CreateCartoonButton(actionPlaque.face, "HeroPlayButton", "PLAY",
                    SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 58f);
                SetAnchored(playBtn.GetComponent<RectTransform>(), new Vector2(0.08f, 0.43f), new Vector2(0.92f, 0.71f));
                playBtn.onClick.AddListener(() => ShowScreen(AppScreenId.ModeSelection));

                _resumeMatchBtn = SnackUiFactory.CreateCartoonButton(actionPlaque.face, "ResumeSavedBtn", "RESUME SAVED MATCH",
                    SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 26f);
                SetAnchored(_resumeMatchBtn.GetComponent<RectTransform>(), new Vector2(0.10f, 0.24f), new Vector2(0.90f, 0.39f));
                _resumeMatchBtn.onClick.AddListener(HandleResumeSavedMatch);

                _lobbyAdFreeBtn = SnackUiFactory.CreateCartoonButton(actionPlaque.face, "AdFreeRewardBtn", "WATCH AD: 30M AD-FREE",
                    SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 22f);
                SetAnchored(_lobbyAdFreeBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.06f), new Vector2(0.88f, 0.20f));
                _lobbyAdFreeLabel = _lobbyAdFreeBtn.GetComponentInChildren<TextMeshProUGUI>();
                _lobbyAdFreeBtn.onClick.AddListener(HandleWatchRewardedAdFree);
            }
            else
            {
                // Portrait Stacked Hero Stage (leaves clean >=12dp margin at bottom for Adaptive Banner)
                CreateResponsiveLogo(panel, new Vector2(0.22f, 0.665f), new Vector2(0.78f, 0.875f));

                CreateTitleWordmark(panel, new Vector2(0.04f, 0.50f), new Vector2(0.96f, 0.665f));

                BuildMascotParade(panel, new Vector2(0.07f, 0.40f), new Vector2(0.93f, 0.498f));

                var playBtn = SnackUiFactory.CreateCartoonButton(panel, "HeroPlayButton", "PLAY",
                    SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 60f);
                SetAnchored(playBtn.GetComponent<RectTransform>(), new Vector2(0.10f, 0.265f), new Vector2(0.90f, 0.382f));
                playBtn.onClick.AddListener(() => ShowScreen(AppScreenId.ModeSelection));

                _resumeMatchBtn = SnackUiFactory.CreateCartoonButton(panel, "ResumeSavedBtn", "RESUME SAVED MATCH",
                    SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 28f);
                SetAnchored(_resumeMatchBtn.GetComponent<RectTransform>(), new Vector2(0.14f, 0.185f), new Vector2(0.86f, 0.250f));
                _resumeMatchBtn.onClick.AddListener(HandleResumeSavedMatch);

                _lobbyAdFreeBtn = SnackUiFactory.CreateCartoonButton(panel, "AdFreeRewardBtn", "WATCH AD: 30M AD-FREE",
                    SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 24f);
                SetAnchored(_lobbyAdFreeBtn.GetComponent<RectTransform>(), new Vector2(0.16f, 0.112f), new Vector2(0.84f, 0.172f));
                _lobbyAdFreeLabel = _lobbyAdFreeBtn.GetComponentInChildren<TextMeshProUGUI>();
                _lobbyAdFreeBtn.onClick.AddListener(HandleWatchRewardedAdFree);
            }
        }

        private void BuildMascotParade(Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var parade = new GameObject("SnackParade", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            parade.transform.SetParent(parent, false);
            SetAnchored(parade.GetComponent<RectTransform>(), anchorMin, anchorMax);
            var hlg = parade.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 14f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;

            Color[] discColors = { SnackPalette.CoralRed, SnackPalette.SkyBlue, SnackPalette.GoldenYellow, SnackPalette.BrightGreen };
            for (int i = 0; i < 4; i++)
            {
                var slot = new GameObject($"MascotSlot_{i}", typeof(RectTransform));
                slot.transform.SetParent(parade.transform, false);
                Color col = (i < characters.Count && characters[i] != null) ? characters[i].PrimaryColor : discColors[i];
                var med = SnackUiFactory.CreateAvatarMedallion(slot.transform, $"Mascot_{i}", Color.Lerp(col, Color.white, 0.22f));
                SnackUiFactory.StretchFull(med.root);
                if (i < characters.Count && characters[i] != null)
                {
                    med.iconImg.sprite = characters[i].TokenSprite != null ? characters[i].TokenSprite : characters[i].PortraitSprite;
                    med.iconImg.color = Color.white;
                }
            }
        }

        // Screen 5: Game Mode Selection (Rich Illustrated Mascot Mode Cards!)
        private void BuildModeSelectionPanel(Transform parent, bool landscape)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_ModeSelection", AppScreenId.ModeSelection);
            BuildTopHeader(panel, "CHOOSE MODE", landscape, () => ShowScreen(AppScreenId.MainLobby));

            var stack = new GameObject("ModeCards", typeof(RectTransform));
            stack.transform.SetParent(panel, false);
            SetAnchored(stack.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.04f, 0.125f) : new Vector2(0.06f, 0.125f),
                landscape ? new Vector2(0.96f, 0.855f) : new Vector2(0.94f, 0.865f));

            if (landscape)
            {
                var hlg = stack.AddComponent<HorizontalLayoutGroup>();
                hlg.spacing = 24f;
                hlg.childControlWidth = true;
                hlg.childControlHeight = true;
                hlg.childForceExpandWidth = true;
                hlg.childForceExpandHeight = true;
            }
            else
            {
                var vlg = stack.AddComponent<VerticalLayoutGroup>();
                vlg.spacing = 24f;
                vlg.childControlWidth = true;
                vlg.childControlHeight = true;
                vlg.childForceExpandWidth = true;
                vlg.childForceExpandHeight = true;
            }

            CreateIllustratedModeCard(stack.transform, landscape, 0,
                "LOCAL MULTIPLAYER", "2-4 Players on One Device\nNo Internet Needed", "PASS & PLAY",
                SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark,
                () => GameManager.Instance.LoadCharacterSelection(GameModeType.LocalMultiplayer));

            CreateIllustratedModeCard(stack.transform, landscape, 3,
                "PLAY AGAINST AI", "Challenge Easy, Medium\nor Hard Snack Bots", "SOLO VS BOTS",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark,
                () => GameManager.Instance.LoadCharacterSelection(GameModeType.PlayAgainstAI));

            CreateIllustratedModeCard(stack.transform, landscape, 1,
                "ONLINE MULTIPLAYER", "Room Code, Invite Friends\nor Quick Match", "ONLINE PLAY",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark,
                () => GameManager.Instance.LoadOnlineLobby());
        }

        private void CreateIllustratedModeCard(
            Transform parent,
            bool landscape,
            int mascotIndex,
            string title,
            string desc,
            string badgeText,
            Color fill,
            Color dark,
            Action onClick)
        {
            var btn = SnackUiFactory.CreateCartoonButton(parent, $"Mode_{title}", "", fill, dark, Color.white, 30f);
            var label = btn.GetComponentInChildren<TextMeshProUGUI>();
            if (label != null) label.text = string.Empty;

            Transform face = btn.transform.Find("Face");
            Sprite art = (mascotIndex < characters.Count && characters[mascotIndex] != null)
                ? (characters[mascotIndex].TokenSprite != null ? characters[mascotIndex].TokenSprite : characters[mascotIndex].PortraitSprite)
                : null;

            if (landscape)
            {
                // Tall card with Cream Showcase Alcove on top, Bold Title + Description + Pill CTA below
                var alcove = SnackUiFactory.CreatePanel(face, "ArtAlcove", SnackPalette.CreamLight);
                SetAnchored(alcove, new Vector2(0.08f, 0.48f), new Vector2(0.92f, 0.93f));
                var medSlot = new GameObject("MedSlot", typeof(RectTransform));
                medSlot.transform.SetParent(alcove, false);
                SetAnchored(medSlot.GetComponent<RectTransform>(), new Vector2(0.10f, 0.08f), new Vector2(0.90f, 0.92f));
                var med = SnackUiFactory.CreateAvatarMedallion(medSlot.transform, "ModeMed", Color.Lerp(fill, Color.white, 0.30f));
                SnackUiFactory.StretchFull(med.root);
                if (art != null) { med.iconImg.sprite = art; med.iconImg.color = Color.white; }

                var titleTxt = SnackUiFactory.CreateText(face, "CardTitle", title, 28f, Color.white);
                SetAnchored(titleTxt.rectTransform, new Vector2(0.06f, 0.34f), new Vector2(0.94f, 0.46f));

                var descTxt = SnackUiFactory.CreateText(face, "CardDesc", desc, 20f, SnackPalette.CreamLight, TextAlignmentOptions.Center, FontStyles.Normal);
                SetAnchored(descTxt.rectTransform, new Vector2(0.08f, 0.17f), new Vector2(0.92f, 0.33f));

                var ctaPill = SnackUiFactory.CreateBadgePill(face, "CtaPill", badgeText, Color.white, dark, 18f);
                SetAnchored(ctaPill.root, new Vector2(0.16f, 0.045f), new Vector2(0.84f, 0.145f));
            }
            else
            {
                // Wide Portrait Card: Circular Medallion Left + Title & Desc Right
                var medSlot = new GameObject("MedSlot", typeof(RectTransform));
                medSlot.transform.SetParent(face, false);
                SetAnchored(medSlot.GetComponent<RectTransform>(), new Vector2(0.04f, 0.14f), new Vector2(0.30f, 0.86f));
                var med = SnackUiFactory.CreateAvatarMedallion(medSlot.transform, "ModeMed", SnackPalette.CreamLight);
                SnackUiFactory.StretchFull(med.root);
                if (art != null) { med.iconImg.sprite = art; med.iconImg.color = Color.white; }

                var titleTxt = SnackUiFactory.CreateText(face, "CardTitle", title, 34f, Color.white, TextAlignmentOptions.MidlineLeft);
                SetAnchored(titleTxt.rectTransform, new Vector2(0.33f, 0.56f), new Vector2(0.95f, 0.88f));

                var descTxt = SnackUiFactory.CreateText(face, "CardDesc", desc, 23f, SnackPalette.CreamLight, TextAlignmentOptions.MidlineLeft, FontStyles.Normal);
                SetAnchored(descTxt.rectTransform, new Vector2(0.33f, 0.14f), new Vector2(0.95f, 0.54f));
            }

            btn.onClick.AddListener(() => onClick?.Invoke());
        }

        // Screen 14: Player Profile
        private void BuildProfilePanel(Transform parent, bool landscape)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_Profile", AppScreenId.PlayerProfile);
            BuildTopHeader(panel, "PLAYER PROFILE", landscape, () => ShowScreen(AppScreenId.MainLobby));

            var plaque = SnackUiFactory.CreateWoodPlaque(panel, "ProfileCard", SnackPalette.CreamLight, 10f);
            SetAnchored(plaque.root,
                landscape ? new Vector2(0.10f, 0.125f) : new Vector2(0.05f, 0.115f),
                landscape ? new Vector2(0.90f, 0.865f) : new Vector2(0.95f, 0.875f));
            RectTransform card = plaque.face;

            var avSlot = new GameObject("ProfileAvSlot", typeof(RectTransform));
            avSlot.transform.SetParent(card, false);
            SetAnchored(avSlot.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.05f, 0.42f) : new Vector2(0.28f, 0.72f),
                landscape ? new Vector2(0.36f, 0.92f) : new Vector2(0.72f, 0.95f));
            var profMed = SnackUiFactory.CreateAvatarMedallion(avSlot.transform, "ProfileMed", SnackPalette.WarmOrange);
            SnackUiFactory.StretchFull(profMed.root);
            _profileAvatarDisc = profMed.discImg;
            _profileAvatarPreview = profMed.iconImg;

            var picker = new GameObject("AvatarPicker", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            picker.transform.SetParent(card, false);
            SetAnchored(picker.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.04f, 0.24f) : new Vector2(0.05f, 0.59f),
                landscape ? new Vector2(0.38f, 0.37f) : new Vector2(0.95f, 0.69f));
            var phlg = picker.GetComponent<HorizontalLayoutGroup>();
            phlg.spacing = 8f;
            phlg.childControlWidth = true;
            phlg.childControlHeight = true;

            string[] shortNames = { "Burger", "Donut", "Fries", "Pizza" };
            Color[] colors = { SnackPalette.CoralRed, SnackPalette.SkyBlue, SnackPalette.GoldenYellow, SnackPalette.BrightGreen };
            Color[] darks = { SnackPalette.CoralRedDark, SnackPalette.SkyBlueDark, SnackPalette.GoldenYellowDark, SnackPalette.BrightGreenDark };
            for (int i = 0; i < 4; i++)
            {
                int captured = i;
                Color txtColor = (i == 2) ? SnackPalette.InkBrown : Color.white;
                var pickBtn = SnackUiFactory.CreateCartoonButton(picker.transform, $"Pick_{shortNames[i]}", shortNames[i], colors[i], darks[i], txtColor, 20f);
                var glow = SnackUiFactory.CreatePanel(pickBtn.transform, "PickGlow", SnackPalette.InkBrown);
                SnackUiFactory.StretchFull(glow, -4f);
                glow.SetAsFirstSibling();
                _profilePickGlows[i] = glow.GetComponent<UnityEngine.UI.Image>();
                pickBtn.onClick.AddListener(() =>
                {
                    _selectedProfileAvatarIndex = captured;
                    UpdateProfileAvatarPreview();
                });
            }

            _profileNameInput = SnackUiFactory.CreateInputField(card, "ProfileNameInput", "Your Nickname", 28f, 16);
            SetAnchored(_profileNameInput.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.42f, 0.74f) : new Vector2(0.06f, 0.45f),
                landscape ? new Vector2(0.95f, 0.90f) : new Vector2(0.94f, 0.555f));

            var statsPanel = SnackUiFactory.CreatePanel(card, "StatsBox", SnackPalette.CreamWarm);
            SetAnchored(statsPanel,
                landscape ? new Vector2(0.42f, 0.28f) : new Vector2(0.06f, 0.21f),
                landscape ? new Vector2(0.95f, 0.69f) : new Vector2(0.94f, 0.42f));
            _profileStatsText = SnackUiFactory.CreateText(statsPanel, "StatsLabel", "Matches Played: 0\nWins: 0\nLadders Climbed: 0", 26f, SnackPalette.InkBrown);
            SnackUiFactory.StretchFull(_profileStatsText.rectTransform, 16f);

            var saveBtn = SnackUiFactory.CreateCartoonButton(card, "SaveProfileBtn", "SAVE PROFILE",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 32f);
            SetAnchored(saveBtn.GetComponent<RectTransform>(),
                landscape ? new Vector2(0.42f, 0.06f) : new Vector2(0.12f, 0.05f),
                landscape ? new Vector2(0.95f, 0.22f) : new Vector2(0.88f, 0.165f));
            saveBtn.onClick.AddListener(HandleSaveProfile);
        }

        // Screen 15: Settings
        private void BuildSettingsPanel(Transform parent, bool landscape)
        {
            RectTransform panel = CreateFullScreenContainer(parent, "Panel_Settings", AppScreenId.Settings);
            BuildTopHeader(panel, "SETTINGS", landscape, () => ShowScreen(AppScreenId.MainLobby));

            var plaque = SnackUiFactory.CreateWoodPlaque(panel, "SettingsCard", SnackPalette.CreamLight, 10f);
            SetAnchored(plaque.root,
                landscape ? new Vector2(0.16f, 0.06f) : new Vector2(0.05f, 0.06f),
                landscape ? new Vector2(0.84f, 0.865f) : new Vector2(0.95f, 0.875f));
            RectTransform card = plaque.face;

            var musicLbl = SnackUiFactory.CreateText(card, "MusicLbl", "MUSIC VOLUME", 24f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(musicLbl.rectTransform, new Vector2(0.06f, 0.85f), new Vector2(0.60f, 0.93f));
            var musicMuteBtn = SnackUiFactory.CreateCartoonButton(card, "MusicMuteBtn", "ON", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 22f);
            SetAnchored(musicMuteBtn.GetComponent<RectTransform>(), new Vector2(0.68f, 0.85f), new Vector2(0.94f, 0.93f));
            _musicToggleLabel = musicMuteBtn.GetComponentInChildren<TextMeshProUGUI>();
            musicMuteBtn.onClick.AddListener(() =>
            {
                if (SettingsManager.Instance == null) return;
                SettingsManager.Instance.SetMusicMuted(!SettingsManager.Instance.MusicMuted);
                RefreshSettingsState();
            });

            _musicSlider = SnackUiFactory.CreateSlider(card, "MusicSlider", SnackPalette.WarmOrange);
            SetAnchored(_musicSlider.GetComponent<RectTransform>(), new Vector2(0.06f, 0.77f), new Vector2(0.94f, 0.835f));
            _musicSlider.onValueChanged.AddListener(v => SettingsManager.Instance?.SetMusicVolume(v));

            var sfxLbl = SnackUiFactory.CreateText(card, "SfxLbl", "SOUND EFFECTS", 24f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(sfxLbl.rectTransform, new Vector2(0.06f, 0.66f), new Vector2(0.60f, 0.74f));
            var sfxMuteBtn = SnackUiFactory.CreateCartoonButton(card, "SfxMuteBtn", "ON", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 22f);
            SetAnchored(sfxMuteBtn.GetComponent<RectTransform>(), new Vector2(0.68f, 0.66f), new Vector2(0.94f, 0.74f));
            _sfxToggleLabel = sfxMuteBtn.GetComponentInChildren<TextMeshProUGUI>();
            sfxMuteBtn.onClick.AddListener(() =>
            {
                if (SettingsManager.Instance == null) return;
                SettingsManager.Instance.SetSfxMuted(!SettingsManager.Instance.SfxMuted);
                RefreshSettingsState();
            });

            _sfxSlider = SnackUiFactory.CreateSlider(card, "SfxSlider", SnackPalette.SkyBlue);
            SetAnchored(_sfxSlider.GetComponent<RectTransform>(), new Vector2(0.06f, 0.58f), new Vector2(0.94f, 0.645f));
            _sfxSlider.onValueChanged.AddListener(v => SettingsManager.Instance?.SetSfxVolume(v));

            var hapLbl = SnackUiFactory.CreateText(card, "HapLbl", "VIBRATION", 24f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(hapLbl.rectTransform, new Vector2(0.06f, 0.46f), new Vector2(0.60f, 0.54f));
            var hapBtn = SnackUiFactory.CreateCartoonButton(card, "HapBtn", "ON", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 22f);
            SetAnchored(hapBtn.GetComponent<RectTransform>(), new Vector2(0.64f, 0.46f), new Vector2(0.94f, 0.54f));
            _hapticsToggleLabel = hapBtn.GetComponentInChildren<TextMeshProUGUI>();
            hapBtn.onClick.AddListener(() =>
            {
                if (SettingsManager.Instance == null) return;
                SettingsManager.Instance.SetHapticsEnabled(!SettingsManager.Instance.HapticsEnabled);
                RefreshSettingsState();
            });

            var spdLbl = SnackUiFactory.CreateText(card, "SpdLbl", "GAME SPEED", 24f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(spdLbl.rectTransform, new Vector2(0.06f, 0.34f), new Vector2(0.60f, 0.42f));
            var spdBtn = SnackUiFactory.CreateCartoonButton(card, "SpdBtn", "NORMAL", SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 22f);
            SetAnchored(spdBtn.GetComponent<RectTransform>(), new Vector2(0.64f, 0.34f), new Vector2(0.94f, 0.42f));
            _speedToggleLabel = spdBtn.GetComponentInChildren<TextMeshProUGUI>();
            spdBtn.onClick.AddListener(() =>
            {
                if (SettingsManager.Instance == null) return;
                SettingsManager.Instance.SetFastAnimations(!SettingsManager.Instance.FastAnimations);
                RefreshSettingsState();
            });

            var notifLbl = SnackUiFactory.CreateText(card, "NotifLbl", "NOTIFICATIONS", 24f, SnackPalette.InkBrown, TextAlignmentOptions.MidlineLeft);
            SetAnchored(notifLbl.rectTransform, new Vector2(0.06f, 0.22f), new Vector2(0.60f, 0.30f));
            var notifBtn = SnackUiFactory.CreateCartoonButton(card, "NotifBtn", "ON", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 22f);
            SetAnchored(notifBtn.GetComponent<RectTransform>(), new Vector2(0.64f, 0.22f), new Vector2(0.94f, 0.30f));
            _notificationsToggleLabel = notifBtn.GetComponentInChildren<TextMeshProUGUI>();
            notifBtn.onClick.AddListener(() =>
            {
                bool currentOn = FirebaseNotificationManager.Instance != null
                    ? FirebaseNotificationManager.Instance.AreNotificationsEffectivelyEnabled
                    : (SettingsManager.Instance != null && SettingsManager.Instance.NotificationsEnabled);
                bool nextState = !currentOn;
                if (FirebaseNotificationManager.Instance != null)
                {
                    FirebaseNotificationManager.Instance.SetUserNotificationsEnabled(nextState);
                }
                else
                {
                    SettingsManager.Instance?.SetNotificationsEnabled(nextState);
                }
                RefreshSettingsState();
            });

            var clearSaveBtn = SnackUiFactory.CreateCartoonButton(card, "ClearSaveBtn", "CLEAR SAVED MATCH",
                SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white, 22f);
            SetAnchored(clearSaveBtn.GetComponent<RectTransform>(), new Vector2(0.06f, 0.05f), new Vector2(0.48f, 0.165f));
            clearSaveBtn.onClick.AddListener(() =>
            {
                SaveManager.Instance?.ClearSavedMatch();
                UIManager.Instance?.ShowToast("Saved match cleared!");
            });

            var privacyBtn = SnackUiFactory.CreateCartoonButton(card, "PrivacySettingsBtn", "PRIVACY & ADS",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 22f);
            SetAnchored(privacyBtn.GetComponent<RectTransform>(), new Vector2(0.52f, 0.05f), new Vector2(0.94f, 0.165f));
            privacyBtn.onClick.AddListener(() => AdMobManager.Instance?.ShowPrivacyOptionsOrPolicy());
        }

        private void BuildTopHeader(Transform parent, string title, bool landscape, Action onBack)
        {
            var barPlaque = SnackUiFactory.CreateWoodPlaque(parent, "HeaderBar", new Color(0.45f, 0.24f, 0.11f, 0.96f), 5f, darkWoodFrame: true);
            SetAnchored(barPlaque.root, new Vector2(0.04f, 0.89f), new Vector2(0.96f, 0.975f));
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

        private RectTransform CreateFullScreenContainer(Transform parent, string name, AppScreenId screenId)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            SnackUiFactory.StretchFull(rt);
            _panels[screenId] = go;
            return rt;
        }

        private UnityEngine.UI.Image CreateResponsiveLogo(Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject("LogoEmblem", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            SetAnchored(rt, anchorMin, anchorMax);
            var img = go.GetComponent<UnityEngine.UI.Image>();
            img.sprite = logoSprite;
            img.preserveAspect = true;
            img.raycastTarget = false;
            return img;
        }

        private void CreateTitleWordmark(Transform parent, Vector2 anchorMin, Vector2 anchorMax)
        {
            if (titleLogoSprite != null)
            {
                var go = new GameObject("GameTitleLogo", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                go.transform.SetParent(parent, false);
                SetAnchored(go.GetComponent<RectTransform>(), anchorMin, anchorMax);
                var img = go.GetComponent<UnityEngine.UI.Image>();
                img.sprite = titleLogoSprite;
                img.preserveAspect = true;
                img.color = Color.white;
                img.raycastTarget = false;
            }
            else
            {
                var ribbon = SnackUiFactory.CreateHeaderRibbon(parent, "TitleBanner", SnackPalette.GameTitleTwoLine,
                    SnackPalette.WoodFrame, SnackPalette.WoodFrameDark, SnackPalette.GoldenYellow, 32f);
                SetAnchored(ribbon, anchorMin, anchorMax);
            }
        }

        private void RefreshLobbyState()
        {
            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : new PlayerProfileData();
            if (_lobbyGreetingText != null) _lobbyGreetingText.text = $"Hi, {profile.DisplayName}!";
            if (_lobbyAvatarImage != null && characters.Count > 0)
            {
                int idx = Mathf.Clamp(profile.FavoriteCharacterId, 0, characters.Count - 1);
                _lobbyAvatarImage.sprite = characters[idx].TokenSprite != null ? characters[idx].TokenSprite : characters[idx].PortraitSprite;
                _lobbyAvatarImage.color = Color.white;
                if (_lobbyAvatarDisc != null) _lobbyAvatarDisc.color = Color.Lerp(characters[idx].PrimaryColor, Color.white, 0.28f);
            }
            if (_resumeMatchBtn != null)
            {
                bool hasSave = SaveManager.Instance != null && SaveManager.Instance.HasValidSavedMatch();
                _resumeMatchBtn.gameObject.SetActive(hasSave);
            }
            RefreshLobbyAdFreeButton();
        }

        private void RefreshLobbyAdFreeButton()
        {
            if (_lobbyAdFreeLabel == null) return;
            AdMobManager ads = AdMobManager.Instance;
            if (ads != null && ads.RemainingAdFreeMinutes > 0)
            {
                _lobbyAdFreeLabel.text = $"AD-FREE ACTIVE ({ads.RemainingAdFreeMinutes}M) +30M";
            }
            else if (ads != null && ads.AdFreeMatchesRemaining > 0)
            {
                _lobbyAdFreeLabel.text = "NEXT MATCH AD-FREE  |  +30M";
            }
            else
            {
                _lobbyAdFreeLabel.text = "WATCH AD: 30M AD-FREE";
            }
        }

        private void HandleWatchRewardedAdFree()
        {
            AdMobManager.Instance?.ShowRewardedAdForAdFreePass(_ => RefreshLobbyAdFreeButton());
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
            _profileAvatarPreview.color = Color.white;
            if (_profileAvatarDisc != null) _profileAvatarDisc.color = Color.Lerp(characters[idx].PrimaryColor, Color.white, 0.25f);
            for (int i = 0; i < _profilePickGlows.Length; i++)
            {
                if (_profilePickGlows[i] != null) _profilePickGlows[i].enabled = (i == idx);
            }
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
            if (_notificationsToggleLabel != null)
            {
                bool alertsOn = FirebaseNotificationManager.Instance != null
                    ? FirebaseNotificationManager.Instance.AreNotificationsEffectivelyEnabled
                    : sm.NotificationsEnabled;
                _notificationsToggleLabel.text = alertsOn ? "ON" : "OFF";
            }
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
            if (titleLogoSprite == null) titleLogoSprite = Resources.Load<Sprite>("UI/GameTitleLogo");
            if (backdropSprite == null) backdropSprite = Resources.Load<Sprite>("Backgrounds/SnackTabletopBackdrop");
            if (logoSprite == null) Debug.LogWarning("[MainMenu] Missing logoSprite and Resources/UI/AppLogoEmblem fallback.");
            if (titleLogoSprite == null) Debug.LogWarning("[MainMenu] Missing titleLogoSprite and Resources/UI/GameTitleLogo fallback.");

            CanvasScaler scaler = GetComponentInParent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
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
