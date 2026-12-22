using System;
using System.Collections;
using System.Collections.Concurrent;
using UnityEngine;
using SnackAndLadder.Analytics;
using SnackAndLadder.Audio;
using SnackAndLadder.Core;
using SnackAndLadder.UI;

#if SNACK_ADMOB_SDK
using GoogleMobileAds.Api;
using GoogleMobileAds.Common;
using GoogleMobileAds.Ump.Api;
#endif

namespace SnackAndLadder.Monetization
{
    /// <summary>
    /// Persistent Google AdMob controller managing all 6 ad formats with strict policy compliance:
    /// 1. Adaptive Anchored Banner (Menus/Lobby only — ZERO during active gameplay)
    /// 2. Interstitial (Post-match exit transitions only, capped &amp; cooldown-protected)
    /// 3. Rewarded Interstitial (Optional post-match intro dialog granting 1 Ad-Free Next Match)
    /// 4. Rewarded Video (Explicit opt-in granting 30-Minute Ad-Free Time Pass)
    /// 5. Native Advanced Overlay (Themed card on Winner Screen only — never overlapping Banner)
    /// 6. App Open Ad (Background resume after >= 4h cooldown, skipped on Day-0 first launch)
    ///
    /// Enforces Google UMP consent before MobileAds.Initialize() and automatically uses Google's
    /// official Test Ad Unit IDs in Editor and Development Builds.
    /// </summary>
    public sealed class AdMobManager : MonoBehaviour
    {
        public static AdMobManager Instance { get; private set; }

        private const string PrefKeyAdFreeUntilUtc = "Snack_AdFreeUntilUtcTicks";
        private const string PrefKeyAdFreeMatches = "Snack_AdFreeMatchesRemaining";
        private const string PrefKeyHasLaunchedBefore = "Snack_HasLaunchedBefore";

        [SerializeField] private AdMobConfigSO configAsset;

        public event Action OnAdFreeStateChanged;
        public event Action OnPrivacyOptionsAvailabilityChanged;

        private AdMobConfigData _config;
        private AdMobPacingPolicy _policy;
        private RewardedInterstitialIntroModal _introModal;
        private UnityAdsFallbackController _unityFallback;
        private readonly ConcurrentQueue<Action> _mainThreadActions = new ConcurrentQueue<Action>();

        private bool _consentFlowStarted;
        private bool _umpRetryPending;
        private int _umpRetryAttempt;
        private bool _sdkInitialized;
        private bool _bannerVisible;
        private bool _lastBannerLandscape;

#if SNACK_ADMOB_SDK
        private bool _isInitializingSdk;
        private bool _bannerLoaded;
        private bool _bannerRetryPending;
        private bool _nativeLoaded;
        private bool _nativeRendered;
        private long _appOpenLoadedUtcTicks;

        private int _bannerRetryAttempt;
        private int _interstitialRetryAttempt;
        private int _rewardedRetryAttempt;
        private int _rewardedInterstitialRetryAttempt;
        private int _nativeRetryAttempt;
        private int _appOpenRetryAttempt;

        private BannerView _bannerView;
        private InterstitialAd _interstitialAd;
        private RewardedAd _rewardedAd;
        private RewardedInterstitialAd _rewardedInterstitialAd;
        private NativeOverlayAd _nativeOverlayAd;
        private AppOpenAd _appOpenAd;
#endif

        public AdMobConfigData ActiveConfig => _config;
        public AdMobPacingPolicy Policy => _policy;
        public AdPlacementSurface CurrentSurface => _policy != null ? _policy.CurrentSurface : AdPlacementSurface.Splash;

        public bool IsAdFreeActive => _policy != null && _policy.IsAnyAdFreeActive(DateTime.UtcNow.Ticks);
        public int RemainingAdFreeMinutes => _policy != null ? _policy.GetRemainingAdFreeMinutes(DateTime.UtcNow.Ticks) : 0;
        public int AdFreeMatchesRemaining => _policy != null ? _policy.AdFreeNextMatchesRemaining : 0;

        public bool IsRewardedAdReady
        {
            get
            {
                bool unityReady = _unityFallback != null && _unityFallback.IsRewardedReady;
#if SNACK_ADMOB_SDK
                return (_sdkInitialized && _rewardedAd != null && _rewardedAd.CanShowAd()) || unityReady;
#else
                return unityReady;
#endif
            }
        }

        public bool IsPrivacyOptionsRequired
        {
            get
            {
#if SNACK_ADMOB_SDK
                return ConsentInformation.PrivacyOptionsRequirementStatus == PrivacyOptionsRequirementStatus.Required;
#else
                return false;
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

            _introModal = gameObject.AddComponent<RewardedInterstitialIntroModal>();
            _unityFallback = gameObject.AddComponent<UnityAdsFallbackController>();

#if SNACK_ADMOB_SDK
            AppStateEventNotifier.AppStateChanged += HandleAppStateChanged;
#endif
            BeginConsentAndInitialization();
        }

        private void Update()
        {
            while (_mainThreadActions.TryDequeue(out Action action))
            {
                try
                {
                    action?.Invoke();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[AdMobManager] Deferred main-thread action error: {ex.Message}");
                }
            }

            // Rebuild adaptive banner cleanly if orientation changes while displayed on a menu screen.
            if (_bannerVisible && _policy != null)
            {
                bool landscapeNow = Screen.width > Screen.height;
                if (landscapeNow != _lastBannerLandscape)
                {
                    _lastBannerLandscape = landscapeNow;
                    RefreshBannerForCurrentSurface(forceRecreate: true);
                }
            }
        }

        private void OnDestroy()
        {
#if SNACK_ADMOB_SDK
            AppStateEventNotifier.AppStateChanged -= HandleAppStateChanged;
            DestroyBanner();
            DestroyInterstitial();
            DestroyRewarded();
            DestroyRewardedInterstitial();
            DestroyNativeOverlay();
            DestroyAppOpen();
#endif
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
        /// Notifies AdMobManager of the currently visible screen surface so Banners and
        /// Native Overlays strictly respect active-gameplay and non-overlap rules.
        /// </summary>
        public void SetSurface(AdPlacementSurface surface)
        {
            if (_policy == null) return;
            _policy.SetSurface(surface);

            // Retry UMP/SDK initialization cleanly if the player started offline and later regained connectivity.
            if (!_sdkInitialized && !_consentFlowStarted && surface == AdPlacementSurface.MainLobby)
            {
                BeginConsentAndInitialization();
            }

            long nowTicks = DateTime.UtcNow.Ticks;

            // Banner & Native Advanced are mutually exclusive by policy.
            if (_policy.CanShowBannerOnSurface(surface, nowTicks))
            {
                HideNativeOverlay();
                RefreshBannerForCurrentSurface(forceRecreate: false);
            }
            else
            {
                HideBanner();
            }

            if (_policy.CanShowNativeOverlayOnSurface(surface, nowTicks))
            {
                HideBanner();
                ShowNativeOverlayOnWinnerScreen();
            }
            else
            {
                HideNativeOverlay();
            }

            // When starting/entering a match, silently preload the post-match Interstitial in the background
            // while keeping zero ads on screen during gameplay.
            if (surface == AdPlacementSurface.ActiveGameplay)
            {
                WarmupInterstitial();
            }
        }

        /// <summary>
        /// Proactively preloads AdMob + Unity Ads fallback Interstitials in the background when a match begins
        /// so post-match BACK TO LOBBY / PLAY AGAIN transitions feel instant with zero wait.
        /// </summary>
        public void WarmupInterstitial()
        {
            if (_policy == null || _config == null || !_config.AdsEnabled || !_config.InterstitialEnabled) return;
            if (!IsCurrentPlatformAllowed()) return;
            if (_policy.IsAnyAdFreeActive(DateTime.UtcNow.Ticks)) return;

            if (_sdkInitialized && !IsInterstitialReadyInternal())
            {
                LoadInterstitialAd();
            }

            if (_unityFallback != null && _unityFallback.IsInitialized && !_unityFallback.IsInterstitialReady)
            {
                _unityFallback.LoadInterstitial();
            }
        }

        public void HideAllOverlaysImmediate()
        {
            HideBanner();
            HideNativeOverlay();
        }

        /// <summary>
        /// Player-initiated opt-in Rewarded Ad granting a 30-minute Ad-Free Time Pass.
        /// Always validates Google Mobile Ads' verified reward callback before granting time.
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

            bool adMobReady = IsAdMobRewardedReadyInternal();
            bool unityReady = _unityFallback != null && _unityFallback.IsRewardedReady;
            AdNetworkProvider provider = _policy.SelectNetworkProvider(adMobReady, unityReady);

            if (provider == AdNetworkProvider.UnityAdsFallback)
            {
                ShowUnityFallbackRewarded(onCompleted);
                return;
            }

#if SNACK_ADMOB_SDK
            if (provider != AdNetworkProvider.AdMob || _rewardedAd == null || !_rewardedAd.CanShowAd())
            {
                UIManager.Instance?.ShowToast("Loading reward video — please try again in a moment!");
                if (!_sdkInitialized && !_consentFlowStarted)
                {
                    BeginConsentAndInitialization();
                }
                LoadRewardedAd();
                _unityFallback?.LoadRewarded();
                onCompleted?.Invoke(false);
                return;
            }

            bool earnedReward = false;
            bool callbackSent = false;
            RewardedAd adToShow = _rewardedAd;
            _rewardedAd = null;

            HideAllOverlaysImmediate();
            SetAudioDuckForAd(true);
            _policy.SetFullScreenAdShowing(true, DateTime.UtcNow.Ticks);

            void Finish(bool rewarded)
            {
                if (callbackSent) return;
                callbackSent = true;
                SetAudioDuckForAd(false);
                _policy.SetFullScreenAdShowing(false, DateTime.UtcNow.Ticks);
                adToShow?.Destroy();
                LoadRewardedAd();

                CompleteRewardedOutcome(rewarded, "admob", onCompleted);
            }

            adToShow.OnAdFullScreenContentClosed += () => EnqueueMainThread(() => Finish(earnedReward));
            adToShow.OnAdFullScreenContentFailed += err => EnqueueMainThread(() =>
            {
                Debug.LogWarning($"[AdMobManager] Rewarded ad failed to show: {err}");
                if (!callbackSent && _unityFallback != null && _unityFallback.IsRewardedReady)
                {
                    callbackSent = true;
                    SetAudioDuckForAd(false);
                    _policy.SetFullScreenAdShowing(false, DateTime.UtcNow.Ticks);
                    adToShow?.Destroy();
                    LoadRewardedAd();
                    ShowUnityFallbackRewarded(onCompleted);
                    return;
                }
                Finish(false);
            });

            adToShow.Show(_ =>
            {
                earnedReward = true;
            });
#else
            UIManager.Instance?.ShowToast("Reward video is ready after installing the AdMob SDK in Unity.");
            onCompleted?.Invoke(false);
#endif
        }

        private bool IsAdMobRewardedReadyInternal()
        {
#if SNACK_ADMOB_SDK
            return _sdkInitialized && _rewardedAd != null && _rewardedAd.CanShowAd();
#else
            return false;
#endif
        }

        private void ShowUnityFallbackRewarded(Action<bool> onCompleted)
        {
            if (_unityFallback == null || !_unityFallback.IsRewardedReady)
            {
                UIManager.Instance?.ShowToast("Loading reward video — please try again in a moment!");
                _unityFallback?.LoadRewarded();
                onCompleted?.Invoke(false);
                return;
            }

            HideAllOverlaysImmediate();
            SetAudioDuckForAd(true);
            _policy.SetFullScreenAdShowing(true, DateTime.UtcNow.Ticks);

            bool started = _unityFallback.TryShowRewarded(earned =>
            {
                SetAudioDuckForAd(false);
                _policy.SetFullScreenAdShowing(false, DateTime.UtcNow.Ticks);
                CompleteRewardedOutcome(earned, "unity_ads_fallback", onCompleted);
            });

            if (!started)
            {
                SetAudioDuckForAd(false);
                _policy.SetFullScreenAdShowing(false, DateTime.UtcNow.Ticks);
                RefreshSurfaceVisuals();
                onCompleted?.Invoke(false);
            }
        }

        private void CompleteRewardedOutcome(bool rewarded, string network, Action<bool> onCompleted)
        {
            if (rewarded)
            {
                _policy.GrantRewardedAdFreeTimePass(DateTime.UtcNow.Ticks);
                PersistAdFreeState();
                HideAllOverlaysImmediate();
                OnAdFreeStateChanged?.Invoke();
                int mins = _policy.GetRemainingAdFreeMinutes(DateTime.UtcNow.Ticks);
                AnalyticsManager.Instance?.TrackAdImpression("rewarded", network);
                AnalyticsManager.Instance?.TrackRewardedAdFreeEarned(mins, network);
                UIManager.Instance?.ShowToast($"Ad-Free Pass active for {mins} minutes!");
            }
            else
            {
                RefreshSurfaceVisuals();
            }

            onCompleted?.Invoke(rewarded);
        }

        /// <summary>
        /// Evaluates and executes policy-safe post-match transition ads (Interstitial or optional
        /// Rewarded Interstitial with mandatory opt-out intro dialog). Guarantees onContinue ALWAYS runs.
        /// </summary>
        public void HandlePostMatchExit(bool isQuickRematch, Action onContinue)
        {
            HideAllOverlaysImmediate();

            bool anySdkReady = _sdkInitialized || (_unityFallback != null && _unityFallback.IsInitialized);
            if (_policy == null || !anySdkReady || !IsCurrentPlatformAllowed())
            {
                onContinue?.Invoke();
                return;
            }

            long nowTicks = DateTime.UtcNow.Ticks;
            bool adMobInterstitialReady = IsInterstitialReadyInternal();
            bool unityInterstitialReady = _unityFallback != null && _unityFallback.IsInterstitialReady;
            bool interstitialReady = adMobInterstitialReady || unityInterstitialReady;
            bool riReady = IsRewardedInterstitialReadyInternal();

            PostMatchAdAction decision = _policy.EvaluatePostMatchTransition(
                nowTicks, isQuickRematch, interstitialReady, riReady);
            PersistAdFreeState();

            switch (decision)
            {
                case PostMatchAdAction.ShowInterstitial:
                    ShowInterstitialInternal(onContinue);
                    break;

                case PostMatchAdAction.OfferRewardedInterstitial:
                    ShowRewardedInterstitialWithIntro(onContinue);
                    break;

                default:
                    // Preload for future transitions if empty
                    if (!adMobInterstitialReady) LoadInterstitialAd();
                    if (!unityInterstitialReady) _unityFallback?.LoadInterstitial();
                    if (!riReady) LoadRewardedInterstitialAd();
                    onContinue?.Invoke();
                    break;
            }
        }

        /// <summary>
        /// Opens Google UMP Privacy Options form when required by region (EEA/UK/US states),
        /// or opens the published Privacy Policy URL otherwise so players always have clear privacy control.
        /// </summary>
        public void ShowPrivacyOptionsOrPolicy()
        {
#if SNACK_ADMOB_SDK
            if (IsPrivacyOptionsRequired)
            {
                SetSurface(AdPlacementSurface.ModalOrPrivacy);
                ConsentForm.ShowPrivacyOptionsForm(formError => EnqueueMainThread(() =>
                {
                    if (formError != null)
                    {
                        Debug.LogWarning($"[AdMobManager] Privacy options form error: {formError.Message}");
                        OpenPrivacyPolicyUrl();
                        return;
                    }

                    bool canRequest = ConsentInformation.CanRequestAds();
                    _unityFallback?.ApplyConsentMetaData(canRequest);
                    AnalyticsManager.Instance?.ApplyConsent(canRequest, canRequest, canRequest);
                    if (canRequest && !_sdkInitialized)
                    {
                        InitializeMobileAdsSdk();
                    }
                    OnPrivacyOptionsAvailabilityChanged?.Invoke();
                    UIManager.Instance?.ShowToast("Privacy preferences updated.");
                }));
                return;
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
            bool isEditor = Application.isEditor;
            bool isDevBuild = Debug.isDebugBuild;
            return _config.ResolveAdUnitId(format, GetCurrentPlatformTarget(), isEditor, isDevBuild);
        }

        private void BeginConsentAndInitialization()
        {
            if (_consentFlowStarted || !IsCurrentPlatformAllowed()) return;
            _consentFlowStarted = true;
            _umpRetryPending = false;

#if SNACK_ADMOB_SDK
            var requestParams = new ConsentRequestParameters
            {
                TagForUnderAgeOfConsent = _config.TagForUnderAgeOfConsent
            };

            Debug.Log($"[SnackAds] Requesting Google UMP consent (testAds={Application.isEditor || Debug.isDebugBuild || _config.ForceTestAds}).");

            ConsentInformation.Update(requestParams, updateError => EnqueueMainThread(() =>
            {
                if (updateError != null)
                {
                    Debug.LogWarning($"[SnackAds] UMP consent update error ({updateError.ErrorCode}): {updateError.Message}");
                    // If consent was already obtained in a prior session, CanRequestAds() remains true.
                    if (ConsentInformation.CanRequestAds())
                    {
                        _umpRetryAttempt = 0;
                        AnalyticsManager.Instance?.ApplyConsent(true, true, true);
                        InitializeMobileAdsSdk();
                    }
                    else
                    {
                        // Retry automatically with exponential backoff instead of staying dead for the session.
                        AnalyticsManager.Instance?.ApplyConsent(false, false, false);
                        _consentFlowStarted = false;
                        ScheduleUmpConsentRetry();
                    }
                    OnPrivacyOptionsAvailabilityChanged?.Invoke();
                    return;
                }

                _umpRetryAttempt = 0;
                ConsentForm.LoadAndShowConsentFormIfRequired(formError => EnqueueMainThread(() =>
                {
                    if (formError != null)
                    {
                        Debug.LogWarning($"[SnackAds] UMP consent form error ({formError.ErrorCode}): {formError.Message}");
                    }

                    OnPrivacyOptionsAvailabilityChanged?.Invoke();

                    if (ConsentInformation.CanRequestAds())
                    {
                        Debug.Log("[SnackAds] UMP consent resolved: CanRequestAds=true -> initializing AdMob + Unity Ads fallback.");
                        AnalyticsManager.Instance?.ApplyConsent(true, true, true);
                        InitializeMobileAdsSdk();
                    }
                    else
                    {
                        Debug.LogWarning("[SnackAds] UMP consent resolved: CanRequestAds=false; ad requests remain paused.");
                        AnalyticsManager.Instance?.ApplyConsent(false, false, false);
                    }
                }));
            }));
#endif
        }

        private void ScheduleUmpConsentRetry()
        {
            if (_umpRetryPending || _sdkInitialized || _umpRetryAttempt >= 4) return;
            _umpRetryPending = true;
            _umpRetryAttempt++;
            float delaySeconds = Mathf.Min(60f, 5f * Mathf.Pow(2f, _umpRetryAttempt - 1));
            Debug.Log($"[SnackAds] Scheduling UMP consent retry #{_umpRetryAttempt} in {delaySeconds:F0}s.");
            StartCoroutine(RetryAfterDelay(delaySeconds, () =>
            {
                _umpRetryPending = false;
                if (!_sdkInitialized && !_consentFlowStarted)
                {
                    BeginConsentAndInitialization();
                }
            }));
        }

        private void InitializeMobileAdsSdk()
        {
            // Forward Google UMP consent to Unity Ads (both Mediation Adapter and Direct Fallback) & GA4 BEFORE MobileAds.Initialize!
            bool useUnityTestMode = Application.isEditor || Debug.isDebugBuild || (_config != null && _config.ForceTestAds);
            AnalyticsManager.Instance?.ApplyConsent(true, true, true);
            _unityFallback?.ApplyConsentMetaData(consented: true);
            _unityFallback?.Initialize(_config, useUnityTestMode);

#if SNACK_ADMOB_SDK
            if (_sdkInitialized || _isInitializingSdk || !IsCurrentPlatformAllowed()) return;
            _isInitializingSdk = true;

            Debug.Log($"[SnackAds] Initializing Google Mobile Ads (mode={(useUnityTestMode ? "TEST_ADS" : "LIVE")}, " +
                      $"banner={ResolveUnitId(AdFormatType.Banner)}, " +
                      $"interstitial={ResolveUnitId(AdFormatType.Interstitial)}, " +
                      $"rewarded={ResolveUnitId(AdFormatType.Rewarded)}).");

            MobileAds.SetiOSAppPauseOnBackground(true);

            var reqConfig = new RequestConfiguration
            {
                MaxAdContentRating = ParseContentRating(_config.MaxAdContentRating),
                AgeRestrictedTreatment = _config.TagForChildDirectedTreatment
                    ? AgeRestrictedTreatment.Child
                    : (_config.TagForUnderAgeOfConsent
                        ? AgeRestrictedTreatment.Teen
                        : AgeRestrictedTreatment.Unspecified)
            };
            MobileAds.SetRequestConfiguration(reqConfig);

            MobileAds.Initialize(initStatus => EnqueueMainThread(() =>
            {
                _isInitializingSdk = false;
                _sdkInitialized = true;

                if (initStatus != null)
                {
                    var adapterMap = initStatus.getAdapterStatusMap();
                    if (adapterMap != null)
                    {
                        foreach (var kv in adapterMap)
                        {
                            AdapterStatus st = kv.Value;
                            Debug.Log($"[SnackAds] Mediation adapter {kv.Key} -> {st.InitializationState} ({st.Description}, {st.Latency}ms)");
                        }
                    }
                }

                PreloadAllFormats();
                RefreshSurfaceVisuals();
            }));
#endif
        }

        private void PreloadAllFormats()
        {
            LoadInterstitialAd();
            LoadRewardedAd();
            LoadRewardedInterstitialAd();
            LoadNativeOverlayAd();
            LoadAppOpenAd();
        }

        private void RefreshSurfaceVisuals()
        {
            if (_policy == null) return;
            SetSurface(_policy.CurrentSurface);
        }

        // --- 1. ADAPTIVE ANCHORED BANNER (WITH AUTOMATIC UNITY ADS FALLBACK) ---
        private void RefreshBannerForCurrentSurface(bool forceRecreate)
        {
            if (!IsCurrentPlatformAllowed()) return;

#if SNACK_ADMOB_SDK
            if (!_sdkInitialized)
            {
                if (_unityFallback != null && _unityFallback.IsInitialized)
                {
                    _unityFallback.ShowBanner();
                }
                return;
            }
            string unitId = ResolveUnitId(AdFormatType.Banner);
            if (string.IsNullOrEmpty(unitId))
            {
                _unityFallback?.ShowBanner();
                return;
            }

            if (forceRecreate)
            {
                DestroyBanner();
            }

            if (_bannerView == null || _bannerView.IsDestroyed)
            {
                _lastBannerLandscape = Screen.width > Screen.height;
                AdSize adaptiveSize = AdSize.GetCurrentOrientationAnchoredAdaptiveBannerAdSizeWithWidth(AdSize.FullWidth);
                _bannerView = new BannerView(unitId, adaptiveSize, AdPosition.Bottom);
                _bannerLoaded = false;

                _bannerView.OnBannerAdLoaded += () => EnqueueMainThread(() =>
                {
                    _bannerRetryAttempt = 0;
                    _bannerRetryPending = false;
                    _bannerLoaded = true;
                    string adapter = _bannerView?.GetResponseInfo()?.GetMediationAdapterClassName() ?? "admob";
                    Debug.Log($"[SnackAds] AdMob Banner loaded (adapter={adapter}).");

                    if (_policy != null && _policy.CanShowBannerOnSurface(_policy.CurrentSurface, DateTime.UtcNow.Ticks))
                    {
                        _unityFallback?.HideBanner();
                        _bannerView?.Show();
                        _bannerVisible = true;
                    }
                    else
                    {
                        _bannerView?.Hide();
                        _bannerVisible = false;
                    }
                });

                _bannerView.OnBannerAdLoadFailed += err => EnqueueMainThread(() =>
                {
                    _bannerLoaded = false;
                    _bannerVisible = false;
                    Debug.LogWarning($"[SnackAds] AdMob Banner failed (code={err?.GetCode()}, msg={err?.GetMessage()}); falling back to Unity Ads & scheduling retry.");
                    if (_policy != null && _policy.CanShowBannerOnSurface(_policy.CurrentSurface, DateTime.UtcNow.Ticks))
                    {
                        _unityFallback?.ShowBanner();
                        ScheduleBannerRetry();
                    }
                });

                _bannerView.LoadAd(new AdRequest());
            }
            else if (_bannerLoaded)
            {
                _unityFallback?.HideBanner();
                _bannerView.Show();
                _bannerVisible = true;
            }
            else
            {
                // AdMob banner previously failed or is still warming up — show Unity Ads fallback AND retry AdMob cleanly
                _unityFallback?.ShowBanner();
                if (!_bannerRetryPending)
                {
                    ScheduleBannerRetry();
                }
            }
#else
            _unityFallback?.ShowBanner();
#endif
        }

#if SNACK_ADMOB_SDK
        private void ScheduleBannerRetry()
        {
            if (_bannerRetryPending || !_sdkInitialized) return;
            _bannerRetryPending = true;
            _bannerRetryAttempt = Math.Min(_bannerRetryAttempt + 1, 5);
            float delaySeconds = Mathf.Min(60f, 5f * Mathf.Pow(2f, _bannerRetryAttempt - 1));
            StartCoroutine(RetryAfterDelay(delaySeconds, () =>
            {
                _bannerRetryPending = false;
                if (!_sdkInitialized || _policy == null) return;
                if (!_policy.CanShowBannerOnSurface(_policy.CurrentSurface, DateTime.UtcNow.Ticks)) return;
                if (_bannerLoaded) return;

                if (_bannerView != null && !_bannerView.IsDestroyed)
                {
                    Debug.Log($"[SnackAds] Retrying AdMob Banner load (attempt #{_bannerRetryAttempt})...");
                    _bannerView.LoadAd(new AdRequest());
                }
                else
                {
                    RefreshBannerForCurrentSurface(forceRecreate: true);
                }
            }));
        }
#endif

        private void HideBanner()
        {
#if SNACK_ADMOB_SDK
            if (_bannerView != null && _bannerVisible)
            {
                _bannerView.Hide();
            }
#endif
            _unityFallback?.HideBanner();
            _bannerVisible = false;
        }

        private void DestroyBanner()
        {
#if SNACK_ADMOB_SDK
            if (_bannerView != null)
            {
                _bannerView.Destroy();
                _bannerView = null;
            }
            _bannerLoaded = false;
#endif
            _bannerVisible = false;
        }

        // --- 2. INTERSTITIAL ---
        private bool IsInterstitialReadyInternal()
        {
#if SNACK_ADMOB_SDK
            return _interstitialAd != null && _interstitialAd.CanShowAd();
#else
            return false;
#endif
        }

        private void LoadInterstitialAd()
        {
#if SNACK_ADMOB_SDK
            if (!_sdkInitialized || !IsCurrentPlatformAllowed()) return;
            string unitId = ResolveUnitId(AdFormatType.Interstitial);
            if (string.IsNullOrEmpty(unitId)) return;

            DestroyInterstitial();
            InterstitialAd.Load(unitId, new AdRequest(), (InterstitialAd ad, LoadAdError error) => EnqueueMainThread(() =>
            {
                if (error != null || ad == null)
                {
                    Debug.LogWarning($"[SnackAds] AdMob Interstitial load failed (code={error?.GetCode()}, msg={error?.GetMessage()}).");
                    ScheduleRetry(ref _interstitialRetryAttempt, LoadInterstitialAd);
                    return;
                }
                _interstitialRetryAttempt = 0;
                _interstitialAd = ad;
                Debug.Log($"[SnackAds] AdMob Interstitial loaded (adapter={ad.GetResponseInfo()?.GetMediationAdapterClassName() ?? "admob"}).");
            }));
#endif
        }

        private void ShowInterstitialInternal(Action onContinue)
        {
            bool adMobReady = IsInterstitialReadyInternal();
            bool unityReady = _unityFallback != null && _unityFallback.IsInterstitialReady;
            AdNetworkProvider provider = _policy.SelectNetworkProvider(adMobReady, unityReady);

            if (provider == AdNetworkProvider.UnityAdsFallback)
            {
                ShowUnityFallbackInterstitial(onContinue);
                return;
            }

#if SNACK_ADMOB_SDK
            if (provider != AdNetworkProvider.AdMob || _interstitialAd == null || !_interstitialAd.CanShowAd())
            {
                LoadInterstitialAd();
                _unityFallback?.LoadInterstitial();
                onContinue?.Invoke();
                return;
            }

            InterstitialAd adToShow = _interstitialAd;
            _interstitialAd = null;
            bool finished = false;

            SetAudioDuckForAd(true);
            _policy.SetFullScreenAdShowing(true, DateTime.UtcNow.Ticks);

            void Complete(bool wasShown)
            {
                if (finished) return;
                finished = true;
                SetAudioDuckForAd(false);
                long now = DateTime.UtcNow.Ticks;
                _policy.SetFullScreenAdShowing(false, now);
                if (wasShown)
                {
                    _policy.RecordInterstitialShown(now);
                    AnalyticsManager.Instance?.TrackAdImpression("interstitial", "admob");
                }
                adToShow?.Destroy();
                LoadInterstitialAd();
                onContinue?.Invoke();
            }

            adToShow.OnAdFullScreenContentClosed += () => EnqueueMainThread(() => Complete(true));
            adToShow.OnAdFullScreenContentFailed += err => EnqueueMainThread(() =>
            {
                Debug.LogWarning($"[AdMobManager] Interstitial show failed ({err}); checking Unity Ads fallback.");
                if (!finished && _unityFallback != null && _unityFallback.IsInterstitialReady)
                {
                    finished = true;
                    SetAudioDuckForAd(false);
                    _policy.SetFullScreenAdShowing(false, DateTime.UtcNow.Ticks);
                    adToShow?.Destroy();
                    LoadInterstitialAd();
                    ShowUnityFallbackInterstitial(onContinue);
                    return;
                }
                Complete(false);
            });

            adToShow.Show();
#else
            onContinue?.Invoke();
#endif
        }

        private void ShowUnityFallbackInterstitial(Action onContinue)
        {
            if (_unityFallback == null || !_unityFallback.IsInterstitialReady)
            {
                _unityFallback?.LoadInterstitial();
                onContinue?.Invoke();
                return;
            }

            SetAudioDuckForAd(true);
            _policy.SetFullScreenAdShowing(true, DateTime.UtcNow.Ticks);

            bool started = _unityFallback.TryShowInterstitial(wasShown =>
            {
                SetAudioDuckForAd(false);
                long now = DateTime.UtcNow.Ticks;
                _policy.SetFullScreenAdShowing(false, now);
                if (wasShown)
                {
                    _policy.RecordInterstitialShown(now);
                    AnalyticsManager.Instance?.TrackAdImpression("interstitial", "unity_ads_fallback");
                }
                LoadInterstitialAd();
                onContinue?.Invoke();
            });

            if (!started)
            {
                SetAudioDuckForAd(false);
                _policy.SetFullScreenAdShowing(false, DateTime.UtcNow.Ticks);
                LoadInterstitialAd();
                onContinue?.Invoke();
            }
        }

        private void DestroyInterstitial()
        {
#if SNACK_ADMOB_SDK
            if (_interstitialAd != null)
            {
                _interstitialAd.Destroy();
                _interstitialAd = null;
            }
#endif
        }

        // --- 3. REWARDED INTERSTITIAL (WITH MANDATORY OPT-OUT INTRO MODAL) ---
        private bool IsRewardedInterstitialReadyInternal()
        {
#if SNACK_ADMOB_SDK
            return _rewardedInterstitialAd != null && _rewardedInterstitialAd.CanShowAd();
#else
            return false;
#endif
        }

        private void LoadRewardedInterstitialAd()
        {
#if SNACK_ADMOB_SDK
            if (!_sdkInitialized || !IsCurrentPlatformAllowed()) return;
            string unitId = ResolveUnitId(AdFormatType.RewardedInterstitial);
            if (string.IsNullOrEmpty(unitId)) return;

            DestroyRewardedInterstitial();
            RewardedInterstitialAd.Load(unitId, new AdRequest(), (RewardedInterstitialAd ad, LoadAdError error) => EnqueueMainThread(() =>
            {
                if (error != null || ad == null)
                {
                    Debug.LogWarning($"[AdMobManager] Rewarded Interstitial load failed: {error}");
                    ScheduleRetry(ref _rewardedInterstitialRetryAttempt, LoadRewardedInterstitialAd);
                    return;
                }
                _rewardedInterstitialRetryAttempt = 0;
                _rewardedInterstitialAd = ad;
            }));
#endif
        }

        private void ShowRewardedInterstitialWithIntro(Action onContinue)
        {
#if SNACK_ADMOB_SDK
            if (_rewardedInterstitialAd == null || !_rewardedInterstitialAd.CanShowAd() || _introModal == null)
            {
                LoadRewardedInterstitialAd();
                onContinue?.Invoke();
                return;
            }

            _introModal.Show(
                _config.RewardedInterstitialCountdownSeconds,
                onAccept: () => ShowRewardedInterstitialAdNow(onContinue),
                onDecline: () => onContinue?.Invoke());
#else
            onContinue?.Invoke();
#endif
        }

        private void ShowRewardedInterstitialAdNow(Action onContinue)
        {
#if SNACK_ADMOB_SDK
            if (_rewardedInterstitialAd == null || !_rewardedInterstitialAd.CanShowAd())
            {
                LoadRewardedInterstitialAd();
                onContinue?.Invoke();
                return;
            }

            RewardedInterstitialAd adToShow = _rewardedInterstitialAd;
            _rewardedInterstitialAd = null;
            bool earnedReward = false;
            bool finished = false;

            SetAudioDuckForAd(true);
            _policy.SetFullScreenAdShowing(true, DateTime.UtcNow.Ticks);

            void Complete()
            {
                if (finished) return;
                finished = true;
                SetAudioDuckForAd(false);
                long now = DateTime.UtcNow.Ticks;
                _policy.SetFullScreenAdShowing(false, now);
                adToShow?.Destroy();
                LoadRewardedInterstitialAd();

                if (earnedReward)
                {
                    _policy.GrantRewardedInterstitialAdFreeMatch(now);
                    PersistAdFreeState();
                    OnAdFreeStateChanged?.Invoke();
                    UIManager.Instance?.ShowToast("Your next match will be Ad-Free!");
                }

                onContinue?.Invoke();
            }

            adToShow.OnAdFullScreenContentClosed += () => EnqueueMainThread(Complete);
            adToShow.OnAdFullScreenContentFailed += err => EnqueueMainThread(() =>
            {
                Debug.LogWarning($"[AdMobManager] Rewarded Interstitial show failed: {err}");
                Complete();
            });

            adToShow.Show(_ =>
            {
                earnedReward = true;
            });
#else
            onContinue?.Invoke();
#endif
        }

        private void DestroyRewardedInterstitial()
        {
#if SNACK_ADMOB_SDK
            if (_rewardedInterstitialAd != null)
            {
                _rewardedInterstitialAd.Destroy();
                _rewardedInterstitialAd = null;
            }
#endif
        }

        // --- 4. REWARDED VIDEO ---
        private void LoadRewardedAd()
        {
#if SNACK_ADMOB_SDK
            if (!_sdkInitialized || !IsCurrentPlatformAllowed()) return;
            string unitId = ResolveUnitId(AdFormatType.Rewarded);
            if (string.IsNullOrEmpty(unitId)) return;

            DestroyRewarded();
            RewardedAd.Load(unitId, new AdRequest(), (RewardedAd ad, LoadAdError error) => EnqueueMainThread(() =>
            {
                if (error != null || ad == null)
                {
                    Debug.LogWarning($"[SnackAds] AdMob Rewarded load failed (code={error?.GetCode()}, msg={error?.GetMessage()}).");
                    ScheduleRetry(ref _rewardedRetryAttempt, LoadRewardedAd);
                    return;
                }
                _rewardedRetryAttempt = 0;
                _rewardedAd = ad;
                Debug.Log($"[SnackAds] AdMob Rewarded loaded (adapter={ad.GetResponseInfo()?.GetMediationAdapterClassName() ?? "admob"}).");
            }));
#endif
        }

        private void DestroyRewarded()
        {
#if SNACK_ADMOB_SDK
            if (_rewardedAd != null)
            {
                _rewardedAd.Destroy();
                _rewardedAd = null;
            }
#endif
        }

        // --- 5. NATIVE ADVANCED OVERLAY (WINNER SCREEN ONLY — NEVER OVERLAPS BANNER) ---
        private void LoadNativeOverlayAd()
        {
#if SNACK_ADMOB_SDK
            if (!_sdkInitialized || !IsCurrentPlatformAllowed()) return;
            string unitId = ResolveUnitId(AdFormatType.NativeAdvanced);
            if (string.IsNullOrEmpty(unitId)) return;

            DestroyNativeOverlay();
            var options = new NativeAdOptions
            {
                AdChoicesPlacement = AdChoicesPlacement.TopRightCorner,
                MediaAspectRatio = MediaAspectRatio.Landscape
            };

            NativeOverlayAd.Load(unitId, new AdRequest(), options, (NativeOverlayAd ad, LoadAdError error) => EnqueueMainThread(() =>
            {
                if (error != null || ad == null)
                {
                    Debug.LogWarning($"[AdMobManager] Native Overlay load failed: {error}");
                    ScheduleRetry(ref _nativeRetryAttempt, LoadNativeOverlayAd);
                    return;
                }
                _nativeRetryAttempt = 0;
                _nativeOverlayAd = ad;
                _nativeLoaded = true;
                _nativeRendered = false;

                if (_policy != null && _policy.CanShowNativeOverlayOnSurface(_policy.CurrentSurface, DateTime.UtcNow.Ticks))
                {
                    ShowNativeOverlayOnWinnerScreen();
                }
            }));
#endif
        }

        private void ShowNativeOverlayOnWinnerScreen()
        {
#if SNACK_ADMOB_SDK
            if (!_sdkInitialized || !IsCurrentPlatformAllowed()) return;
            if (_nativeOverlayAd == null || !_nativeLoaded)
            {
                LoadNativeOverlayAd();
                return;
            }

            if (!_nativeRendered)
            {
                var style = new NativeTemplateStyle
                {
                    TemplateId = NativeTemplateId.Small,
                    MainBackgroundColor = SnackPalette.CreamLight,
                    PrimaryText = new NativeTemplateTextStyle
                    {
                        TextColor = SnackPalette.InkBrown,
                        BackgroundColor = SnackPalette.CreamLight,
                        FontSize = 14,
                        Style = NativeTemplateFontStyle.Bold
                    },
                    SecondaryText = new NativeTemplateTextStyle
                    {
                        TextColor = SnackPalette.InkBrownMuted,
                        BackgroundColor = SnackPalette.CreamLight,
                        FontSize = 12,
                        Style = NativeTemplateFontStyle.Normal
                    },
                    TertiaryText = new NativeTemplateTextStyle
                    {
                        TextColor = SnackPalette.InkBrownMuted,
                        BackgroundColor = SnackPalette.CreamLight,
                        FontSize = 11,
                        Style = NativeTemplateFontStyle.Normal
                    },
                    CallToActionText = new NativeTemplateTextStyle
                    {
                        TextColor = Color.white,
                        BackgroundColor = SnackPalette.BrightGreen,
                        FontSize = 14,
                        Style = NativeTemplateFontStyle.Bold
                    }
                };
                _nativeOverlayAd.RenderTemplate(style, AdPosition.Bottom);
                _nativeRendered = true;
            }

            _nativeOverlayAd.Show();
#endif
        }

        private void HideNativeOverlay()
        {
#if SNACK_ADMOB_SDK
            if (_nativeOverlayAd != null && _nativeRendered)
            {
                _nativeOverlayAd.Hide();
            }
#endif
        }

        private void DestroyNativeOverlay()
        {
#if SNACK_ADMOB_SDK
            if (_nativeOverlayAd != null)
            {
                _nativeOverlayAd.Destroy();
                _nativeOverlayAd = null;
            }
            _nativeLoaded = false;
            _nativeRendered = false;
#endif
        }

        // --- 6. APP OPEN AD (BACKGROUND RESUME AFTER >= 4 HOURS, SKIPPED ON FIRST LAUNCH) ---
        private void LoadAppOpenAd()
        {
#if SNACK_ADMOB_SDK
            if (!_sdkInitialized || !IsCurrentPlatformAllowed()) return;
            string unitId = ResolveUnitId(AdFormatType.AppOpen);
            if (string.IsNullOrEmpty(unitId)) return;

            DestroyAppOpen();
            AppOpenAd.Load(unitId, new AdRequest(), (AppOpenAd ad, LoadAdError error) => EnqueueMainThread(() =>
            {
                if (error != null || ad == null)
                {
                    Debug.LogWarning($"[AdMobManager] App Open load failed: {error}");
                    ScheduleRetry(ref _appOpenRetryAttempt, LoadAppOpenAd);
                    return;
                }
                _appOpenRetryAttempt = 0;
                _appOpenAd = ad;
                _appOpenLoadedUtcTicks = DateTime.UtcNow.Ticks;
            }));
#endif
        }

#if SNACK_ADMOB_SDK
        private void HandleAppStateChanged(AppState state)
        {
            EnqueueMainThread(() =>
            {
                if (_policy == null) return;
                long now = DateTime.UtcNow.Ticks;

                if (state == AppState.Background)
                {
                    _policy.RecordAppBackgrounded(now);
                    return;
                }

                if (state == AppState.Foreground)
                {
                    if (_config == null || !_config.AppOpenEnabled)
                    {
                        return;
                    }

                    bool ready = _appOpenAd != null && _appOpenAd.CanShowAd();
                    if (_policy.CanShowAppOpenOnForeground(now, ready, _appOpenLoadedUtcTicks))
                    {
                        ShowAppOpenInternal();
                    }
                    else if (!ready || (now - _appOpenLoadedUtcTicks) >= TimeSpan.FromHours(4).Ticks)
                    {
                        LoadAppOpenAd();
                    }
                }
            });
        }

        private void ShowAppOpenInternal()
        {
            if (_appOpenAd == null || !_appOpenAd.CanShowAd())
            {
                LoadAppOpenAd();
                return;
            }

            AppOpenAd adToShow = _appOpenAd;
            _appOpenAd = null;
            _appOpenLoadedUtcTicks = 0;
            bool finished = false;

            HideAllOverlaysImmediate();
            SetAudioDuckForAd(true);
            _policy.SetFullScreenAdShowing(true, DateTime.UtcNow.Ticks);

            void Complete(bool wasShown)
            {
                if (finished) return;
                finished = true;
                SetAudioDuckForAd(false);
                long now = DateTime.UtcNow.Ticks;
                _policy.SetFullScreenAdShowing(false, now);
                if (wasShown)
                {
                    _policy.RecordAppOpenShown(now);
                }
                adToShow?.Destroy();
                LoadAppOpenAd();
                RefreshSurfaceVisuals();
            }

            adToShow.OnAdFullScreenContentClosed += () => EnqueueMainThread(() => Complete(true));
            adToShow.OnAdFullScreenContentFailed += err => EnqueueMainThread(() =>
            {
                Debug.LogWarning($"[AdMobManager] App Open show failed: {err}");
                Complete(false);
            });

            adToShow.Show();
        }
#endif

        private void DestroyAppOpen()
        {
#if SNACK_ADMOB_SDK
            if (_appOpenAd != null)
            {
                _appOpenAd.Destroy();
                _appOpenAd = null;
            }
            _appOpenLoadedUtcTicks = 0;
#endif
        }

        private void ScheduleRetry(ref int attemptCounter, Action retryAction)
        {
            attemptCounter = Math.Min(attemptCounter + 1, 6);
            float delaySeconds = Mathf.Min(60f, Mathf.Pow(2f, attemptCounter));
            StartCoroutine(RetryAfterDelay(delaySeconds, retryAction));
        }

        private IEnumerator RetryAfterDelay(float seconds, Action retryAction)
        {
            yield return new WaitForSecondsRealtime(seconds);
            retryAction?.Invoke();
        }

        private static void SetAudioDuckForAd(bool duck)
        {
            AudioManager.Instance?.SetPauseDucking(duck);
        }

        private void EnqueueMainThread(Action action)
        {
            if (action != null)
            {
                _mainThreadActions.Enqueue(action);
            }
        }

#if SNACK_ADMOB_SDK
        private static MaxAdContentRating ParseContentRating(string rating)
        {
            if (string.IsNullOrWhiteSpace(rating)) return MaxAdContentRating.T;
            return rating.Trim().ToUpperInvariant() switch
            {
                "G" => MaxAdContentRating.G,
                "PG" => MaxAdContentRating.PG,
                "MA" => MaxAdContentRating.MA,
                _ => MaxAdContentRating.T
            };
        }
#endif
    }
}
