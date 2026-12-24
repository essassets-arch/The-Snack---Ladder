using System;
using UnityEngine;
using UnityEngine.Scripting;

namespace SnackAndLadder.Monetization
{
    /// <summary>
    /// Compatibility facade querying unified native SnackAdsBridge.java
    /// (com.emperorsmartsolutions.snackandladder.ads.SnackAdsBridge).
    /// All Unity Ads 4.22 consent, Waterfall/BP_* failover, banner, interstitial, and rewarded
    /// operations now run directly inside SnackAdsBridge on Android's UI thread.
    /// </summary>
    [Preserve]
    public sealed class UnityAdsFallbackController : MonoBehaviour
    {
        private const string BridgeClass = "com.emperorsmartsolutions.snackandladder.ads.SnackAdsBridge";

        public bool IsInitialized => QueryBool("isInitialized");
        public bool IsInterstitialReady => QueryBool("isInterstitialReady");
        public bool IsRewardedReady => QueryBool("isRewardedReady");
        public bool IsBannerVisible => QueryBool("isBannerVisible");

        public void ApplyConsentMetaData(bool consented) { }
        public void Initialize(AdMobConfigData config, bool testMode) { }
        public void PreloadFallbackFormats() { }
        public void LoadInterstitial() { }
        public void LoadRewarded() { }
        public bool TryShowInterstitial(Action<bool> onClosed) => false;
        public bool TryShowRewarded(Action<bool> onCompleted) => false;
        public void ShowBanner() { }
        public void HideBanner() { }

        private static bool QueryBool(string methodName)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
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
#else
            return false;
#endif
        }
    }
}
