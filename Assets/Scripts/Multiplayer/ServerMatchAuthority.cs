using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Gameplay;

namespace SnackAndLadder.Multiplayer
{
    /// <summary>
    /// Authoritative NGO NetworkBehaviour running strictly on IsServer (Host or Dedicated Multiplay Server).
    /// Replicates compact authoritative NetMatchSnapshot and broadcasts validated NetTurnResults.
    /// </summary>
    [RequireComponent(typeof(NetworkObject))]
    public sealed class ServerMatchAuthority : NetworkBehaviour
    {
        public static ServerMatchAuthority Instance { get; private set; }
        public static event Action<ServerMatchAuthority> OnAuthoritySpawned;

        [SerializeField] private BoardConfigSO boardConfigAsset;
        [SerializeField] private GameSettingsSO gameSettings;

        public void SetConfigReferences(BoardConfigSO board, GameSettingsSO settings)
        {
            boardConfigAsset = board;
            gameSettings = settings;
        }

        public readonly NetworkVariable<NetMatchSnapshot> ReplicatedSnapshot = new NetworkVariable<NetMatchSnapshot>(
            default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public event Action<NetMatchSnapshot> OnSnapshotChanged;
        public event Action<NetTurnResult> OnTurnResultReceived;
        public event Action<RollRejectionReason> OnLocalRequestRejected;

        private ServerMatchAuthorityCore _core;
        private double _turnTimerStart;
        private float _botAutoRollCooldown;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            ReplicatedSnapshot.OnValueChanged += HandleSnapshotValueChanged;

            if (IsServer)
            {
                if (NetworkManager.Singleton != null)
                {
                    NetworkManager.Singleton.OnClientDisconnectCallback += HandleClientDisconnected;
                }
            }
            else
            {
                // Late-join or reconnecting client immediately syncs from replicated snapshot
                if (ReplicatedSnapshot.Value.StateVersion > 0)
                {
                    OnSnapshotChanged?.Invoke(ReplicatedSnapshot.Value);
                }
            }

            OnAuthoritySpawned?.Invoke(this);
        }

        public override void OnNetworkDespawn()
        {
            ReplicatedSnapshot.OnValueChanged -= HandleSnapshotValueChanged;
            if (IsServer && NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientDisconnectCallback -= HandleClientDisconnected;
            }
            if (Instance == this) Instance = null;
        }

        public void InitializeServerMatch(IReadOnlyList<PlayerSetupEntry> players)
        {
            if (!IsServer) return;

            BoardConfigData boardData = boardConfigAsset != null
                ? boardConfigAsset.ToRuntimeData()
                : BoardConfigData.CreateClassicDefault();

            double rateLimit = gameSettings != null ? gameSettings.RollRateLimitSeconds : 0.40;
            double grace = gameSettings != null ? gameSettings.DisconnectGraceSeconds : 45.0;

            _core = new ServerMatchAuthorityCore(boardData, rateLimit, grace);
            NetMatchSnapshot initial = _core.InitializeMatch(players);
            _turnTimerStart = Time.realtimeSinceStartupAsDouble;
            _botAutoRollCooldown = 1.1f;
            ReplicatedSnapshot.Value = initial;
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestDiceRollServerRpc(uint requestId, ServerRpcParams rpcParams = default)
        {
            if (!IsServer || _core == null) return;

            ulong senderId = rpcParams.Receive.SenderClientId;
            double now = Time.realtimeSinceStartupAsDouble;

            if (_core.TryProcessClientRoll(senderId, requestId, now, out NetTurnResult result, out RollRejectionReason rejection))
            {
                _turnTimerStart = now;
                _botAutoRollCooldown = 1.4f;
                ReplicatedSnapshot.Value = _core.Snapshot;
                BroadcastTurnResolutionClientRpc(result);
            }
            else
            {
                var target = new ClientRpcParams
                {
                    Send = new ClientRpcSendParams { TargetClientIds = new[] { senderId } }
                };
                NotifyRollRejectedClientRpc(rejection, target);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void RegisterReconnectingPlayerServerRpc(string cloudPlayerId, ServerRpcParams rpcParams = default)
        {
            if (!IsServer || _core == null) return;
            if (_core.HandleClientReconnected(cloudPlayerId, rpcParams.Receive.SenderClientId, out _))
            {
                ReplicatedSnapshot.Value = _core.Snapshot;
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestRematchServerRpc(ServerRpcParams rpcParams = default)
        {
            if (!IsServer || _core == null) return;
            // Only host/server owner can reset an online match
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return;

            NetMatchSnapshot prev = _core.Snapshot;
            var fresh = new List<PlayerSetupEntry>(prev.PlayerCount);
            for (int i = 0; i < prev.PlayerCount; i++)
            {
                NetPlayerSlot s = prev.GetSlot(i);
                fresh.Add(new PlayerSetupEntry
                {
                    PlayerIndex = i,
                    DisplayName = s.DisplayName.ToString(),
                    CharacterId = (SnackCharacterId)s.CharacterId,
                    NetworkClientId = s.ClientId,
                    CloudPlayerId = s.CloudPlayerId.ToString(),
                    IsAI = s.IsBotControlled,
                    StartingSquare = 1,
                    Connection = (ConnectionState)s.ConnectionState
                });
            }
            InitializeServerMatch(fresh);
        }

        [ClientRpc]
        private void BroadcastTurnResolutionClientRpc(NetTurnResult result)
        {
            OnTurnResultReceived?.Invoke(result);
        }

        [ClientRpc]
        private void NotifyRollRejectedClientRpc(RollRejectionReason reason, ClientRpcParams rpcParams = default)
        {
            OnLocalRequestRejected?.Invoke(reason);
        }

        private void Update()
        {
            if (!IsServer || _core == null || !_core.IsMatchActive) return;

            double now = Time.realtimeSinceStartupAsDouble;
            if (_core.TickDisconnectGrace(now))
            {
                ReplicatedSnapshot.Value = _core.Snapshot;
            }

            NetPlayerSlot activeSlot = _core.Snapshot.GetSlot(_core.Snapshot.ActiveTurnIndex);
            float turnTimeout = gameSettings != null ? gameSettings.OnlineTurnTimeoutSeconds : 30f;

            // Auto-roll if active player was taken over by bot after disconnect OR exceeded AFK turn timer
            bool botTurn = activeSlot.IsBotControlled;
            bool timedOut = (now - _turnTimerStart) >= turnTimeout;

            if (botTurn)
            {
                _botAutoRollCooldown -= Time.deltaTime;
                if (_botAutoRollCooldown <= 0f)
                {
                    TriggerServerAutoRoll(now);
                }
            }
            else if (timedOut)
            {
                TriggerServerAutoRoll(now);
            }
        }

        private void TriggerServerAutoRoll(double now)
        {
            if (_core.TryProcessServerAutoRoll(out NetTurnResult result))
            {
                _turnTimerStart = now;
                _botAutoRollCooldown = 1.6f;
                ReplicatedSnapshot.Value = _core.Snapshot;
                BroadcastTurnResolutionClientRpc(result);
            }
        }

        private void HandleClientDisconnected(ulong clientId)
        {
            if (!IsServer || _core == null) return;
            if (_core.HandleClientDisconnected(clientId, Time.realtimeSinceStartupAsDouble, out _))
            {
                ReplicatedSnapshot.Value = _core.Snapshot;
            }
        }

        private void HandleSnapshotValueChanged(NetMatchSnapshot previous, NetMatchSnapshot current)
        {
            OnSnapshotChanged?.Invoke(current);
        }
    }
}
