using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using SnackAndLadder.Core;

namespace SnackAndLadder.Multiplayer
{
    /// <summary>
    /// Manages Unity Gaming Services initialization, Anonymous Authentication, Unity Multiplayer Services
    /// (Private Rooms by Code, Quick Random Matchmaking, Relay Networking, Reconnection), and NGO scene sync.
    /// Zero server secrets stored in the Unity client (Section 15).
    /// </summary>
    public sealed class MultiplayerManager : MonoBehaviour, IOnlineSessionService
    {
        public static MultiplayerManager Instance { get; private set; }

        private const string LastSessionIdKey = "snl_last_online_session_id";
        private const string PropDisplayName = "name";
        private const string PropCharacterId = "charId";

        private ISession _activeSession;
        private OnlineRoomSnapshot _cachedSnapshot = new OnlineRoomSnapshot();
        private string _localDisplayName = "Snack Fan";
        private SnackCharacterId _localCharacter = SnackCharacterId.BurgerBuddy;
        private Task<OnlineOperationResult> _inFlightAuthTask;

        public bool IsInitialized { get; private set; }
        public bool IsInRoom => _activeSession != null;
        public bool IsHost => _activeSession != null && _activeSession.IsHost;
        public OnlineRoomSnapshot CurrentRoom => _cachedSnapshot;
        public ISession ActiveSession => _activeSession;

        public event Action<OnlineRoomSnapshot> OnRoomUpdated;
        public event Action<string> OnOnlineError;
        public event Action OnMatchStarting;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            EnsureNetworkPrefabsRegistered();
        }

        private void EnsureNetworkPrefabsRegistered()
        {
            NetworkManager nm = GetComponent<NetworkManager>() ?? NetworkManager.Singleton;
            if (nm == null) return;
            GameObject authPrefab = Resources.Load<GameObject>("ServerMatchAuthority");
            if (authPrefab == null) return;

            bool alreadyListed = false;
            foreach (var list in nm.NetworkConfig.Prefabs.NetworkPrefabsLists)
            {
                if (list != null && list.Contains(authPrefab))
                {
                    alreadyListed = true;
                    break;
                }
            }
            if (!alreadyListed)
            {
                nm.AddNetworkPrefab(authPrefab);
            }
        }

        private async void OnDestroy()
        {
            if (Instance == this)
            {
                await LeaveRoomAsync();
                Instance = null;
            }
        }

        public Task<OnlineOperationResult> EnsureSignedInAsync(string displayName)
        {
            _localDisplayName = string.IsNullOrWhiteSpace(displayName) ? "Snack Fan" : displayName.Trim();
            if (IsInitialized && UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn)
            {
                return Task.FromResult(new OnlineOperationResult(true));
            }
            if (_inFlightAuthTask != null && !_inFlightAuthTask.IsCompleted)
            {
                return _inFlightAuthTask;
            }
            _inFlightAuthTask = SignInInternalAsync();
            return _inFlightAuthTask;
        }

        private async Task<OnlineOperationResult> SignInInternalAsync()
        {
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized)
                {
                    var initOptions = new InitializationOptions();
                    // Give MPPM virtual players distinct auth profiles automatically so 2-process tests get unique PlayerIds
                    string profileName = BuildSafeProfileName();
                    initOptions.SetProfile(profileName);
                    await UnityServices.InitializeAsync(initOptions);
                }

                if (!AuthenticationService.Instance.IsSignedIn)
                {
                    await AuthenticationService.Instance.SignInAnonymouslyAsync();
                }

                IsInitialized = true;
                return new OnlineOperationResult(true);
            }
            catch (Exception ex)
            {
                string msg = $"Could not sign in to Unity Gaming Services: {ex.Message}";
                OnOnlineError?.Invoke(msg);
                return new OnlineOperationResult(false, errorMessage: msg);
            }
            finally
            {
                _inFlightAuthTask = null;
            }
        }

        public async Task<OnlineOperationResult> CreateRoomAsync(int maxPlayers, bool isPrivate, string displayName, SnackCharacterId characterId)
        {
            _localCharacter = characterId;
            OnlineOperationResult auth = await EnsureSignedInAsync(displayName);
            if (!auth.Success) return auth;

            try
            {
                await LeaveRoomAsync();

                var options = new SessionOptions
                {
                    Name = $"{_localDisplayName}'s Snack Table",
                    MaxPlayers = Mathf.Clamp(maxPlayers, 2, 4),
                    IsPrivate = isPrivate,
                    PlayerProperties = BuildPlayerProperties(_localDisplayName, characterId)
                }.WithRelayNetwork();

                IHostSession hostSession = await MultiplayerService.Instance.CreateSessionAsync(options);
                BindSession(hostSession);
                return new OnlineOperationResult(true, hostSession.Code);
            }
            catch (Exception ex)
            {
                string msg = FormatFriendlySessionError(ex);
                OnOnlineError?.Invoke(msg);
                return new OnlineOperationResult(false, errorMessage: msg);
            }
        }

        public async Task<OnlineOperationResult> JoinRoomByCodeAsync(string roomCode, string displayName, SnackCharacterId characterId)
        {
            _localCharacter = characterId;
            OnlineOperationResult auth = await EnsureSignedInAsync(displayName);
            if (!auth.Success) return auth;

            try
            {
                await LeaveRoomAsync();

                var joinOptions = new JoinSessionOptions
                {
                    PlayerProperties = BuildPlayerProperties(_localDisplayName, characterId)
                };

                ISession session = await MultiplayerService.Instance.JoinSessionByCodeAsync(roomCode.Trim().ToUpperInvariant(), joinOptions);
                BindSession(session);
                return new OnlineOperationResult(true, session.Code);
            }
            catch (Exception ex)
            {
                string msg = FormatFriendlySessionError(ex);
                OnOnlineError?.Invoke(msg);
                return new OnlineOperationResult(false, errorMessage: msg);
            }
        }

        public async Task<OnlineOperationResult> QuickMatchmakeAsync(int maxPlayers, string displayName, SnackCharacterId characterId)
        {
            _localCharacter = characterId;
            OnlineOperationResult auth = await EnsureSignedInAsync(displayName);
            if (!auth.Success) return auth;

            try
            {
                await LeaveRoomAsync();

                var quickOptions = new QuickJoinOptions
                {
                    CreateSession = true
                };

                var sessionOptions = new SessionOptions
                {
                    Name = "Quick Snack Match",
                    MaxPlayers = Mathf.Clamp(maxPlayers, 2, 4),
                    IsPrivate = false,
                    PlayerProperties = BuildPlayerProperties(_localDisplayName, characterId)
                }.WithRelayNetwork();

                ISession session = await MultiplayerService.Instance.MatchmakeSessionAsync(quickOptions, sessionOptions);
                BindSession(session);
                return new OnlineOperationResult(true, session.Code);
            }
            catch (Exception ex)
            {
                string msg = FormatFriendlySessionError(ex);
                OnOnlineError?.Invoke(msg);
                return new OnlineOperationResult(false, errorMessage: msg);
            }
        }

        public async Task<OnlineOperationResult> ReconnectToLastSessionAsync()
        {
            string lastId = PlayerPrefs.GetString(LastSessionIdKey, string.Empty);
            if (string.IsNullOrWhiteSpace(lastId))
            {
                return new OnlineOperationResult(false, errorMessage: "No recent online match available to reconnect.");
            }

            OnlineOperationResult auth = await EnsureSignedInAsync(_localDisplayName);
            if (!auth.Success) return auth;

            try
            {
                ISession reconnected = await MultiplayerService.Instance.ReconnectToSessionAsync(lastId, new ReconnectSessionOptions());
                BindSession(reconnected);
                return new OnlineOperationResult(true, reconnected.Code);
            }
            catch (Exception ex)
            {
                string msg = $"Reconnect expired or unavailable: {ex.Message}";
                OnOnlineError?.Invoke(msg);
                return new OnlineOperationResult(false, errorMessage: msg);
            }
        }

        public async Task LeaveRoomAsync()
        {
            if (_activeSession == null) return;

            ISession closing = _activeSession;
            UnbindSession(closing);
            _activeSession = null;

            try
            {
                await closing.LeaveAsync();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[MultiplayerManager] Clean leave notice: {ex.Message}");
            }
        }

        public async Task<OnlineOperationResult> StartOnlineMatchAsync()
        {
            if (_activeSession == null || !_activeSession.IsHost)
            {
                return new OnlineOperationResult(false, errorMessage: "Only the room host can start the match.");
            }

            if (_activeSession.Players.Count < 2)
            {
                return new OnlineOperationResult(false, errorMessage: "Wait for at least 2 players to join.");
            }

            try
            {
                IHostSession host = _activeSession.AsHost();
                if (host != null)
                {
                    host.IsLocked = true;
                    await host.SavePropertiesAsync();
                }

                MatchConfig onlineConfig = BuildOnlineMatchConfigFromSession();
                GameManager.EnsureExists().SetActiveMatchConfig(onlineConfig);
                OnMatchStarting?.Invoke();

                if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && NetworkManager.Singleton.SceneManager != null)
                {
                    OrientationManager.Instance?.SetLandscapeMode();
                    NetworkManager.Singleton.SceneManager.LoadScene(GameManager.SceneGameplay, LoadSceneMode.Single);
                }
                else
                {
                    GameManager.Instance.StartMatchAndLoadGameplay(onlineConfig);
                }

                return new OnlineOperationResult(true, _activeSession.Code);
            }
            catch (Exception ex)
            {
                string msg = $"Could not start online match: {ex.Message}";
                OnOnlineError?.Invoke(msg);
                return new OnlineOperationResult(false, errorMessage: msg);
            }
        }

        public string BuildInviteShareMessage()
        {
            string code = _activeSession != null ? _activeSession.Code : _cachedSnapshot.RoomCode;
            return $"Join my {SnackPalette.GameDisplayName} game! Room Code: {code}";
        }

        public MatchConfig BuildOnlineMatchConfigFromSession()
        {
            var cfg = new MatchConfig
            {
                Mode = GameModeType.OnlineMultiplayer,
                OnlineRoomCode = _activeSession != null ? _activeSession.Code : string.Empty,
                IsOnlineHost = IsHost,
                Players = new List<PlayerSetupEntry>()
            };

            if (_activeSession != null)
            {
                IReadOnlyList<IReadOnlyPlayer> sessionPlayers = _activeSession.Players;
                IReadOnlyList<ulong> connectedClientIds = (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer)
                    ? NetworkManager.Singleton.ConnectedClientsIds
                    : Array.Empty<ulong>();

                for (int i = 0; i < sessionPlayers.Count && i < 4; i++)
                {
                    IReadOnlyPlayer p = sessionPlayers[i];
                    string pName = GetProp(p, PropDisplayName, $"Player {i + 1}");
                    int charIdx = i;
                    if (int.TryParse(GetProp(p, PropCharacterId, i.ToString()), out int parsedChar))
                    {
                        charIdx = Mathf.Clamp(parsedChar, 0, 3);
                    }
                    ulong netClientId = i < connectedClientIds.Count ? connectedClientIds[i] : (ulong)i;

                    cfg.Players.Add(new PlayerSetupEntry
                    {
                        PlayerIndex = i,
                        DisplayName = pName,
                        CharacterId = (SnackCharacterId)charIdx,
                        IsAI = false,
                        StartingSquare = 1,
                        CloudPlayerId = p.Id,
                        NetworkClientId = netClientId,
                        Connection = ConnectionState.Connected
                    });
                }
            }

            return cfg;
        }

        private void BindSession(ISession session)
        {
            _activeSession = session;
            PlayerPrefs.SetString(LastSessionIdKey, session.Id ?? string.Empty);
            PlayerPrefs.Save();

            session.Changed += HandleSessionChanged;
            session.PlayerJoined += HandlePlayerJoinedOrLeft;
            session.PlayerHasLeft += HandlePlayerJoinedOrLeft;
            session.RemovedFromSession += HandleRemovedFromSession;

            RebuildSnapshotAndNotify();
        }

        private void UnbindSession(ISession session)
        {
            if (session == null) return;
            session.Changed -= HandleSessionChanged;
            session.PlayerJoined -= HandlePlayerJoinedOrLeft;
            session.PlayerHasLeft -= HandlePlayerJoinedOrLeft;
            session.RemovedFromSession -= HandleRemovedFromSession;
        }

        private void HandleSessionChanged() => RebuildSnapshotAndNotify();
        private void HandlePlayerJoinedOrLeft(string _) => RebuildSnapshotAndNotify();

        private void HandleRemovedFromSession()
        {
            _activeSession = null;
            OnOnlineError?.Invoke("Disconnected from online room.");
        }

        private void RebuildSnapshotAndNotify()
        {
            if (_activeSession == null) return;

            var snap = new OnlineRoomSnapshot
            {
                RoomCode = _activeSession.Code ?? string.Empty,
                SessionId = _activeSession.Id ?? string.Empty,
                MaxPlayers = _activeSession.MaxPlayers,
                IsHost = _activeSession.IsHost,
                IsPrivate = _activeSession.IsPrivate,
                Members = new List<OnlineRoomMemberInfo>(_activeSession.Players.Count)
            };

            for (int i = 0; i < _activeSession.Players.Count; i++)
            {
                IReadOnlyPlayer p = _activeSession.Players[i];
                int charVal = i % 4;
                if (int.TryParse(GetProp(p, PropCharacterId, charVal.ToString()), out int parsed))
                {
                    charVal = Mathf.Clamp(parsed, 0, 3);
                }

                snap.Members.Add(new OnlineRoomMemberInfo
                {
                    PlayerId = p.Id,
                    DisplayName = GetProp(p, PropDisplayName, $"Player {i + 1}"),
                    CharacterId = (SnackCharacterId)charVal,
                    IsHost = p.Id == _activeSession.Host,
                    IsReady = true,
                    Connection = ConnectionState.Connected
                });
            }

            _cachedSnapshot = snap;
            OnRoomUpdated?.Invoke(snap);
        }

        private static Dictionary<string, PlayerProperty> BuildPlayerProperties(string name, SnackCharacterId characterId)
        {
            return new Dictionary<string, PlayerProperty>
            {
                { PropDisplayName, new PlayerProperty(name, VisibilityPropertyOptions.Member) },
                { PropCharacterId, new PlayerProperty(((int)characterId).ToString(), VisibilityPropertyOptions.Member) }
            };
        }

        private static string GetProp(IReadOnlyPlayer player, string key, string fallback)
        {
            if (player?.Properties != null && player.Properties.TryGetValue(key, out PlayerProperty prop) && !string.IsNullOrWhiteSpace(prop.Value))
            {
                return prop.Value;
            }
            return fallback;
        }

        private static string BuildSafeProfileName()
        {
            // Differentiate MPPM clones automatically by Application.dataPath hash while keeping profile <= 30 chars alphanumeric
            int hash = Math.Abs(Application.dataPath.GetHashCode()) % 9999;
            return $"snack_{hash:D4}";
        }

        private static string FormatFriendlySessionError(Exception ex)
        {
            if (ex is SessionException se)
            {
                return $"Online room error ({se.Error}): {se.Message}";
            }
            return ex.Message;
        }
    }
}
