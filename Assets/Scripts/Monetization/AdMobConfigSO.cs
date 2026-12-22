using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SnackAndLadder.Monetization
{
    public enum AdFormatType
    {
        Banner,
        Interstitial,
        RewardedInterstitial,
        Rewarded,
        NativeAdvanced,
        AppOpen
    }

    public enum AdPlatformTarget
    {
        Android,
        iOS,
        Unsupported
    }

    /// <summary>
    /// Pure serializable single source of truth for Google AdMob tokens, test-ID routing,
    /// audience rating, and policy-safe pacing caps.
    /// Zero hardcoded ad unit IDs should exist anywhere outside this configuration.
    /// </summary>
    [Serializable]
    public sealed class AdMobConfigData
    {
        // Canonical Android Production Tokens (Emperor Smart Solutions — The Snack & Ladder Multiplayer)
        public const string DefaultAndroidAppId = "ca-app-pub-9661048212416719~7555445285";
        public const string DefaultAndroidBannerUnitId = "ca-app-pub-9661048212416719/3420438352";
        public const string DefaultAndroidInterstitialUnitId = "ca-app-pub-9661048212416719/6565476447";
        public const string DefaultAndroidRewardedInterstitialUnitId = "ca-app-pub-9661048212416719/4350376646";
        public const string DefaultAndroidRewardedUnitId = "ca-app-pub-9661048212416719/4546138564";
        public const string DefaultAndroidNativeAdvancedUnitId = "ca-app-pub-9661048212416719/3775661577";
        public const string DefaultAndroidAppOpenUnitId = "ca-app-pub-9661048212416719/1668372982";

        // Unity Ads Android Fallback / Mediation Public Client Identifiers (NEVER store Stats API Key in client code!)
        // Primary direct fallback uses standard Unity Monetization V2 placements; secondary fallback retains BP_* placements.
        public const string DefaultUnityAdsAndroidGameId = "800543634";
        public const string DefaultUnityAdsAndroidBannerPlacement = "Banner_Android";
        public const string DefaultUnityAdsAndroidInterstitialPlacement = "Interstitial_Android";
        public const string DefaultUnityAdsAndroidRewardedPlacement = "Rewarded_Android";
        public const string DefaultUnityAdsAndroidSecondaryBannerPlacement = "BP_Banner_Android";
        public const string DefaultUnityAdsAndroidSecondaryInterstitialPlacement = "BP_Interstitial_Android";
        public const string DefaultUnityAdsAndroidSecondaryRewardedPlacement = "BP_Rewarded_Android";

        // Official Google AdMob Test Ad Unit IDs (automatically enforced in Unity Editor & Development Builds)
        public const string GoogleTestAndroidBannerUnitId = "ca-app-pub-3940256099942544/9214589741";
        public const string GoogleTestAndroidInterstitialUnitId = "ca-app-pub-3940256099942544/1033173712";
        public const string GoogleTestAndroidRewardedInterstitialUnitId = "ca-app-pub-3940256099942544/5354046379";
        public const string GoogleTestAndroidRewardedUnitId = "ca-app-pub-3940256099942544/5224354917";
        public const string GoogleTestAndroidNativeAdvancedUnitId = "ca-app-pub-3940256099942544/2247696110";
        public const string GoogleTestAndroidAppOpenUnitId = "ca-app-pub-3940256099942544/9257395921";

        public const string GoogleTestIosBannerUnitId = "ca-app-pub-3940256099942544/2435281174";
        public const string GoogleTestIosInterstitialUnitId = "ca-app-pub-3940256099942544/4411468910";
        public const string GoogleTestIosRewardedInterstitialUnitId = "ca-app-pub-3940256099942544/6978759866";
        public const string GoogleTestIosRewardedUnitId = "ca-app-pub-3940256099942544/1712485313";
        public const string GoogleTestIosNativeAdvancedUnitId = "ca-app-pub-3940256099942544/3986624511";
        public const string GoogleTestIosAppOpenUnitId = "ca-app-pub-3940256099942544/5575463023";

        private static readonly Regex AppIdPattern = new Regex(@"^ca-app-pub-\d{16}~\d{10}$", RegexOptions.Compiled);
        private static readonly Regex AdUnitIdPattern = new Regex(@"^ca-app-pub-\d{16}/\d{10}$", RegexOptions.Compiled);
        private static readonly Regex UnityGameIdPattern = new Regex(@"^\d{4,12}$", RegexOptions.Compiled);

        [Header("Master Switches")]
        public bool AdsEnabled = true;
        public bool AndroidEnabled = true;
        public bool IosEnabled = false;
        [Tooltip("Editor and Development Builds ALWAYS use Google Test IDs. Enable this only if you also want test ads in a release QA build.")]
        public bool ForceTestAds = false;

        [Header("Android Production AdMob IDs")]
        public string AndroidAppId = DefaultAndroidAppId;
        public string AndroidBannerUnitId = DefaultAndroidBannerUnitId;
        public string AndroidInterstitialUnitId = DefaultAndroidInterstitialUnitId;
        public string AndroidRewardedInterstitialUnitId = DefaultAndroidRewardedInterstitialUnitId;
        public string AndroidRewardedUnitId = DefaultAndroidRewardedUnitId;
        public string AndroidNativeAdvancedUnitId = DefaultAndroidNativeAdvancedUnitId;
        public string AndroidAppOpenUnitId = DefaultAndroidAppOpenUnitId;

        [Header("iOS Production AdMob IDs (Disabled until iOS AdMob app is created)")]
        public string IosAppId = string.Empty;
        public string IosBannerUnitId = string.Empty;
        public string IosInterstitialUnitId = string.Empty;
        public string IosRewardedInterstitialUnitId = string.Empty;
        public string IosRewardedUnitId = string.Empty;
        public string IosNativeAdvancedUnitId = string.Empty;
        public string IosAppOpenUnitId = string.Empty;

        [Header("Unity Ads Android Fallback & Mediation (Used automatically when AdMob fails to fill)")]
        public bool UnityAdsFallbackEnabled = true;
        public string UnityAdsAndroidGameId = DefaultUnityAdsAndroidGameId;
        public string UnityAdsAndroidBannerPlacementId = DefaultUnityAdsAndroidBannerPlacement;
        public string UnityAdsAndroidInterstitialPlacementId = DefaultUnityAdsAndroidInterstitialPlacement;
        public string UnityAdsAndroidRewardedPlacementId = DefaultUnityAdsAndroidRewardedPlacement;
        public string UnityAdsAndroidSecondaryBannerPlacementId = DefaultUnityAdsAndroidSecondaryBannerPlacement;
        public string UnityAdsAndroidSecondaryInterstitialPlacementId = DefaultUnityAdsAndroidSecondaryInterstitialPlacement;
        public string UnityAdsAndroidSecondaryRewardedPlacementId = DefaultUnityAdsAndroidSecondaryRewardedPlacement;

        [Header("Per-Format Switches (Streamlined Play-Session Timeline)")]
        public bool BannerEnabled = true;
        public bool InterstitialEnabled = true;
        public bool RewardedInterstitialEnabled = false;
        public bool RewardedEnabled = true;
        public bool NativeAdvancedEnabled = false;
        public bool AppOpenEnabled = false;

        [Header("Policy-Safe Balanced Pacing")]
        [Min(1)] public int InterstitialEveryNMatches = 1;
        [Min(30)] public int InterstitialCooldownSeconds = 120;
        public bool AllowInterstitialOnPlayAgain = true;
        [Min(1)] public int MaxInterstitialsPerSession = 8;
        [Min(0)] public int SuppressInterstitialAfterRewardedSeconds = 90;
        [Min(1)] public int RewardedInterstitialOfferEveryNMatches = 3;
        [Range(3, 10)] public int RewardedInterstitialCountdownSeconds = 5;
        [Min(5)] public int RewardedAdFreeMinutes = 30;
        [Min(60)] public int AppOpenBackgroundCooldownSeconds = 14400; // 4 hours
        public bool SkipAppOpenOnFirstLaunch = true;

        [Header("Audience & Privacy Compliance (General Audience 13+)")]
        public string MaxAdContentRating = "T";
        public bool TagForChildDirectedTreatment = false;
        public bool TagForUnderAgeOfConsent = false;
        public string PrivacyPolicyUrl = "https://emperorsmartsolutions.com/Snake/privacy.html";

        public static AdMobConfigData CreateProductionDefault() => new AdMobConfigData();

        public bool IsPlatformEnabled(AdPlatformTarget platform)
        {
            if (!AdsEnabled) return false;
            return platform switch
            {
                AdPlatformTarget.Android => AndroidEnabled,
                AdPlatformTarget.iOS => IosEnabled,
                _ => false
            };
        }

        public bool IsFormatEnabled(AdFormatType format)
        {
            if (!AdsEnabled) return false;
            return format switch
            {
                AdFormatType.Banner => BannerEnabled,
                AdFormatType.Interstitial => InterstitialEnabled,
                AdFormatType.RewardedInterstitial => RewardedInterstitialEnabled,
                AdFormatType.Rewarded => RewardedEnabled,
                AdFormatType.NativeAdvanced => NativeAdvancedEnabled,
                AdFormatType.AppOpen => AppOpenEnabled,
                _ => false
            };
        }

        /// <summary>
        /// Resolves the exact Ad Unit ID for the requested format and platform.
        /// Enforces Google official test IDs automatically in Editor or Development builds
        /// to protect the publisher account from invalid-traffic self-clicks.
        /// </summary>
        public string ResolveAdUnitId(AdFormatType format, AdPlatformTarget platform, bool isEditor, bool isDevelopmentBuild)
        {
            if (!IsFormatEnabled(format)) return string.Empty;

            bool useTestIds = isEditor || isDevelopmentBuild || ForceTestAds;
            if (useTestIds)
            {
                if (platform == AdPlatformTarget.iOS)
                {
                    return IosEnabled ? GetGoogleTestIosUnitId(format) : string.Empty;
                }
                // Editor defaults to Android test units when Android is enabled so Editor mock ads work smoothly.
                return AndroidEnabled ? GetGoogleTestAndroidUnitId(format) : string.Empty;
            }

            if (!IsPlatformEnabled(platform)) return string.Empty;

            if (platform == AdPlatformTarget.Android)
            {
                return format switch
                {
                    AdFormatType.Banner => TrimOrEmpty(AndroidBannerUnitId),
                    AdFormatType.Interstitial => TrimOrEmpty(AndroidInterstitialUnitId),
                    AdFormatType.RewardedInterstitial => TrimOrEmpty(AndroidRewardedInterstitialUnitId),
                    AdFormatType.Rewarded => TrimOrEmpty(AndroidRewardedUnitId),
                    AdFormatType.NativeAdvanced => TrimOrEmpty(AndroidNativeAdvancedUnitId),
                    AdFormatType.AppOpen => TrimOrEmpty(AndroidAppOpenUnitId),
                    _ => string.Empty
                };
            }

            if (platform == AdPlatformTarget.iOS)
            {
                return format switch
                {
                    AdFormatType.Banner => TrimOrEmpty(IosBannerUnitId),
                    AdFormatType.Interstitial => TrimOrEmpty(IosInterstitialUnitId),
                    AdFormatType.RewardedInterstitial => TrimOrEmpty(IosRewardedInterstitialUnitId),
                    AdFormatType.Rewarded => TrimOrEmpty(IosRewardedUnitId),
                    AdFormatType.NativeAdvanced => TrimOrEmpty(IosNativeAdvancedUnitId),
                    AdFormatType.AppOpen => TrimOrEmpty(IosAppOpenUnitId),
                    _ => string.Empty
                };
            }

            return string.Empty;
        }

        public static string GetGoogleTestAndroidUnitId(AdFormatType format) => format switch
        {
            AdFormatType.Banner => GoogleTestAndroidBannerUnitId,
            AdFormatType.Interstitial => GoogleTestAndroidInterstitialUnitId,
            AdFormatType.RewardedInterstitial => GoogleTestAndroidRewardedInterstitialUnitId,
            AdFormatType.Rewarded => GoogleTestAndroidRewardedUnitId,
            AdFormatType.NativeAdvanced => GoogleTestAndroidNativeAdvancedUnitId,
            AdFormatType.AppOpen => GoogleTestAndroidAppOpenUnitId,
            _ => string.Empty
        };

        public static string GetGoogleTestIosUnitId(AdFormatType format) => format switch
        {
            AdFormatType.Banner => GoogleTestIosBannerUnitId,
            AdFormatType.Interstitial => GoogleTestIosInterstitialUnitId,
            AdFormatType.RewardedInterstitial => GoogleTestIosRewardedInterstitialUnitId,
            AdFormatType.Rewarded => GoogleTestIosRewardedUnitId,
            AdFormatType.NativeAdvanced => GoogleTestIosNativeAdvancedUnitId,
            AdFormatType.AppOpen => GoogleTestIosAppOpenUnitId,
            _ => string.Empty
        };

        public static bool IsValidAppIdFormat(string id) => !string.IsNullOrWhiteSpace(id) && AppIdPattern.IsMatch(id.Trim());
        public static bool IsValidAdUnitIdFormat(string id) => !string.IsNullOrWhiteSpace(id) && AdUnitIdPattern.IsMatch(id.Trim());
        public static bool IsValidUnityGameIdFormat(string id) => !string.IsNullOrWhiteSpace(id) && UnityGameIdPattern.IsMatch(id.Trim());

        public string ResolveUnityFallbackPlacementId(AdFormatType format, AdPlatformTarget platform)
        {
            if (!AdsEnabled || !UnityAdsFallbackEnabled || !IsFormatEnabled(format)) return string.Empty;
            if (platform != AdPlatformTarget.Android || !AndroidEnabled) return string.Empty;

            return format switch
            {
                AdFormatType.Banner => TrimOrEmpty(UnityAdsAndroidBannerPlacementId),
                AdFormatType.Interstitial => TrimOrEmpty(UnityAdsAndroidInterstitialPlacementId),
                AdFormatType.Rewarded => TrimOrEmpty(UnityAdsAndroidRewardedPlacementId),
                _ => string.Empty
            };
        }

        public string ResolveUnitySecondaryPlacementId(AdFormatType format, AdPlatformTarget platform)
        {
            if (!AdsEnabled || !UnityAdsFallbackEnabled || !IsFormatEnabled(format)) return string.Empty;
            if (platform != AdPlatformTarget.Android || !AndroidEnabled) return string.Empty;

            return format switch
            {
                AdFormatType.Banner => TrimOrEmpty(UnityAdsAndroidSecondaryBannerPlacementId),
                AdFormatType.Interstitial => TrimOrEmpty(UnityAdsAndroidSecondaryInterstitialPlacementId),
                AdFormatType.Rewarded => TrimOrEmpty(UnityAdsAndroidSecondaryRewardedPlacementId),
                _ => string.Empty
            };
        }

        public bool ValidateUnityAdsFallbackConfig(out List<string> errors)
        {
            errors = new List<string>();
            if (!UnityAdsFallbackEnabled || !AndroidEnabled) return true;

            string gameId = TrimOrEmpty(UnityAdsAndroidGameId);
            if (!IsValidUnityGameIdFormat(gameId))
            {
                errors.Add($"Invalid Unity Ads Android Game ID format: '{gameId}'. Expected 4-12 digits.");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            ValidateUnityPlacement("Banner", UnityAdsAndroidBannerPlacementId, seen, errors);
            ValidateUnityPlacement("Interstitial", UnityAdsAndroidInterstitialPlacementId, seen, errors);
            ValidateUnityPlacement("Rewarded", UnityAdsAndroidRewardedPlacementId, seen, errors);

            return errors.Count == 0;
        }

        private static void ValidateUnityPlacement(string label, string rawPlacement, HashSet<string> seen, List<string> errors)
        {
            string placement = TrimOrEmpty(rawPlacement);
            if (string.IsNullOrEmpty(placement))
            {
                errors.Add($"Unity Ads Android {label} placement ID is empty.");
                return;
            }
            if (!seen.Add(placement))
            {
                errors.Add($"Duplicate Unity Ads placement ID detected on {label}: '{placement}'.");
            }
        }

        /// <summary>
        /// Validates all configured Android production tokens: format, publisher prefix match, and uniqueness across all 6 formats.
        /// </summary>
        public bool ValidateAndroidTokens(out List<string> errors)
        {
            errors = new List<string>();

            if (!AndroidEnabled)
            {
                return true;
            }

            string appId = TrimOrEmpty(AndroidAppId);
            if (!IsValidAppIdFormat(appId))
            {
                errors.Add($"Invalid Android AdMob App ID format: '{appId}'. Expected ca-app-pub-XXXXXXXXXXXXXXXX~XXXXXXXXXX.");
            }

            string publisherPrefix = appId.Contains("~") ? appId.Substring(0, appId.IndexOf('~')) : string.Empty;
            var seenUnits = new HashSet<string>(StringComparer.Ordinal);

            ValidateUnit("Banner", AndroidBannerUnitId, publisherPrefix, seenUnits, errors);
            ValidateUnit("Interstitial", AndroidInterstitialUnitId, publisherPrefix, seenUnits, errors);
            ValidateUnit("RewardedInterstitial", AndroidRewardedInterstitialUnitId, publisherPrefix, seenUnits, errors);
            ValidateUnit("Rewarded", AndroidRewardedUnitId, publisherPrefix, seenUnits, errors);
            ValidateUnit("NativeAdvanced", AndroidNativeAdvancedUnitId, publisherPrefix, seenUnits, errors);
            ValidateUnit("AppOpen", AndroidAppOpenUnitId, publisherPrefix, seenUnits, errors);

            return errors.Count == 0;
        }

        private static void ValidateUnit(
            string label,
            string rawUnitId,
            string publisherPrefix,
            HashSet<string> seenUnits,
            List<string> errors)
        {
            string unitId = TrimOrEmpty(rawUnitId);
            if (!IsValidAdUnitIdFormat(unitId))
            {
                errors.Add($"Invalid Android {label} Ad Unit ID format: '{unitId}'.");
                return;
            }
            if (!string.IsNullOrEmpty(publisherPrefix) && !unitId.StartsWith(publisherPrefix + "/", StringComparison.Ordinal))
            {
                errors.Add($"Android {label} Ad Unit ID '{unitId}' publisher does not match App ID publisher '{publisherPrefix}'.");
            }
            if (!seenUnits.Add(unitId))
            {
                errors.Add($"Duplicate Android Ad Unit ID detected on {label}: '{unitId}'.");
            }
        }

        private static string TrimOrEmpty(string value) => string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
    }

    [CreateAssetMenu(fileName = "DefaultAdMobConfig", menuName = "Snack & Ladder/AdMob Config")]
    public sealed class AdMobConfigSO : ScriptableObject
    {
        public AdMobConfigData Config = AdMobConfigData.CreateProductionDefault();

        public void PopulateProductionDefaults()
        {
            Config = AdMobConfigData.CreateProductionDefault();
        }
    }
}
