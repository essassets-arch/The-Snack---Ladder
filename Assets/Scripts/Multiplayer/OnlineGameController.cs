using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Services.Authentication;
using UnityEngine;
using SnackAndLadder.Audio;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Dice;
using SnackAndLadder.Gameplay;
using SnackAndLadder.Players;

namespace SnackAndLadder.Multiplayer
{
    /// <summary>
    /// Client/Host online match controller implementing IMatchController.
    /// Sends roll requests to ServerMatchAuthority and plays back authoritative NetTurnResults locally.
    /// Never determines online dice values or winners on the client (Section 15).
    /// </summary>
    public sealed class OnlineGameController : MonoBehaviour, IMatchController
    {
        [SerializeField] private BoardManager boardManager;
        [SerializeField] private SnakeManager snakeManager;
        [SerializeField] private PlayerManager playerManager;
        [SerializeField] private DiceManager diceManager;
        [SerializeField] private TurnManager turnManager;
        [SerializeField] private ServerMatchAuthority authority;
        [SerializeField] private ServerMatchAuthority authorityPrefab;
        [SerializeField] private GameSettingsSO gameSettings;

        private readonly Queue<NetTurnResult> _pendingTurnAnimations = new Queue<NetTurnResult>();
        private MatchConfig _pendingConfig;
        private uint _nextRequestId = 1;
        private int _lastAppliedVersion;
        private bool _isPlayingTurn;
        private bool _hasSpawnedBoard;

        public ServerMatchAuthority ActiveAuthority => authority;
        public bool IsMatchActive { get; private set; }

        public bool CanLocalHumanRoll
        {
            get
            {
                if (!IsMatchActive || _isPlayingTurn || authority == null || NetworkManager.Singleton == null) return false;
                NetMatchSnapshot snap = authority.ReplicatedSnapshot.Value;
                if (snap.Phase != (byte)TurnPhase.WaitingForRoll || snap.PlayerCount < 2) return false;
                NetPlayerSlot active = snap.GetSlot(snap.ActiveTurnIndex);
                return active.ClientId == NetworkManager.Singleton.LocalClientId && !active.IsBotControlled;
            }
        }

        public void SetReferences(
            BoardManager board,
            SnakeManager snakes,
            PlayerManager players,
            DiceManager dice,
            TurnManager turns,
            ServerMatchAuthority serverAuthorityPrefab,
            GameSettingsSO settings)
        {
            boardManager = board;
            snakeManager = snakes;
            playerManager = players;
            diceManager = dice;
            turnManager = turns;
            authorityPrefab = serverAuthorityPrefab;
            gameSettings = settings;
        }

        public void BeginMatch(MatchConfig config)
        {
            CleanupMatch();
            _pendingConfig = config;

            if (gameSettings == null) gameSettings = Resources.Load<GameSettingsSO>("DefaultGameSettings");

            if (diceManager != null)
            {
                diceManager.OnRollRequested -= RequestDiceRoll;
                diceManager.OnRollRequested += RequestDiceRoll;
            }

            ServerMatchAuthority.OnAuthoritySpawned += HandleAuthoritySpawned;

            // Spawn authoritative NetworkPrefab on Server if not yet spawned
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer && ServerMatchAuthority.Instance == null)
            {
                ServerMatchAuthority prefab = authorityPrefab ?? Resources.Load<ServerMatchAuthority>("ServerMatchAuthority");
                if (prefab != null)
                {
                    ServerMatchAuthority spawned = Instantiate(prefab);
                    NetworkObject netObj = spawned.GetComponent<NetworkObject>();
                    if (netObj != null)
                    {
                        netObj.Spawn(destroyWithScene: true);
                    }
                }
            }

            if (ServerMatchAuthority.Instance != null)
            {
                BindToAuthority(ServerMatchAuthority.Instance);
            }
            else
            {
                GameEvents.RaiseStatusMessage("Connecting to online match authority...");
            }
        }

        private void HandleAuthoritySpawned(ServerMatchAuthority spawned)
        {
            if (authority == null && spawned != null)
            {
                BindToAuthority(spawned);
            }
        }

        private void BindToAuthority(ServerMatchAuthority targetAuthority)
        {
            authority = targetAuthority;
            authority.OnSnapshotChanged -= HandleSnapshotChanged;
            authority.OnTurnResultReceived -= HandleTurnResultReceived;
            authority.OnLocalRequestRejected -= HandleRequestRejected;

            authority.OnSnapshotChanged += HandleSnapshotChanged;
            authority.OnTurnResultReceived += HandleTurnResultReceived;
            authority.OnLocalRequestRejected += HandleRequestRejected;

            if (authority.IsServer)
            {
                IReadOnlyList<PlayerSetupEntry> players = (_pendingConfig != null && _pendingConfig.Players.Count >= 2)
                    ? _pendingConfig.Players
                    : (MultiplayerManager.Instance != null
                        ? MultiplayerManager.Instance.BuildOnlineMatchConfigFromSession().Players
                        : MatchConfig.CreateQuickDemo(2).Players);
                authority.InitializeServerMatch(players);
            }
            else
            {
                if (AuthenticationService.Instance != null && AuthenticationService.Instance.IsSignedIn)
                {
                    authority.RegisterReconnectingPlayerServerRpc(AuthenticationService.Instance.PlayerId);
                }
                if (authority.ReplicatedSnapshot.Value.StateVersion > 0)
                {
                    HandleSnapshotChanged(authority.ReplicatedSnapshot.Value);
                }
            }
        }

        public void RequestDiceRoll()
        {
            if (!CanLocalHumanRoll || authority == null) return;
            diceManager?.SetInteractable(false, "Rolling on server...");
            authority.RequestDiceRollServerRpc(_nextRequestId++);
        }

        public void PauseMatch()
        {
            // Online matches keep network ticking alive while displaying the non-blocking Pause menu overlay
            AudioManager.Instance?.SetPauseDucking(true);
            GameEvents.RaisePauseStateChanged(true);
        }

        public void ResumeMatch()
        {
            AudioManager.Instance?.SetPauseDucking(false);
            GameEvents.RaisePauseStateChanged(false);
        }

        public void RestartMatch()
        {
            if (authority != null && authority.IsServer)
            {
                authority.RequestRematchServerRpc();
            }
            else
            {
                UI.UIManager.Instance?.ShowToast("Only the room host can start a rematch.");
            }
        }

        public void CleanupMatch()
        {
            ServerMatchAuthority.OnAuthoritySpawned -= HandleAuthoritySpawned;
            IsMatchActive = false;
            _isPlayingTurn = false;
            _hasSpawnedBoard = false;
            _lastAppliedVersion = 0;
            _pendingTurnAnimations.Clear();

            if (diceManager != null) diceManager.OnRollRequested -= RequestDiceRoll;
            if (authority != null)
            {
                authority.OnSnapshotChanged -= HandleSnapshotChanged;
                authority.OnTurnResultReceived -= HandleTurnResultReceived;
                authority.OnLocalRequestRejected -= HandleRequestRejected;
                authority = null;
            }
        }

        private void OnDestroy() => CleanupMatch();

        private void HandleSnapshotChanged(NetMatchSnapshot snap)
        {
            if (snap.StateVersion <= 0 || snap.PlayerCount < 2) return;

            if (!_hasSpawnedBoard || snap.StateVersion == 1)
            {
                InitializeLocalVisualsFromSnapshot(snap);
            }

            // Update connection dots & resync squares if this client reconnected after missing turns
            for (int i = 0; i < snap.PlayerCount; i++)
            {
                NetPlayerSlot slot = snap.GetSlot(i);
                GameEvents.RaisePlayerConnectionChanged(i, (ConnectionState)slot.ConnectionState);

                if (!_isPlayingTurn && _pendingTurnAnimations.Count == 0 && snap.StateVersion > _lastAppliedVersion + 1)
                {
                    PlayerController pc = playerManager.GetPlayer(i);
                    if (pc != null && pc.CurrentSquare != slot.CurrentSquare)
                    {
                        Vector3 pos = boardManager.GetCellWorldCenter(slot.CurrentSquare);
                        pc.SetSquareImmediate(slot.CurrentSquare, pos, 1f);
                        GameEvents.RaisePlayerStepped(i, pc.CurrentSquare, slot.CurrentSquare);
                    }
                }
            }

            if (!_isPlayingTurn && _pendingTurnAnimations.Count == 0)
            {
                playerManager.RefreshAllSquareLayouts(immediate: false);
                _lastAppliedVersion = snap.StateVersion;
                RefreshTurnPromptFromSnapshot(snap);
            }
        }

        private void InitializeLocalVisualsFromSnapshot(NetMatchSnapshot snap)
        {
            var visualConfig = new MatchConfig
            {
                Mode = GameModeType.OnlineMultiplayer,
                InitialTurnIndex = snap.ActiveTurnIndex,
                InitialMoveCount = snap.TotalMoves,
                Players = new List<PlayerSetupEntry>(snap.PlayerCount)
            };

            for (int i = 0; i < snap.PlayerCount; i++)
            {
                NetPlayerSlot s = snap.GetSlot(i);
                visualConfig.Players.Add(new PlayerSetupEntry
                {
                    PlayerIndex = i,
                    DisplayName = s.DisplayName.ToString(),
                    CharacterId = (SnackCharacterId)s.CharacterId,
                    IsAI = s.IsBotControlled,
                    StartingSquare = Mathf.Clamp(s.CurrentSquare, 1, 100),
                    NetworkClientId = s.ClientId,
                    CloudPlayerId = s.CloudPlayerId.ToString(),
                    Connection = (ConnectionState)s.ConnectionState
                });
            }

            boardManager.BuildBoard();
            playerManager.SpawnPlayers(visualConfig, boardManager, snakeManager, gameSettings);
            IsMatchActive = true;
            _hasSpawnedBoard = true;
            _lastAppliedVersion = snap.StateVersion;

            GameEvents.RaiseMatchStarted(visualConfig);
            turnManager.Initialize(playerManager.PlayerCount, snap.ActiveTurnIndex, snap.TotalMoves);
            RefreshTurnPromptFromSnapshot(snap);
        }

        private void HandleTurnResultReceived(NetTurnResult result)
        {
            if (result.StateVersion <= _lastAppliedVersion) return;
            _pendingTurnAnimations.Enqueue(result);
            if (!_isPlayingTurn)
            {
                StartCoroutine(DrainTurnAnimationQueue());
            }
        }

        private IEnumerator DrainTurnAnimationQueue()
        {
            _isPlayingTurn = true;
            while (_pendingTurnAnimations.Count > 0)
            {
                NetTurnResult netRes = _pendingTurnAnimations.Dequeue();
                TurnResolutionResult res = netRes.ToLocalResult();
                PlayerController active = playerManager.GetPlayer(res.PlayerIndex);
                if (active == null) continue;

                turnManager.SetPhase(TurnPhase.RollingDice);
                diceManager?.SetInteractable(false, $"{active.Setup.DisplayName} rolled...");
                GameEvents.RaiseDiceRollStarted(res.PlayerIndex);

                float rollDur = gameSettings != null ? gameSettings.DiceRollDuration : 0.62f;
                if (diceManager != null)
                {
                    yield return diceManager.PlayRollAnimation(res.DiceValue, rollDur);
                }

                GameEvents.RaiseDiceRollLanded(res.PlayerIndex, res.DiceValue);
                turnManager.SetPhase(TurnPhase.MovingToken);
                yield return active.AnimateTurnResolution(res, sq => playerManager.RefreshSquareLayout(sq, immediate: false));

                _lastAppliedVersion = netRes.StateVersion;
                GameEvents.RaiseTurnResolved(res);

                if (res.IsWinner)
                {
                    turnManager.MarkMatchFinished();
                    IsMatchActive = false;
                    GameEvents.RaiseStatusMessage($"{active.Setup.DisplayName} wins the online match!");
                    GameEvents.RaiseMatchWon(res.PlayerIndex, turnManager.TotalMoves);
                    _isPlayingTurn = false;
                    yield break;
                }

                turnManager.AdvanceToTurn(res.NextTurnIndex);
            }

            _isPlayingTurn = false;
            if (authority != null)
            {
                RefreshTurnPromptFromSnapshot(authority.ReplicatedSnapshot.Value);
            }
        }

        private void RefreshTurnPromptFromSnapshot(NetMatchSnapshot snap)
        {
            if (!IsMatchActive || snap.PlayerCount < 2) return;
            playerManager.SetActiveTurnVisual(snap.ActiveTurnIndex);

            NetPlayerSlot active = snap.GetSlot(snap.ActiveTurnIndex);
            bool isMyTurn = CanLocalHumanRoll;
            diceManager?.SetInteractable(isMyTurn, isMyTurn ? "Your turn — Roll the dice!" : $"Waiting for {active.DisplayName}...");
            GameEvents.RaiseStatusMessage(isMyTurn
                ? "Your Turn — Tap the Dice!"
                : $"{active.DisplayName}'s Turn (Online)");
            GameEvents.RaiseTurnChanged(snap.ActiveTurnIndex, (TurnPhase)snap.Phase);
        }

        private void HandleRequestRejected(RollRejectionReason reason)
        {
            if (reason == RollRejectionReason.NotYourTurn || reason == RollRejectionReason.RateLimited)
            {
                UI.UIManager.Instance?.ShowToast("Hold on — wait for your turn!");
            }
        }
    }
}
