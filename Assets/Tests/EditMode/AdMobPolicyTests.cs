using System;
using System.Collections.Generic;
using NUnit.Framework;
using SnackAndLadder.Monetization;

namespace SnackAndLadder.Tests.EditMode
{
    public sealed class AdMobPolicyTests
    {
        private static readonly long BaseTicks = new DateTime(2026, 12, 19, 12, 0, 0, DateTimeKind.Utc).Ticks;

        [Test]
        public void DefaultConfig_HasAllSevenExactAndroidTokens_AndPassesValidation()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();

            Assert.AreEqual("ca-app-pub-9661048212416719~7555445285", cfg.AndroidAppId);
            Assert.AreEqual("ca-app-pub-9661048212416719/3420438352", cfg.AndroidBannerUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/6565476447", cfg.AndroidInterstitialUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/4350376646", cfg.AndroidRewardedInterstitialUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/4546138564", cfg.AndroidRewardedUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/3775661577", cfg.AndroidNativeAdvancedUnitId);
            Assert.AreEqual("ca-app-pub-9661048212416719/1668372982", cfg.AndroidAppOpenUnitId);

            // Streamlined play-session defaults: Banner + Interstitial (120s cooldown) + Rewarded only;
            // no fullscreen launch App Open, no Victory Popup Native clutter, no surprise Rewarded Interstitial modal.
            Assert.IsTrue(cfg.BannerEnabled);
            Assert.IsTrue(cfg.InterstitialEnabled);
            Assert.IsTrue(cfg.RewardedEnabled);
            Assert.IsFalse(cfg.AppOpenEnabled);
            Assert.IsFalse(cfg.NativeAdvancedEnabled);
            Assert.IsFalse(cfg.RewardedInterstitialEnabled);
            Assert.AreEqual(1, cfg.InterstitialEveryNMatches);
            Assert.AreEqual(120, cfg.InterstitialCooldownSeconds);
            Assert.IsTrue(cfg.AllowInterstitialOnPlayAgain);

            bool valid = cfg.ValidateAndroidTokens(out List<string> errors);
            Assert.IsTrue(valid, "Expected default Android AdMob tokens to pass validation: " + string.Join("; ", errors));
            Assert.AreEqual(0, errors.Count);
        }

        [Test]
        public void ResolveAdUnitId_UsesGoogleTestIdsInEditorAndDebug_AndLiveTokensInAndroidRelease()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();

            // Disabled formats resolve empty so zero unused ad requests fire in production.
            Assert.AreEqual(string.Empty, cfg.ResolveAdUnitId(AdFormatType.AppOpen, AdPlatformTarget.Android, false, false));
            Assert.AreEqual(string.Empty, cfg.ResolveAdUnitId(AdFormatType.NativeAdvanced, AdPlatformTarget.Android, false, false));
            Assert.AreEqual(string.Empty, cfg.ResolveAdUnitId(AdFormatType.RewardedInterstitial, AdPlatformTarget.Android, false, false));

            // Enable all formats to verify full 6-format test-ID vs live-ID resolution
            cfg.AppOpenEnabled = true;
            cfg.NativeAdvancedEnabled = true;
            cfg.RewardedInterstitialEnabled = true;

            foreach (AdFormatType fmt in Enum.GetValues(typeof(AdFormatType)))
            {
                string editorId = cfg.ResolveAdUnitId(fmt, AdPlatformTarget.Android, isEditor: true, isDevelopmentBuild: false);
                string debugId = cfg.ResolveAdUnitId(fmt, AdPlatformTarget.Android, isEditor: false, isDevelopmentBuild: true);
                string liveAndroidId = cfg.ResolveAdUnitId(fmt, AdPlatformTarget.Android, isEditor: false, isDevelopmentBuild: false);
                string liveIosId = cfg.ResolveAdUnitId(fmt, AdPlatformTarget.iOS, isEditor: false, isDevelopmentBuild: false);

                Assert.AreEqual(AdMobConfigData.GetGoogleTestAndroidUnitId(fmt), editorId, $"Editor must use Google test ID for {fmt}.");
                Assert.AreEqual(AdMobConfigData.GetGoogleTestAndroidUnitId(fmt), debugId, $"Debug build must use Google test ID for {fmt}.");
                Assert.IsTrue(liveAndroidId.StartsWith("ca-app-pub-9661048212416719/"), $"Android release must use live publisher ID for {fmt}.");
                Assert.AreEqual(string.Empty, liveIosId, $"iOS is disabled by default and must resolve empty for {fmt}.");
            }
        }

        [Test]
        public void TypicalPlaySessionTimeline_MatchesExactBannerGameplayVictoryAndInterstitialFlow()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();
            var policy = new AdMobPacingPolicy(cfg, isFirstLaunchSession: false);

            // 1. Open App -> Lobby: Banner appears at bottom, ZERO fullscreen ad on launch
            policy.SetSurface(AdPlacementSurface.MainLobby);
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.MainLobby, BaseTicks));
            Assert.IsFalse(policy.CanShowAppOpenOnForeground(BaseTicks, appOpenReady: true, appOpenLoadedUtcTicks: BaseTicks));

            // 2. Tap Play / Start Match -> ActiveGameplay: Banner hides, ZERO ads on screen during gameplay
            policy.SetSurface(AdPlacementSurface.ActiveGameplay);
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.ActiveGameplay, BaseTicks));
            Assert.IsFalse(policy.CanShowNativeOverlayOnSurface(AdPlacementSurface.ActiveGameplay, BaseTicks));

            // 3. Match Ends (Victory Popup) -> Clean Victory Popup (no Banner/Native clutter) + optional Rewarded Video ready
            policy.SetSurface(AdPlacementSurface.WinnerOverlay);
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.WinnerOverlay, BaseTicks));
            Assert.IsFalse(policy.CanShowNativeOverlayOnSurface(AdPlacementSurface.WinnerOverlay, BaseTicks));
            Assert.IsTrue(policy.CanOfferRewardedAd());

            // 4. Tap BACK TO LOBBY -> Interstitial plays (cooldown clear & Ad-Free off)
            long match1End = BaseTicks + TimeSpan.FromMinutes(2).Ticks;
            Assert.AreEqual(
                PostMatchAdAction.ShowInterstitial,
                policy.EvaluatePostMatchTransition(match1End, isQuickRematch: false, interstitialReady: true, rewardedInterstitialReady: true));
            policy.RecordInterstitialShown(match1End);

            // 5. Back on Lobby / Profile / Menus -> Banner reappears cleanly at bottom
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.MainLobby, match1End + TimeSpan.FromSeconds(5).Ticks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.Profile, match1End + TimeSpan.FromSeconds(5).Ticks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.ModeSelection, match1End + TimeSpan.FromSeconds(5).Ticks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.CharacterSelection, match1End + TimeSpan.FromSeconds(5).Ticks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.OnlineLobby, match1End + TimeSpan.FromSeconds(5).Ticks));

            // 6. Quick Match 2 finishes 60s later -> Tap PLAY AGAIN -> suppressed because 120s cooldown has NOT passed
            long match2End = match1End + TimeSpan.FromSeconds(60).Ticks;
            Assert.AreEqual(
                PostMatchAdAction.None,
                policy.EvaluatePostMatchTransition(match2End, isQuickRematch: true, interstitialReady: true, rewardedInterstitialReady: true));

            // 7. Match 3 finishes 125s after last Interstitial -> Tap PLAY AGAIN -> Interstitial plays!
            long match3End = match1End + TimeSpan.FromSeconds(125).Ticks;
            Assert.AreEqual(
                PostMatchAdAction.ShowInterstitial,
                policy.EvaluatePostMatchTransition(match3End, isQuickRematch: true, interstitialReady: true, rewardedInterstitialReady: true));
            policy.RecordInterstitialShown(match3End);
        }

        [Test]
        public void Surfaces_ZeroAdsDuringActiveGameplay_AndZeroBannerNativeOverlapAnywhere()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();
            cfg.NativeAdvancedEnabled = true; // Verify mutual-exclusion invariant even if Native Overlay is toggled ON
            var policy = new AdMobPacingPolicy(cfg);

            // Active gameplay must NEVER show Banner or Native Overlay
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.ActiveGameplay, BaseTicks));
            Assert.IsFalse(policy.CanShowNativeOverlayOnSurface(AdPlacementSurface.ActiveGameplay, BaseTicks));

            // Banner allowed on low-attention menu screens (including Profile)
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.MainLobby, BaseTicks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.ModeSelection, BaseTicks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.CharacterSelection, BaseTicks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.OnlineLobby, BaseTicks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.Profile, BaseTicks));

            // Never on Splash, Welcome, Settings, Pause, or WinnerOverlay
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.Splash, BaseTicks));
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.Settings, BaseTicks));
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.WinnerOverlay, BaseTicks));

            // Invariant: NO surface may ever allow BOTH Banner AND Native simultaneously
            foreach (AdPlacementSurface surface in Enum.GetValues(typeof(AdPlacementSurface)))
            {
                bool banner = policy.CanShowBannerOnSurface(surface, BaseTicks);
                bool native = policy.CanShowNativeOverlayOnSurface(surface, BaseTicks);
                Assert.IsFalse(banner && native, $"Banner and Native Overlay must never overlap on {surface}.");
            }
        }

        [Test]
        public void RewardedAdFreePass_SuppressesAllForcedAdsFor30Minutes_ThenExpiresCleanly()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();
            var policy = new AdMobPacingPolicy(cfg);

            policy.GrantRewardedAdFreeTimePass(BaseTicks);

            long tenMinutesLater = BaseTicks + TimeSpan.FromMinutes(10).Ticks;
            Assert.IsTrue(policy.IsTimedAdFreeActive(tenMinutesLater));
            Assert.AreEqual(20, policy.GetRemainingAdFreeMinutes(tenMinutesLater));
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.MainLobby, tenMinutesLater));
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.Profile, tenMinutesLater));
            Assert.AreEqual(PostMatchAdAction.None, policy.EvaluatePostMatchTransition(tenMinutesLater, isQuickRematch: false, interstitialReady: true, rewardedInterstitialReady: true));
            Assert.AreEqual(PostMatchAdAction.None, policy.EvaluatePostMatchTransition(tenMinutesLater, isQuickRematch: true, interstitialReady: true, rewardedInterstitialReady: true));
            Assert.IsTrue(policy.CanOfferRewardedAd(), "Opt-in Rewarded Ad should stay available if user wants to extend pass.");

            long afterExpiry = BaseTicks + TimeSpan.FromMinutes(31).Ticks;
            Assert.IsFalse(policy.IsTimedAdFreeActive(afterExpiry));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.MainLobby, afterExpiry));
            Assert.AreEqual(
                PostMatchAdAction.ShowInterstitial,
                policy.EvaluatePostMatchTransition(afterExpiry, isQuickRematch: false, interstitialReady: true, rewardedInterstitialReady: true));
        }

        [Test]
        public void OptionalFormats_WhenExplicitlyEnabled_EnforceCapsAndCooldowns()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();
            cfg.AppOpenEnabled = true;
            cfg.RewardedInterstitialEnabled = true;
            cfg.InterstitialEveryNMatches = 2;
            cfg.AllowInterstitialOnPlayAgain = false;

            // Optional App Open rules when enabled
            var firstLaunchPolicy = new AdMobPacingPolicy(cfg, isFirstLaunchSession: true);
            firstLaunchPolicy.SetSurface(AdPlacementSurface.MainLobby);
            firstLaunchPolicy.RecordAppBackgrounded(BaseTicks);
            long fiveHoursLater = BaseTicks + TimeSpan.FromHours(5).Ticks;
            long freshLoad = fiveHoursLater - TimeSpan.FromMinutes(10).Ticks;
            Assert.IsFalse(firstLaunchPolicy.CanShowAppOpenOnForeground(fiveHoursLater, appOpenReady: true, appOpenLoadedUtcTicks: freshLoad));

            var returningPolicy = new AdMobPacingPolicy(cfg, isFirstLaunchSession: false);
            returningPolicy.SetSurface(AdPlacementSurface.ActiveGameplay);
            returningPolicy.RecordAppBackgrounded(BaseTicks);
            long fourHoursFiveMin = BaseTicks + TimeSpan.FromHours(4).Ticks + TimeSpan.FromMinutes(5).Ticks;
            long freshAppOpenLoad = fourHoursFiveMin - TimeSpan.FromMinutes(20).Ticks;
            Assert.IsFalse(returningPolicy.CanShowAppOpenOnForeground(fourHoursFiveMin, appOpenReady: true, appOpenLoadedUtcTicks: freshAppOpenLoad));

            returningPolicy.SetSurface(AdPlacementSurface.MainLobby);
            Assert.IsTrue(returningPolicy.CanShowAppOpenOnForeground(fourHoursFiveMin, appOpenReady: true, appOpenLoadedUtcTicks: freshAppOpenLoad));

            // Optional Play-Again suppression toggle respected when turned off
            Assert.AreEqual(PostMatchAdAction.None, returningPolicy.EvaluatePostMatchTransition(BaseTicks, isQuickRematch: true, interstitialReady: true, rewardedInterstitialReady: true));
        }

        [Test]
        public void UnityAdsFallbackConfig_HasExactAndroidGameIdAndPlacements_AndPassesValidation()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();

            Assert.IsTrue(cfg.UnityAdsFallbackEnabled);
            Assert.AreEqual("800543634", cfg.UnityAdsAndroidGameId);
            Assert.AreEqual("Banner_Android", cfg.UnityAdsAndroidBannerPlacementId);
            Assert.AreEqual("Interstitial_Android", cfg.UnityAdsAndroidInterstitialPlacementId);
            Assert.AreEqual("Rewarded_Android", cfg.UnityAdsAndroidRewardedPlacementId);
            Assert.AreEqual("BP_Banner_Android", cfg.UnityAdsAndroidSecondaryBannerPlacementId);
            Assert.AreEqual("BP_Interstitial_Android", cfg.UnityAdsAndroidSecondaryInterstitialPlacementId);
            Assert.AreEqual("BP_Rewarded_Android", cfg.UnityAdsAndroidSecondaryRewardedPlacementId);

            Assert.IsTrue(cfg.ValidateUnityAdsFallbackConfig(out List<string> errors), string.Join("; ", errors));
            Assert.AreEqual(0, errors.Count);

            // Primary placement resolution maps standard Unity Ads Waterfall/Unified placements on Android only
            Assert.AreEqual("Banner_Android", cfg.ResolveUnityFallbackPlacementId(AdFormatType.Banner, AdPlatformTarget.Android));
            Assert.AreEqual("Interstitial_Android", cfg.ResolveUnityFallbackPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android));
            Assert.AreEqual("Rewarded_Android", cfg.ResolveUnityFallbackPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android));
            Assert.AreEqual("BP_Banner_Android", cfg.ResolveUnitySecondaryPlacementId(AdFormatType.Banner, AdPlatformTarget.Android));
            Assert.AreEqual("BP_Interstitial_Android", cfg.ResolveUnitySecondaryPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android));
            Assert.AreEqual("BP_Rewarded_Android", cfg.ResolveUnitySecondaryPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android));
            Assert.AreEqual(string.Empty, cfg.ResolveUnityFallbackPlacementId(AdFormatType.AppOpen, AdPlatformTarget.Android));
            Assert.AreEqual(string.Empty, cfg.ResolveUnityFallbackPlacementId(AdFormatType.NativeAdvanced, AdPlatformTarget.Android));
            Assert.AreEqual(string.Empty, cfg.ResolveUnityFallbackPlacementId(AdFormatType.Rewarded, AdPlatformTarget.iOS));
        }

        [Test]
        public void WaterfallProviderSelection_PrefersAdMob_FallsBackToUnityWhenAdMobFails_AndRespectsToggle()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();
            var policy = new AdMobPacingPolicy(cfg);

            // Both ready -> primary AdMob wins
            Assert.AreEqual(AdNetworkProvider.AdMob, policy.SelectNetworkProvider(adMobReady: true, unityFallbackReady: true));
            // AdMob failed/unavailable, Unity ready -> Unity Ads fallback triggers
            Assert.AreEqual(AdNetworkProvider.UnityAdsFallback, policy.SelectNetworkProvider(adMobReady: false, unityFallbackReady: true));
            // Both failed -> graceful None
            Assert.AreEqual(AdNetworkProvider.None, policy.SelectNetworkProvider(adMobReady: false, unityFallbackReady: false));

            // Full-screen ad already showing -> blocked to prevent overlapping full-screen ads
            policy.SetFullScreenAdShowing(true, BaseTicks);
            Assert.AreEqual(AdNetworkProvider.None, policy.SelectNetworkProvider(adMobReady: false, unityFallbackReady: true));
            policy.SetFullScreenAdShowing(false, BaseTicks + TimeSpan.FromSeconds(10).Ticks);

            // Fallback disabled in config -> does not fall back to Unity Ads
            cfg.UnityAdsFallbackEnabled = false;
            Assert.AreEqual(AdNetworkProvider.None, policy.SelectNetworkProvider(adMobReady: false, unityFallbackReady: true));
        }
    }
}
