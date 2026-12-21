#if ESS_MULTIGAME_NOTIFICATIONS
using System;
using System.IO;
using System.Linq;
using ESS.GamePush;
using ESS.MultiGameNotifications.Core;
using ESS.MultiGameNotifications.Editor;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace ESS.GamePush.Editor
{
    /// <summary>
    /// Generates/syncs Assets/Resources/ESSNotificationSettings.asset (read by the SDK's build-time
    /// ESSAndroidPushPreprocessValidator + ESSAndroidGradlePostprocessor) and validates Game #9
    /// (The Snack &amp; Ladder Multiplayer) push setup strictly as a Release Play Store build.
    /// </summary>
    public static class ESSGamePushEditorHelper
    {
        private const string AssetPath = "Assets/Resources/ESSNotificationSettings.asset";

        [MenuItem("Emperor/Push Notifications/1. Generate or Sync ESSNotificationSettings.asset")]
        public static ESSNotificationSettings EnsureSettingsAsset()
        {
            Directory.CreateDirectory(Path.GetFullPath(Path.Combine(Application.dataPath, "Resources")));
            ESSNotificationSettings asset = AssetDatabase.LoadAssetAtPath<ESSNotificationSettings>(AssetPath);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<ESSNotificationSettings>();
                AssetDatabase.CreateAsset(asset, AssetPath);
            }

            ESSGamePushBootstrap.ApplySnackAndLadderSettings(asset);

            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[ESS Push] Synced {AssetPath} for {ESSGamePushBootstrap.GameDisplayName} ({ESSGamePushBootstrap.ExpectedPackageName}).");
            return asset;
        }

        [MenuItem("Emperor/Push Notifications/2. Validate Push Setup Or Throw")]
        public static void ValidatePushSetupOrThrow()
        {
            ESSNotificationSettings settings = EnsureSettingsAsset();
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string androidPkg = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);

            // Validate under strictest Release Play Store rules (HTTPS required, Play Integrity required, single-client JSON, FID manifest).
            ESSValidationReport report = ESSNotificationValidator.ValidateProjectSetup(settings, projectRoot, androidPkg, isReleaseBuild: true);

            foreach (ESSValidationIssue issue in report.Issues)
            {
                Debug.Log($"[ESS Push] [{issue.Severity}] [{issue.Code}] {issue.Message}");
            }

            if (report.HasErrors)
            {
                throw new Exception("ESS Push validation failed:\n- " + string.Join("\n- ",
                    report.Issues.Where(i => i.Severity == ESSValidationSeverity.Error).Select(i => $"{i.Code}: {i.Message}")));
            }

            int warnings = report.Issues.Count(i => i.Severity == ESSValidationSeverity.Warning);
            Debug.Log($"[ESS Push] PASS: {ESSGamePushBootstrap.GameDisplayName} push integration validated cleanly (errors=0, warnings={warnings}).");
        }

        /// <summary>
        /// Batch-mode entry point:
        /// Unity.exe -batchmode -quit -projectPath . -executeMethod ESS.GamePush.Editor.ESSGamePushEditorHelper.BatchValidate
        /// </summary>
        public static void BatchValidate()
        {
            try
            {
                ValidatePushSetupOrThrow();
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError(ex.Message);
                EditorApplication.Exit(1);
            }
        }
    }
}
#endif
