using System;
using System.Collections;
using System.Collections.Concurrent;
using UnityEngine;

namespace SnackAndLadder.Monetization
{
    /// <summary>
    /// Native Android Unity Ads 4.x fallback bridge talking directly to the Unity Ads AAR
    /// bundled via EDM4U (com.unity3d.ads:unity-ads:4.22.0) with ZERO duplicate SDK conflicts.
    /// Activated ONLY when primary Google AdMob fails to load/show, while also forwarding
    /// Google UMP GDPR/privacy consent metadata to Unity Ads for both Mediation and Fallback.
    /// </summary>
    public sealed class UnityAdsFallbackController : MonoBehaviour
    {
        private readonly ConcurrentQueue<Action> _mainThreadActions = new ConcurrentQueue<Action>();

        private AdMobConfigData _config;
#pragma warning disable 0169, 0414, 0649
        private bool _isInitialized;
        private bool _isInitializing;
        private bool _interstitialLoaded;
        private bool _rewardedLoaded;
        private bool _bannerRequested;
        private bool _bannerVisible;

        private int _interstitialRetryAttempt;
        private int _rewardedRetryAttempt;
#pragma warning restore 0169, 0414, 0649

#if UNITY_ANDROID && !UNITY_EDITOR
        private const string UnityPlayerClass = "com.unity3d.player.UnityPlayer";
        private const string UnityAdsClass = "com.unity3d.ads.UnityAds";
        private const string UnityMetaDataClass = "com.unity3d.ads.metadata.MetaData";
        private const string UnityLoadOptionsClass = "com.unity3d.ads.UnityAdsLoadOptions";
        private const string UnityShowOptionsClass = "com.unity3d.ads.UnityAdsShowOptions";
        private const string UnityBannerViewClass = "com.unity3d.services.banners.BannerView";
        private const string UnityBannerSizeClass = "com.unity3d.services.banners.UnityBannerSize";

        private AndroidJavaObject _bannerView;
        private AndroidJavaObject _bannerContainer;
#endif

        public bool IsInitialized => _isInitialized;
        public bool IsInterstitialReady => _isInitialized && _interstitialLoaded;
        public bool IsRewardedReady => _isInitialized && _rewardedLoaded;
        public bool IsBannerVisible => _bannerVisible;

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
                    Debug.LogWarning($"[UnityAdsFallback] Main-thread dispatch warning: {ex.Message}");
                }
            }
        }

        private void OnDestroy()
        {
            HideBanner();
        }

        /// <summary>
        /// Forwards Google UMP consent state to Unity Ads MetaData (required for BOTH AdMob Mediation
        /// adapter and direct Unity Ads fallback).
        /// </summary>
        public void ApplyConsentMetaData(bool consented)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity == null) return;
                    using (var gdprMeta = new AndroidJavaObject(UnityMetaDataClass, activity))
                    {
                        if (gdprMeta.Call<bool>("set", "gdpr.consent", consented))
                        {
                            gdprMeta.Call("commit");
                        }
                    }
                    using (var privacyMeta = new AndroidJavaObject(UnityMetaDataClass, activity))
                    {
                        if (privacyMeta.Call<bool>("set", "privacy.consent", consented))
                        {
                            privacyMeta.Call("commit");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Could not apply Unity Ads consent metadata: {ex.Message}");
            }
#endif
        }

        public void Initialize(AdMobConfigData config, bool testMode)
        {
            _config = config;
            if (_config == null || !_config.AdsEnabled || !_config.UnityAdsFallbackEnabled || !_config.AndroidEnabled)
            {
                return;
            }

            if (_isInitialized || _isInitializing) return;

            string gameId = _config.UnityAdsAndroidGameId != null ? _config.UnityAdsAndroidGameId.Trim() : string.Empty;
            if (!AdMobConfigData.IsValidUnityGameIdFormat(gameId))
            {
                Debug.LogWarning($"[UnityAdsFallback] Invalid Unity Ads Game ID '{gameId}'; fallback disabled.");
                return;
            }

#if UNITY_ANDROID && !UNITY_EDITOR
            _isInitializing = true;
            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var unityAds = new AndroidJavaClass(UnityAdsClass))
                {
                    if (activity == null)
                    {
                        _isInitializing = false;
                        return;
                    }

                    bool alreadyInit = unityAds.CallStatic<bool>("isInitialized");
                    if (alreadyInit)
                    {
                        _isInitializing = false;
                        _isInitialized = true;
                        PreloadFallbackFormats();
                        return;
                    }

                    using (var appContext = activity.Call<AndroidJavaObject>("getApplicationContext"))
                    {
                        var initProxy = new UnityInitListenerProxy(
                            onComplete: () => EnqueueMainThread(() =>
                            {
                                _isInitializing = false;
                                _isInitialized = true;
                                PreloadFallbackFormats();
                                if (_bannerRequested)
                                {
                                    ShowBanner();
                                }
                            }),
                            onFailed: msg => EnqueueMainThread(() =>
                            {
                                _isInitializing = false;
                                Debug.LogWarning($"[UnityAdsFallback] Unity Ads init failed: {msg}");
                            }));

                        unityAds.CallStatic("initialize", appContext, gameId, testMode, initProxy);
                    }
                }
            }
            catch (Exception ex)
            {
                _isInitializing = false;
                Debug.LogWarning($"[UnityAdsFallback] Unity Ads native SDK unavailable: {ex.Message}");
            }
#endif
        }

        public void PreloadFallbackFormats()
        {
            LoadInterstitial();
            LoadRewarded();
        }

        public void LoadInterstitial()
        {
            if (!_isInitialized || _config == null) return;
            string placement = _config.ResolveUnityFallbackPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android);
            if (string.IsNullOrEmpty(placement)) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            _interstitialLoaded = false;
            try
            {
                using (var unityAds = new AndroidJavaClass(UnityAdsClass))
                using (var loadOpts = new AndroidJavaObject(UnityLoadOptionsClass))
                {
                    var loadProxy = new UnityLoadListenerProxy(
                        onLoaded: _ => EnqueueMainThread(() =>
                        {
                            _interstitialRetryAttempt = 0;
                            _interstitialLoaded = true;
                        }),
                        onFailed: msg => EnqueueMainThread(() =>
                        {
                            _interstitialLoaded = false;
                            Debug.LogWarning($"[UnityAdsFallback] Interstitial load failed ({placement}): {msg}");
                            ScheduleRetry(ref _interstitialRetryAttempt, LoadInterstitial);
                        }));

                    unityAds.CallStatic("load", placement, loadOpts, loadProxy);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Interstitial load exception: {ex.Message}");
            }
#endif
        }

        public void LoadRewarded()
        {
            if (!_isInitialized || _config == null) return;
            string placement = _config.ResolveUnityFallbackPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android);
            if (string.IsNullOrEmpty(placement)) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            _rewardedLoaded = false;
            try
            {
                using (var unityAds = new AndroidJavaClass(UnityAdsClass))
                using (var loadOpts = new AndroidJavaObject(UnityLoadOptionsClass))
                {
                    var loadProxy = new UnityLoadListenerProxy(
                        onLoaded: _ => EnqueueMainThread(() =>
                        {
                            _rewardedRetryAttempt = 0;
                            _rewardedLoaded = true;
                        }),
                        onFailed: msg => EnqueueMainThread(() =>
                        {
                            _rewardedLoaded = false;
                            Debug.LogWarning($"[UnityAdsFallback] Rewarded load failed ({placement}): {msg}");
                            ScheduleRetry(ref _rewardedRetryAttempt, LoadRewarded);
                        }));

                    unityAds.CallStatic("load", placement, loadOpts, loadProxy);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Rewarded load exception: {ex.Message}");
            }
#endif
        }

        public bool TryShowInterstitial(Action<bool> onClosed)
        {
            if (!IsInterstitialReady || _config == null) return false;
            string placement = _config.ResolveUnityFallbackPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android);
            if (string.IsNullOrEmpty(placement)) return false;

#if UNITY_ANDROID && !UNITY_EDITOR
            _interstitialLoaded = false;
            bool finished = false;

            void Finish(bool wasShown)
            {
                if (finished) return;
                finished = true;
                LoadInterstitial();
                onClosed?.Invoke(wasShown);
            }

            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var unityAds = new AndroidJavaClass(UnityAdsClass))
                using (var showOpts = new AndroidJavaObject(UnityShowOptionsClass))
                {
                    if (activity == null) return false;

                    var showProxy = new UnityShowListenerProxy(
                        onComplete: _ => EnqueueMainThread(() => Finish(true)),
                        onFailure: msg => EnqueueMainThread(() =>
                        {
                            Debug.LogWarning($"[UnityAdsFallback] Interstitial show failed ({placement}): {msg}");
                            Finish(false);
                        }));

                    unityAds.CallStatic("show", activity, placement, showOpts, showProxy);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Interstitial show exception: {ex.Message}");
                LoadInterstitial();
                return false;
            }
#else
            return false;
#endif
        }

        public bool TryShowRewarded(Action<bool> onCompleted)
        {
            if (!IsRewardedReady || _config == null) return false;
            string placement = _config.ResolveUnityFallbackPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android);
            if (string.IsNullOrEmpty(placement)) return false;

#if UNITY_ANDROID && !UNITY_EDITOR
            _rewardedLoaded = false;
            bool finished = false;

            void Finish(bool earnedReward)
            {
                if (finished) return;
                finished = true;
                LoadRewarded();
                onCompleted?.Invoke(earnedReward);
            }

            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var unityAds = new AndroidJavaClass(UnityAdsClass))
                using (var showOpts = new AndroidJavaObject(UnityShowOptionsClass))
                {
                    if (activity == null) return false;

                    var showProxy = new UnityShowListenerProxy(
                        onComplete: completed => EnqueueMainThread(() => Finish(completed)),
                        onFailure: msg => EnqueueMainThread(() =>
                        {
                            Debug.LogWarning($"[UnityAdsFallback] Rewarded show failed ({placement}): {msg}");
                            Finish(false);
                        }));

                    unityAds.CallStatic("show", activity, placement, showOpts, showProxy);
                    return true;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Rewarded show exception: {ex.Message}");
                LoadRewarded();
                return false;
            }
#else
            return false;
#endif
        }

        public void ShowBanner()
        {
            _bannerRequested = true;
            if (!_isInitialized || _config == null) return;
            string placement = _config.ResolveUnityFallbackPlacementId(AdFormatType.Banner, AdPlatformTarget.Android);
            if (string.IsNullOrEmpty(placement)) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity == null) return;
                    activity.Call("runOnUiThread", new AndroidJavaRunnable(() => ShowBannerOnAndroidUiThread(placement)));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Banner show error: {ex.Message}");
            }
#endif
        }

        public void HideBanner()
        {
            _bannerRequested = false;
            _bannerVisible = false;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity == null) return;
                    activity.Call("runOnUiThread", new AndroidJavaRunnable(DestroyBannerOnAndroidUiThread));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Banner hide error: {ex.Message}");
            }
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        private void ShowBannerOnAndroidUiThread(string placement)
        {
            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity == null) return;

                    if (_bannerView != null)
                    {
                        if (_bannerContainer != null)
                        {
                            _bannerContainer.Call("setVisibility", 0); // View.VISIBLE
                        }
                        _bannerVisible = true;
                        return;
                    }

                    using (var bannerSize = new AndroidJavaObject(UnityBannerSizeClass, 320, 50))
                    {
                        _bannerView = new AndroidJavaObject(UnityBannerViewClass, activity, placement, bannerSize);
                    }

                    var bannerListener = new UnityBannerListenerProxy(
                        onLoaded: () => EnqueueMainThread(() =>
                        {
                            if (!_bannerRequested)
                            {
                                HideBanner();
                                return;
                            }
                            _bannerVisible = true;
                            AttachBannerViewToWindow();
                        }),
                        onFailed: msg => EnqueueMainThread(() =>
                        {
                            _bannerVisible = false;
                            Debug.LogWarning($"[UnityAdsFallback] Banner load failed ({placement}): {msg}");
                        }));

                    _bannerView.Call("setListener", bannerListener);
                    _bannerView.Call("load");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Banner UI-thread creation error: {ex.Message}");
            }
        }

        private void AttachBannerViewToWindow()
        {
            try
            {
                using (var unityPlayer = new AndroidJavaClass(UnityPlayerClass))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity == null) return;
                    activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                    {
                        if (_bannerView == null || !_bannerRequested) return;
                        try
                        {
                            using (var up = new AndroidJavaClass(UnityPlayerClass))
                            using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                            {
                                if (act == null) return;
                                if (_bannerContainer == null)
                                {
                                    _bannerContainer = new AndroidJavaObject("android.widget.FrameLayout", act);
                                    using (var layoutParams = new AndroidJavaObject(
                                        "android.widget.FrameLayout$LayoutParams",
                                        -2, // WRAP_CONTENT
                                        -2, // WRAP_CONTENT
                                        81)) // Gravity.BOTTOM | Gravity.CENTER_HORIZONTAL (0x50 | 0x01)
                                    {
                                        act.Call("addContentView", _bannerContainer, layoutParams);
                                    }
                                }
                                _bannerContainer.Call("removeAllViews");
                                _bannerContainer.Call("addView", _bannerView);
                                _bannerContainer.Call("setVisibility", 0); // View.VISIBLE
                            }
                        }
                        catch (Exception ex)
                        {
                            Debug.LogWarning($"[UnityAdsFallback] Banner attach error: {ex.Message}");
                        }
                    }));
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Banner window dispatch error: {ex.Message}");
            }
        }

        private void DestroyBannerOnAndroidUiThread()
        {
            try
            {
                if (_bannerContainer != null)
                {
                    _bannerContainer.Call("removeAllViews");
                    _bannerContainer.Call("setVisibility", 8); // View.GONE
                }
                if (_bannerView != null)
                {
                    _bannerView.Call("destroy");
                    _bannerView.Dispose();
                    _bannerView = null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[UnityAdsFallback] Banner destroy warning: {ex.Message}");
            }
        }

        private sealed class UnityInitListenerProxy : AndroidJavaProxy
        {
            private readonly Action _onComplete;
            private readonly Action<string> _onFailed;

            public UnityInitListenerProxy(Action onComplete, Action<string> onFailed)
                : base("com.unity3d.ads.IUnityAdsInitializationListener")
            {
                _onComplete = onComplete;
                _onFailed = onFailed;
            }

            public void onInitializationComplete() => _onComplete?.Invoke();

            public void onInitializationFailed(AndroidJavaObject error, string message)
            {
                string errName = error != null ? error.Call<string>("name") : "UNKNOWN";
                _onFailed?.Invoke($"{errName}: {message}");
            }
        }

        private sealed class UnityLoadListenerProxy : AndroidJavaProxy
        {
            private readonly Action<string> _onLoaded;
            private readonly Action<string> _onFailed;

            public UnityLoadListenerProxy(Action<string> onLoaded, Action<string> onFailed)
                : base("com.unity3d.ads.IUnityAdsLoadListener")
            {
                _onLoaded = onLoaded;
                _onFailed = onFailed;
            }

            public void onUnityAdsAdLoaded(string placementId) => _onLoaded?.Invoke(placementId);

            public void onUnityAdsFailedToLoad(string placementId, AndroidJavaObject error, string message)
            {
                string errName = error != null ? error.Call<string>("name") : "UNKNOWN";
                _onFailed?.Invoke($"{errName}: {message}");
            }
        }

        private sealed class UnityShowListenerProxy : AndroidJavaProxy
        {
            private readonly Action<bool> _onComplete;
            private readonly Action<string> _onFailure;

            public UnityShowListenerProxy(Action<bool> onComplete, Action<string> onFailure)
                : base("com.unity3d.ads.IUnityAdsShowListener")
            {
                _onComplete = onComplete;
                _onFailure = onFailure;
            }

            public void onUnityAdsShowStart(string placementId) { }
            public void onUnityAdsShowClick(string placementId) { }

            public void onUnityAdsShowComplete(string placementId, AndroidJavaObject state)
            {
                string stateName = state != null ? state.Call<string>("name") : string.Empty;
                bool completed = string.Equals(stateName, "COMPLETED", StringComparison.OrdinalIgnoreCase);
                _onComplete?.Invoke(completed);
            }

            public void onUnityAdsShowFailure(string placementId, AndroidJavaObject error, string message)
            {
                string errName = error != null ? error.Call<string>("name") : "UNKNOWN";
                _onFailure?.Invoke($"{errName}: {message}");
            }
        }

        private sealed class UnityBannerListenerProxy : AndroidJavaProxy
        {
            private readonly Action _onLoaded;
            private readonly Action<string> _onFailed;

            public UnityBannerListenerProxy(Action onLoaded, Action<string> onFailed)
                : base("com.unity3d.services.banners.BannerView$IListener")
            {
                _onLoaded = onLoaded;
                _onFailed = onFailed;
            }

            public void onBannerLoaded(AndroidJavaObject bannerAdView) => _onLoaded?.Invoke();
            public void onBannerShown(AndroidJavaObject bannerAdView) { }
            public void onBannerClick(AndroidJavaObject bannerAdView) { }
            public void onBannerLeftApplication(AndroidJavaObject bannerAdView) { }

            public void onBannerFailedToLoad(AndroidJavaObject bannerAdView, AndroidJavaObject errorInfo)
            {
                string msg = errorInfo != null ? errorInfo.Get<string>("errorMessage") : "Banner failed";
                _onFailed?.Invoke(msg);
            }
        }
#endif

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

        private void EnqueueMainThread(Action action)
        {
            if (action != null)
            {
                _mainThreadActions.Enqueue(action);
            }
        }
    }
}
