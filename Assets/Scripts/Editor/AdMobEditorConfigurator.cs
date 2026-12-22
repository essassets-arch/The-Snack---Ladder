using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using SnackAndLadder.Monetization;

#if UNITY_ANDROID
using UnityEditor.Android;
#endif

namespace SnackAndLadder.Editor
{
    /// <summary>
    /// Automatically synchronizes DefaultAdMobConfig.asset, configures GoogleMobileAdsSettings.asset
    /// with the verified Android AdMob App ID before Google's AndroidBuildPreProcessor (-1) and
    /// ManifestProcessor (0) execute, and ensures Android 13+ AD_ID permission is present in exported Gradle builds.
    /// </summary>
    [InitializeOnLoad]
    public sealed class AdMobEditorConfigurator : IPreprocessBuildWithReport
#if UNITY_ANDROID
        , IPostGenerateGradleAndroidProject
#endif
    {
        private const string MainConfigPath = "Assets/ScriptableObjects/GameSettings/DefaultAdMobConfig.asset";
        private const string ResourcesConfigPath = "Assets/Resources/DefaultAdMobConfig.asset";
        private const string AdIdPermission = "com.google.android.gms.permission.AD_ID";
        private const string AppIdMetaKey = "com.google.android.gms.ads.APPLICATION_ID";

        static AdMobEditorConfigurator()
        {
            EditorApplication.delayCall += () =>
            {
                if (!EditorApplication.isCompiling && !EditorApplication.isUpdating)
                {
                    SyncAllAdMobAssets(logResult: false);
                }
            };
        }

        // Execute strictly BEFORE Google Mobile Ads AndroidBuildPreProcessor (-1) & ManifestProcessor (0).
        public int callbackOrder => -10;

        [MenuItem("Snack & Ladder/AdMob/Sync AdMob Settings & Validate Tokens")]
        public static string SyncAllAdMobAssetsMenu()
        {
            return SyncAllAdMobAssets(logResult: true);
        }

        public static string SyncAllAdMobAssets(bool logResult = true)
        {
            AdMobConfigSO configAsset = CreateOrUpdateAdMobConfigAsset();
            if (!configAsset.Config.ValidateAndroidTokens(out List<string> errors))
            {
                string joined = string.Join("; ", errors);
                Debug.LogError($"[AdMobEditorConfigurator] AdMob token validation failed: {joined}");
                throw new InvalidOperationException($"AdMob token validation failed: {joined}");
            }
            if (!configAsset.Config.ValidateUnityAdsFallbackConfig(out List<string> unityErrors))
            {
                string joined = string.Join("; ", unityErrors);
                Debug.LogError($"[AdMobEditorConfigurator] Unity Ads fallback validation failed: {joined}");
                throw new InvalidOperationException($"Unity Ads fallback validation failed: {joined}");
            }

            bool settingsSynced = TrySyncGoogleMobileAdsSettings(configAsset.Config);
            string summary = settingsSynced
                ? $"AdMob + Unity Ads fallback synced: Android App ID {configAsset.Config.AndroidAppId}, Unity Game ID {configAsset.Config.UnityAdsAndroidGameId} (all AdMob & Unity placements validated)."
                : $"DefaultAdMobConfig.asset synced (AdMob + Unity Ads Game ID {configAsset.Config.UnityAdsAndroidGameId} validated). GoogleMobileAdsSettings will auto-sync as soon as com.google.ads.mobile resolves in Unity.";

            if (logResult)
            {
                Debug.Log($"[AdMobEditorConfigurator] {summary}");
            }
            return summary;
        }

        public static AdMobConfigSO CreateOrUpdateAdMobConfigAsset()
        {
            EnsureFolder("Assets/ScriptableObjects");
            EnsureFolder("Assets/ScriptableObjects/GameSettings");
            EnsureFolder("Assets/Resources");

            AdMobConfigSO main = UpsertConfigAsset(MainConfigPath);
            UpsertConfigAsset(ResourcesConfigPath);
            AssetDatabase.SaveAssets();
            return main;
        }

        private static AdMobConfigSO UpsertConfigAsset(string path)
        {
            AdMobConfigSO asset = AssetDatabase.LoadAssetAtPath<AdMobConfigSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<AdMobConfigSO>();
                asset.PopulateProductionDefaults();
                AssetDatabase.CreateAsset(asset, path);
            }
            else if (asset.Config == null || string.IsNullOrWhiteSpace(asset.Config.AndroidAppId))
            {
                asset.PopulateProductionDefaults();
                EditorUtility.SetDirty(asset);
            }
            else if (string.IsNullOrWhiteSpace(asset.Config.UnityAdsAndroidGameId)
                     || string.Equals(asset.Config.UnityAdsAndroidBannerPlacementId, "BP_Banner_Android", StringComparison.Ordinal))
            {
                asset.Config.UnityAdsFallbackEnabled = true;
                asset.Config.UnityAdsAndroidGameId = AdMobConfigData.DefaultUnityAdsAndroidGameId;
                asset.Config.UnityAdsAndroidBannerPlacementId = AdMobConfigData.DefaultUnityAdsAndroidBannerPlacement;
                asset.Config.UnityAdsAndroidInterstitialPlacementId = AdMobConfigData.DefaultUnityAdsAndroidInterstitialPlacement;
                asset.Config.UnityAdsAndroidRewardedPlacementId = AdMobConfigData.DefaultUnityAdsAndroidRewardedPlacement;
                asset.Config.UnityAdsAndroidSecondaryBannerPlacementId = AdMobConfigData.DefaultUnityAdsAndroidSecondaryBannerPlacement;
                asset.Config.UnityAdsAndroidSecondaryInterstitialPlacementId = AdMobConfigData.DefaultUnityAdsAndroidSecondaryInterstitialPlacement;
                asset.Config.UnityAdsAndroidSecondaryRewardedPlacementId = AdMobConfigData.DefaultUnityAdsAndroidSecondaryRewardedPlacement;
                EditorUtility.SetDirty(asset);
            }
            return asset;
        }

        /// <summary>
        /// Uses reflection to configure internal GoogleMobileAds.Editor.GoogleMobileAdsSettings
        /// cleanly without fragile hard-coded script GUIDs.
        /// </summary>
        private static bool TrySyncGoogleMobileAdsSettings(AdMobConfigData cfg)
        {
            Type settingsType = AppDomain.CurrentDomain.GetAssemblies()
                .Select(a => a.GetType("GoogleMobileAds.Editor.GoogleMobileAdsSettings", false))
                .FirstOrDefault(t => t != null);

            if (settingsType == null)
            {
                return false;
            }

            MethodInfo loadMethod = settingsType.GetMethod(
                "LoadInstance",
                BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
            if (loadMethod == null)
            {
                return false;
            }

            UnityEngine.Object instance = loadMethod.Invoke(null, null) as UnityEngine.Object;
            if (instance == null)
            {
                return false;
            }

            bool dirty = false;
            dirty |= SetPropertyIfChanged(settingsType, instance, "GoogleMobileAdsAndroidAppId", cfg.AndroidAppId.Trim());
            dirty |= SetPropertyIfChanged(settingsType, instance, "GoogleMobileAdsIOSAppId", cfg.IosEnabled ? cfg.IosAppId.Trim() : string.Empty);
            dirty |= SetPropertyIfChanged(settingsType, instance, "EnableGradleBuildPreProcessor", true);
            dirty |= SetPropertyIfChanged(settingsType, instance, "EnableKotlinXCoroutinesPackagingOption", true);
            dirty |= SetPropertyIfChanged(settingsType, instance, "DisableOptimizeInitialization", false);
            dirty |= SetPropertyIfChanged(settingsType, instance, "DisableOptimizeAdLoading", false);
            dirty |= SetPropertyIfChanged(settingsType, instance, "EnableExternalDependencyManager", true);

            if (dirty)
            {
                EditorUtility.SetDirty(instance);
                AssetDatabase.SaveAssets();
            }
            return true;
        }

        private static bool SetPropertyIfChanged(Type type, object instance, string propertyName, object newValue)
        {
            PropertyInfo prop = type.GetProperty(propertyName, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (prop == null || !prop.CanWrite) return false;

            object current = prop.GetValue(instance);
            if (Equals(current, newValue)) return false;

            prop.SetValue(instance, newValue);
            return true;
        }

        public void OnPreprocessBuild(BuildReport report)
        {
            if (report.summary.platform != BuildTarget.Android) return;

            AdMobConfigSO configAsset = CreateOrUpdateAdMobConfigAsset();
            if (!configAsset.Config.ValidateAndroidTokens(out List<string> errors))
            {
                throw new BuildFailedException($"[AdMob] Invalid Android AdMob tokens: {string.Join("; ", errors)}");
            }
            if (!configAsset.Config.ValidateUnityAdsFallbackConfig(out List<string> unityErrors))
            {
                throw new BuildFailedException($"[UnityAdsFallback] Invalid Unity Ads fallback config: {string.Join("; ", unityErrors)}");
            }

            if (!TrySyncGoogleMobileAdsSettings(configAsset.Config))
            {
                Debug.LogWarning("[AdMob] Google Mobile Ads Unity Plugin (com.google.ads.mobile) is not resolved yet. Resolve packages in Unity Package Manager before releasing an Android build.");
            }
        }

#if UNITY_ANDROID
        public void OnPostGenerateGradleAndroidProject(string unityLibraryPath)
        {
            AdMobConfigSO configAsset = AssetDatabase.LoadAssetAtPath<AdMobConfigSO>(ResourcesConfigPath);
            string expectedAppId = configAsset != null && configAsset.Config != null
                ? configAsset.Config.AndroidAppId.Trim()
                : AdMobConfigData.DefaultAndroidAppId;

            string manifestPath = Path.Combine(unityLibraryPath, "src", "main", "AndroidManifest.xml");
            if (!File.Exists(manifestPath)) return;

            XDocument doc = XDocument.Load(manifestPath);
            XElement manifest = doc.Element("manifest");
            if (manifest == null) return;

            XNamespace androidNs = "http://schemas.android.com/apk/res/android";
            bool modified = false;

            // 1. Guarantee Android 13+ (API 33+) AD_ID permission declaration for AdMob
            bool hasAdId = manifest.Elements("uses-permission")
                .Any(e => string.Equals((string)e.Attribute(androidNs + "name"), AdIdPermission, StringComparison.Ordinal));
            if (!hasAdId)
            {
                manifest.AddFirst(new XElement("uses-permission", new XAttribute(androidNs + "name", AdIdPermission)));
                modified = true;
            }

            // 2. Safety net: confirm APPLICATION_ID meta-data exists if plugin manifest did not already merge it in Gradle root
            XElement application = manifest.Element("application");
            if (application != null && !string.IsNullOrWhiteSpace(expectedAppId))
            {
                string gradleRoot = Directory.GetParent(unityLibraryPath)?.FullName ?? unityLibraryPath;
                bool hasAppIdInPluginManifest = Directory
                    .GetFiles(gradleRoot, "AndroidManifest.xml", SearchOption.AllDirectories)
                    .Any(p => !string.Equals(p, manifestPath, StringComparison.OrdinalIgnoreCase)
                              && File.ReadAllText(p).Contains(AppIdMetaKey));

                if (!hasAppIdInPluginManifest)
                {
                    XElement existingMeta = application.Elements("meta-data")
                        .FirstOrDefault(e => string.Equals((string)e.Attribute(androidNs + "name"), AppIdMetaKey, StringComparison.Ordinal));
                    if (existingMeta == null)
                    {
                        application.Add(new XElement("meta-data",
                            new XAttribute(androidNs + "name", AppIdMetaKey),
                            new XAttribute(androidNs + "value", expectedAppId)));
                        modified = true;
                    }
                    else if (!string.Equals((string)existingMeta.Attribute(androidNs + "value"), expectedAppId, StringComparison.Ordinal))
                    {
                        existingMeta.SetAttributeValue(androidNs + "value", expectedAppId);
                        modified = true;
                    }
                }
            }

            if (modified)
            {
                doc.Save(manifestPath);
            }
        }
#endif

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
