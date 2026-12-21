using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SnackAndLadder.Analytics
{
    /// <summary>
    /// Platform bridge abstraction for Google Analytics (Firebase Analytics / GA4).
    /// Enables deterministic EditMode verification of consent gating, withdrawal reset, and PII stripping.
    /// </summary>
    public interface ISnackAnalyticsBridge
    {
        void SetConsent(bool analyticsGranted, bool adsGranted, bool adPersonalizationGranted);
        void ResetAnalyticsData();
        void LogEvent(string eventName, string paramsJson);
        void SetUserProperty(string propertyName, string value);
    }

    /// <summary>
    /// Lightweight Android JNI bridge forwarding to com.emperorsmartsolutions.snackandladder.analytics.SnackAnalyticsBridge.
    /// Safe no-op in Unity Editor and non-Android builds.
    /// </summary>
    public sealed class AndroidSnackAnalyticsBridge : ISnackAnalyticsBridge
    {
        private const string BridgeClass = "com.emperorsmartsolutions.snackandladder.analytics.SnackAnalyticsBridge";

        public void SetConsent(bool analyticsGranted, bool adsGranted, bool adPersonalizationGranted)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("setConsent", activity, analyticsGranted, adsGranted, adPersonalizationGranted);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SnackAnalytics] setConsent skipped: {e.Message}");
            }
#endif
        }

        public void ResetAnalyticsData()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("resetAnalyticsData", activity);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SnackAnalytics] resetAnalyticsData skipped: {e.Message}");
            }
#endif
        }

        public void LogEvent(string eventName, string paramsJson)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("logEvent", activity, eventName, paramsJson);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SnackAnalytics] logEvent failed ({eventName}): {e.Message}");
            }
#endif
        }

        public void SetUserProperty(string propertyName, string value)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var bridge = new AndroidJavaClass(BridgeClass))
                {
                    bridge.CallStatic("setUserProperty", activity, propertyName, value);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[SnackAnalytics] setUserProperty skipped: {e.Message}");
            }
#endif
        }
    }

    /// <summary>
    /// Consent-first, zero-PII Google Analytics (Firebase Analytics / GA4) service.
    /// Drops all events until analytics consent is granted, resets local GA4 storage on withdrawal,
    /// sanitizes event &amp; parameter identifiers, and strips any sensitive/PII keys.
    /// </summary>
    public sealed class FirebaseAnalyticsService
    {
        private const int MaxEventNameLen = 40;
        private const int MaxParamCount = 25;
        private const int MaxParamValueLen = 100;

        private static readonly HashSet<string> BlockedParamKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "email", "e_mail", "token", "id_token", "access_token", "password",
            "phone", "mobile", "name", "display_name", "player_name", "fcm_token", "fid", "user_id"
        };

        private static readonly Regex InvalidNameChars =
            new Regex(@"[^a-zA-Z0-9_]", RegexOptions.Compiled);

        private readonly bool _enabled;
        private readonly ISnackAnalyticsBridge _bridge;

        private bool _analyticsConsentGranted;
        private bool _adsConsentGranted;
        private bool _adPersonalizationGranted;
        private bool _appOpenLogged;

        public bool IsEnabled => _enabled;
        public bool AnalyticsConsentGranted => _analyticsConsentGranted;
        public bool AdsConsentGranted => _adsConsentGranted;
        public bool AdPersonalizationGranted => _adPersonalizationGranted;
        public bool HasLoggedAppOpen => _appOpenLogged;

        public FirebaseAnalyticsService(bool enabled = true, ISnackAnalyticsBridge bridge = null)
        {
            _enabled = enabled;
            _bridge = bridge ?? new AndroidSnackAnalyticsBridge();
        }

        public void ApplyConsent(
            bool analyticsGranted,
            bool adsGranted,
            bool adPersonalizationGranted,
            bool resetDataOnRevoke = false)
        {
            if (!_enabled) return;

            bool wasGranted = _analyticsConsentGranted;
            _analyticsConsentGranted = analyticsGranted;
            _adsConsentGranted = adsGranted;
            _adPersonalizationGranted = adPersonalizationGranted;

            _bridge.SetConsent(_analyticsConsentGranted, _adsConsentGranted, _adPersonalizationGranted);

            if (!analyticsGranted && (resetDataOnRevoke || wasGranted))
            {
                _appOpenLogged = false;
                _bridge.ResetAnalyticsData();
            }
        }

        public void ResetAnalyticsData()
        {
            if (!_enabled) return;
            _appOpenLogged = false;
            _bridge.ResetAnalyticsData();
        }

        public bool LogAppOpenOnce(string platformOverride = null)
        {
            if (!_enabled || !_analyticsConsentGranted || _appOpenLogged)
            {
                return false;
            }

            _appOpenLogged = true;
            string platform = !string.IsNullOrWhiteSpace(platformOverride)
                ? platformOverride.Trim()
                : GetDefaultPlatformLabel();
            LogEvent("app_open", new Dictionary<string, object> { ["platform"] = platform });
            return true;
        }

        public void LogScreenView(string screenName)
        {
            if (!_enabled || !_analyticsConsentGranted || string.IsNullOrWhiteSpace(screenName))
            {
                return;
            }

            string clean = SanitizeIdentifier(screenName, MaxParamValueLen);
            if (string.IsNullOrEmpty(clean)) return;

            LogEvent("screen_view", new Dictionary<string, object>
            {
                ["screen_name"] = clean,
                ["screen_class"] = "snack_and_ladder"
            });
        }

        public void LogEvent(string eventName, Dictionary<string, object> props = null)
        {
            if (!_enabled || !_analyticsConsentGranted) return;
            string safeName = SanitizeIdentifier(eventName, MaxEventNameLen);
            if (string.IsNullOrEmpty(safeName)) return;

            string json = BuildSanitizedParamsJson(props);
            _bridge.LogEvent(safeName, json);
        }

        public void SetUserProperty(string propertyName, string value)
        {
            if (!_enabled || !_analyticsConsentGranted) return;
            string safeKey = SanitizeIdentifier(propertyName, 24);
            if (string.IsNullOrEmpty(safeKey) || BlockedParamKeys.Contains(safeKey)) return;

            string safeVal = (value ?? string.Empty).Trim();
            if (safeVal.Length > 36) safeVal = safeVal.Substring(0, 36);
            _bridge.SetUserProperty(safeKey, safeVal);
        }

        public static string SanitizeIdentifier(string raw, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string cleaned = InvalidNameChars.Replace(raw.Trim().ToLowerInvariant(), "_");
            while (cleaned.Contains("__"))
            {
                cleaned = cleaned.Replace("__", "_");
            }
            cleaned = cleaned.Trim('_');
            if (string.IsNullOrEmpty(cleaned)) return string.Empty;
            if (!char.IsLetter(cleaned[0]))
            {
                cleaned = "ev_" + cleaned;
            }
            return cleaned.Length > maxLen ? cleaned.Substring(0, maxLen) : cleaned;
        }

        public static string BuildSanitizedParamsJson(Dictionary<string, object> props)
        {
            if (props == null || props.Count == 0) return "{}";
            var sb = new StringBuilder(128);
            sb.Append('{');
            int emitted = 0;

            foreach (var kv in props)
            {
                if (emitted >= MaxParamCount) break;
                string key = SanitizeIdentifier(kv.Key, MaxEventNameLen);
                if (string.IsNullOrEmpty(key) || BlockedParamKeys.Contains(key) || kv.Value == null)
                {
                    continue;
                }

                if (emitted > 0) sb.Append(',');
                sb.Append('"').Append(EscapeJson(key)).Append("\":");

                if (kv.Value is bool b)
                    sb.Append(b ? "true" : "false");
                else if (kv.Value is int i)
                    sb.Append(i.ToString(CultureInfo.InvariantCulture));
                else if (kv.Value is long l)
                    sb.Append(l.ToString(CultureInfo.InvariantCulture));
                else if (kv.Value is float f && !float.IsNaN(f) && !float.IsInfinity(f))
                    sb.Append(f.ToString("G", CultureInfo.InvariantCulture));
                else if (kv.Value is double d && !double.IsNaN(d) && !double.IsInfinity(d))
                    sb.Append(d.ToString("G", CultureInfo.InvariantCulture));
                else
                {
                    string str = Convert.ToString(kv.Value, CultureInfo.InvariantCulture) ?? string.Empty;
                    if (str.Length > MaxParamValueLen) str = str.Substring(0, MaxParamValueLen);
                    sb.Append('"').Append(EscapeJson(str)).Append('"');
                }
                emitted++;
            }

            sb.Append('}');
            return sb.ToString();
        }

        private static string GetDefaultPlatformLabel()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            return "android";
#elif UNITY_IOS && !UNITY_EDITOR
            return "ios";
#elif UNITY_STANDALONE_WIN && !UNITY_EDITOR
            return "windows";
#else
            return "editor";
#endif
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var sb = new StringBuilder(s.Length + 4);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < ' ') sb.Append(' ');
                        else sb.Append(c);
                        break;
                }
            }
            return sb.ToString();
        }
    }
}
