using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using SnackAndLadder.Core;
using SnackAndLadder.Multiplayer;
using SnackAndLadder.UI;

namespace SnackAndLadder.Tests.PlayMode
{
    /// <summary>
    /// End-to-end NGO PlayMode verification proving NetworkManager host startup,
    /// in-scene ServerMatchAuthority NetworkObject spawn, replicated NetMatchSnapshot,
    /// server-validated RequestDiceRollServerRpc, and synced client board movement.
    /// </summary>
    public sealed class OnlineNetworkingPlayModeTests
    {
        [UnityTest]
        public IEnumerator OnlineGameplay_StartsNGOSession_ReplicatesSnapshot_AndProcessesServerValidatedRoll()
        {
            // Spin up a clean NGO Host on local loopback port 7791 for deterministic PlayMode testing
            GameObject netGo = new GameObject("TestNetworkManager");
            UnityTransport transport = netGo.AddComponent<UnityTransport>();
            transport.SetConnectionData("127.0.0.1", 7791);
            NetworkManager nm = netGo.AddComponent<NetworkManager>();
            nm.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                EnableSceneManagement = true
            };
            ServerMatchAuthority authPrefab = Resources.Load<ServerMatchAuthority>("ServerMatchAuthority");
            Assert.IsNotNull(authPrefab, "Resources/ServerMatchAuthority.prefab missing.");
            nm.NetworkConfig.Prefabs.Add(new NetworkPrefab { Prefab = authPrefab.gameObject });

            GameManager gm = GameManager.EnsureExists();
            var onlineConfig = new MatchConfig
            {
                Mode = GameModeType.OnlineMultiplayer,
                IsOnlineHost = true,
                OnlineRoomCode = "TEST99",
                Players = new List<PlayerSetupEntry>
                {
                    new PlayerSetupEntry { PlayerIndex = 0, DisplayName = "HostBurger", CharacterId = SnackCharacterId.BurgerBuddy, NetworkClientId = 0, CloudPlayerId = "p_host", StartingSquare = 1, Connection = ConnectionState.Connected },
                    new PlayerSetupEntry { PlayerIndex = 1, DisplayName = "GuestDonut", CharacterId = SnackCharacterId.DonutDude, NetworkClientId = 999, CloudPlayerId = "p_guest", StartingSquare = 1, Connection = ConnectionState.Connected }
                }
            };
            gm.SetActiveMatchConfig(onlineConfig);

            Assert.IsTrue(nm.StartHost(), "NGO Host failed to start.");
            yield return null;

            AsyncOperation load = SceneManager.LoadSceneAsync("Gameplay", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;
            yield return null;

            GameplaySceneBootstrapper boot = Object.FindFirstObjectByType<GameplaySceneBootstrapper>();
            Assert.IsNotNull(boot, "GameplaySceneBootstrapper missing.");
            Assert.IsNotNull(boot.OnlineController, "OnlineGameController missing.");
            Assert.IsNotNull(boot.Authority, "ServerMatchAuthority missing.");
            Assert.IsTrue(boot.Authority.IsSpawned, "ServerMatchAuthority NetworkObject did not spawn.");
            Assert.AreSame(boot.OnlineController, boot.ActiveMatchController, "Gameplay must route to OnlineGameController when NGO is listening.");

            if (AnimationManager.Instance != null) AnimationManager.Instance.SpeedMultiplier = 3.0f;

            NetMatchSnapshot initialSnap = boot.Authority.ReplicatedSnapshot.Value;
            Assert.AreEqual(1, initialSnap.StateVersion);
            Assert.AreEqual(2, initialSnap.PlayerCount);
            Assert.AreEqual(0, initialSnap.ActiveTurnIndex);

            // Host submits server-validated roll request
            Assert.IsTrue(boot.OnlineController.CanLocalHumanRoll, "Host should be allowed to roll on Turn 0.");
            boot.OnlineController.RequestDiceRoll();

            float timeout = 8f;
            while (boot.Authority.ReplicatedSnapshot.Value.StateVersion < 2 && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }

            NetMatchSnapshot afterSnap = boot.Authority.ReplicatedSnapshot.Value;
            Assert.AreEqual(2, afterSnap.StateVersion, "ServerMatchAuthority must increment StateVersion on validated roll.");
            Assert.Greater(afterSnap.GetSlot(0).CurrentSquare, 1, "Host token square must advance on server snapshot.");
            Assert.AreEqual(1, afterSnap.ActiveTurnIndex, "Turn must switch to Player 1 (no extra turn on 6).");

            // Clean up NGO Host cleanly so subsequent scenes/tests start fresh
            nm.Shutdown();
            yield return null;
            if (netGo != null) Object.Destroy(netGo);
            if (AnimationManager.Instance != null) AnimationManager.Instance.SpeedMultiplier = 1.0f;
        }
    }
}
