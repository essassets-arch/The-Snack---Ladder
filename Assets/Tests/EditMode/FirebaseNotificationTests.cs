using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SnackAndLadder.Notifications;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
#if ESS_MULTIGAME_NOTIFICATIONS
using ESS.GamePush;
using ESS.MultiGameNotifications.Core;
using ESS.MultiGameNotifications.Editor;
#endif

namespace SnackAndLadder.Tests.EditMode
{
    public sealed class FirebaseNotificationTests
    {
        private static readonly long BaseTicks = new DateTime(2026, 12, 19, 13, 30, 0, DateTimeKind.Utc).Ticks;

        [Test]
        public void DefaultConfig_HasValidChannelAndTopics_AndRejectsMalformedValues()
        {
            FirebaseNotificationConfigData cfg = FirebaseNotificationConfigData.CreateDefault();
            Assert.AreEqual("ess_snack_ladder_alerts", cfg.AndroidChannelId);
            Assert.AreEqual("The Snack & Ladder Multiplayer Alerts", cfg.AndroidChannelName);
            Assert.AreEqual("ess-multigame-notifications", FirebaseNotificationConfigData.DefaultFirebaseProjectId);
            Assert.AreEqual("1:403886749307:android:1efc5c0c0117d12e96d4de", FirebaseNotificationConfigData.DefaultFirebaseAndroidAppId);
            CollectionAssert.Contains(cfg.DefaultTopics, "all_players");
            CollectionAssert.Contains(cfg.DefaultTopics, "android_players");

            Assert.IsTrue(cfg.ValidateConfig(out List<string> errors), string.Join("; ", errors));
            Assert.AreEqual(0, errors.Count);

            cfg.DefaultTopics.Add("invalid topic with spaces!");
            Assert.IsFalse(cfg.ValidateConfig(out List<string> badErrors));
            Assert.Greater(badErrors.Count, 0);
        }

        [Test]
        public void JustInTimePrompt_NeverNagsOnFirstLaunch_AndEnforcesCooldownAndMaxAttempts()
        {
            FirebaseNotificationConfigData cfg = FirebaseNotificationConfigData.CreateDefault();
            var policy = new NotificationPermissionPolicy(cfg);

            // Blocked before onboarding or before completing 1st match
            Assert.IsFalse(policy.ShouldShowJustInTimePrompt(BaseTicks, true, false, 0, false, false, 0, 0));
            Assert.IsFalse(policy.ShouldShowJustInTimePrompt(BaseTicks, true, true, 0, false, false, 0, 0));

            // Blocked off MainLobby (e.g. during Splash or ActiveGameplay)
            Assert.IsFalse(policy.ShouldShowJustInTimePrompt(BaseTicks, false, true, 2, false, false, 0, 0));

            // Allowed cleanly on MainLobby after onboarding + 1 completed match
            Assert.IsTrue(policy.ShouldShowJustInTimePrompt(BaseTicks, true, true, 1, false, false, 0, 0));

            // Blocked during 14-day cooldown after "Not Now"
            long fiveDaysLater = BaseTicks + TimeSpan.FromDays(5).Ticks;
            Assert.IsFalse(policy.ShouldShowJustInTimePrompt(fiveDaysLater, true, true, 5, false, false, 1, BaseTicks));

            // Allowed once 15 days have elapsed (2nd attempt)
            long fifteenDaysLater = BaseTicks + TimeSpan.FromDays(15).Ticks;
            Assert.IsTrue(policy.ShouldShowJustInTimePrompt(fifteenDaysLater, true, true, 5, false, false, 1, BaseTicks));

            // Blocked forever once MaxPromptAttempts (2) reached, or if already granted / disabled in Settings
            long fortyDaysLater = BaseTicks + TimeSpan.FromDays(40).Ticks;
            Assert.IsFalse(policy.ShouldShowJustInTimePrompt(fortyDaysLater, true, true, 10, false, false, 2, fifteenDaysLater));
            Assert.IsFalse(policy.ShouldShowJustInTimePrompt(BaseTicks, true, true, 2, true, false, 0, 0));
            Assert.IsFalse(policy.ShouldShowJustInTimePrompt(BaseTicks, true, true, 2, false, true, 0, 0));
        }

        [Test]
        public void TopicSync_SubscribesOnlyWhenBothUserAndSystemPermit_AndUnsubscribesWhenOff()
        {
            var policy = new NotificationPermissionPolicy(FirebaseNotificationConfigData.CreateDefault());

            Assert.AreEqual(NotificationTopicSyncAction.SubscribeAll, policy.DecideTopicSync(true, true));
            Assert.AreEqual(NotificationTopicSyncAction.UnsubscribeAll, policy.DecideTopicSync(false, true));
            Assert.AreEqual(NotificationTopicSyncAction.UnsubscribeAll, policy.DecideTopicSync(true, false));
            Assert.AreEqual(NotificationTopicSyncAction.UnsubscribeAll, policy.DecideTopicSync(false, false));
        }

        [Test]
        public void ForegroundToastAndTokenMasking_SanitizeAndProtectSensitiveTokens()
        {
            string formatted = NotificationPermissionPolicy.FormatForegroundToast("  Weekend  \n Event ", "Roll dice & win!");
            Assert.AreEqual("Weekend Event: Roll dice & win!", formatted);

            string masked = NotificationPermissionPolicy.MaskTokenForDebugLog("eX9aBcDeFgHiJkLmNoPqRsTuVwXyZ123456");
            Assert.AreEqual("****123456", masked);
            Assert.IsFalse(masked.Contains("eX9aBc"));
        }

        [Test]
        public void ValidateGoogleServicesJson_AcceptsExactBundleId_AndRejectsMismatch()
        {
            const string validJson = @"{
                ""project_info"": {
                    ""project_number"": ""403886749307"",
                    ""project_id"": ""ess-multigame-notifications""
                },
                ""client"": [{
                    ""client_info"": {
                        ""mobilesdk_app_id"": ""1:403886749307:android:1efc5c0c0117d12e96d4de"",
                        ""android_client_info"": { ""package_name"": ""com.emperorsmartsolutions.snackandladdermultiplayer"" }
                    },
                    ""api_key"": [{ ""current_key"": ""AIzaSyExampleKey123456"" }]
                }]
            }";

            Assert.IsTrue(NotificationPermissionPolicy.ValidateGoogleServicesJson(
                validJson,
                FirebaseNotificationConfigData.DefaultAndroidPackageName,
                FirebaseNotificationConfigData.DefaultFirebaseProjectId,
                FirebaseNotificationConfigData.DefaultFirebaseAndroidAppId,
                out List<string> errors), string.Join("; ", errors));
            Assert.AreEqual(0, errors.Count);

            string wrongPkgJson = validJson.Replace("snackandladdermultiplayer", "wrong.package");
            Assert.IsFalse(NotificationPermissionPolicy.ValidateGoogleServicesJson(
                wrongPkgJson,
                FirebaseNotificationConfigData.DefaultAndroidPackageName,
                FirebaseNotificationConfigData.DefaultFirebaseProjectId,
                FirebaseNotificationConfigData.DefaultFirebaseAndroidAppId,
                out List<string> mismatchErrors));
            Assert.Greater(mismatchErrors.Count, 0);

            string wrongProjJson = validJson.Replace("ess-multigame-notifications", "snack-and-ladder-db9ac");
            Assert.IsFalse(NotificationPermissionPolicy.ValidateGoogleServicesJson(
                wrongProjJson,
                FirebaseNotificationConfigData.DefaultAndroidPackageName,
                FirebaseNotificationConfigData.DefaultFirebaseProjectId,
                FirebaseNotificationConfigData.DefaultFirebaseAndroidAppId,
                out List<string> projErrors));
            Assert.Greater(projErrors.Count, 0);
        }

        [Test]
        public void TryBuildGoogleServicesXml_GeneratesExactFirebaseAndroidResourceStrings()
        {
            const string prodJson = @"{
                ""project_info"": {
                    ""project_number"": ""403886749307"",
                    ""project_id"": ""ess-multigame-notifications"",
                    ""storage_bucket"": ""ess-multigame-notifications.firebasestorage.app""
                },
                ""client"": [{
                    ""client_info"": {
                        ""mobilesdk_app_id"": ""1:403886749307:android:1efc5c0c0117d12e96d4de"",
                        ""android_client_info"": { ""package_name"": ""com.emperorsmartsolutions.snackandladdermultiplayer"" }
                    },
                    ""api_key"": [{ ""current_key"": ""AIzaSyExampleKey"" }]
                }]
            }";

            bool ok = NotificationPermissionPolicy.TryBuildGoogleServicesXml(
                prodJson,
                FirebaseNotificationConfigData.DefaultAndroidPackageName,
                out string xml,
                out List<string> errors);

            Assert.IsTrue(ok, string.Join("; ", errors));
            Assert.IsTrue(xml.Contains("<string name=\"gcm_defaultSenderId\" translatable=\"false\">403886749307</string>"));
            Assert.IsTrue(xml.Contains("<string name=\"google_app_id\" translatable=\"false\">1:403886749307:android:1efc5c0c0117d12e96d4de</string>"));
            Assert.IsTrue(xml.Contains("<string name=\"project_id\" translatable=\"false\">ess-multigame-notifications</string>"));
            Assert.IsTrue(xml.Contains("<string name=\"google_storage_bucket\" translatable=\"false\">ess-multigame-notifications.firebasestorage.app</string>"));
        }

#if ESS_MULTIGAME_NOTIFICATIONS
        [Test]
        public void EssPushSdk_SettingsAndReleaseProjectValidation_PassWithZeroErrorsAndWarnings()
        {
            ESSNotificationSettings settings = ScriptableObject.CreateInstance<ESSNotificationSettings>();
            try
            {
                ESSGamePushBootstrap.ApplySnackAndLadderSettings(settings);

                Assert.AreEqual("The Snack & Ladder Multiplayer", settings.GameDisplayName);
                Assert.AreEqual("com.emperorsmartsolutions.snackandladdermultiplayer", settings.ExpectedPackageName);
                Assert.AreEqual("ess-multigame-notifications", settings.ExpectedFirebaseProjectId);
                Assert.AreEqual("1:403886749307:android:1efc5c0c0117d12e96d4de", settings.ExpectedFirebaseAppId);
                Assert.AreEqual("https://push-api.emperorsmartsolutions.com", settings.BackendBaseUrl);
                Assert.AreEqual("ess_snack_ladder_alerts", settings.DefaultChannelId);
                Assert.IsTrue(settings.EnablePlayIntegrityAppCheck);
                Assert.IsFalse(settings.AllowDebugAppCheckInDevBuilds);
                Assert.AreEqual(ESSPushProviderPreference.NativeAndroidFidBridge, settings.ProviderPreference);
                Assert.AreEqual(ESSPermissionPromptMode.ManualOnly, settings.PermissionPromptMode);
                CollectionAssert.Contains(settings.AllowedDeepLinkSchemes, "snackladder");
                CollectionAssert.Contains(settings.AllowedDeepLinkSchemes, "essgame");

                string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
                string androidPkg = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);

                ESSValidationReport report = ESSNotificationValidator.ValidateProjectSetup(
                    settings,
                    projectRoot,
                    androidPkg,
                    isReleaseBuild: true);

                string issueDump = string.Join("\n", report.Issues.Select(i => $"[{i.Severity}] {i.Code}: {i.Message}"));
                Assert.IsFalse(report.HasErrors, "Expected 0 ESS Push validation errors:\n" + issueDump);
                Assert.IsFalse(report.HasWarnings, "Expected 0 ESS Push validation warnings:\n" + issueDump);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void FirebaseNotificationManager_EssForegroundAndRegistrationCallbacks_DispatchCleanly()
        {
            var go = new GameObject("TestFirebaseNotificationManager");
            try
            {
                var mgr = go.AddComponent<FirebaseNotificationManager>();
                string observedToken = null;
                IncomingPushNotification observedPush = null;

                mgr.OnFcmTokenUpdated += t => observedToken = t;
                mgr.OnNotificationReceived += p => observedPush = p;

                mgr.HandleEssRegistrationUpdated("cFidSampleIdentifier123456", "Fid");
                Assert.AreEqual("cFidSampleIdentifier123456", observedToken);
                Assert.AreEqual("Fid", mgr.CurrentRegistrationType);
                Assert.IsTrue(mgr.IsFirebaseReady);

                var data = new Dictionary<string, string> { ["campaignId"] = "camp_weekend_01", ["deepLink"] = "snackladder://lobby" };
                mgr.HandleEssForegroundNotification("Weekend Roll!", "Play 1 match now!", data);

                Assert.IsNotNull(observedPush);
                Assert.AreEqual("Weekend Roll!", observedPush.Title);
                Assert.AreEqual("Play 1 match now!", observedPush.Body);
                Assert.AreEqual("camp_weekend_01", observedPush.Data["campaignId"]);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }
#endif
    }
}
