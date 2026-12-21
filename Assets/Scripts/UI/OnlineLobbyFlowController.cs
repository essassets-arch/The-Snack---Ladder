using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Monetization;
using SnackAndLadder.Saving;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Controls Screens 8, 9, and 10 inside Lobby.unity with responsive Portrait + Landscape 2.5D tabletop wood plaques:
    /// 8. Online Room Creation (2-4 players, Private/Public)
    /// 9. Join Room (Room Code input + Quick Random Matchmaking + Reconnect)
    /// 10. Waiting Lobby (Live Room Code, Copy/Share Invite, Connected Players Roster, Host Start Match)
    /// </summary>
    public sealed class OnlineLobbyFlowController : MonoBehaviour
    {
        private IOnlineSessionService _sessionService;
        private GameObject _createPanel;
        private GameObject _joinPanel;
        private GameObject _waitingPanel;

        private int _maxPlayers = 4;
        private bool _isPrivate = true;
        private bool _showingCreate = true;
        private bool _showingWaiting;
        private bool _lastBuiltLandscape;
        private bool _hasBuiltOnce;
        private string _lastStatusText = "Ready";

        private TextMeshProUGUI _createMaxPlayersLabel;
        private TextMeshProUGUI _createPrivacyLabel;
        private TextMeshProUGUI _statusBanner;
        private readonly UnityEngine.UI.Image[] _maxPlayerGlows = new UnityEngine.UI.Image[3];

        private TMP_InputField _roomCodeInput;
        private TextMeshProUGUI _waitingCodeText;
        private TextMeshProUGUI _waitingRosterText;
        private UnityEngine.UI.Button _startMatchButton;
        private bool _isBusy;

        private async void Start()
        {
            GameManager.EnsureExists();
            UIManager.EnsureExists();
            OrientationManager.Instance?.SetPortraitMode();
            AdMobManager.Instance?.SetSurface(AdPlacementSurface.OnlineLobby);

            FindSessionService();
            BuildUI(IsLandscapeNow());
            ShowJoinOrCreateScreen(showCreate: true);

            if (_sessionService != null)
            {
                _sessionService.OnRoomUpdated += HandleRoomUpdated;
                _sessionService.OnOnlineError += HandleOnlineError;
                SetStatus("Connecting to online match service...");
                string nick = GetPlayerName();
                OnlineOperationResult auth = await _sessionService.EnsureSignedInAsync(nick);
                SetStatus(auth.Success
                    ? $"Online ready as {nick}"
                    : $"Offline notice: {auth.ErrorMessage}");
            }
            else
            {
                SetStatus("Online session service initializing...");
            }
        }

        private void Update()
        {
            bool landscape = IsLandscapeNow();
            if (_hasBuiltOnce && landscape != _lastBuiltLandscape)
            {
                BuildUI(landscape);
                SetStatus(_lastStatusText);
                if (_showingWaiting && _sessionService != null && _sessionService.CurrentRoom != null)
                {
                    ShowWaitingLobby(_sessionService.CurrentRoom);
                }
                else
                {
                    ShowJoinOrCreateScreen(_showingCreate);
                }
            }
        }

        private static bool IsLandscapeNow() => Screen.width > Screen.height;

        private void OnDestroy()
        {
            if (_sessionService != null)
            {
                _sessionService.OnRoomUpdated -= HandleRoomUpdated;
                _sessionService.OnOnlineError -= HandleOnlineError;
            }
        }

        private void FindSessionService()
        {
            MonoBehaviour[] all = FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None);
            foreach (var mb in all)
            {
                if (mb is IOnlineSessionService svc)
                {
                    _sessionService = svc;
                    return;
                }
            }
        }

        private void BuildUI(bool landscape)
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

            for (int i = safeRoot.childCount - 1; i >= 0; i--) Destroy(safeRoot.GetChild(i).gameObject);

            float sideMargin = landscape ? 0.16f : 0.05f;

            // Top Wood Header
            var barPlaque = SnackUiFactory.CreateWoodPlaque(safeRoot, "HeaderBar", new Color(0.45f, 0.24f, 0.11f, 0.96f), 5f, darkWoodFrame: true);
            SetAnchored(barPlaque.root, new Vector2(0.04f, 0.895f), new Vector2(0.96f, 0.975f));
            SnackUiFactory.AddGlossStrip(barPlaque.face, 0.12f);

            var backBtn = SnackUiFactory.CreateCartoonButton(barPlaque.face, "BackBtn", "< MENU",
                SnackPalette.CreamLight, SnackPalette.CreamWarm, SnackPalette.InkBrown, 22f);
            SetAnchored(backBtn.GetComponent<RectTransform>(),
                new Vector2(0.015f, 0.13f),
                new Vector2(landscape ? 0.17f : 0.28f, 0.87f));
            backBtn.onClick.AddListener(HandleBackToMenu);

            var title = SnackUiFactory.CreateText(barPlaque.face, "HeaderTitle", "ONLINE MULTIPLAYER", 32f, SnackPalette.GoldenYellow);
            SetAnchored(title.rectTransform,
                new Vector2(landscape ? 0.20f : 0.30f, 0.08f),
                new Vector2(landscape ? 0.80f : 0.96f, 0.92f));

            // Segmented Tab Switcher (Create Room vs Join Room)
            var tabRow = new GameObject("TabRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tabRow.transform.SetParent(safeRoot, false);
            SetAnchored(tabRow.GetComponent<RectTransform>(), new Vector2(sideMargin, 0.815f), new Vector2(1f - sideMargin, 0.880f));
            var thlg = tabRow.GetComponent<HorizontalLayoutGroup>();
            thlg.spacing = 16f;
            thlg.childControlWidth = true;
            thlg.childControlHeight = true;

            var createTabBtn = SnackUiFactory.CreateCartoonButton(tabRow.transform, "TabCreate", "CREATE ROOM",
                SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 24f);
            createTabBtn.onClick.AddListener(() => ShowJoinOrCreateScreen(showCreate: true));

            var joinTabBtn = SnackUiFactory.CreateCartoonButton(tabRow.transform, "TabJoin", "JOIN / QUICK MATCH",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 24f);
            joinTabBtn.onClick.AddListener(() => ShowJoinOrCreateScreen(showCreate: false));

            // Live Status Pill (lifted clear above Adaptive Banner safe zone)
            var statusPill = SnackUiFactory.CreatePill(safeRoot, "StatusPill", new Color(0.24f, 0.12f, 0.05f, 0.90f));
            SetAnchored(statusPill, new Vector2(sideMargin, 0.112f), new Vector2(1f - sideMargin, 0.168f));
            _statusBanner = SnackUiFactory.CreateText(statusPill, "StatusText", _lastStatusText, 22f, SnackPalette.CreamLight);
            SnackUiFactory.StretchFull(_statusBanner.rectTransform, 10f);

            BuildCreateRoomPanel(safeRoot, sideMargin);
            BuildJoinRoomPanel(safeRoot, sideMargin);
            BuildWaitingLobbyPanel(safeRoot, sideMargin);
        }

        // Screen 8: Online Room Creation
        private void BuildCreateRoomPanel(Transform parent, float sideMargin)
        {
            var plaque = SnackUiFactory.CreateWoodPlaque(parent, "Panel_CreateRoom", SnackPalette.CreamLight, 10f);
            _createPanel = plaque.root.gameObject;
            SetAnchored(plaque.root, new Vector2(sideMargin, 0.180f), new Vector2(1f - sideMargin, 0.795f));
            RectTransform face = plaque.face;

            var ribbon = SnackUiFactory.CreateHeaderRibbon(face, "HeadingRibbon", "HOST A NEW ROOM",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 30f);
            SetAnchored(ribbon, new Vector2(0.10f, 0.83f), new Vector2(0.90f, 0.95f));

            _createMaxPlayersLabel = SnackUiFactory.CreateText(face, "MaxPLbl", $"MAX PLAYERS: {_maxPlayers}", 26f, SnackPalette.InkBrown);
            SetAnchored(_createMaxPlayersLabel.rectTransform, new Vector2(0.08f, 0.69f), new Vector2(0.92f, 0.78f));

            var pRow = new GameObject("PlayerCountBtns", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            pRow.transform.SetParent(face, false);
            SetAnchored(pRow.GetComponent<RectTransform>(), new Vector2(0.08f, 0.56f), new Vector2(0.92f, 0.67f));
            var hlg = pRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 14f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            for (int c = 2; c <= 4; c++)
            {
                int count = c;
                var btn = SnackUiFactory.CreateCartoonButton(pRow.transform, $"OnlineMax_{c}", $"{c} Players",
                    SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 24f);
                var glow = SnackUiFactory.CreatePanel(btn.transform, "SelGlow", SnackPalette.InkBrown);
                SnackUiFactory.StretchFull(glow, -4f);
                glow.SetAsFirstSibling();
                _maxPlayerGlows[c - 2] = glow.GetComponent<UnityEngine.UI.Image>();
                btn.onClick.AddListener(() =>
                {
                    _maxPlayers = count;
                    if (_createMaxPlayersLabel != null) _createMaxPlayersLabel.text = $"MAX PLAYERS: {_maxPlayers}";
                    RefreshMaxPlayerGlows();
                });
            }
            RefreshMaxPlayerGlows();

            _createPrivacyLabel = SnackUiFactory.CreateText(face, "PrivacyLbl",
                _isPrivate ? "VISIBILITY: PRIVATE (CODE ONLY)" : "VISIBILITY: PUBLIC (MATCHMAKING)",
                24f, SnackPalette.InkBrown);
            SetAnchored(_createPrivacyLabel.rectTransform, new Vector2(0.08f, 0.42f), new Vector2(0.92f, 0.51f));

            var togglePriv = SnackUiFactory.CreateCartoonButton(face, "TogglePrivacy", "SWITCH PUBLIC / PRIVATE",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 24f);
            SetAnchored(togglePriv.GetComponent<RectTransform>(), new Vector2(0.12f, 0.29f), new Vector2(0.88f, 0.40f));
            togglePriv.onClick.AddListener(() =>
            {
                _isPrivate = !_isPrivate;
                if (_createPrivacyLabel != null)
                {
                    _createPrivacyLabel.text = _isPrivate ? "VISIBILITY: PRIVATE (CODE ONLY)" : "VISIBILITY: PUBLIC (MATCHMAKING)";
                }
            });

            var createBtn = SnackUiFactory.CreateCartoonButton(face, "CreateRoomBtn", "CREATE ROOM",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 34f);
            SetAnchored(createBtn.GetComponent<RectTransform>(), new Vector2(0.10f, 0.07f), new Vector2(0.90f, 0.22f));
            createBtn.onClick.AddListener(HandleCreateRoomClicked);
        }

        private void RefreshMaxPlayerGlows()
        {
            for (int i = 0; i < _maxPlayerGlows.Length; i++)
            {
                if (_maxPlayerGlows[i] != null) _maxPlayerGlows[i].enabled = (_maxPlayers == i + 2);
            }
        }

        // Screen 9: Join Room & Random Matchmaking
        private void BuildJoinRoomPanel(Transform parent, float sideMargin)
        {
            var plaque = SnackUiFactory.CreateWoodPlaque(parent, "Panel_JoinRoom", SnackPalette.CreamLight, 10f);
            _joinPanel = plaque.root.gameObject;
            SetAnchored(plaque.root, new Vector2(sideMargin, 0.180f), new Vector2(1f - sideMargin, 0.795f));
            RectTransform face = plaque.face;

            var ribbon = SnackUiFactory.CreateHeaderRibbon(face, "JoinHeading", "JOIN WITH ROOM CODE",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 30f);
            SetAnchored(ribbon, new Vector2(0.10f, 0.83f), new Vector2(0.90f, 0.95f));

            _roomCodeInput = SnackUiFactory.CreateInputField(face, "RoomCodeInput", "Enter 6-letter Room Code", 30f, 10);
            SetAnchored(_roomCodeInput.GetComponent<RectTransform>(), new Vector2(0.10f, 0.65f), new Vector2(0.90f, 0.78f));

            var joinBtn = SnackUiFactory.CreateCartoonButton(face, "JoinCodeBtn", "JOIN ROOM",
                SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 34f);
            SetAnchored(joinBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.48f), new Vector2(0.88f, 0.61f));
            joinBtn.onClick.AddListener(HandleJoinByCodeClicked);

            var quickBtn = SnackUiFactory.CreateCartoonButton(face, "QuickMatchBtn", "RANDOM QUICK MATCH",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 32f);
            SetAnchored(quickBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.25f), new Vector2(0.88f, 0.40f));
            quickBtn.onClick.AddListener(HandleQuickMatchClicked);

            var reconnectBtn = SnackUiFactory.CreateCartoonButton(face, "ReconnectBtn", "RECONNECT LAST MATCH",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 24f);
            SetAnchored(reconnectBtn.GetComponent<RectTransform>(), new Vector2(0.18f, 0.07f), new Vector2(0.82f, 0.19f));
            reconnectBtn.onClick.AddListener(HandleReconnectClicked);
        }

        // Screen 10: Waiting Lobby
        private void BuildWaitingLobbyPanel(Transform parent, float sideMargin)
        {
            var plaque = SnackUiFactory.CreateWoodPlaque(parent, "Panel_WaitingLobby", SnackPalette.CreamLight, 10f);
            _waitingPanel = plaque.root.gameObject;
            SetAnchored(plaque.root, new Vector2(sideMargin, 0.180f), new Vector2(1f - sideMargin, 0.795f));
            RectTransform face = plaque.face;

            var codeRibbon = SnackUiFactory.CreateHeaderRibbon(face, "RoomCodeHeader", "ROOM CODE: ------",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 34f);
            SetAnchored(codeRibbon, new Vector2(0.08f, 0.83f), new Vector2(0.92f, 0.95f));
            _waitingCodeText = codeRibbon.GetComponentInChildren<TextMeshProUGUI>();

            var inviteBtn = SnackUiFactory.CreateCartoonButton(face, "CopyInviteBtn", "COPY INVITE CODE",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 26f);
            SetAnchored(inviteBtn.GetComponent<RectTransform>(), new Vector2(0.16f, 0.70f), new Vector2(0.84f, 0.80f));
            inviteBtn.onClick.AddListener(HandleCopyInviteClicked);

            var rosterCard = SnackUiFactory.CreatePanel(face, "RosterCard", SnackPalette.CreamWarm);
            SetAnchored(rosterCard, new Vector2(0.06f, 0.27f), new Vector2(0.94f, 0.67f));
            _waitingRosterText = SnackUiFactory.CreateText(rosterCard, "RosterList", "Waiting for players...", 26f, SnackPalette.InkBrown, TextAlignmentOptions.TopLeft);
            SnackUiFactory.StretchFull(_waitingRosterText.rectTransform, 20f);

            _startMatchButton = SnackUiFactory.CreateCartoonButton(face, "StartOnlineMatchBtn", "START ONLINE MATCH",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 32f);
            SetAnchored(_startMatchButton.GetComponent<RectTransform>(), new Vector2(0.10f, 0.13f), new Vector2(0.90f, 0.24f));
            _startMatchButton.onClick.AddListener(HandleStartOnlineMatchClicked);

            var leaveBtn = SnackUiFactory.CreateCartoonButton(face, "LeaveRoomBtn", "LEAVE ROOM",
                SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white, 24f);
            SetAnchored(leaveBtn.GetComponent<RectTransform>(), new Vector2(0.22f, 0.025f), new Vector2(0.78f, 0.11f));
            leaveBtn.onClick.AddListener(HandleLeaveRoomClicked);
        }

        private void ShowJoinOrCreateScreen(bool showCreate)
        {
            _showingCreate = showCreate;
            _showingWaiting = false;
            if (_createPanel != null) _createPanel.SetActive(showCreate);
            if (_joinPanel != null) _joinPanel.SetActive(!showCreate);
            if (_waitingPanel != null) _waitingPanel.SetActive(false);
        }

        private void ShowWaitingLobby(OnlineRoomSnapshot snapshot)
        {
            _showingWaiting = true;
            if (_createPanel != null) _createPanel.SetActive(false);
            if (_joinPanel != null) _joinPanel.SetActive(false);
            if (_waitingPanel != null) _waitingPanel.SetActive(true);
            HandleRoomUpdated(snapshot);
        }

        private async void HandleCreateRoomClicked()
        {
            if (_isBusy || _sessionService == null) return;
            _isBusy = true;
            SetStatus("Creating online room...");
            OnlineOperationResult res = await _sessionService.CreateRoomAsync(_maxPlayers, _isPrivate, GetPlayerName(), GetPreferredCharacter());
            _isBusy = false;

            if (res.Success)
            {
                ShowWaitingLobby(_sessionService.CurrentRoom);
                SetStatus($"Room {res.RoomCode} ready! Share the code with friends.");
            }
            else
            {
                SetStatus($"Could not create room: {res.ErrorMessage}");
            }
        }

        private async void HandleJoinByCodeClicked()
        {
            if (_isBusy || _sessionService == null) return;
            string code = _roomCodeInput != null ? _roomCodeInput.text.Trim().ToUpperInvariant() : string.Empty;
            if (string.IsNullOrWhiteSpace(code))
            {
                UIManager.Instance?.ShowToast("Please enter a room code.");
                return;
            }
            _isBusy = true;
            SetStatus($"Joining room {code}...");
            OnlineOperationResult res = await _sessionService.JoinRoomByCodeAsync(code, GetPlayerName(), GetPreferredCharacter());
            _isBusy = false;

            if (res.Success)
            {
                ShowWaitingLobby(_sessionService.CurrentRoom);
                SetStatus($"Joined room {res.RoomCode}!");
            }
            else
            {
                SetStatus($"Join failed: {res.ErrorMessage}");
            }
        }

        private async void HandleQuickMatchClicked()
        {
            if (_isBusy || _sessionService == null) return;
            _isBusy = true;
            SetStatus($"Finding an open {SnackPalette.GameDisplayName} match...");
            OnlineOperationResult res = await _sessionService.QuickMatchmakeAsync(4, GetPlayerName(), GetPreferredCharacter());
            _isBusy = false;

            if (res.Success)
            {
                ShowWaitingLobby(_sessionService.CurrentRoom);
                SetStatus($"Matched into room {res.RoomCode}!");
            }
            else
            {
                SetStatus($"Matchmaking failed: {res.ErrorMessage}");
            }
        }

        private async void HandleReconnectClicked()
        {
            if (_isBusy || _sessionService == null) return;
            _isBusy = true;
            SetStatus("Attempting to reconnect to last match...");
            OnlineOperationResult res = await _sessionService.ReconnectToLastSessionAsync();
            _isBusy = false;

            if (res.Success)
            {
                ShowWaitingLobby(_sessionService.CurrentRoom);
                SetStatus($"Reconnected to room {res.RoomCode}!");
            }
            else
            {
                SetStatus($"Reconnect unavailable: {res.ErrorMessage}");
            }
        }

        private void HandleCopyInviteClicked()
        {
            if (_sessionService == null) return;
            string invite = _sessionService.BuildInviteShareMessage();
            GUIUtility.systemCopyBuffer = invite;
            UIManager.Instance?.ShowToast("Invite code copied to clipboard!");
        }

        private async void HandleStartOnlineMatchClicked()
        {
            if (_isBusy || _sessionService == null) return;
            _isBusy = true;
            SetStatus("Starting online match...");
            OnlineOperationResult res = await _sessionService.StartOnlineMatchAsync();
            _isBusy = false;
            if (!res.Success)
            {
                SetStatus(res.ErrorMessage);
            }
        }

        private async void HandleLeaveRoomClicked()
        {
            if (_sessionService != null) await _sessionService.LeaveRoomAsync();
            ShowJoinOrCreateScreen(showCreate: true);
            SetStatus("Left room.");
        }

        private async void HandleBackToMenu()
        {
            if (_sessionService != null && _sessionService.IsInRoom)
            {
                await _sessionService.LeaveRoomAsync();
            }
            GameManager.Instance.LoadMainMenu(AppScreenId.ModeSelection);
        }

        private void HandleRoomUpdated(OnlineRoomSnapshot snapshot)
        {
            if (snapshot == null) return;
            if (_waitingCodeText != null) _waitingCodeText.text = $"ROOM CODE: {snapshot.RoomCode}";

            if (_waitingRosterText != null)
            {
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"Players ({snapshot.Members.Count}/{snapshot.MaxPlayers}):\n");
                for (int i = 0; i < snapshot.Members.Count; i++)
                {
                    OnlineRoomMemberInfo m = snapshot.Members[i];
                    string hostTag = m.IsHost ? " [HOST]" : string.Empty;
                    string connTag = m.Connection == ConnectionState.Connected ? "Online" : m.Connection.ToString();
                    sb.AppendLine($"{i + 1}. {m.DisplayName}{hostTag} — {m.CharacterId} ({connTag})");
                }
                _waitingRosterText.text = sb.ToString();
            }

            if (_startMatchButton != null)
            {
                _startMatchButton.gameObject.SetActive(snapshot.IsHost);
                _startMatchButton.interactable = snapshot.Members.Count >= 2;
            }
        }

        private void HandleOnlineError(string msg)
        {
            SetStatus(msg);
            UIManager.Instance?.ShowToast(msg);
        }

        private void SetStatus(string msg)
        {
            _lastStatusText = msg;
            if (_statusBanner != null) _statusBanner.text = msg;
        }

        private static string GetPlayerName()
        {
            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : null;
            return (profile != null && !string.IsNullOrWhiteSpace(profile.DisplayName)) ? profile.DisplayName : "Snack Fan";
        }

        private static SnackCharacterId GetPreferredCharacter()
        {
            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : null;
            return profile != null ? (SnackCharacterId)Mathf.Clamp(profile.FavoriteCharacterId, 0, 3) : SnackCharacterId.BurgerBuddy;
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
