using System;
using UnityEngine;

namespace SnackAndLadder.Monetization
{
    /// <summary>
    /// Thin C# wrapper over native Android UI-thread SnackUnityAdsBridge.java
    /// (com.emperorsmartsolutions.snackandladder.ads.SnackUnityAdsBridge).
    /// All Unity Ads 4.22 initialize, consent, load, show, and Edge-to-Edge BannerView operations
    /// run strictly on Android's Main/UI Looper thread with automatic exponential backoff retries
    /// and primary Waterfall -> secondary placement failover.
    /// </summary>
    public sealed class UnityAdsFallbackController : MonoBehaviour
    {
        private const string BridgeClass = "com.emperorsmartsolutions.snackandladder.ads.SnackUnityAdsBridge";
        private const string UnityPlayerClass = "com.unity3d.player.UnityPlayer";

        private AdMobConfigData _config;
        private bool _isInitialized;
        private bool _isInitializing;
        private bool _interstitialLoaded;
        private bool _rewardedLoaded;
        private bool _bannerVisible;

        private Action<bool> _pendingInterstitialClosed;
        private Action<bool> _pendingRewardedCompleted;

        public bool IsInitialized
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return _isInitialized || QueryBridgeBool("isInitialized");
#else
                return _isInitialized;
#endif
            }
        }

        public bool IsInterstitialReady
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return _interstitialLoaded || QueryBridgeBool("isInterstitialReady");
#else
                return _isInitialized && _interstitialLoaded;
#endif
            }
        }

        public bool IsRewardedReady
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return _rewardedLoaded || QueryBridgeBool("isRewardedReady");
#else
                return _isInitialized && _rewardedLoaded;
#endif
            }
        }

        public bool IsBannerVisible => _bannerVisible;

        private void OnDestroy()
        {
            DestroyBanner();
        }

        /// <summary>
        /// Forwards Google UMP consent state to Unity Ads MetaData + UnityAds.setUserConsent
        /// on Android's UI thread (required for BOTH AdMob Mediation adapter and direct fallback).
        /// </summary>
        public void ApplyConsentMetaData(bool consented)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity == null) return;
                    bridge.CallStatic("applyConsent", activity, consented);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] Unity Ads consent bridge error: {ex.Message}");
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
                Debug.LogWarning($"[SnackAds] Invalid Unity Ads Game ID '{gameId}'; fallback disabled.");
                return;
            }

            string bannerPrimary = _config.ResolveUnityFallbackPlacementId(AdFormatType.Banner, AdPlatformTarget.Android);
            string bannerSecondary = _config.ResolveUnitySecondaryPlacementId(AdFormatType.Banner, AdPlatformTarget.Android);
            string interPrimary = _config.ResolveUnityFallbackPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android);
            string interSecondary = _config.ResolveUnitySecondaryPlacementId(AdFormatType.Interstitial, AdPlatformTarget.Android);
            string rewPrimary = _config.ResolveUnityFallbackPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android);
            string rewSecondary = _config.ResolveUnitySecondaryPlacementId(AdFormatType.Rewarded, AdPlatformTarget.Android);

#if UNITY_ANDROID && !UNITY_EDITOR
            _isInitializing = true;
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity == null)
                    {
                        _isInitializing = false;
                        return;
                    }

                    bridge.CallStatic(
                        "initialize",
                        activity,
                        gameObject.name,
                        gameId,
                        testMode,
                        bannerPrimary,
                        bannerSecondary,
                        interPrimary,
                        interSecondary,
                        rewPrimary,
                        rewSecondary);
                }
            }
            catch (Exception ex)
            {
                _isInitializing = false;
                Debug.LogWarning($"[SnackAds] SnackUnityAdsBridge.initialize unavailable: {ex.Message}");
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
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("loadInterstitial");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] Unity fallback LoadInterstitial error: {ex.Message}");
            }
#endif
        }

        public void LoadRewarded()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("loadRewarded");
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] Unity fallback LoadRewarded error: {ex.Message}");
            }
#endif
        }

        public bool TryShowInterstitial(Action<bool> onClosed)
        {
            if (!IsInterstitialReady || _config == null) return false;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity == null) return false;
                    _pendingInterstitialClosed = onClosed;
                    bool started = bridge.CallStatic<bool>("showInterstitial", activity);
                    if (started)
                    {
                        _interstitialLoaded = false;
                        return true;
                    }
                    _pendingInterstitialClosed = null;
                    return false;
                }
            }
            catch (Exception ex)
            {
                _pendingInterstitialClosed = null;
                Debug.LogWarning($"[SnackAds] Unity fallback TryShowInterstitial error: {ex.Message}");
                return false;
            }
#else
            return false;
#endif
        }

        public bool TryShowRewarded(Action<bool> onCompleted)
        {
            if (!IsRewardedReady || _config == null) return false;

#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity == null) return false;
                    _pendingRewardedCompleted = onCompleted;
                    bool started = bridge.CallStatic<bool>("showRewarded", activity);
                    if (started)
                    {
                        _rewardedLoaded = false;
                        return true;
                    }
                    _pendingRewardedCompleted = null;
                    return false;
                }
            }
            catch (Exception ex)
            {
                _pendingRewardedCompleted = null;
                Debug.LogWarning($"[SnackAds] Unity fallback TryShowRewarded error: {ex.Message}");
                return false;
            }
#else
            return false;
#endif
        }

        public void ShowBanner()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    if (activity == null) return;
                    bridge.CallStatic("showBanner", activity);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] Unity fallback ShowBanner error: {ex.Message}");
            }
#endif
        }

        public void HideBanner()
        {
            _bannerVisible = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("hideBanner", activity);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] Unity fallback HideBanner error: {ex.Message}");
            }
#endif
        }

        public void DestroyBanner()
        {
            _bannerVisible = false;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var activity = GetCurrentActivity())
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("destroyBanner", activity);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SnackAds] Unity fallback DestroyBanner error: {ex.Message}");
            }
#endif
        }

        // ==================== UNITY SENDMESSAGE CALLBACKS FROM SnackUnityAdsBridge.java ====================

        [Serializable]
        private struct InitPayload { public bool ok; public string error; }

        [Serializable]
        private struct ReadyPayload { public bool ready; public string placement; }

        [Serializable]
        private struct ClosedPayload { public bool shown; public string placement; }

        [Serializable]
        private struct RewardPayload { public bool earned; public string placement; }

        [Serializable]
        private struct BannerPayload { public bool visible; public string placement; }

        private void OnUnityFallbackInitResult(string json)
        {
            _isInitializing = false;
            InitPayload payload = ParsePayload<InitPayload>(json);
            _isInitialized = payload.ok;
            if (!payload.ok)
            {
                Debug.LogWarning($"[SnackAds] Unity Ads fallback init failed: {payload.error}");
            }
            else
            {
                Debug.Log("[SnackAds] Unity Ads fallback bridge ready.");
            }
        }

        private void OnUnityInterstitialState(string json)
        {
            ReadyPayload payload = ParsePayload<ReadyPayload>(json);
            _interstitialLoaded = payload.ready;
        }

        private void OnUnityInterstitialClosed(string json)
        {
            ClosedPayload payload = ParsePayload<ClosedPayload>(json);
            _interstitialLoaded = false;
            Action<bool> cb = _pendingInterstitialClosed;
            _pendingInterstitialClosed = null;
            cb?.Invoke(payload.shown);
        }

        private void OnUnityRewardedState(string json)
        {
            ReadyPayload payload = ParsePayload<ReadyPayload>(json);
            _rewardedLoaded = payload.ready;
        }

        private void OnUnityRewardedResult(string json)
        {
            RewardPayload payload = ParsePayload<RewardPayload>(json);
            _rewardedLoaded = false;
            Action<bool> cb = _pendingRewardedCompleted;
            _pendingRewardedCompleted = null;
            cb?.Invoke(payload.earned);
        }

        private void OnUnityBannerState(string json)
        {
            BannerPayload payload = ParsePayload<BannerPayload>(json);
            _bannerVisible = payload.visible;
        }

        private static T ParsePayload<T>(string json) where T : struct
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
