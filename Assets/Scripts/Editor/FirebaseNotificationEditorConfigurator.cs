using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using SnackAndLadder.Notifications;

#if UNITY_ANDROID
using UnityEditor.Android;
#endif

#if ESS_MULTIGAME_NOTIFICATIONS
using ESS.GamePush;
using ESS.GamePush.Editor;
using ESS.MultiGameNotifications.Core;
using ESS.MultiGameNotifications.Editor;
#endif

namespace SnackAndLadder.Editor
{
    /// <summary>
    /// Automatically maintains DefaultNotificationConfig.asset, auto-enables the
    /// SNACK_FIREBASE_MESSAGING Scripting Define Symbol whenever the Firebase Messaging Unity SDK
    /// is imported (via .unitypackage or local .tgz), validates Assets/Plugins/Android/google-services.json
    /// against the central ESS Multi-Game Firebase project (ess-multigame-notifications, Game #9),
    /// skips legacy googleservices.xml generation when com.google.gms.google-services is applied in
    /// launcherTemplate.gradle (preventing duplicate Android resources), and copies google-services.json
    /// into the generated :launcher Gradle module on Android builds.
    /// </summary>
    [InitializeOnLoad]
    public sealed class FirebaseNotificationEditorConfigurator : IPreprocessBuildWithReport
#if UNITY_ANDROID
        , IPostGenerateGradleAndroidProject
#endif
    {
        private const string MainConfigPath = "Assets/ScriptableObjects/GameSettings/DefaultNotificationConfig.asset";
        private const string ResourcesConfigPath = "Assets/Resources/DefaultNotificationConfig.asset";
        private const string AndroidPluginGoogleServicesJsonPath = "Assets/Plugins/Android/google-services.json";
        private const string LegacyGoogleServicesJsonPath = "Assets/google-services.json";
        private const string LauncherTemplatePath = "Assets/Plugins/Android/launcherTemplate.gradle";
        private const string GeneratedGoogleServicesXmlPath = "Assets/Plugins/Android/SnackNotificationResources.androidlib/res/values/googleservices.xml";
        private const string FirebaseUnityAndroidLibPath = "Assets/Plugins/Android/FirebaseApp.androidlib";
        private const string FirebaseDefineSymbol = "SNACK_FIREBASE_MESSAGING";

        static FirebaseNotificationEditorConfigurator()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isCompiling && !EditorApplication.isUpdating)
                {
                    SyncFirebaseNotificationSetup(logResult: false);
                }
            };
        }

        public int callbackOrder => -8;

        [MenuItem("Snack & Ladder/Firebase/Validate Notifications & google-services.json")]
        public static string ValidateFirebaseNotificationsMenu()
        {
            return SyncFirebaseNotificationSetup(logResult: true);
        }

        public static string SyncFirebaseNotificationSetup(bool logResult = true)
        {
            FirebaseNotificationConfigSO configAsset = CreateOrUpdateNotificationConfigAsset();
            if (!configAsset.Config.ValidateConfig(out List<string> configErrors))
            {
                string joined = string.Join("; ", configErrors);
                Debug.LogError($"[FirebaseNotifications] Invalid notification config: {joined}");
                throw new InvalidOperationException($"Invalid notification config: {joined}");
            }

            bool firebaseSdkDetected = IsFirebaseMessagingSdkInstalled();
            SyncDefineSymbol(NamedBuildTarget.Android, firebaseSdkDetected);
            SyncDefineSymbol(NamedBuildTarget.iOS, firebaseSdkDetected);
            SyncDefineSymbol(NamedBuildTarget.Standalone, firebaseSdkDetected);

            string gsPath = ResolveGoogleServicesJsonPath();
            bool usesGradlePlugin = UsesGoogleServicesGradlePlugin();
            string gsStatus;
            if (!string.IsNullOrEmpty(gsPath))
            {
                string json = File.ReadAllText(gsPath);
                if (NotificationPermissionPolicy.ValidateGoogleServicesJson(
                    json,
                    FirebaseNotificationConfigData.DefaultAndroidPackageName,
                    FirebaseNotificationConfigData.DefaultFirebaseProjectId,
                    FirebaseNotificationConfigData.DefaultFirebaseAndroidAppId,
                    out List<string> gsErrors))
                {
                    if (usesGradlePlugin)
                    {
                        DeleteGeneratedGoogleServicesXml();
                        gsStatus = $"{gsPath} VALID for {FirebaseNotificationConfigData.DefaultFirebaseProjectId} ({FirebaseNotificationConfigData.DefaultFirebaseAndroidAppId}) — handled by com.google.gms.google-services Gradle plugin";
                    }
                    else if (NotificationPermissionPolicy.TryBuildGoogleServicesXml(
                        json,
                        FirebaseNotificationConfigData.DefaultAndroidPackageName,
                        out string xmlContent,
                        out gsErrors))
                    {
                        SyncGoogleServicesXmlResource(xmlContent);
                        gsStatus = $"{gsPath} VALID & synced to Android resources for {FirebaseNotificationConfigData.DefaultAndroidPackageName}";
                    }
                    else
                    {
                        gsStatus = $"{gsPath} INVALID XML conversion: " + string.Join("; ", gsErrors);
                        Debug.LogError($"[FirebaseNotifications] {gsStatus}");
                    }
                }
                else
                {
                    gsStatus = $"{gsPath} INVALID: " + string.Join("; ", gsErrors);
                    Debug.LogError($"[FirebaseNotifications] {gsStatus}");
                }
            }
            else
            {
                gsStatus = "Assets/Plugins/Android/google-services.json not yet placed (drop Game #9 JSON there to enable live Firebase Push)";
            }

            string sdkStatus;
#if ESS_MULTIGAME_NOTIFICATIONS
            ESSNotificationSettings essSettings = ESSGamePushEditorHelper.EnsureSettingsAsset();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string androidPkg = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            ESSValidationReport essReport = ESSNotificationValidator.ValidateProjectSetup(essSettings, projectRoot, androidPkg, isReleaseBuild: true);
            int essErrors = essReport.Issues.Count(i => i.Severity == ESSValidationSeverity.Error);
            int essWarnings = essReport.Issues.Count(i => i.Severity == ESSValidationSeverity.Warning);
            sdkStatus = $"com.ess.multigame-notifications v1.1.0 active (FID + Play Integrity App Check + Foreground Toast; validator errors={essErrors}, warnings={essWarnings})";
            if (essErrors > 0)
            {
                Debug.LogError($"[FirebaseNotifications] ESS Push Validator errors: {string.Join("; ", essReport.Issues.Where(i => i.Severity == ESSValidationSeverity.Error).Select(i => $"{i.Code}: {i.Message}"))}");
            }
#else
            sdkStatus = firebaseSdkDetected
                ? "FirebaseMessaging C# SDK detected (SNACK_FIREBASE_MESSAGING active)"
                : "Native Android FCM bridge active via Firebase BoM 35.3.0 (firebase-messaging + firebase-appcheck-playintegrity)";
#endif

            string summary = $"{sdkStatus} | {gsStatus}";
            if (logResult)
            {
                Debug.Log($"[FirebaseNotifications] {summary}");
            }
            return summary;
        }

        public static FirebaseNotificationConfigSO CreateOrUpdateNotificationConfigAsset()
        {
            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder("Assets/ScriptableObjects/GameSettings");
            EnsureFolder("Assets/Resources");

            FirebaseNotificationConfigSO main = UpsertConfigAsset(MainConfigPath);
            UpsertConfigAsset(ResourcesConfigPath);
            AssetDatabase.SaveAssets();
            return main;
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;

            FirebaseNotificationConfigSO configAsset = CreateOrUpdateNotificationConfigAsset();
            if (!configAsset.Config.ValidateConfig(out List<string> errors))
            {
                throw new BuildFailedException($"[FirebaseNotifications] Invalid config: {string.Join("; ", errors)}");
            }

            string gsPath = ResolveGoogleServicesJsonPath();
            if (!string.IsNullOrEmpty(gsPath))
            {
                string json = File.ReadAllText(gsPath);
                if (!NotificationPermissionPolicy.ValidateGoogleServicesJson(
                    json,
                    FirebaseNotificationConfigData.DefaultAndroidPackageName,
                    FirebaseNotificationConfigData.DefaultFirebaseProjectId,
                    FirebaseNotificationConfigData.DefaultFirebaseAndroidAppId,
                    out List<string> gsErrors))
                {
                    throw new BuildFailedException($"[FirebaseNotifications] google-services.json mismatch: {string.Join("; ", gsErrors)}");
                }

                if (UsesGoogleServicesGradlePlugin())
                {
                    DeleteGeneratedGoogleServicesXml();
                }
                else if (NotificationPermissionPolicy.TryBuildGoogleServicesXml(
                    json,
                    FirebaseNotificationConfigData.DefaultAndroidPackageName,
                    out string xmlContent,
                    out gsErrors))
                {
                    SyncGoogleServicesXmlResource(xmlContent);
                }
            }
            else if (IsFirebaseMessagingSdkInstalled() || UsesGoogleServicesGradlePlugin())
            {
                throw new BuildFailedException("[FirebaseNotifications] Assets/Plugins/Android/google-services.json is missing for Game #9 (ess-multigame-notifications).");
            }
        }

#if UNITY_ANDROID
        public void OnPostGenerateGradleAndroidProject(string path)
        {
            if (!UsesGoogleServicesGradlePlugin()) return;

            string gsPath = ResolveGoogleServicesJsonPath();
            if (string.IsNullOrEmpty(gsPath)) return;

            try
            {
                DirectoryInfo unityLibDir = new DirectoryInfo(path);
                string launcherDir = unityLibDir.Parent != null
                    ? Path.Combine(unityLibDir.Parent.FullName, "launcher")
                    : string.Empty;

                if (string.IsNullOrEmpty(launcherDir) || !Directory.Exists(launcherDir))
                {
                    Debug.LogWarning($"[FirebaseNotifications] Could not locate generated :launcher module relative to '{path}'.");
                    return;
                }

                string targetPath = Path.Combine(launcherDir, "google-services.json");
                File.Copy(gsPath, targetPath, overwrite: true);
                Debug.Log($"[FirebaseNotifications] Copied {gsPath} -> {targetPath}");
            }
            catch (Exception ex)
            {
                throw new BuildFailedException($"[FirebaseNotifications] Failed to copy google-services.json to :launcher: {ex.Message}");
            }
        }
#endif

        private static string ResolveGoogleServicesJsonPath()
        {
            if (File.Exists(AndroidPluginGoogleServicesJsonPath)) return AndroidPluginGoogleServicesJsonPath;
            if (File.Exists(LegacyGoogleServicesJsonPath)) return LegacyGoogleServicesJsonPath;
            return string.Empty;
        }

        private static bool UsesGoogleServicesGradlePlugin()
        {
            if (!File.Exists(LauncherTemplatePath)) return false;
            string text = File.ReadAllText(LauncherTemplatePath);
            return text.Contains("com.google.gms.google-services");
        }

        private static void DeleteGeneratedGoogleServicesXml()
        {
            if (File.Exists(GeneratedGoogleServicesXmlPath))
            {
                File.Delete(GeneratedGoogleServicesXmlPath);
            }
        }

        private static void SyncGoogleServicesXmlResource(string xmlContent)
        {
            // Avoid duplicate Android string resources if the optional Firebase Unity SDK already generated FirebaseApp.androidlib
            if (Directory.Exists(FirebaseUnityAndroidLibPath) || UsesGoogleServicesGradlePlugin())
            {
                DeleteGeneratedGoogleServicesXml();
                return;
            }

            string dir = Path.GetDirectoryName(GeneratedGoogleServicesXmlPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            string existing = File.Exists(GeneratedGoogleServicesXmlPath)
                ? File.ReadAllText(GeneratedGoogleServicesXmlPath)
                : string.Empty;
            if (!string.Equals(existing, xmlContent, StringComparison.Ordinal))
            {
                File.WriteAllText(GeneratedGoogleServicesXmlPath, xmlContent);
            }
        }

        private static bool IsFirebaseMessagingSdkInstalled()
        {
            return AppDomain.CurrentDomain.GetAssemblies()
                .Any(a => a.GetType("Firebase.Messaging.FirebaseMessaging", false) != null);
        }

        private static void SyncDefineSymbol(NamedBuildTarget target, bool shouldBeDefined)
        {
            try
            {
                string raw = PlayerSettings.GetScriptingDefineSymbols(target);
                var symbols = new HashSet<string>(
                    raw.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Select(s => s.Trim()),
                    StringComparer.Ordinal);

                bool changed = shouldBeDefined
                    ? symbols.Add(FirebaseDefineSymbol)
                    : symbols.Remove(FirebaseDefineSymbol);

                if (changed)
                {
                    PlayerSettings.SetScriptingDefineSymbols(target, string.Join(";", symbols));
                }
            }
            catch
            {
                // Ignore unsupported build target groups on the current editor installation.
            }
        }

        private static FirebaseNotificationConfigSO UpsertConfigAsset(string path)
        {
            FirebaseNotificationConfigSO asset = AssetDatabase.LoadAssetAtPath<FirebaseNotificationConfigSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<FirebaseNotificationConfigSO>();
                asset.PopulateDefaults();
                AssetDatabase.CreateAsset(asset, path);
            }
            else if (asset.Config == null || string.IsNullOrWhiteSpace(asset.Config.AndroidChannelId))
            {
                asset.PopulateDefaults();
                EditorUtility.SetDirty(asset);
            }
            return asset;
        }

        private static void EnsureFolder(string folderPath)
        {
            if (AssetDatabase.IsValidFolder(folderPath)) return;
            string parent = Path.GetDirectoryName(folderPath)?.Replace('\\', '/');
            string leaf = Path.GetFileName(folderPath);
            if (!string.IsNullOrEmpty(parent) && !AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            if (!string.IsNullOrEmpty(parent) && !string.IsNullOrEmpty(leaf))
            {
                AssetDatabase.CreateFolder(parent, leaf);
            }
        }
    }
}
