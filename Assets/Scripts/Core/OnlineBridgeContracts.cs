using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SnackAndLadder.Core
{
    [Serializable]
    public sealed class OnlineRoomMemberInfo
    {
        public string PlayerId;
        public string DisplayName;
        public SnackCharacterId CharacterId;
        public bool IsHost;
        public bool IsReady;
        public ConnectionState Connection;
    }

    public sealed class OnlineRoomSnapshot
    {
        public string RoomCode = string.Empty;
        public string SessionId = string.Empty;
        public int MaxPlayers = 4;
        public bool IsHost;
        public bool IsPrivate;
        public string StatusMessage = string.Empty;
        public List<OnlineRoomMemberInfo> Members = new List<OnlineRoomMemberInfo>();
    }

    public readonly struct OnlineOperationResult
    {
        public readonly bool Success;
        public readonly string RoomCode;
        public readonly string ErrorMessage;

        public OnlineOperationResult(bool success, string roomCode = "", string errorMessage = "")
        {
            Success = success;
            RoomCode = roomCode ?? string.Empty;
            ErrorMessage = errorMessage ?? string.Empty;
        }
    }

    /// <summary>
    /// Clean service contract implemented by MultiplayerManager (NGO + UGS Sessions &amp; Relay)
    /// so Lobby UI remains cleanly decoupled from transport internals.
    /// </summary>
    public interface IOnlineSessionService
    {
        bool IsInitialized { get; }
        bool IsInRoom { get; }
        bool IsHost { get; }
        OnlineRoomSnapshot CurrentRoom { get; }

        event Action<OnlineRoomSnapshot> OnRoomUpdated;
        event Action<string> OnOnlineError;
        event Action OnMatchStarting;

        Task<OnlineOperationResult> EnsureSignedInAsync(string displayName);
        Task<OnlineOperationResult> CreateRoomAsync(int maxPlayers, bool isPrivate, string displayName, SnackCharacterId characterId);
        Task<OnlineOperationResult> JoinRoomByCodeAsync(string roomCode, string displayName, SnackCharacterId characterId);
        Task<OnlineOperationResult> QuickMatchmakeAsync(int maxPlayers, string displayName, SnackCharacterId characterId);
        Task<OnlineOperationResult> ReconnectToLastSessionAsync();
        Task LeaveRoomAsync();
        Task<OnlineOperationResult> StartOnlineMatchAsync();
        string BuildInviteShareMessage();
    }
}
