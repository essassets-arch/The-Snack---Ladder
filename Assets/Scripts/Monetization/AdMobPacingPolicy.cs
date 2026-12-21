using System;

namespace SnackAndLadder.Monetization
{
    public enum AdPlacementSurface
    {
        Splash,
        Welcome,
        GuestLogin,
        MainLobby,
        ModeSelection,
        CharacterSelection,
        OnlineLobby,
        ActiveGameplay,
        PauseOverlay,
        WinnerOverlay,
        Profile,
        Settings,
        ModalOrPrivacy
    }

    public enum PostMatchAdAction
    {
        None,
        ShowInterstitial,
        OfferRewardedInterstitial
    }

    public enum AdNetworkProvider
    {
        None,
        AdMob,
        UnityAdsFallback
    }

    /// <summary>
    /// Pure, deterministic C# policy engine governing all 6 Google AdMob formats.
    /// Zero UnityEngine MonoBehaviour dependencies so every anti-ban and UX rule can be
    /// exhaustively verified via EditMode unit tests:
    /// - ZERO ads during ActiveGameplay (never Banner, Native, Interstitial, or App Open)
    /// - Banner and Native Advanced NEVER overlap on the same screen
    /// - 30-minute Ad-Free Time Pass (Rewarded) &amp; 1 Ad-Free Next Match (Rewarded Interstitial)
    /// - Interstitial frequency cap, cooldown, session cap, rematch suppression &amp; post-rewarded cooldown
    /// - App Open skips first launch, enforces 4-hour background cooldown &amp; suppresses after full-screen ads
    /// </summary>
    public sealed class AdMobPacingPolicy
    {
        private const long MinSecondsAfterFullScreenBeforeAppOpen = 30;

        private readonly AdMobConfigData _config;

        public AdPlacementSurface CurrentSurface { get; private set; } = AdPlacementSurface.Splash;
        public long AdFreeUntilUtcTicks { get; private set; }
        public int AdFreeNextMatchesRemaining { get; private set; }
        public int CompletedMatchesCount { get; private set; }
        public int InterstitialsShownThisSession { get; private set; }
        public long LastInterstitialShownUtcTicks { get; private set; }
        public long LastRewardedWatchedUtcTicks { get; private set; }
        public long LastFullScreenAdClosedUtcTicks { get; private set; }
        public long LastAppOpenShownUtcTicks { get; private set; }
        public long BackgroundedUtcTicks { get; private set; }
        public bool IsFirstLaunchSession { get; private set; }
        public bool IsFullScreenAdShowing { get; private set; }

        public AdMobPacingPolicy(
            AdMobConfigData config,
            long persistedAdFreeUntilUtcTicks = 0,
            int persistedAdFreeMatchesRemaining = 0,
            bool isFirstLaunchSession = false)
        {
            _config = config ?? AdMobConfigData.CreateProductionDefault();
            AdFreeUntilUtcTicks = Math.Max(0L, persistedAdFreeUntilUtcTicks);
            AdFreeNextMatchesRemaining = Math.Max(0, persistedAdFreeMatchesRemaining);
            IsFirstLaunchSession = isFirstLaunchSession;
        }

        public void SetSurface(AdPlacementSurface surface)
        {
            CurrentSurface = surface;
        }

        public void SetFullScreenAdShowing(bool showing, long nowUtcTicks)
        {
            if (IsFullScreenAdShowing && !showing)
            {
                LastFullScreenAdClosedUtcTicks = nowUtcTicks;
            }
            IsFullScreenAdShowing = showing;
        }

        public bool IsTimedAdFreeActive(long nowUtcTicks) => AdFreeUntilUtcTicks > nowUtcTicks;

        public bool IsAnyAdFreeActive(long nowUtcTicks) =>
            IsTimedAdFreeActive(nowUtcTicks) || AdFreeNextMatchesRemaining > 0;

        public int GetRemainingAdFreeMinutes(long nowUtcTicks)
        {
            if (AdFreeUntilUtcTicks <= nowUtcTicks) return 0;
            TimeSpan remaining = TimeSpan.FromTicks(AdFreeUntilUtcTicks - nowUtcTicks);
            return Math.Max(1, (int)Math.Ceiling(remaining.TotalMinutes));
        }

        /// <summary>
        /// Adaptive Anchored Banner is allowed ONLY on low-attention menu/lobby screens,
        /// NEVER during active gameplay, splash, onboarding, overlays, or when Ad-Free Pass is active.
        /// </summary>
        public bool CanShowBannerOnSurface(AdPlacementSurface surface, long nowUtcTicks)
        {
            if (!_config.AdsEnabled || !_config.BannerEnabled) return false;
            if (IsAnyAdFreeActive(nowUtcTicks)) return false;
            if (IsFullScreenAdShowing) return false;

            return surface == AdPlacementSurface.MainLobby
                || surface == AdPlacementSurface.ModeSelection
                || surface == AdPlacementSurface.CharacterSelection
                || surface == AdPlacementSurface.OnlineLobby
                || surface == AdPlacementSurface.Profile;
        }

        /// <summary>
        /// Native Advanced Overlay is allowed ONLY on the post-match Winner Overlay so it
        /// NEVER competes with or overlaps a Banner ad and NEVER appears during active gameplay.
        /// </summary>
        public bool CanShowNativeOverlayOnSurface(AdPlacementSurface surface, long nowUtcTicks)
        {
            if (!_config.AdsEnabled || !_config.NativeAdvancedEnabled) return false;
            if (IsAnyAdFreeActive(nowUtcTicks)) return false;
            if (IsFullScreenAdShowing) return false;

            return surface == AdPlacementSurface.WinnerOverlay;
        }

        /// <summary>
        /// Opt-in Rewarded Ad remains available whenever Rewarded ads are enabled
        /// (even if a user already has an Ad-Free pass and chooses to extend it).
        /// </summary>
        public bool CanOfferRewardedAd()
        {
            return _config.AdsEnabled && _config.RewardedEnabled && !IsFullScreenAdShowing;
        }

        /// <summary>
        /// Deterministic waterfall selector: always prefers primary Google AdMob when ready,
        /// seamlessly falling back to Unity Ads only when AdMob fails or is unavailable.
        /// </summary>
        public AdNetworkProvider SelectNetworkProvider(bool adMobReady, bool unityFallbackReady)
        {
            if (!_config.AdsEnabled || IsFullScreenAdShowing) return AdNetworkProvider.None;
            if (adMobReady) return AdNetworkProvider.AdMob;
            if (_config.UnityAdsFallbackEnabled && unityFallbackReady) return AdNetworkProvider.UnityAdsFallback;
            return AdNetworkProvider.None;
        }

        /// <summary>
        /// Evaluates what post-match transition ad (if any) is eligible when leaving a finished match.
        /// Quick 1-tap rematch suppresses forced Interstitials for frictionless flow.
        /// </summary>
        public PostMatchAdAction EvaluatePostMatchTransition(
            long nowUtcTicks,
            bool isQuickRematch,
            bool interstitialReady,
            bool rewardedInterstitialReady)
        {
            CompletedMatchesCount++;

            if (!_config.AdsEnabled || IsFullScreenAdShowing)
            {
                return PostMatchAdAction.None;
            }

            // If user earned a 1-Match Ad-Free reward, consume it for this match boundary.
            if (AdFreeNextMatchesRemaining > 0)
            {
                AdFreeNextMatchesRemaining--;
                return PostMatchAdAction.None;
            }

            // Active 30-minute Ad-Free Time Pass suppresses all forced post-match ads.
            if (IsTimedAdFreeActive(nowUtcTicks))
            {
                return PostMatchAdAction.None;
            }

            // Suppress forced ads shortly after the player voluntarily watched a Rewarded ad.
            if (LastRewardedWatchedUtcTicks > 0)
            {
                double secsSinceRewarded = TimeSpan.FromTicks(Math.Max(0L, nowUtcTicks - LastRewardedWatchedUtcTicks)).TotalSeconds;
                if (secsSinceRewarded < _config.SuppressInterstitialAfterRewardedSeconds)
                {
                    return PostMatchAdAction.None;
                }
            }

            // Respect config option for Play Again / Rematch interstitial eligibility.
            if (isQuickRematch && !_config.AllowInterstitialOnPlayAgain)
            {
                return PostMatchAdAction.None;
            }

            int everyN = Math.Max(1, _config.InterstitialEveryNMatches);
            double secsSinceLastInterstitial = LastInterstitialShownUtcTicks > 0
                ? TimeSpan.FromTicks(Math.Max(0L, nowUtcTicks - LastInterstitialShownUtcTicks)).TotalSeconds
                : double.MaxValue;

            bool interstitialDue = _config.InterstitialEnabled
                && interstitialReady
                && (CompletedMatchesCount % everyN == 0)
                && InterstitialsShownThisSession < _config.MaxInterstitialsPerSession
                && secsSinceLastInterstitial >= _config.InterstitialCooldownSeconds;

            if (interstitialDue)
            {
                return PostMatchAdAction.ShowInterstitial;
            }

            // Offer optional Rewarded Interstitial ONLY on non-interstitial match boundaries (zero stacking!).
            int riEveryN = Math.Max(1, _config.RewardedInterstitialOfferEveryNMatches);
            double secsSinceAnyFullScreen = LastFullScreenAdClosedUtcTicks > 0
                ? TimeSpan.FromTicks(Math.Max(0L, nowUtcTicks - LastFullScreenAdClosedUtcTicks)).TotalSeconds
                : double.MaxValue;

            bool riEligible = _config.RewardedInterstitialEnabled
                && rewardedInterstitialReady
                && (CompletedMatchesCount % riEveryN == 0)
                && secsSinceAnyFullScreen >= _config.InterstitialCooldownSeconds;

            return riEligible ? PostMatchAdAction.OfferRewardedInterstitial : PostMatchAdAction.None;
        }

        public void RecordInterstitialShown(long nowUtcTicks)
        {
            InterstitialsShownThisSession++;
            LastInterstitialShownUtcTicks = nowUtcTicks;
            LastFullScreenAdClosedUtcTicks = nowUtcTicks;
        }

        /// <summary>
        /// Grants the 30-minute Ad-Free Time Pass (extending cleanly if already active).
        /// Called ONLY after verified Google Mobile Ads Rewarded callback fires.
        /// </summary>
        public void GrantRewardedAdFreeTimePass(long nowUtcTicks)
        {
            long baseTicks = Math.Max(nowUtcTicks, AdFreeUntilUtcTicks);
            AdFreeUntilUtcTicks = baseTicks + TimeSpan.FromMinutes(Math.Max(5, _config.RewardedAdFreeMinutes)).Ticks;
            LastRewardedWatchedUtcTicks = nowUtcTicks;
            LastFullScreenAdClosedUtcTicks = nowUtcTicks;
        }

        /// <summary>
        /// Grants 1 Ad-Free Next Match. Called ONLY after verified Rewarded Interstitial reward callback fires.
        /// </summary>
        public void GrantRewardedInterstitialAdFreeMatch(long nowUtcTicks)
        {
            AdFreeNextMatchesRemaining = Math.Min(3, AdFreeNextMatchesRemaining + 1);
            LastRewardedWatchedUtcTicks = nowUtcTicks;
            LastFullScreenAdClosedUtcTicks = nowUtcTicks;
        }

        public void RecordAppBackgrounded(long nowUtcTicks)
        {
            BackgroundedUtcTicks = nowUtcTicks;
        }

        /// <summary>
        /// App Open Ad is shown ONLY when returning from background after >= 4 hours,
        /// never on Day-0 first launch, never during active gameplay or splash/onboarding,
        /// never during Ad-Free Pass, and never immediately after another full-screen ad closed.
        /// </summary>
        public bool CanShowAppOpenOnForeground(long nowUtcTicks, bool appOpenReady, long appOpenLoadedUtcTicks)
        {
            if (!_config.AdsEnabled || !_config.AppOpenEnabled || !appOpenReady) return false;
            if (IsFullScreenAdShowing) return false;
            if (_config.SkipAppOpenOnFirstLaunch && IsFirstLaunchSession) return false;
            if (IsAnyAdFreeActive(nowUtcTicks)) return false;

            // Never interrupt active gameplay, splash, welcome onboarding, or privacy/modal flows.
            if (CurrentSurface == AdPlacementSurface.ActiveGameplay
                || CurrentSurface == AdPlacementSurface.Splash
                || CurrentSurface == AdPlacementSurface.Welcome
                || CurrentSurface == AdPlacementSurface.GuestLogin
                || CurrentSurface == AdPlacementSurface.ModalOrPrivacy)
            {
                return false;
            }

            // Google AdMob expires App Open ads after 4 hours from load time.
            if (appOpenLoadedUtcTicks <= 0 || TimeSpan.FromTicks(Math.Max(0L, nowUtcTicks - appOpenLoadedUtcTicks)).TotalHours >= 4.0)
            {
                return false;
            }

            // Do not fire right after another full-screen ad returns focus to the app.
            if (LastFullScreenAdClosedUtcTicks > 0)
            {
                double secsSinceAd = TimeSpan.FromTicks(Math.Max(0L, nowUtcTicks - LastFullScreenAdClosedUtcTicks)).TotalSeconds;
                if (secsSinceAd < MinSecondsAfterFullScreenBeforeAppOpen)
                {
                    return false;
                }
            }

            // Must have genuinely spent >= AppOpenBackgroundCooldownSeconds in background.
            if (BackgroundedUtcTicks <= 0)
            {
                return false;
            }

            double backgroundedSeconds = TimeSpan.FromTicks(Math.Max(0L, nowUtcTicks - BackgroundedUtcTicks)).TotalSeconds;
            if (backgroundedSeconds < _config.AppOpenBackgroundCooldownSeconds)
            {
                return false;
            }

            if (LastAppOpenShownUtcTicks > 0)
            {
                double secsSinceAppOpen = TimeSpan.FromTicks(Math.Max(0L, nowUtcTicks - LastAppOpenShownUtcTicks)).TotalSeconds;
                if (secsSinceAppOpen < _config.AppOpenBackgroundCooldownSeconds)
                {
                    return false;
                }
            }

            return true;
        }

        public void RecordAppOpenShown(long nowUtcTicks)
        {
            LastAppOpenShownUtcTicks = nowUtcTicks;
            LastFullScreenAdClosedUtcTicks = nowUtcTicks;
            BackgroundedUtcTicks = 0;
        }
    }
}
