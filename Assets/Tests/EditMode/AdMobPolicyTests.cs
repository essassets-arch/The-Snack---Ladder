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

            bool valid = cfg.ValidateAndroidTokens(out List<string> errors);
            Assert.IsTrue(valid, "Expected default Android AdMob tokens to pass validation: " + string.Join("; ", errors));
            Assert.AreEqual(0, errors.Count);
        }

        [Test]
        public void ResolveAdUnitId_UsesGoogleTestIdsInEditorAndDebug_AndLiveTokensInAndroidRelease()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();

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
        public void Surfaces_ZeroAdsDuringActiveGameplay_AndZeroBannerNativeOverlapAnywhere()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();
            var policy = new AdMobPacingPolicy(cfg);

            // Active gameplay must NEVER show Banner or Native Overlay
            Assert.IsFalse(policy.CanShowBannerOnSurface(AdPlacementSurface.ActiveGameplay, BaseTicks));
            Assert.IsFalse(policy.CanShowNativeOverlayOnSurface(AdPlacementSurface.ActiveGameplay, BaseTicks));

            // Banner allowed on low-attention menu screens
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.MainLobby, BaseTicks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.ModeSelection, BaseTicks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.CharacterSelection, BaseTicks));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.OnlineLobby, BaseTicks));

            // Native Advanced allowed strictly on Winner Overlay
            Assert.IsTrue(policy.CanShowNativeOverlayOnSurface(AdPlacementSurface.WinnerOverlay, BaseTicks));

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
            Assert.IsFalse(policy.CanShowNativeOverlayOnSurface(AdPlacementSurface.WinnerOverlay, tenMinutesLater));
            Assert.AreEqual(PostMatchAdAction.None, policy.EvaluatePostMatchTransition(tenMinutesLater, isQuickRematch: false, interstitialReady: true, rewardedInterstitialReady: true));
            Assert.AreEqual(PostMatchAdAction.None, policy.EvaluatePostMatchTransition(tenMinutesLater, isQuickRematch: false, interstitialReady: true, rewardedInterstitialReady: true));
            Assert.IsTrue(policy.CanOfferRewardedAd(), "Opt-in Rewarded Ad should stay available if user wants to extend pass.");

            long afterExpiry = BaseTicks + TimeSpan.FromMinutes(31).Ticks;
            Assert.IsFalse(policy.IsTimedAdFreeActive(afterExpiry));
            Assert.IsTrue(policy.CanShowBannerOnSurface(AdPlacementSurface.MainLobby, afterExpiry));
            Assert.IsTrue(policy.CanShowNativeOverlayOnSurface(AdPlacementSurface.WinnerOverlay, afterExpiry));
        }

        [Test]
        public void PostMatchTransitions_EnforceFrequencyCap_Cooldown_RematchSuppression_AndRewardedInterstitialOffer()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();
            var policy = new AdMobPacingPolicy(cfg);

            // Match 1 -> None
            long t1 = BaseTicks;
            Assert.AreEqual(PostMatchAdAction.None, policy.EvaluatePostMatchTransition(t1, false, true, true));

            // Match 2 (Lobby exit) -> Interstitial
            long t2 = t1 + TimeSpan.FromMinutes(3).Ticks;
            Assert.AreEqual(PostMatchAdAction.ShowInterstitial, policy.EvaluatePostMatchTransition(t2, false, true, true));
            policy.RecordInterstitialShown(t2);

            // Match 3 (3 minutes later, non-interstitial boundary) -> Optional Rewarded Interstitial Offer
            long t3 = t2 + TimeSpan.FromMinutes(3).Ticks;
            Assert.AreEqual(PostMatchAdAction.OfferRewardedInterstitial, policy.EvaluatePostMatchTransition(t3, false, true, true));

            // User watches Rewarded Interstitial -> earns 1 Ad-Free Next Match
            policy.GrantRewardedInterstitialAdFreeMatch(t3);
            Assert.AreEqual(1, policy.AdFreeNextMatchesRemaining);

            // Match 4 (even though 4 % 2 == 0 and > 3 min later) -> consumed Ad-Free Next Match => None
            long t4 = t3 + TimeSpan.FromMinutes(4).Ticks;
            Assert.AreEqual(PostMatchAdAction.None, policy.EvaluatePostMatchTransition(t4, false, true, true));
            Assert.AreEqual(0, policy.AdFreeNextMatchesRemaining);

            // Match 5 -> None
            long t5 = t4 + TimeSpan.FromMinutes(3).Ticks;
            Assert.AreEqual(PostMatchAdAction.None, policy.EvaluatePostMatchTransition(t5, false, true, true));

            // Match 6 with 1-tap Quick Rematch -> suppressed => None
            long t6 = t5 + TimeSpan.FromMinutes(3).Ticks;
            Assert.AreEqual(PostMatchAdAction.None, policy.EvaluatePostMatchTransition(t6, isQuickRematch: true, interstitialReady: true, rewardedInterstitialReady: true));
        }

        [Test]
        public void AppOpen_SkipsFirstLaunch_BlocksActiveGameplay_AndRequires4HourBackgroundCooldown()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();

            // 1. First-launch Day-0 session must NEVER show App Open
            var firstLaunchPolicy = new AdMobPacingPolicy(cfg, isFirstLaunchSession: true);
            firstLaunchPolicy.SetSurface(AdPlacementSurface.MainLobby);
            firstLaunchPolicy.RecordAppBackgrounded(BaseTicks);
            long fiveHoursLater = BaseTicks + TimeSpan.FromHours(5).Ticks;
            long freshLoad = fiveHoursLater - TimeSpan.FromMinutes(10).Ticks;
            Assert.IsFalse(firstLaunchPolicy.CanShowAppOpenOnForeground(fiveHoursLater, appOpenReady: true, appOpenLoadedUtcTicks: freshLoad));

            // 2. Returning user after only 1 hour -> blocked (< 4h cooldown)
            var returningPolicy = new AdMobPacingPolicy(cfg, isFirstLaunchSession: false);
            returningPolicy.SetSurface(AdPlacementSurface.MainLobby);
            returningPolicy.RecordAppBackgrounded(BaseTicks);
            long oneHourLater = BaseTicks + TimeSpan.FromHours(1).Ticks;
            Assert.IsFalse(returningPolicy.CanShowAppOpenOnForeground(oneHourLater, appOpenReady: true, appOpenLoadedUtcTicks: BaseTicks));

            // 3. Returning user after 4h 5m on ActiveGameplay -> blocked!
            long fourHoursFiveMin = BaseTicks + TimeSpan.FromHours(4).Ticks + TimeSpan.FromMinutes(5).Ticks;
            long freshAppOpenLoad = fourHoursFiveMin - TimeSpan.FromMinutes(20).Ticks;
            returningPolicy.SetSurface(AdPlacementSurface.ActiveGameplay);
            Assert.IsFalse(returningPolicy.CanShowAppOpenOnForeground(fourHoursFiveMin, appOpenReady: true, appOpenLoadedUtcTicks: freshAppOpenLoad));

            // 4. Returning user on MainLobby with fresh App Open load -> allowed!
            returningPolicy.SetSurface(AdPlacementSurface.MainLobby);
            Assert.IsTrue(returningPolicy.CanShowAppOpenOnForeground(fourHoursFiveMin, appOpenReady: true, appOpenLoadedUtcTicks: freshAppOpenLoad));

            // 5. Stale App Open loaded >= 4 hours ago -> blocked (must reload!)
            long staleAppOpenLoad = fourHoursFiveMin - TimeSpan.FromHours(4).Ticks - TimeSpan.FromSeconds(1).Ticks;
            Assert.IsFalse(returningPolicy.CanShowAppOpenOnForeground(fourHoursFiveMin, appOpenReady: true, appOpenLoadedUtcTicks: staleAppOpenLoad));
        }

        [Test]
        public void UnityAdsFallbackConfig_HasExactAndroidGameIdAndPlacements_AndPassesValidation()
        {
            AdMobConfigData cfg = AdMobConfigData.CreateProductionDefault();

            Assert.IsTrue(cfg.UnityAdsFallbackEnabled);
            Assert.AreEqual("800543634", cfg.UnityAdsAndroidGameId);
            Assert.AreEqual("BP_Banner_Android", cfg.UnityAdsAndroidBannerPlacementId);
            Assert.AreEqual("BP_Interstitial_Android", cfg.UnityAdsAndroidInterstitialPlacementId);
            Assert.AreEqual("BP_Rewarded_Android", cfg.UnityAdsAndroidRewardedPlacementId);

            Assert.IsTrue(cfg.ValidateUnityAdsFallbackConfig(out List<string> errors), string.Join("; ", errors));
            Assert.AreEqual(0, errors.Count);

            // Placement resolution strictly maps Banner, Interstitial, Rewarded on Android only
            Assert.AreEqual("BP_Banner_Android", cfg.ResolveUnityFallbackPlacementId(AdFormatType.Banner, AdPlatformTarget.Android));
            Assert.AreEqual("BP_Interstitial_Android", cfg.ResolveUnityFallbackPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android));
            Assert.AreEqual("BP_Rewarded_Android", cfg.ResolveUnityFallbackPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android));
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
