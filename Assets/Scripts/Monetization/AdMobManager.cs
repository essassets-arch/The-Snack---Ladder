using System;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;
using SnackAndLadder.Analytics;
using SnackAndLadder.Audio;
using SnackAndLadder.Core;
using SnackAndLadder.UI;

namespace SnackAndLadder.Monetization
{
    /// <summary>
    /// Persistent monetization coordinator backed on Android by the unified 100% native UI-thread
    /// SnackAdsBridge.java (Google UMP 4.0 + Google Mobile Ads primary + Unity Ads 4.22 direct fallback).
    /// Enforces the exact policy-safe play-session timeline via AdMobPacingPolicy:
    /// - Lobby / Menu / Profile: Bottom adaptive Banner (AdMob primary -> Unity Ads fallback)
    /// - Active Gameplay: ZERO ads on screen; silently preloads post-match Interstitial
    /// - Winner Popup: Optional 30-Minute Ad-Free Rewarded video
    /// - Post-Match Exit (MAIN LOBBY / PLAY AGAIN): Interstitial when 120s cooldown passed &amp; Ad-Free off
    /// - Development / Test-Ads Builds: Automatically enforces Google Official Test IDs + Unity testMode
    ///   and displays a compact Debug-only QA diagnostics strip (strictly excluded from Production builds).
    /// </summary>
    [Preserve]
    public sealed class AdMobManager : MonoBehaviour
    {
        public static AdMobManager Instance { get; private set; }

        private const string BridgeClass = "com.emperorsmartsolutions.snackandladder.ads.SnackAdsBridge";
        private const string UnityPlayerClass = "com.unity3d.player.UnityPlayer";
        private const string PrefKeyAdFreeUntilUtc = "Snack_AdFreeUntilUtcTicks";
        private const string PrefKeyAdFreeMatches = "Snack_AdFreeMatchesRemaining";
        private const string PrefKeyHasLaunchedBefore = "Snack_HasLaunchedBefore";

        [SerializeField] private AdMobConfigSO configAsset;

        public event Action OnAdFreeStateChanged;
        public event Action OnPrivacyOptionsAvailabilityChanged;

        private AdMobConfigData _config;
        private AdMobPacingPolicy _policy;
        private UnityAdsFallbackController _unityFallback;

        private bool _canRequestAds;
        private bool _privacyOptionsRequired;
        private bool _sdkInitialized;
        private bool _bannerVisible;
        private bool _interstitialReady;
        private bool _rewardedReady;
        private bool _lastBannerLandscape;
        private string _latestDiagnostics = "Initializing...";

        // Pending full-screen callbacks + watchdogs (guarantees UI transitions never hang)
        private Action _pendingInterstitialContinue;
        private bool _interstitialShowConfirmed;
        private float _interstitialWatchdogDeadline = -1f;

        private Action<bool> _pendingRewardedCallback;
        private bool _rewardedShowConfirmed;
        private float _rewardedWatchdogDeadline = -1f;

        // Debug-only QA diagnostics strip (never instantiated in Production Release AAB)
        private TextMeshProUGUI _debugDiagLabel;

        public AdMobConfigData ActiveConfig => _config;
        public AdMobPacingPolicy Policy => _policy;
        public AdPlacementSurface CurrentSurface => _policy != null ? _policy.CurrentSurface : AdPlacementSurface.Splash;
        public string LatestDiagnostics => _latestDiagnostics;

        public bool IsAdFreeActive => _policy != null && _policy.IsAnyAdFreeActive(DateTime.UtcNow.Ticks);
        public int RemainingAdFreeMinutes => _policy != null ? _policy.GetRemainingAdFreeMinutes(DateTime.UtcNow.Ticks) : 0;
        public int AdFreeMatchesRemaining => _policy != null ? _policy.AdFreeNextMatchesRemaining : 0;

        public bool IsRewardedAdReady
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return _rewardedReady || QueryBridgeBool("isRewardedReady");
#else
                return _sdkInitialized && _rewardedReady;
#endif
            }
        }

        public bool IsPrivacyOptionsRequired
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return _privacyOptionsRequired || QueryBridgeBool("isPrivacyOptionsRequired");
#else
                return _privacyOptionsRequired;
#endif
            }
        }

        public static AdMobManager EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("AdMobManager");
            return go.AddComponent<AdMobManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            LoadConfiguration();
            InitializePolicyState();
            _unityFallback = gameObject.AddComponent<UnityAdsFallbackController>();

            if (Debug.isDebugBuild)
            {
                BuildDebugDiagnosticsOverlay();
            }

            InitializeNativeAdsBridge();
        }

        private void Update()
        {
            // Rebuild adaptive banner cleanly if orientation changes while displayed on a menu screen.
            if (_bannerVisible && _policy != null)
            {
                bool landscapeNow = Screen.width > Screen.height;
                if (landscapeNow != _lastBannerLandscape)
                {
                    _lastBannerLandscape = landscapeNow;
                    RefreshBannerOrientationOnAndroid();
                }
            }

            // Interstitial show-start watchdog (4.5s) — ensures navigation never stalls
            if (_pendingInterstitialContinue != null &&
                !_interstitialShowConfirmed &&
                _interstitialWatchdogDeadline > 0f &&
                Time.realtimeSinceStartup >= _interstitialWatchdogDeadline)
            {
                Debug.LogWarning("[SnackAds] Interstitial show watchdog elapsed; resuming navigation cleanly.");
                FinishPendingInterstitial(wasShown: false, network: "timeout");
            }

            // Rewarded show-start watchdog (10s) — releases button cleanly without unearned reward
            if (_pendingRewardedCallback != null &&
                !_rewardedShowConfirmed &&
                _rewardedWatchdogDeadline > 0f &&
                Time.realtimeSinceStartup >= _rewardedWatchdogDeadline)
            {
                Debug.LogWarning("[SnackAds] Rewarded show watchdog elapsed; releasing callback.");
                UIManager.Instance?.ShowToast("Reward video timed out — please try again.");
                FinishPendingRewarded(earned: false, network: "timeout");
            }
        }

        private void OnDestroy()
        {
            HideAllOverlaysImmediate();
            if (Instance == this) Instance = null;
        }

        private void OnApplicationPause(bool pauseStatus)
        {
            if (_policy == null) return;
            if (pauseStatus)
            {
                _policy.RecordAppBackgrounded(DateTime.UtcNow.Ticks);
            }
        }

        /// <summary>
        /// Notifies AdMobManager of the currently visible screen surface so Banners strictly
        /// respect active-gameplay and non-overlap rules.
        /// </summary>
        public void SetSurface(AdPlacementSurface surface)
        {
            if (_policy == null) return;
            _policy.SetSurface(surface);

            if (!_canRequestAds && surface == AdPlacementSurface.MainLobby)
            {
                RetryConsentOnAndroid();
            }

            long nowTicks = DateTime.UtcNow.Ticks;
            if (_policy.CanShowBannerOnSurface(surface, nowTicks))
            {
                ShowBannerInternal();
            }
            else
            {
                HideBannerInternal();
            }

            if (surface == AdPlacementSurface.ActiveGameplay)
            {
                WarmupInterstitial();
            }
        }

        public void WarmupInterstitial()
        {
            if (_policy == null || _config == null || !_config.AdsEnabled || !_config.InterstitialEnabled) return;
            if (!IsCurrentPlatformAllowed()) return;
            if (_policy.IsAnyAdFreeActive(DateTime.UtcNow.Ticks)) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity != null)
                    {
                        bridge.CallStatic("preloadInterstitial", activity);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] WarmupInterstitial skipped: {ex.Message}");
            }
#endif
        }

        public void HideAllOverlaysImmediate()
        {
            HideBannerInternal();
        }

        /// <summary>
        /// Player-initiated opt-in Rewarded Ad granting a 30-minute Ad-Free Time Pass.
        /// Grants time ONLY after verified completion callback from AdMob or Unity Ads.
        /// </summary>
        public void ShowRewardedAdForAdFreePass(Action<bool> onCompleted = null)
        {
            if (_policy == null || !_policy.CanOfferRewardedAd())
            {
                UIManager.Instance?.ShowToast("Ad-Free reward is unavailable right now.");
                onCompleted?.Invoke(false);
                return;
            }

            if (!IsCurrentPlatformAllowed())
            {
                UIManager.Instance?.ShowToast("Ad-Free reward is available on supported mobile devices.");
                onCompleted?.Invoke(false);
                return;
            }

            if (_pendingRewardedCallback != null)
            {
                onCompleted?.Invoke(false);
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            if (!IsRewardedAdReady)
            {
                UIManager.Instance?.ShowToast("Loading reward video — please try again in a moment!");
                if (!_canRequestAds) RetryConsentOnAndroid();
                PreloadRewardedOnAndroid();
                onCompleted?.Invoke(false);
                return;
            }

            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity == null)
                    {
                        onCompleted?.Invoke(false);
                        return;
                    }

                    _pendingRewardedCallback = onCompleted;
                    _rewardedShowConfirmed = false;
                    _rewardedWatchdogDeadline = Time.realtimeSinceStartup + 10.0f;
                    HideAllOverlaysImmediate();
                    SetAudioDuckForAd(true);
                    _policy.SetFullScreenAdShowing(true, DateTime.UtcNow.Ticks);
                    bridge.CallStatic("showRewarded", activity);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] ShowRewarded exception: {ex.Message}");
                FinishPendingRewarded(earned: false, network: "exception");
            }
#else
            UIManager.Instance?.ShowToast("Reward video plays on Android mobile devices.");
            onCompleted?.Invoke(false);
#endif
        }

        /// <summary>
        /// Evaluates and executes policy-safe post-match Interstitial ads on MAIN LOBBY / PLAY AGAIN.
        /// Guarantees onContinue ALWAYS runs cleanly.
        /// </summary>
        public void HandlePostMatchExit(bool isQuickRematch, Action onContinue)
        {
            HideAllOverlaysImmediate();

            if (_policy == null || !IsCurrentPlatformAllowed())
            {
                onContinue?.Invoke();
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            bool bridgeReady = _sdkInitialized || QueryBridgeBool("isInitialized");
            if (!bridgeReady)
            {
                onContinue?.Invoke();
                return;
            }

            bool interstitialReady = _interstitialReady || QueryBridgeBool("isInterstitialReady");
            long nowTicks = DateTime.UtcNow.Ticks;
            PostMatchAdAction decision = _policy.EvaluatePostMatchTransition(
                nowTicks, isQuickRematch, interstitialReady, rewardedInterstitialReady: false);
            PersistAdFreeState();

            if (decision == PostMatchAdAction.ShowInterstitial && _pendingInterstitialContinue == null)
            {
                try
                {
                    using (var activity = GetCurrentActivity())
                    using (var bridge = new AndroidJavaClass(BridgeClass))
                    {
                        if (activity != null)
                        {
                            _pendingInterstitialContinue = onContinue;
                            _interstitialShowConfirmed = false;
                            _interstitialWatchdogDeadline = Time.realtimeSinceStartup + 4.5f;
                            SetAudioDuckForAd(true);
                            _policy.SetFullScreenAdShowing(true, nowTicks);
                            bridge.CallStatic("showInterstitial", activity);
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[SnackAds] ShowInterstitial exception: {ex.Message}");
                    FinishPendingInterstitial(wasShown: false, network: "exception");
                    return;
                }
            }

            if (!interstitialReady)
            {
                WarmupInterstitial();
            }
#endif
            onContinue?.Invoke();
        }

        public void ShowPrivacyOptionsOrPolicy()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (IsPrivacyOptionsRequired)
            {
                try
                {
                    SetSurface(AdPlacementSurface.ModalOrPrivacy);
                    using (var activity = GetCurrentActivity())
                    using (var bridge = new AndroidJavaClass(BridgeClass))
                    {
                        if (activity != null)
                        {
                            bridge.CallStatic("showPrivacyOptionsForm", activity);
                            return;
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[SnackAds] ShowPrivacyOptionsForm exception: {ex.Message}");
                }
            }
#endif
            OpenPrivacyPolicyUrl();
        }

        public void OpenPrivacyPolicyUrl()
        {
            string url = _config != null && !string.IsNullOrWhiteSpace(_config.PrivacyPolicyUrl)
                ? _config.PrivacyPolicyUrl
                : "https://emperorsmartsolutions.com/Snake/privacy.html";
            Application.OpenURL(url);
        }

        // ==================== [Preserve] PUBLIC UNITYSENDMESSAGE CALLBACKS FROM SnackAdsBridge.java ====================

        [Serializable]
        private struct ConsentPayload { public bool canRequestAds; public bool privacyOptionsRequired; }

        [Serializable]
        private struct ReadyPayload { public string status; public string details; }

        [Serializable]
        private struct BannerPayload { public bool visible; public string network; }

        [Serializable]
        private struct ReadyNetPayload { public bool ready; public string network; }

        [Serializable]
        private struct InterstitialResultPayload { public string phase; public string network; public string reason; }

        [Serializable]
        private struct RewardStartedPayload { public string network; }

        [Serializable]
        private struct RewardResultPayload { public bool earned; public string network; public string reason; }

        [Preserve]
        public void OnSnackConsentResolved(string json)
        {
            ConsentPayload payload = ParseJson<ConsentPayload>(json);
            _canRequestAds = payload.canRequestAds;
            _privacyOptionsRequired = payload.privacyOptionsRequired;

            AnalyticsManager.Instance?.ApplyConsent(_canRequestAds, _canRequestAds, _canRequestAds);
            OnPrivacyOptionsAvailabilityChanged?.Invoke();

            if (_canRequestAds && _policy != null)
            {
                SetSurface(_policy.CurrentSurface);
            }
            RefreshDebugDiagText();
        }

        [Preserve]
        public void OnSnackAdsSdkReady(string json)
        {
            ReadyPayload payload = ParseJson<ReadyPayload>(json);
            _sdkInitialized = true;
            Debug.Log($"[SnackAds] Native SDK ready: {payload.status} ({payload.details})");
            if (_policy != null)
            {
                SetSurface(_policy.CurrentSurface);
            }
            RefreshDebugDiagText();
        }

        [Preserve]
        public void OnSnackBannerState(string json)
        {
            BannerPayload payload = ParseJson<BannerPayload>(json);
            _bannerVisible = payload.visible;
            if (payload.visible && !string.IsNullOrEmpty(payload.network))
            {
                AnalyticsManager.Instance?.TrackAdImpression("banner", payload.network);
            }
            RefreshDebugDiagText();
        }

        [Preserve]
        public void OnSnackInterstitialState(string json)
        {
            ReadyNetPayload payload = ParseJson<ReadyNetPayload>(json);
            _interstitialReady = payload.ready;
            RefreshDebugDiagText();
        }

        [Preserve]
        public void OnSnackInterstitialResult(string json)
        {
            InterstitialResultPayload payload = ParseJson<InterstitialResultPayload>(json);
            string phase = payload.phase ?? string.Empty;
            string network = string.IsNullOrEmpty(payload.network) ? "admob" : payload.network;

            if (string.Equals(phase, "shown", StringComparison.OrdinalIgnoreCase))
            {
                _interstitialShowConfirmed = true;
                _interstitialWatchdogDeadline = -1f;
                _interstitialReady = false;
                return;
            }

            bool wasShown = string.Equals(phase, "closed", StringComparison.OrdinalIgnoreCase);
            FinishPendingInterstitial(wasShown, network);
        }

        [Preserve]
        public void OnSnackRewardedState(string json)
        {
            ReadyNetPayload payload = ParseJson<ReadyNetPayload>(json);
            _rewardedReady = payload.ready;
            RefreshDebugDiagText();
        }

        [Preserve]
        public void OnSnackRewardedStarted(string json)
        {
            _rewardedShowConfirmed = true;
            _rewardedWatchdogDeadline = -1f;
            _rewardedReady = false;
            RefreshDebugDiagText();
        }

        [Preserve]
        public void OnSnackRewardedResult(string json)
        {
            RewardResultPayload payload = ParseJson<RewardResultPayload>(json);
            string network = string.IsNullOrEmpty(payload.network) ? "admob" : payload.network;
            FinishPendingRewarded(payload.earned, network);
        }

        [Preserve]
        public void OnSnackAdDiagnostic(string summary)
        {
            if (!string.IsNullOrEmpty(summary))
            {
                _latestDiagnostics = summary;
                RefreshDebugDiagText();
            }
        }

        // ==================== INTERNAL HELPERS ====================

        private void FinishPendingInterstitial(bool wasShown, string network)
        {
            _interstitialShowConfirmed = false;
            _interstitialWatchdogDeadline = -1f;
            SetAudioDuckForAd(false);

            long now = DateTime.UtcNow.Ticks;
            _policy?.SetFullScreenAdShowing(false, now);
            if (wasShown)
            {
                _policy?.RecordInterstitialShown(now);
                AnalyticsManager.Instance?.TrackAdImpression("interstitial", network);
            }

            Action cont = _pendingInterstitialContinue;
            _pendingInterstitialContinue = null;
            RefreshDebugDiagText();
            cont?.Invoke();
        }

        private void FinishPendingRewarded(bool earned, string network)
        {
            _rewardedShowConfirmed = false;
            _rewardedWatchdogDeadline = -1f;
            SetAudioDuckForAd(false);

            long now = DateTime.UtcNow.Ticks;
            _policy?.SetFullScreenAdShowing(false, now);

            if (earned && _policy != null)
            {
                _policy.GrantRewardedAdFreeTimePass(now);
                PersistAdFreeState();
                HideAllOverlaysImmediate();
                OnAdFreeStateChanged?.Invoke();
                int mins = _policy.GetRemainingAdFreeMinutes(now);
                AnalyticsManager.Instance?.TrackAdImpression("rewarded", network);
                AnalyticsManager.Instance?.TrackRewardedAdFreeEarned(mins, network);
                UIManager.Instance?.ShowToast($"Ad-Free Pass active for {mins} minutes!");
            }
            else if (_policy != null)
            {
                SetSurface(_policy.CurrentSurface);
            }

            Action<bool> cb = _pendingRewardedCallback;
            _pendingRewardedCallback = null;
            RefreshDebugDiagText();
            cb?.Invoke(earned);
        }

        private void InitializeNativeAdsBridge()
        {
            if (!IsCurrentPlatformAllowed()) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            bool useTestMode = Debug.isDebugBuild || (_config != null && _config.ForceTestAds);
            string bannerId = ResolveUnitId(AdFormatType.Banner);
            string interId = ResolveUnitId(AdFormatType.Interstitial);
            string rewId = ResolveUnitId(AdFormatType.Rewarded);

            string unityGameId = _config.UnityAdsFallbackEnabled ? (_config.UnityAdsAndroidGameId ?? string.Empty).Trim() : string.Empty;
            string uBanPri = _config.ResolveUnityFallbackPlacementId(AdFormatType.Banner, AdPlatformTarget.Android);
            string uBanSec = _config.ResolveUnitySecondaryPlacementId(AdFormatType.Banner, AdPlatformTarget.Android);
            string uIntPri = _config.ResolveUnityFallbackPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android);
            string uIntSec = _config.ResolveUnitySecondaryPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android);
            string uRewPri = _config.ResolveUnityFallbackPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android);
            string uRewSec = _config.ResolveUnitySecondaryPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android);

            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity == null)
                    {
                        Debug.LogWarning("[SnackAds] Current Android activity was null during InitializeNativeAdsBridge.");
                        return;
                    }

                    bridge.CallStatic(
                        "initializeWithConsent",
                        activity,
                        gameObject.name,
                        bannerId,
                        interId,
                        rewId,
                        unityGameId,
                        uBanPri,
                        uBanSec,
                        uIntPri,
                        uIntSec,
                        uRewPri,
                        uRewSec,
                        _config.MaxAdContentRating ?? "T",
                        _config.TagForChildDirectedTreatment,
                        _config.TagForUnderAgeOfConsent,
                        useTestMode);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] SnackAdsBridge.initializeWithConsent failed: {ex.Message}");
                _latestDiagnostics = $"Bridge error: {ex.Message}";
                RefreshDebugDiagText();
            }
#else
            _latestDiagnostics = "Editor / Non-Android (Mobile bridge inactive)";
            RefreshDebugDiagText();
#endif
        }

        private void ShowBannerInternal()
        {
            if (!IsCurrentPlatformAllowed()) return;
            _lastBannerLandscape = Screen.width > Screen.height;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity != null)
                    {
                        bridge.CallStatic("setBannerVisible", activity, true);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] ShowBanner error: {ex.Message}");
            }
#endif
        }

        private void HideBannerInternal()
        {
            _bannerVisible = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity != null)
                    {
                        bridge.CallStatic("setBannerVisible", activity, false);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] HideBanner error: {ex.Message}");
            }
#endif
        }

        private void RefreshBannerOrientationOnAndroid()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity != null)
                    {
                        bridge.CallStatic("refreshBannerForOrientation", activity);
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] RefreshBannerOrientation error: {ex.Message}");
            }
#endif
        }

        private void RetryConsentOnAndroid()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity != null)
                    {
                        bridge.CallStatic("retryConsentIfNeeded", activity);
                    }
                }
            }
            catch { }
#endif
        }

        private void PreloadRewardedOnAndroid()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity != null)
                    {
                        bridge.CallStatic("preloadRewarded", activity);
                    }
                }
            }
            catch { }
#endif
        }

        private void LoadConfiguration()
        {
            if (configAsset == null)
            {
                configAsset = Resources.Load<AdMobConfigSO>("DefaultAdMobConfig");
            }
            _config = configAsset != null && configAsset.Config != null
                ? configAsset.Config
                : AdMobConfigData.CreateProductionDefault();
        }

        private void InitializePolicyState()
        {
            long savedUntil = 0L;
            if (long.TryParse(PlayerPrefs.GetString(PrefKeyAdFreeUntilUtc, "0"), out long parsed))
            {
                savedUntil = parsed;
            }
            int savedMatches = PlayerPrefs.GetInt(PrefKeyAdFreeMatches, 0);

            bool firstLaunch = PlayerPrefs.GetInt(PrefKeyHasLaunchedBefore, 0) == 0;
            if (firstLaunch)
            {
                PlayerPrefs.SetInt(PrefKeyHasLaunchedBefore, 1);
                PlayerPrefs.Save();
            }

            _policy = new AdMobPacingPolicy(_config, savedUntil, savedMatches, firstLaunch);
        }

        private void PersistAdFreeState()
        {
            if (_policy == null) return;
            PlayerPrefs.SetString(PrefKeyAdFreeUntilUtc, _policy.AdFreeUntilUtcTicks.ToString());
            PlayerPrefs.SetInt(PrefKeyAdFreeMatches, _policy.AdFreeNextMatchesRemaining);
            PlayerPrefs.Save();
        }

        private AdPlatformTarget GetCurrentPlatformTarget()
        {
#if UNITY_ANDROID
            return AdPlatformTarget.Android;
#elif UNITY_IOS
            return AdPlatformTarget.iOS;
#else
            return Application.isEditor ? AdPlatformTarget.Android : AdPlatformTarget.Unsupported;
#endif
        }

        private bool IsCurrentPlatformAllowed()
        {
            if (_config == null || !_config.AdsEnabled) return false;
            AdPlatformTarget target = GetCurrentPlatformTarget();
            if (Application.isEditor) return _config.AndroidEnabled || _config.IosEnabled;
            return _config.IsPlatformEnabled(target);
        }

        private string ResolveUnitId(AdFormatType format)
        {
            if (_config == null) return string.Empty;
            return _config.ResolveAdUnitId(format, GetCurrentPlatformTarget(), Application.isEditor, Debug.isDebugBuild);
        }

        private void BuildDebugDiagnosticsOverlay()
        {
            var canvasGo = new GameObject("DebugAdsQaCanvas");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 1000;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

            var pillGo = new GameObject("AdsQaPill", typeof(RectTransform), typeof(Image));
            pillGo.transform.SetParent(canvasGo.transform, false);
            var rt = pillGo.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.02f, 0.962f);
            rt.anchorMax = new Vector2(0.98f, 0.994f);
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            var bg = pillGo.GetComponent<Image>();
            bg.color = new Color(0.08f, 0.08f, 0.12f, 0.78f);
            bg.raycastTarget = false;

            var txtGo = new GameObject("AdsQaText", typeof(RectTransform), typeof(TextMeshProUGUI));
            txtGo.transform.SetParent(pillGo.transform, false);
            var trt = txtGo.GetComponent<RectTransform>();
            trt.anchorMin = Vector2.zero;
            trt.anchorMax = Vector2.one;
            trt.offsetMin = new Vector2(12f, 2f);
            trt.offsetMax = new Vector2(-12f, -2f);
            _debugDiagLabel = txtGo.GetComponent<TextMeshProUGUI>();
            _debugDiagLabel.fontSize = 18f;
            _debugDiagLabel.enableAutoSizing = true;
            _debugDiagLabel.fontSizeMin = 11f;
            _debugDiagLabel.fontSizeMax = 19f;
            _debugDiagLabel.alignment = TextAlignmentOptions.Center;
            _debugDiagLabel.color = new Color(0.65f, 1f, 0.72f, 1f);
            _debugDiagLabel.raycastTarget = false;
            RefreshDebugDiagText();
        }

        private void RefreshDebugDiagText()
        {
            if (_debugDiagLabel == null) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    string live = bridge.CallStatic<string>("getDiagnosticsSummary");
                    if (!string.IsNullOrEmpty(live)) _latestDiagnostics = live;
                }
            }
            catch { }
#endif
            _debugDiagLabel.text = $"QA ADS | {_latestDiagnostics}";
        }

        private static void SetAudioDuckForAd(bool duck)
        {
            AudioManager.Instance?.SetPauseDucking(duck);
        }

        private static T ParseJson<T>(string json) where T : struct
        {
            if (string.IsNullOrWhiteSpace(json)) return default;
            try
            {
                return JsonUtility.FromJson<T>(json);
            }
            catch
            {
                return default;
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private static AndroidJavaObject GetCurrentActivity()
        {
            using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
            {
                return unityPlayer.GetStatic<AndroidJavaObject>("currentActivity");
            }
        }

        private static bool QueryBridgeBool(string methodName)
        {
            try
            {
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    return bridge.CallStatic<bool>(methodName);
                }
            }
            catch
            {
                return false;
            }
        }
#endif
    }
}
