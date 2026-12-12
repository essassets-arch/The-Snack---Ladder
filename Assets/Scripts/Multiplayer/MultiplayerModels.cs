using System;
using Unity.Collections;
using Unity.Netcode;
using SnackAndLadder.Core;

namespace SnackAndLadder.Multiplayer
{
    public enum RollRejectionReason : byte
    {
        None = 0,
        MatchNotActive = 1,
        UnauthorizedPlayer = 2,
        NotYourTurn = 3,
        DuplicateRequest = 4,
        RateLimited = 5,
        InvalidPhase = 6
    }

    public struct NetPlayerSlot : INetworkSerializable, IEquatable<NetPlayerSlot>
    {
        public ulong ClientId;
        public FixedString64Bytes CloudPlayerId;
        public FixedString32Bytes DisplayName;
        public byte CharacterId;
        public byte CurrentSquare;
        public byte ConnectionState;
        public bool IsBotControlled;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref ClientId);
            serializer.SerializeValue(ref CloudPlayerId);
            serializer.SerializeValue(ref DisplayName);
            serializer.SerializeValue(ref CharacterId);
            serializer.SerializeValue(ref CurrentSquare);
            serializer.SerializeValue(ref ConnectionState);
            serializer.SerializeValue(ref IsBotControlled);
        }

        public bool Equals(NetPlayerSlot other)
        {
            return ClientId == other.ClientId &&
                   CloudPlayerId.Equals(other.CloudPlayerId) &&
                   DisplayName.Equals(other.DisplayName) &&
                   CharacterId == other.CharacterId &&
                   CurrentSquare == other.CurrentSquare &&
                   ConnectionState == other.ConnectionState &&
                   IsBotControlled == other.IsBotControlled;
        }
    }

    public struct NetMatchSnapshot : INetworkSerializable, IEquatable<NetMatchSnapshot>
    {
        public int StateVersion;
        public int ActiveTurnIndex;
        public int TotalMoves;
        public byte Phase;
        public sbyte WinnerSlot;
        public byte PlayerCount;
        public NetPlayerSlot Slot0;
        public NetPlayerSlot Slot1;
        public NetPlayerSlot Slot2;
        public NetPlayerSlot Slot3;

        public NetPlayerSlot GetSlot(int index)
        {
            switch (index)
            {
                case 0: return Slot0;
                case 1: return Slot1;
                case 2: return Slot2;
                default: return Slot3;
            }
        }

        public void SetSlot(int index, NetPlayerSlot slot)
        {
            switch (index)
            {
                case 0: Slot0 = slot; break;
                case 1: Slot1 = slot; break;
                case 2: Slot2 = slot; break;
                default: Slot3 = slot; break;
            }
        }

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref StateVersion);
            serializer.SerializeValue(ref ActiveTurnIndex);
            serializer.SerializeValue(ref TotalMoves);
            serializer.SerializeValue(ref Phase);
            serializer.SerializeValue(ref WinnerSlot);
            serializer.SerializeValue(ref PlayerCount);
            serializer.SerializeValue(ref Slot0);
            serializer.SerializeValue(ref Slot1);
            serializer.SerializeValue(ref Slot2);
            serializer.SerializeValue(ref Slot3);
        }

        public bool Equals(NetMatchSnapshot other)
        {
            return StateVersion == other.StateVersion &&
                   ActiveTurnIndex == other.ActiveTurnIndex &&
                   TotalMoves == other.TotalMoves &&
                   Phase == other.Phase &&
                   WinnerSlot == other.WinnerSlot &&
                   PlayerCount == other.PlayerCount &&
                   Slot0.Equals(other.Slot0) &&
                   Slot1.Equals(other.Slot1) &&
                   Slot2.Equals(other.Slot2) &&
                   Slot3.Equals(other.Slot3);
        }
    }

    public struct NetTurnResult : INetworkSerializable
    {
        public int StateVersion;
        public byte PlayerIndex;
        public byte DiceValue;
        public byte StartSquare;
        public byte LandedSquare;
        public byte FinalSquare;
        public bool Overshot;
        public byte TriggeredLinkType;
        public sbyte LinkIndex;
        public bool IsWinner;
        public byte NextTurnIndex;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref StateVersion);
            serializer.SerializeValue(ref PlayerIndex);
            serializer.SerializeValue(ref DiceValue);
            serializer.SerializeValue(ref StartSquare);
            serializer.SerializeValue(ref LandedSquare);
            serializer.SerializeValue(ref FinalSquare);
            serializer.SerializeValue(ref Overshot);
            serializer.SerializeValue(ref TriggeredLinkType);
            serializer.SerializeValue(ref LinkIndex);
            serializer.SerializeValue(ref IsWinner);
            serializer.SerializeValue(ref NextTurnIndex);
        }

        public TurnResolutionResult ToLocalResult()
        {
            return new TurnResolutionResult(
                PlayerIndex,
                DiceValue,
                StartSquare,
                LandedSquare,
                FinalSquare,
                Overshot,
                (LinkType)TriggeredLinkType,
                LinkIndex,
                IsWinner,
                NextTurnIndex);
        }
    }
}
