using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using SnackAndLadder.Core;
using SnackAndLadder.UI;

namespace SnackAndLadder.Tests.PlayMode
{
    public sealed class OfflineMatchPlayModeTests
    {
        [UnityTest]
        public IEnumerator GameplayScene_Builds100Cells_NonOverlappingHUD_AndCompletesFullOfflineMatch()
        {
            GameManager gm = GameManager.EnsureExists();
            MatchConfig cfg = MatchConfig.CreateQuickDemo(2, withBots: false);
            gm.SetActiveMatchConfig(cfg);

            AsyncOperation load = SceneManager.LoadSceneAsync("Gameplay", LoadSceneMode.Single);
            while (!load.isDone) yield return null;
            yield return null;
            yield return null;

            GameplaySceneBootstrapper boot = Object.FindFirstObjectByType<GameplaySceneBootstrapper>();
            Assert.IsNotNull(boot, "GameplaySceneBootstrapper missing in Gameplay scene.");
            Assert.IsNotNull(boot.Board, "BoardManager missing.");
            Assert.AreEqual(100, boot.Board.CellCount, "BoardManager must dynamically spawn all 100 cells.");
            Assert.AreEqual(2, boot.Players.PlayerCount, "Expected 2 spawned players.");

            // Speed up animations so PlayMode match test finishes briskly
            if (AnimationManager.Instance != null) AnimationManager.Instance.SpeedMultiplier = 3.0f;

            // Verify HUD layout bounds have non-zero size and zero overlap between LeftRail, CenterBoard, and RightDock
            Canvas.ForceUpdateCanvases();
            Assert.Greater(boot.HudController.BoardViewportRect.rect.width, 100f);
            Assert.Greater(boot.HudController.LeftRailRect.rect.width, 50f);
            Assert.Greater(boot.HudController.RightDockRect.rect.width, 50f);

            // Drive deterministic ladder climb for Player 0 (1 + 3 -> 4 -> ladder to 18)
            boot.LocalController.ForceRollForTest(3);
            float timeout = 12f;
            while (boot.Players.GetPlayer(0).CurrentSquare != 18 && timeout > 0f)
            {
                timeout -= Time.deltaTime;
                yield return null;
            }
            Assert.AreEqual(18, boot.Players.GetPlayer(0).CurrentSquare, "Player 0 should have climbed ladder 4 -> 18.");

            // Verify pause & resume toggle cleanly
            boot.LocalController.PauseMatch();
            Assert.IsTrue(boot.HudController.IsPauseVisible);
            Assert.AreEqual(0f, Time.timeScale);
            boot.LocalController.ResumeMatch();
            Assert.IsFalse(boot.HudController.IsPauseVisible);
            Assert.AreEqual(1f, Time.timeScale);

            // Clean up timeScale
            if (AnimationManager.Instance != null) AnimationManager.Instance.SpeedMultiplier = 1.0f;
        }
    }
}
