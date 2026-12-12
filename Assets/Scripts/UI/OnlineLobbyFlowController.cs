using System.Collections.Generic;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Saving;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Controls Screens 8, 9, and 10 inside Lobby.unity (Portrait):
    /// 8. Online Room Creation (2-4 players, Private/Public)
    /// 9. Join Room (Room Code input + Quick Random Matchmaking + Reconnect)
    /// 10. Waiting Lobby (Live Room Code, Copy/Share Invite, Connected Players Roster, Host Start Match)
    /// Connects to any IOnlineSessionService implementation (MultiplayerManager in Phase 6).
    /// </summary>
    public sealed class OnlineLobbyFlowController : MonoBehaviour
    {
        private IOnlineSessionService _sessionService;
        private GameObject _createPanel;
        private GameObject _joinPanel;
        private GameObject _waitingPanel;

        private int _maxPlayers = 4;
        private bool _isPrivate = true;
        private TextMeshProUGUI _createMaxPlayersLabel;
        private TextMeshProUGUI _createPrivacyLabel;
        private TextMeshProUGUI _statusBanner;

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

            FindSessionService();
            BuildUI();
            ShowJoinOrCreateScreen(showCreate: true);

            if (_sessionService != null)
            {
                _sessionService.OnRoomUpdated += HandleRoomUpdated;
                _sessionService.OnOnlineError += HandleOnlineError;
                SetStatus("Connecting to Unity Gaming Services...");
                string nick = GetPlayerName();
                OnlineOperationResult auth = await _sessionService.EnsureSignedInAsync(nick);
                SetStatus(auth.Success
                    ? $"Online ready as {nick}"
                    : $"Offline / UGS notice: {auth.ErrorMessage}");
            }
            else
            {
                SetStatus("Online session service initializing...");
            }
        }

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

            for (int i = safeRoot.childCount - 1; i >= 0; i--) Destroy(safeRoot.GetChild(i).gameObject);

            // Top Header
            var bar = SnackUiFactory.CreatePanel(safeRoot, "HeaderBar", new Color(0.39f, 0.21f, 0.09f, 0.90f));
            SetAnchored(bar, new Vector2(0.05f, 0.90f), new Vector2(0.95f, 0.975f));

            var backBtn = SnackUiFactory.CreateCartoonButton(bar, "BackBtn", "< MENU", SnackPalette.CreamLight, SnackPalette.CreamWarm, SnackPalette.InkBrown, 24f);
            SetAnchored(backBtn.GetComponent<RectTransform>(), new Vector2(0.03f, 0.14f), new Vector2(0.28f, 0.86f));
            backBtn.onClick.AddListener(HandleBackToMenu);

            var title = SnackUiFactory.CreateText(bar, "HeaderTitle", "ONLINE MULTIPLAYER", 34f, SnackPalette.CreamLight);
            SetAnchored(title.rectTransform, new Vector2(0.30f, 0.10f), new Vector2(0.96f, 0.90f));

            // Segmented Tab Switcher (Create Room vs Join Room)
            var tabRow = new GameObject("TabRow", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            tabRow.transform.SetParent(safeRoot, false);
            SetAnchored(tabRow.GetComponent<RectTransform>(), new Vector2(0.06f, 0.82f), new Vector2(0.94f, 0.885f));
            var thlg = tabRow.GetComponent<HorizontalLayoutGroup>();
            thlg.spacing = 16f;
            thlg.childControlWidth = true;
            thlg.childControlHeight = true;

            var createTabBtn = SnackUiFactory.CreateCartoonButton(tabRow.transform, "TabCreate", "CREATE ROOM", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 26f);
            createTabBtn.onClick.AddListener(() => ShowJoinOrCreateScreen(showCreate: true));

            var joinTabBtn = SnackUiFactory.CreateCartoonButton(tabRow.transform, "TabJoin", "JOIN / QUICK MATCH", SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 26f);
            joinTabBtn.onClick.AddListener(() => ShowJoinOrCreateScreen(showCreate: false));

            // Live Status Bar
            var statusPill = SnackUiFactory.CreatePanel(safeRoot, "StatusPill", new Color(0.23f, 0.12f, 0.05f, 0.85f));
            SetAnchored(statusPill, new Vector2(0.06f, 0.03f), new Vector2(0.94f, 0.09f));
            _statusBanner = SnackUiFactory.CreateText(statusPill, "StatusText", "Ready", 24f, SnackPalette.CreamLight);
            SnackUiFactory.StretchFull(_statusBanner.rectTransform, 10f);

            BuildCreateRoomPanel(safeRoot);
            BuildJoinRoomPanel(safeRoot);
            BuildWaitingLobbyPanel(safeRoot);
        }

        // Screen 8: Online Room Creation
        private void BuildCreateRoomPanel(Transform parent)
        {
            _createPanel = SnackUiFactory.CreatePanel(parent, "Panel_CreateRoom", new Color(1f, 0.97f, 0.90f, 0.96f)).gameObject;
            SetAnchored(_createPanel.GetComponent<RectTransform>(), new Vector2(0.06f, 0.12f), new Vector2(0.94f, 0.79f));

            var heading = SnackUiFactory.CreateText(_createPanel.transform, "Heading", "HOST A NEW ROOM", 38f, SnackPalette.InkBrown);
            SetAnchored(heading.rectTransform, new Vector2(0.08f, 0.84f), new Vector2(0.92f, 0.94f));

            _createMaxPlayersLabel = SnackUiFactory.CreateText(_createPanel.transform, "MaxPLbl", "MAX PLAYERS: 4", 30f, SnackPalette.InkBrown);
            SetAnchored(_createMaxPlayersLabel.rectTransform, new Vector2(0.08f, 0.68f), new Vector2(0.92f, 0.77f));

            var pRow = new GameObject("PlayerCountBtns", typeof(RectTransform), typeof(HorizontalLayoutGroup));
            pRow.transform.SetParent(_createPanel.transform, false);
            SetAnchored(pRow.GetComponent<RectTransform>(), new Vector2(0.10f, 0.56f), new Vector2(0.90f, 0.66f));
            var hlg = pRow.GetComponent<HorizontalLayoutGroup>();
            hlg.spacing = 18f;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            for (int c = 2; c <= 4; c++)
            {
                int count = c;
                var btn = SnackUiFactory.CreateCartoonButton(pRow.transform, $"OnlineMax_{c}", $"{c} Players", SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, 28f);
                btn.onClick.AddListener(() =>
                {
                    _maxPlayers = count;
                    if (_createMaxPlayersLabel != null) _createMaxPlayersLabel.text = $"MAX PLAYERS: {_maxPlayers}";
                });
            }

            _createPrivacyLabel = SnackUiFactory.CreateText(_createPanel.transform, "PrivacyLbl", "VISIBILITY: PRIVATE (CODE ONLY)", 28f, SnackPalette.InkBrown);
            SetAnchored(_createPrivacyLabel.rectTransform, new Vector2(0.08f, 0.42f), new Vector2(0.92f, 0.50f));

            var togglePriv = SnackUiFactory.CreateCartoonButton(_createPanel.transform, "TogglePrivacy", "SWITCH PUBLIC / PRIVATE", SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 28f);
            SetAnchored(togglePriv.GetComponent<RectTransform>(), new Vector2(0.14f, 0.30f), new Vector2(0.86f, 0.40f));
            togglePriv.onClick.AddListener(() =>
            {
                _isPrivate = !_isPrivate;
                if (_createPrivacyLabel != null)
                {
                    _createPrivacyLabel.text = _isPrivate ? "VISIBILITY: PRIVATE (CODE ONLY)" : "VISIBILITY: PUBLIC (MATCHMAKING)";
                }
            });

            var createBtn = SnackUiFactory.CreateCartoonButton(_createPanel.transform, "CreateRoomBtn", "CREATE ROOM", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 40f);
            SetAnchored(createBtn.GetComponent<RectTransform>(), new Vector2(0.10f, 0.08f), new Vector2(0.90f, 0.22f));
            createBtn.onClick.AddListener(HandleCreateRoomClicked);
        }

        // Screen 9: Join Room & Random Matchmaking
        private void BuildJoinRoomPanel(Transform parent)
        {
            _joinPanel = SnackUiFactory.CreatePanel(parent, "Panel_JoinRoom", new Color(1f, 0.97f, 0.90f, 0.96f)).gameObject;
            SetAnchored(_joinPanel.GetComponent<RectTransform>(), new Vector2(0.06f, 0.12f), new Vector2(0.94f, 0.79f));

            var heading = SnackUiFactory.CreateText(_joinPanel.transform, "JoinHeading", "JOIN WITH ROOM CODE", 36f, SnackPalette.InkBrown);
            SetAnchored(heading.rectTransform, new Vector2(0.08f, 0.82f), new Vector2(0.92f, 0.92f));

            _roomCodeInput = SnackUiFactory.CreateInputField(_joinPanel.transform, "RoomCodeInput", "Enter 6-letter Room Code", 34f, 10);
            SetAnchored(_roomCodeInput.GetComponent<RectTransform>(), new Vector2(0.10f, 0.66f), new Vector2(0.90f, 0.78f));

            var joinBtn = SnackUiFactory.CreateCartoonButton(_joinPanel.transform, "JoinCodeBtn", "JOIN ROOM", SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, 38f);
            SetAnchored(joinBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.50f), new Vector2(0.88f, 0.62f));
            joinBtn.onClick.AddListener(HandleJoinByCodeClicked);

            var quickBtn = SnackUiFactory.CreateCartoonButton(_joinPanel.transform, "QuickMatchBtn", "RANDOM QUICK MATCH", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 36f);
            SetAnchored(quickBtn.GetComponent<RectTransform>(), new Vector2(0.12f, 0.26f), new Vector2(0.88f, 0.40f));
            quickBtn.onClick.AddListener(HandleQuickMatchClicked);

            var reconnectBtn = SnackUiFactory.CreateCartoonButton(_joinPanel.transform, "ReconnectBtn", "RECONNECT LAST MATCH", SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 28f);
            SetAnchored(reconnectBtn.GetComponent<RectTransform>(), new Vector2(0.18f, 0.08f), new Vector2(0.82f, 0.19f));
            reconnectBtn.onClick.AddListener(HandleReconnectClicked);
        }

        // Screen 10: Waiting Lobby
        private void BuildWaitingLobbyPanel(Transform parent)
        {
            _waitingPanel = SnackUiFactory.CreatePanel(parent, "Panel_WaitingLobby", new Color(1f, 0.97f, 0.90f, 0.97f)).gameObject;
            SetAnchored(_waitingPanel.GetComponent<RectTransform>(), new Vector2(0.06f, 0.12f), new Vector2(0.94f, 0.79f));

            _waitingCodeText = SnackUiFactory.CreateText(_waitingPanel.transform, "RoomCodeHeader", "ROOM CODE: ------", 42f, SnackPalette.WarmOrangeDark);
            SetAnchored(_waitingCodeText.rectTransform, new Vector2(0.06f, 0.83f), new Vector2(0.94f, 0.94f));

            var inviteBtn = SnackUiFactory.CreateCartoonButton(_waitingPanel.transform, "CopyInviteBtn", "COPY INVITE CODE", SnackPalette.SkyBlue, SnackPalette.SkyBlueDark, Color.white, 30f);
            SetAnchored(inviteBtn.GetComponent<RectTransform>(), new Vector2(0.16f, 0.71f), new Vector2(0.84f, 0.81f));
            inviteBtn.onClick.AddListener(HandleCopyInviteClicked);

            var rosterCard = SnackUiFactory.CreatePanel(_waitingPanel.transform, "RosterCard", SnackPalette.CreamWarm);
            SetAnchored(rosterCard, new Vector2(0.07f, 0.27f), new Vector2(0.93f, 0.67f));
            _waitingRosterText = SnackUiFactory.CreateText(rosterCard, "RosterList", "Waiting for players...", 30f, SnackPalette.InkBrown, TextAlignmentOptions.TopLeft);
            SnackUiFactory.StretchFull(_waitingRosterText.rectTransform, 24f);

            _startMatchButton = SnackUiFactory.CreateCartoonButton(_waitingPanel.transform, "StartOnlineMatchBtn", "START ONLINE MATCH", SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, 36f);
            SetAnchored(_startMatchButton.GetComponent<RectTransform>(), new Vector2(0.10f, 0.13f), new Vector2(0.90f, 0.24f));
            _startMatchButton.onClick.AddListener(HandleStartOnlineMatchClicked);

            var leaveBtn = SnackUiFactory.CreateCartoonButton(_waitingPanel.transform, "LeaveRoomBtn", "LEAVE ROOM", SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white, 28f);
            SetAnchored(leaveBtn.GetComponent<RectTransform>(), new Vector2(0.22f, 0.03f), new Vector2(0.78f, 0.11f));
            leaveBtn.onClick.AddListener(HandleLeaveRoomClicked);
        }

        private void ShowJoinOrCreateScreen(bool showCreate)
        {
            if (_createPanel != null) _createPanel.SetActive(showCreate);
            if (_joinPanel != null) _joinPanel.SetActive(!showCreate);
            if (_waitingPanel != null) _waitingPanel.SetActive(false);
        }

        private void ShowWaitingLobby(OnlineRoomSnapshot snapshot)
        {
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
            SetStatus("Finding an open Snack & Ladder match...");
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
