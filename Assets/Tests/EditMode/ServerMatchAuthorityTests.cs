using System.Collections.Generic;
using NUnit.Framework;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Multiplayer;

namespace SnackAndLadder.Tests.EditMode
{
    /// <summary>
    /// Security &amp; anti-cheat verification tests for Section 15 online authority invariants.
    /// </summary>
    public sealed class ServerMatchAuthorityTests
    {
        private List<PlayerSetupEntry> CreateTwoOnlinePlayers()
        {
            return new List<PlayerSetupEntry>
            {
                new PlayerSetupEntry { PlayerIndex = 0, DisplayName = "HostBurger", CharacterId = SnackCharacterId.BurgerBuddy, NetworkClientId = 0, CloudPlayerId = "ugs_host_001", StartingSquare = 1 },
                new PlayerSetupEntry { PlayerIndex = 1, DisplayName = "GuestDonut", CharacterId = SnackCharacterId.DonutDude, NetworkClientId = 1, CloudPlayerId = "ugs_guest_002", StartingSquare = 1 }
            };
        }

        [Test]
        public void OutOfTurnAndUnauthorizedClient_AreRejected()
        {
            var core = new ServerMatchAuthorityCore(BoardConfigData.CreateClassicDefault(), 0.4, 45.0, () => 3);
            core.InitializeMatch(CreateTwoOnlinePlayers());

            // Player 1 tries to roll on Player 0's turn -> REJECTED
            Assert.IsFalse(core.TryProcessClientRoll(1, 1, 10.0, out _, out RollRejectionReason reason));
            Assert.AreEqual(RollRejectionReason.NotYourTurn, reason);

            // Unknown attacker ClientId 99 -> REJECTED
            Assert.IsFalse(core.TryProcessClientRoll(99, 1, 10.0, out _, out reason));
            Assert.AreEqual(RollRejectionReason.UnauthorizedPlayer, reason);
            Assert.AreEqual(1, core.StateVersion, "Rejected rolls must never advance StateVersion.");
        }

        [Test]
        public void DuplicateRequestAndRateLimitFlood_AreRejected()
        {
            int nextDice = 2;
            var core = new ServerMatchAuthorityCore(BoardConfigData.CreateClassicDefault(), 0.5, 45.0, () => nextDice);
            core.InitializeMatch(CreateTwoOnlinePlayers());

            // Valid roll by Player 0 (requestId = 10)
            Assert.IsTrue(core.TryProcessClientRoll(0, 10, 10.0, out NetTurnResult res0, out _));
            Assert.AreEqual(3, res0.FinalSquare);
            Assert.AreEqual(2, core.StateVersion);

            // Player 1 valid roll at t=10.1
            Assert.IsTrue(core.TryProcessClientRoll(1, 5, 10.1, out _, out _));

            // Player 0 tries to replay requestId 10 -> DuplicateRequest
            Assert.IsFalse(core.TryProcessClientRoll(0, 10, 11.0, out _, out RollRejectionReason dupReason));
            Assert.AreEqual(RollRejectionReason.DuplicateRequest, dupReason);

            // Player 0 sends new requestId 11 too fast (only 0.2s after t=10.0) -> RateLimited
            Assert.IsFalse(core.TryProcessClientRoll(0, 11, 10.2, out _, out RollRejectionReason rlReason));
            Assert.AreEqual(RollRejectionReason.RateLimited, rlReason);

            // After cooldown (t=10.6), requestId 11 succeeds cleanly
            Assert.IsTrue(core.TryProcessClientRoll(0, 11, 10.6, out _, out _));
        }

        [Test]
        public void DisconnectGraceTakeover_AndReconnectRestoresFullOwnership()
        {
            var core = new ServerMatchAuthorityCore(BoardConfigData.CreateClassicDefault(), 0.2, 30.0, () => 4);
            core.InitializeMatch(CreateTwoOnlinePlayers());

            // Guest (client 1) disconnects at t=100
            Assert.IsTrue(core.HandleClientDisconnected(1, 100.0, out int slot));
            Assert.AreEqual(1, slot);
            Assert.AreEqual((byte)ConnectionState.Reconnecting, core.Snapshot.GetSlot(1).ConnectionState);

            // After 31s grace expires -> bot takeover enables so match never stalls
            Assert.IsTrue(core.TickDisconnectGrace(131.0));
            Assert.AreEqual((byte)ConnectionState.Disconnected, core.Snapshot.GetSlot(1).ConnectionState);
            Assert.IsTrue(core.Snapshot.GetSlot(1).IsBotControlled);

            // Guest reconnects with new NGO ClientId 42 using their UGS CloudPlayerId
            Assert.IsTrue(core.HandleClientReconnected("ugs_guest_002", 42, out int restoredSlot));
            Assert.AreEqual(1, restoredSlot);
            Assert.AreEqual(42ul, core.Snapshot.GetSlot(1).ClientId);
            Assert.AreEqual((byte)ConnectionState.Connected, core.Snapshot.GetSlot(1).ConnectionState);
            Assert.IsFalse(core.Snapshot.GetSlot(1).IsBotControlled);

            // Advance turn to slot 1 and prove new ClientId 42 can roll authoritatively
            Assert.IsTrue(core.TryProcessClientRoll(0, 1, 132.0, out _, out _));
            Assert.IsTrue(core.TryProcessClientRoll(42, 1, 133.0, out NetTurnResult guestRes, out _));
            Assert.AreEqual(5, guestRes.FinalSquare);
        }
    }
}
