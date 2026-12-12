using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Gameplay;

namespace SnackAndLadder.Multiplayer
{
    /// <summary>
    /// Pure C# Server-Authoritative Match Security &amp; State Engine (Dedicated-Server-Ready).
    /// Enforces Section 15 invariants: server CSPRNG dice, sender/turn authorization,
    /// duplicate request-ID rejection, per-client rate limiting, monotonic state versioning,
    /// disconnect grace &amp; bot takeover, and reconnect state recovery.
    /// </summary>
    public sealed class ServerMatchAuthorityCore
    {
        private readonly BoardConfigData _boardConfig;
        private readonly double _rateLimitSeconds;
        private readonly double _disconnectGraceSeconds;
        private readonly Func<int> _diceProvider;

        private readonly uint[] _lastRequestIds = new uint[4];
        private readonly double[] _lastRequestTimes = new double[4];
        private readonly double[] _disconnectStartTimes = new double[4];

        private NetMatchSnapshot _snapshot;

        public NetMatchSnapshot Snapshot => _snapshot;
        public int StateVersion => _snapshot.StateVersion;
        public bool IsMatchActive => _snapshot.PlayerCount >= 2 && _snapshot.Phase != (byte)TurnPhase.MatchFinished;

        public ServerMatchAuthorityCore(
            BoardConfigData boardConfig,
            double rateLimitSeconds = 0.40,
            double disconnectGraceSeconds = 45.0,
            Func<int> diceProvider = null)
        {
            _boardConfig = boardConfig ?? BoardConfigData.CreateClassicDefault();
            _rateLimitSeconds = Math.Max(0.05, rateLimitSeconds);
            _disconnectGraceSeconds = Math.Max(5.0, disconnectGraceSeconds);
            _diceProvider = diceProvider ?? (() => RandomNumberGenerator.GetInt32(1, 7));
        }

        public NetMatchSnapshot InitializeMatch(IReadOnlyList<PlayerSetupEntry> players)
        {
            if (players == null || players.Count < GameRules.MinPlayers || players.Count > GameRules.MaxPlayers)
            {
                throw new ArgumentException("Online match requires 2 to 4 players.");
            }

            Array.Clear(_lastRequestIds, 0, _lastRequestIds.Length);
            for (int i = 0; i < 4; i++)
            {
                _lastRequestTimes[i] = -999.0;
                _disconnectStartTimes[i] = -1.0;
            }

            _snapshot = new NetMatchSnapshot
            {
                StateVersion = 1,
                ActiveTurnIndex = 0,
                TotalMoves = 0,
                Phase = (byte)TurnPhase.WaitingForRoll,
                WinnerSlot = -1,
                PlayerCount = (byte)players.Count
            };

            for (int i = 0; i < players.Count; i++)
            {
                PlayerSetupEntry p = players[i];
                _snapshot.SetSlot(i, new NetPlayerSlot
                {
                    ClientId = p.NetworkClientId,
                    CloudPlayerId = p.CloudPlayerId ?? string.Empty,
                    DisplayName = string.IsNullOrWhiteSpace(p.DisplayName) ? $"Player {i + 1}" : p.DisplayName,
                    CharacterId = (byte)p.CharacterId,
                    CurrentSquare = (byte)Math.Clamp(p.StartingSquare, 1, 100),
                    ConnectionState = (byte)ConnectionState.Connected,
                    IsBotControlled = p.IsAI
                });
            }

            return _snapshot;
        }

        public bool TryProcessClientRoll(
            ulong senderClientId,
            uint requestId,
            double currentServerTimeSeconds,
            out NetTurnResult turnResult,
            out RollRejectionReason rejection)
        {
            turnResult = default;

            if (!IsMatchActive)
            {
                rejection = RollRejectionReason.MatchNotActive;
                return false;
            }

            if (_snapshot.Phase != (byte)TurnPhase.WaitingForRoll)
            {
                rejection = RollRejectionReason.InvalidPhase;
                return false;
            }

            int senderSlot = FindSlotByClientId(senderClientId);
            if (senderSlot < 0)
            {
                rejection = RollRejectionReason.UnauthorizedPlayer;
                return false;
            }

            if (senderSlot != _snapshot.ActiveTurnIndex)
            {
                rejection = RollRejectionReason.NotYourTurn;
                return false;
            }

            // Duplicate / replay protection
            if (requestId == 0 || requestId <= _lastRequestIds[senderSlot])
            {
                rejection = RollRejectionReason.DuplicateRequest;
                return false;
            }

            // Per-client rate limiting
            if ((currentServerTimeSeconds - _lastRequestTimes[senderSlot]) < _rateLimitSeconds)
            {
                rejection = RollRejectionReason.RateLimited;
                return false;
            }

            _lastRequestIds[senderSlot] = requestId;
            _lastRequestTimes[senderSlot] = currentServerTimeSeconds;

            turnResult = ExecuteAuthoritativeRoll(senderSlot);
            rejection = RollRejectionReason.None;
            return true;
        }

        /// <summary>
        /// Server-initiated roll for AFK turn timeout or disconnected-slot AI takeover.
        /// </summary>
        public bool TryProcessServerAutoRoll(out NetTurnResult turnResult)
        {
            turnResult = default;
            if (!IsMatchActive || _snapshot.Phase != (byte)TurnPhase.WaitingForRoll)
            {
                return false;
            }

            turnResult = ExecuteAuthoritativeRoll(_snapshot.ActiveTurnIndex);
            return true;
        }

        public bool HandleClientDisconnected(ulong clientId, double currentServerTimeSeconds, out int affectedSlot)
        {
            affectedSlot = FindSlotByClientId(clientId);
            if (affectedSlot < 0) return false;

            NetPlayerSlot slot = _snapshot.GetSlot(affectedSlot);
            slot.ConnectionState = (byte)ConnectionState.Reconnecting;
            _snapshot.SetSlot(affectedSlot, slot);
            _disconnectStartTimes[affectedSlot] = currentServerTimeSeconds;
            _snapshot.StateVersion++;
            return true;
        }

        public bool HandleClientReconnected(string cloudPlayerId, ulong newClientId, out int restoredSlot)
        {
            restoredSlot = -1;
            if (string.IsNullOrWhiteSpace(cloudPlayerId)) return false;

            for (int i = 0; i < _snapshot.PlayerCount; i++)
            {
                NetPlayerSlot slot = _snapshot.GetSlot(i);
                if (slot.CloudPlayerId.ToString() == cloudPlayerId)
                {
                    slot.ClientId = newClientId;
                    slot.ConnectionState = (byte)ConnectionState.Connected;
                    slot.IsBotControlled = false;
                    _snapshot.SetSlot(i, slot);
                    _disconnectStartTimes[i] = -1.0;
                    _snapshot.StateVersion++;
                    restoredSlot = i;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Transitions expired Reconnecting players to Disconnected + AI auto-roll so rooms never stall.
        /// </summary>
        public bool TickDisconnectGrace(double currentServerTimeSeconds)
        {
            bool changed = false;
            for (int i = 0; i < _snapshot.PlayerCount; i++)
            {
                NetPlayerSlot slot = _snapshot.GetSlot(i);
                if (slot.ConnectionState == (byte)ConnectionState.Reconnecting &&
                    _disconnectStartTimes[i] >= 0.0 &&
                    (currentServerTimeSeconds - _disconnectStartTimes[i]) >= _disconnectGraceSeconds)
                {
                    slot.ConnectionState = (byte)ConnectionState.Disconnected;
                    slot.IsBotControlled = true;
                    _snapshot.SetSlot(i, slot);
                    _snapshot.StateVersion++;
                    changed = true;
                }
            }
            return changed;
        }

        public int FindSlotByClientId(ulong clientId)
        {
            for (int i = 0; i < _snapshot.PlayerCount; i++)
            {
                if (_snapshot.GetSlot(i).ClientId == clientId) return i;
            }
            return -1;
        }

        private NetTurnResult ExecuteAuthoritativeRoll(int activeSlotIndex)
        {
            NetPlayerSlot activeSlot = _snapshot.GetSlot(activeSlotIndex);
            int diceValue = Math.Clamp(_diceProvider(), 1, 6);

            TurnResolutionResult resolved = GameRules.ResolveMove(
                activeSlotIndex,
                activeSlot.CurrentSquare,
                diceValue,
                _snapshot.PlayerCount,
                _boardConfig);

            activeSlot.CurrentSquare = (byte)resolved.FinalSquare;
            _snapshot.SetSlot(activeSlotIndex, activeSlot);
            _snapshot.TotalMoves++;
            _snapshot.StateVersion++;

            if (resolved.IsWinner)
            {
                _snapshot.WinnerSlot = (sbyte)activeSlotIndex;
                _snapshot.Phase = (byte)TurnPhase.MatchFinished;
            }
            else
            {
                _snapshot.ActiveTurnIndex = resolved.NextTurnIndex;
                _snapshot.Phase = (byte)TurnPhase.WaitingForRoll;
            }

            return new NetTurnResult
            {
                StateVersion = _snapshot.StateVersion,
                PlayerIndex = (byte)resolved.PlayerIndex,
                DiceValue = (byte)resolved.DiceValue,
                StartSquare = (byte)resolved.StartSquare,
                LandedSquare = (byte)resolved.LandedSquare,
                FinalSquare = (byte)resolved.FinalSquare,
                Overshot = resolved.Overshot,
                TriggeredLinkType = (byte)resolved.TriggeredLinkType,
                LinkIndex = (sbyte)resolved.LinkIndex,
                IsWinner = resolved.IsWinner,
                NextTurnIndex = (byte)resolved.NextTurnIndex
            };
        }
    }
}
