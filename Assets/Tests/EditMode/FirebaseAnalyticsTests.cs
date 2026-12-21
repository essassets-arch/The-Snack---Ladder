using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SnackAndLadder.Analytics;
using UnityEngine;

namespace SnackAndLadder.Tests.EditMode
{
    public sealed class FirebaseAnalyticsTests
    {
        private sealed class FakeAnalyticsBridge : ISnackAnalyticsBridge
        {
            public bool LastAnalyticsConsent;
            public bool LastAdsConsent;
            public bool LastAdPersonalizationConsent;
            public int SetConsentCalls;
            public int ResetCalls;
            public readonly List<(string name, string json)> LoggedEvents = new List<(string, string)>();
            public readonly List<(string key, string value)> UserProperties = new List<(string, string)>();

            public void SetConsent(bool analyticsGranted, bool adsGranted, bool adPersonalizationGranted)
            {
                SetConsentCalls++;
                LastAnalyticsConsent = analyticsGranted;
                LastAdsConsent = adsGranted;
                LastAdPersonalizationConsent = adPersonalizationGranted;
            }

            public void ResetAnalyticsData() => ResetCalls++;
            public void LogEvent(string eventName, string paramsJson) => LoggedEvents.Add((eventName, paramsJson));
            public void SetUserProperty(string propertyName, string value) => UserProperties.Add((propertyName, value));
        }

        [Test]
        public void ConsentGate_BlocksEventsUntilGranted_AndResetsOnWithdrawal()
        {
            var bridge = new FakeAnalyticsBridge();
            var svc = new FirebaseAnalyticsService(enabled: true, bridge: bridge);

            // Before consent -> zero events forwarded
            svc.LogEvent("match_start", new Dictionary<string, object> { ["player_count"] = 2 });
            Assert.IsFalse(svc.LogAppOpenOnce("android"));
            Assert.AreEqual(0, bridge.LoggedEvents.Count);

            // Grant consent -> app_open logs once and gameplay events flow cleanly
            svc.ApplyConsent(analyticsGranted: true, adsGranted: true, adPersonalizationGranted: true);
            Assert.AreEqual(1, bridge.SetConsentCalls);
            Assert.IsTrue(bridge.LastAnalyticsConsent);
            Assert.IsTrue(svc.LogAppOpenOnce("android"));
            Assert.IsFalse(svc.LogAppOpenOnce("android"), "app_open must only fire once per consented session.");

            svc.LogEvent("match_start", new Dictionary<string, object> { ["game_mode"] = "local", ["player_count"] = 4 });
            Assert.AreEqual(2, bridge.LoggedEvents.Count);
            Assert.AreEqual("app_open", bridge.LoggedEvents[0].name);
            Assert.AreEqual("match_start", bridge.LoggedEvents[1].name);

            // Revoke consent -> resets analytics data and blocks subsequent events
            svc.ApplyConsent(analyticsGranted: false, adsGranted: false, adPersonalizationGranted: false);
            Assert.AreEqual(1, bridge.ResetCalls);
            svc.LogEvent("match_complete");
            Assert.AreEqual(2, bridge.LoggedEvents.Count);
        }

        [Test]
        public void Sanitization_StripsPiiKeys_ClampsValues_AndSanitizesIdentifiers()
        {
            var bridge = new FakeAnalyticsBridge();
            var svc = new FirebaseAnalyticsService(enabled: true, bridge: bridge);
            svc.ApplyConsent(true, true, true);

            svc.LogEvent("  123 Match-Start!! ", new Dictionary<string, object>
            {
                ["email"] = "secret@example.com",
                ["token"] = "raw_jwt_secret",
                ["player_name"] = "PrivatePlayer",
                ["fid"] = "cFidSecret123",
                ["fcm_token"] = "fcmSecret456",
                ["game_mode"] = "online",
                ["long_text"] = new string('x', 150)
            });

            Assert.AreEqual(1, bridge.LoggedEvents.Count);
            Assert.AreEqual("ev_123_match_start", bridge.LoggedEvents[0].name);

            string json = bridge.LoggedEvents[0].json;
            Assert.IsFalse(json.Contains("secret@example.com"));
            Assert.IsFalse(json.Contains("raw_jwt_secret"));
            Assert.IsFalse(json.Contains("PrivatePlayer"));
            Assert.IsFalse(json.Contains("cFidSecret123"));
            Assert.IsFalse(json.Contains("fcmSecret456"));
            Assert.IsTrue(json.Contains("\"game_mode\":\"online\""));
            Assert.IsFalse(json.Contains(new string('x', 101)), "String parameter values must clamp cleanly to <= 100 chars.");
        }

        [Test]
        public void AndroidBuildFiles_DeclareFirebaseAnalyticsAndConsentDefaults()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string mainGradle = File.ReadAllText(Path.Combine(projectRoot, "Assets", "Plugins", "Android", "mainTemplate.gradle"));
            string manifest = File.ReadAllText(Path.Combine(projectRoot, "Assets", "Plugins", "Android", "AndroidManifest.xml"));
            string javaBridgePath = Path.Combine(projectRoot, "Assets", "Plugins", "Android", "SnackAnalyticsBridge.java");

            Assert.IsTrue(mainGradle.Contains("com.google.firebase:firebase-bom:35.3.0"));
            Assert.IsTrue(mainGradle.Contains("com.google.firebase:firebase-analytics"));
            Assert.IsTrue(manifest.Contains("firebase_analytics_collection_enabled"));
            Assert.IsTrue(manifest.Contains("google_analytics_default_allow_analytics_storage"));
            Assert.IsTrue(File.Exists(javaBridgePath));
        }
    }
}
