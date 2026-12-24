using System;
using System.Collections.Generic;
using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.Rendering;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using SnackAndLadder.AI;
using SnackAndLadder.Audio;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Dice;
using SnackAndLadder.Gameplay;
using SnackAndLadder.Multiplayer;
using SnackAndLadder.Players;
using SnackAndLadder.UI;

namespace SnackAndLadder.Editor
{
    /// <summary>
    /// Deterministic Unity Editor builder that configures mobile settings, imports TMP Essentials,
    /// configures 2D Sprite importers, writes WAV audio clips, generates ScriptableObjects &amp; Prefabs,
    /// and constructs all 5 wired scenes registered in Build Settings.
    /// </summary>
    public static class SnackProjectBuilder
    {
        private const string BundleId = "com.emperorsmartsolutions.snackandladdermultiplayer";

        [MenuItem("Snack & Ladder/Build Full Project (Assets, Prefabs & All 5 Scenes)")]
        public static string BuildAll()
        {
            EnsureTmpEssentials();
            ConfigureMobilePlayerSettings();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            ConfigureAllSpriteImporters();
            TMP_FontAsset gameFont = CreateOrUpdateGameFontAsset();
            GenerateWavAudioBank();

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            BoardConfigSO boardConfig = CreateOrUpdateBoardConfig();
            GameSettingsSO gameSettings = CreateOrUpdateGameSettings();
            AdMobEditorConfigurator.SyncAllAdMobAssets(logResult: false);
            FirebaseNotificationEditorConfigurator.SyncFirebaseNotificationSetup(logResult: false);
            List<CharacterConfigSO> characters = CreateOrUpdateCharacters();

            BoardCell cellPrefab = CreateOrUpdateBoardCellPrefab();
            PlayerToken tokenPrefab = CreateOrUpdatePlayerTokenPrefab();
            ServerMatchAuthority authorityPrefab = CreateOrUpdateServerAuthorityPrefab(boardConfig, gameSettings);
            NetworkPrefabsList networkPrefabs = CreateOrUpdateNetworkPrefabsList(authorityPrefab.gameObject);

            BuildBootScene();
            BuildMainMenuScene(characters);
            BuildCharacterSelectionScene(characters);
            BuildOnlineLobbyScene(networkPrefabs);
            BuildGameplayScene(boardConfig, gameSettings, characters, cellPrefab, tokenPrefab, authorityPrefab, gameFont);

            RegisterBuildScenes();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // Leave Boot.unity or Gameplay.unity ready; keep Gameplay.unity open for scene inspection
            EditorSceneManager.OpenScene("Assets/Scenes/Gameplay/Gameplay.unity", OpenSceneMode.Single);
            return "SnackProjectBuilder.BuildAll succeeded: 5 scenes, 6 ScriptableObjects, 3 prefabs, 10 WAV audio clips configured.";
        }

        public static void BuildAllBatch()
        {
            try
            {
                string summary = BuildAll();
                Debug.Log($"[SnackProjectBuilder] {summary}");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SnackProjectBuilder] BuildAllBatch FAILED: {ex}");
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Snack & Ladder/Build Android APK")]
        public static string BuildAndroidApk()
        {
            ConfigureMobilePlayerSettings();
            RegisterBuildScenes();
            AssetDatabase.SaveAssets();

            string outputDir = Path.GetFullPath("Builds/Android");
            Directory.CreateDirectory(outputDir);
            string apkPath = Path.Combine(outputDir, "TheSnackAndLadderMultiplayer.apk");

            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.Android.useCustomKeystore = false;

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                bool switched = EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
                if (!switched)
                {
                    throw new InvalidOperationException("Failed to switch active build target to Android.");
                }
            }

            string[] scenes =
            {
                "Assets/Scenes/Boot/Boot.unity",
                "Assets/Scenes/MainMenu/MainMenu.unity",
                "Assets/Scenes/CharacterSelection/CharacterSelection.unity",
                "Assets/Scenes/Lobby/Lobby.unity",
                "Assets/Scenes/Gameplay/Gameplay.unity"
            };

            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
            UnityEditor.Build.Reporting.BuildSummary summary = report.summary;

            if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Android APK build failed: {summary.result} ({summary.totalErrors} errors, {summary.totalWarnings} warnings).");
            }

            long fileSize = File.Exists(apkPath) ? new FileInfo(apkPath).Length : 0;
            return $"ANDROID_BUILD_OK|Path={apkPath}|Bytes={fileSize}|Errors={summary.totalErrors}|Warnings={summary.totalWarnings}|Time={summary.totalTime.TotalSeconds:F1}s";
        }

        [MenuItem("Snack & Ladder/Build Android Test-Ads Debug APK (QA)")]
        public static string BuildAndroidTestAdsDebugApk()
        {
            PrepareAndResolveAndroidForBuild();

            string outputDir = Path.GetFullPath("Builds/Android");
            Directory.CreateDirectory(outputDir);
            string apkFileName = $"TheSnackAndLadderMultiplayer_v{PlayerSettings.bundleVersion}_TestAds_Debug.apk";
            string apkPath = Path.Combine(outputDir, apkFileName);

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    throw new InvalidOperationException("Failed to switch active build target to Android.");
                }
            }

            string[] scenes =
            {
                "Assets/Scenes/Boot/Boot.unity",
                "Assets/Scenes/MainMenu/MainMenu.unity",
                "Assets/Scenes/CharacterSelection/CharacterSelection.unity",
                "Assets/Scenes/Lobby/Lobby.unity",
                "Assets/Scenes/Gameplay/Gameplay.unity"
            };

            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.Android.useCustomKeystore = false;

            // BuildOptions.Development sets Debug.isDebugBuild = true, which automatically routes AdMob to
            // Google Official Test Ad Unit IDs and Unity Ads fallback to testMode = true (100% policy-safe).
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = apkPath,
                target = BuildTarget.Android,
                options = BuildOptions.Development
            };

            UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
            UnityEditor.Build.Reporting.BuildSummary summary = report.summary;

            if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
            {
                throw new InvalidOperationException($"Android Test-Ads Debug APK build failed: {summary.result} ({summary.totalErrors} errors, {summary.totalWarnings} warnings).");
            }

            long fileSize = File.Exists(apkPath) ? new FileInfo(apkPath).Length : 0;
            return $"ANDROID_TEST_APK_OK|Path={apkPath}|Bytes={fileSize}|Errors={summary.totalErrors}|Warnings={summary.totalWarnings}|Time={summary.totalTime.TotalSeconds:F1}s";
        }

        public static void BuildAndroidTestAdsDebugApkBatch()
        {
            try
            {
                string summary = BuildAndroidTestAdsDebugApk();
                Debug.Log($"[SnackProjectBuilder] {summary}");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SnackProjectBuilder] BuildAndroidTestAdsDebugApkBatch FAILED: {ex}");
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Snack & Ladder/Build Signed Android AAB (Play Store)")]
        public static string BuildSignedAndroidAab()
        {
            string defaultCredPath = Path.GetFullPath(Path.Combine("..", "Keys", "KEYSTORE_CREDENTIALS.txt"));
            string ksPath = Environment.GetEnvironmentVariable("SNACK_KEYSTORE_PATH");
            string alias = Environment.GetEnvironmentVariable("SNACK_KEY_ALIAS");
            string storePass = Environment.GetEnvironmentVariable("SNACK_KEYSTORE_PASS");
            string keyPass = Environment.GetEnvironmentVariable("SNACK_KEY_PASS");

            if (string.IsNullOrWhiteSpace(ksPath) && File.Exists(defaultCredPath))
            {
                foreach (string rawLine in File.ReadAllLines(defaultCredPath))
                {
                    if (rawLine.StartsWith("Keystore Path:")) ksPath = rawLine.Substring("Keystore Path:".Length).Trim();
                    else if (rawLine.StartsWith("Key Alias:")) alias = rawLine.Substring("Key Alias:".Length).Trim();
                    else if (rawLine.StartsWith("Store Password:")) storePass = rawLine.Substring("Store Password:".Length).Trim();
                    else if (rawLine.StartsWith("Key Password:")) keyPass = rawLine.Substring("Key Password:".Length).Trim();
                }
            }

            if (!string.IsNullOrWhiteSpace(ksPath) && !File.Exists(ksPath))
            {
                string siblingKeystore = Path.Combine(Path.GetDirectoryName(defaultCredPath) ?? string.Empty, Path.GetFileName(ksPath));
                if (File.Exists(siblingKeystore)) ksPath = siblingKeystore;
            }

            if (string.IsNullOrWhiteSpace(ksPath) || !File.Exists(ksPath))
            {
                throw new InvalidOperationException($"Upload keystore not found. Expected SNACK_KEYSTORE_PATH env var or {defaultCredPath}");
            }
            if (string.IsNullOrWhiteSpace(alias) || string.IsNullOrWhiteSpace(storePass) || string.IsNullOrWhiteSpace(keyPass))
            {
                throw new InvalidOperationException("Upload keystore alias/passwords missing.");
            }

            PrepareAndResolveAndroidForBuild();

            string outputDir = Path.GetFullPath("Builds/Android");
            Directory.CreateDirectory(outputDir);
            string aabFileName = $"TheSnackAndLadderMultiplayer_v{PlayerSettings.bundleVersion}_vc{PlayerSettings.Android.bundleVersionCode}.aab";
            string aabPath = Path.Combine(outputDir, aabFileName);

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    throw new InvalidOperationException("Failed to switch active build target to Android.");
                }
            }

            string[] scenes =
            {
                "Assets/Scenes/Boot/Boot.unity",
                "Assets/Scenes/MainMenu/MainMenu.unity",
                "Assets/Scenes/CharacterSelection/CharacterSelection.unity",
                "Assets/Scenes/Lobby/Lobby.unity",
                "Assets/Scenes/Gameplay/Gameplay.unity"
            };

            try
            {
                EditorUserBuildSettings.buildAppBundle = true;
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = ksPath;
                PlayerSettings.Android.keystorePass = storePass;
                PlayerSettings.Android.keyaliasName = alias;
                PlayerSettings.Android.keyaliasPass = keyPass;

                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = aabPath,
                    target = BuildTarget.Android,
                    options = BuildOptions.None
                };

                UnityEditor.Build.Reporting.BuildReport report = BuildPipeline.BuildPlayer(options);
                UnityEditor.Build.Reporting.BuildSummary summary = report.summary;

                if (summary.result != UnityEditor.Build.Reporting.BuildResult.Succeeded)
                {
                    throw new InvalidOperationException($"Android AAB build failed: {summary.result} ({summary.totalErrors} errors, {summary.totalWarnings} warnings).");
                }

                long fileSize = File.Exists(aabPath) ? new FileInfo(aabPath).Length : 0;
                return $"ANDROID_AAB_OK|Path={aabPath}|Bytes={fileSize}|Errors={summary.totalErrors}|Warnings={summary.totalWarnings}|Time={summary.totalTime.TotalSeconds:F1}s";
            }
            finally
            {
                // Never persist plaintext keystore credentials inside ProjectSettings.asset
                PlayerSettings.Android.keystorePass = string.Empty;
                PlayerSettings.Android.keyaliasPass = string.Empty;
                PlayerSettings.Android.useCustomKeystore = false;
                EditorUserBuildSettings.buildAppBundle = false;
                AssetDatabase.SaveAssets();
            }
        }

        /// <summary>
        /// Batch-mode entry point for CI/CLI signed Play Store AAB builds:
        /// Unity.exe -batchmode -nographics -quit -projectPath . -executeMethod SnackAndLadder.Editor.SnackProjectBuilder.BuildSignedAndroidAabBatch
        /// </summary>
        public static void BuildSignedAndroidAabBatch()
        {
            try
            {
                string summary = BuildSignedAndroidAab();
                Debug.Log($"[SnackProjectBuilder] {summary}");
                EditorApplication.Exit(0);
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SnackProjectBuilder] BuildSignedAndroidAabBatch FAILED: {ex}");
                EditorApplication.Exit(1);
            }
        }

        [MenuItem("Snack & Ladder/Prepare & Resolve Android Dependencies")]
        public static string PrepareAndResolveAndroidForBuild()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
                {
                    throw new InvalidOperationException("Failed to switch active build target to Android.");
                }
            }

            ConfigureMobilePlayerSettings();
            RegisterBuildScenes();
            string adMobSummary = AdMobEditorConfigurator.SyncAllAdMobAssets(logResult: true);
            string fbSummary = FirebaseNotificationEditorConfigurator.SyncFirebaseNotificationSetup(logResult: true);
            AssetDatabase.SaveAssets();

            // Invoke Unity External Dependency Manager Android Resolver if installed
            bool edmResolved = false;
            System.Type resolverType = null;
            foreach (System.Reflection.Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                resolverType = asm.GetType("GooglePlayServices.PlayServicesResolver", false);
                if (resolverType != null) break;
            }
            if (resolverType != null)
            {
                System.Reflection.MethodInfo resolveSync = resolverType.GetMethod(
                    "ResolveSync",
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static,
                    null,
                    new[] { typeof(bool) },
                    null);
                if (resolveSync != null)
                {
                    resolveSync.Invoke(null, new object[] { true });
                    edmResolved = true;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            string result = $"ANDROID_PREP_OK|Version={PlayerSettings.bundleVersion}|VersionCode={PlayerSettings.Android.bundleVersionCode}|EdmResolved={edmResolved}|{adMobSummary}|{fbSummary}";
            Debug.Log($"[SnackProjectBuilder] {result}");
            return result;
        }

        [MenuItem("Snack & Ladder/Validate iOS Build Readiness")]
        public static string ValidateIosBuildReadiness()
        {
            string iosId = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.iOS);
            ScriptingImplementation iosBackend = PlayerSettings.GetScriptingBackend(NamedBuildTarget.iOS);
            string minOs = PlayerSettings.iOS.targetOSVersionString;
            bool iosModuleInstalled = BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS);
            int enabledScenes = EditorBuildSettings.scenes.Length;
            return $"IOS_READINESS|ModuleInstalled={iosModuleInstalled}|BundleId={iosId}|Backend={iosBackend}|MinIOS={minOs}|Scenes={enabledScenes}|Note=Xcode signing requires macOS";
        }

        public static void EnsureTmpEssentials()
        {
            if (!AssetDatabase.IsValidFolder("Assets/TextMesh Pro"))
            {
                TMP_PackageResourceImporter.ImportResources(importEssentials: true, importExamples: false, interactive: false);
                AssetDatabase.Refresh();
            }
        }

        public static void ConfigureMobilePlayerSettings()
        {
            PlayerSettings.companyName = "Emperor Smart Solutions";
            PlayerSettings.productName = SnackPalette.GameDisplayName;
            PlayerSettings.bundleVersion = "1.1.3";

            // Android configuration (IL2CPP + ARM64, Min API 26 for Firebase BoM 35.3.0 + Unity 6.6)
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, BundleId);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;
            PlayerSettings.Android.bundleVersionCode = 5;

            // Use OpenGLES3 primary (with Vulkan secondary fallback and PreTransform disabled) to eliminate
            // the Unity 6 GameActivity + Vulkan PreTransform + URP Portrait->Landscape half-blank screen bug
            // while maintaining compatibility on Vulkan-only test devices and Play Pre-Launch emulators.
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.OpenGLES3, GraphicsDeviceType.Vulkan });
            PlayerSettings.vulkanEnablePreTransform = false;

            // iOS configuration (ready for macOS Xcode export)
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, BundleId);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
            PlayerSettings.iOS.targetOSVersionString = "15.0";
            PlayerSettings.iOS.buildNumber = "5";

            // Default orientation starts Portrait for Splash & Menus; Gameplay switches to Landscape cleanly
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.runInBackground = true;
            PlayerSettings.SplashScreen.backgroundColor = SnackPalette.CreamWarm;

            // Native App Launcher Icons: Android Adaptive (Bg + 66% safe-zone Fg), Round, Legacy (all 6 densities) + iOS + Default
            ConfigureNativeAppIcons();

            // Keep Google Mobile Ads & Firebase Notification configs synchronized on every mobile configure/build
            AdMobEditorConfigurator.SyncAllAdMobAssets(logResult: false);
            FirebaseNotificationEditorConfigurator.SyncFirebaseNotificationSetup(logResult: false);

            // Guarantee crisp 1.0 renderScale on both Mobile and PC URP assets via SerializedObject
            string[] rpGuids = AssetDatabase.FindAssets("t:RenderPipelineAsset", new[] { "Assets/Settings" });
            foreach (string guid in rpGuids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                UnityEngine.Object asset = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(path);
                if (asset == null) continue;
                var so = new SerializedObject(asset);
                SerializedProperty prop = so.FindProperty("m_RenderScale");
                if (prop != null && Mathf.Abs(prop.floatValue - 1.0f) > 0.001f)
                {
                    prop.floatValue = 1.0f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(asset);
                }
            }
        }

        private static void ConfigureNativeAppIcons()
        {
            const string legacyIconPath = "Assets/Art/UI/AppIcon_512.png";
            const string roundIconPath = "Assets/Art/UI/AppIcon_Round_512.png";
            const string adaptiveBgPath = "Assets/Art/UI/AppIcon_AdaptiveBackground.png";
            const string adaptiveFgPath = "Assets/Art/UI/AppIcon_AdaptiveForeground.png";

            ConfigureLauncherIconImporter(legacyIconPath, opaque: true);
            ConfigureLauncherIconImporter(roundIconPath, opaque: false);
            ConfigureLauncherIconImporter(adaptiveBgPath, opaque: true);
            ConfigureLauncherIconImporter(adaptiveFgPath, opaque: false);

            Texture2D legacyIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(legacyIconPath);
            Texture2D roundIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(roundIconPath) ?? legacyIcon;
            Texture2D adaptiveBg = AssetDatabase.LoadAssetAtPath<Texture2D>(adaptiveBgPath) ?? legacyIcon;
            Texture2D adaptiveFg = AssetDatabase.LoadAssetAtPath<Texture2D>(adaptiveFgPath) ?? legacyIcon;

            if (legacyIcon != null)
            {
                PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { legacyIcon }, IconKind.Any);
            }

            // Populate ALL supported Android Platform Icon kinds dynamically (Unity 6.6 deprecates
            // compile-time Legacy/Round enum refs in favor of Adaptive / GetSupportedIconKindsForPlatform)
            // so Unity never falls back to the default Unity cube or black adaptive background.
            PlatformIconKind[] androidKinds = PlayerSettings.GetSupportedIconKinds(NamedBuildTarget.Android);
            if (androidKinds != null)
            {
                foreach (PlatformIconKind kind in androidKinds)
                {
                    PlatformIcon[] icons = PlayerSettings.GetPlatformIcons(NamedBuildTarget.Android, kind);
                    if (icons == null || icons.Length == 0) continue;

                    for (int i = 0; i < icons.Length; i++)
                    {
                        if (icons[i].maxLayerCount >= 2 && adaptiveBg != null && adaptiveFg != null)
                        {
                            icons[i].SetTextures(new[] { adaptiveBg, adaptiveFg });
                        }
                        else if (legacyIcon != null)
                        {
                            Texture2D singleTex = kind.ToString().IndexOf("Round", StringComparison.OrdinalIgnoreCase) >= 0 && roundIcon != null
                                ? roundIcon
                                : legacyIcon;
                            icons[i].SetTexture(singleTex);
                        }
                    }

                    PlayerSettings.SetPlatformIcons(NamedBuildTarget.Android, kind, icons);
                    Debug.Log($"[SnackProjectBuilder] Configured Android platform icons: {kind} ({icons.Length} density slots).");
                }
            }
        }

        private static void ConfigureLauncherIconImporter(string assetPath, bool opaque)
        {
            if (!File.Exists(assetPath))
            {
                Debug.LogWarning($"[SnackProjectBuilder] Launcher icon asset missing on disk: {assetPath}");
                return;
            }
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
                importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            }
            if (importer == null) return;

            bool dirty = false;
            if (importer.textureType != TextureImporterType.Default) { importer.textureType = TextureImporterType.Default; dirty = true; }
            if (!importer.isReadable) { importer.isReadable = true; dirty = true; }
            if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
            if (importer.npotScale != TextureImporterNPOTScale.None) { importer.npotScale = TextureImporterNPOTScale.None; dirty = true; }
            if (importer.textureCompression != TextureImporterCompression.Uncompressed) { importer.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (importer.maxTextureSize != 512) { importer.maxTextureSize = 512; dirty = true; }

            TextureImporterAlphaSource desiredAlpha = opaque
                ? TextureImporterAlphaSource.None
                : TextureImporterAlphaSource.FromInput;
            if (importer.alphaSource != desiredAlpha) { importer.alphaSource = desiredAlpha; dirty = true; }
            if (importer.alphaIsTransparency != !opaque) { importer.alphaIsTransparency = !opaque; dirty = true; }

            if (dirty)
            {
                importer.SaveAndReimport();
            }
        }

        public static void ConfigureAllSpriteImporters()
        {
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Art", "Assets/Resources/UI" });
            foreach (string guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                // Keep Android/iOS launcher icon textures as uncompressed readable Default textures
                if (Path.GetFileName(path).StartsWith("AppIcon_", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                bool isLargeArt = path.Contains("Backgrounds") || path.Contains("GameTitleLogo");
                int targetMax = isLargeArt ? 1024 : 512;

                bool dirty = false;
                if (importer.textureType != TextureImporterType.Sprite) { importer.textureType = TextureImporterType.Sprite; dirty = true; }
                if (importer.spriteImportMode != SpriteImportMode.Single) { importer.spriteImportMode = SpriteImportMode.Single; dirty = true; }
                if (importer.mipmapEnabled) { importer.mipmapEnabled = false; dirty = true; }
                if (!importer.alphaIsTransparency) { importer.alphaIsTransparency = true; dirty = true; }
                if (Mathf.Abs(importer.spritePixelsPerUnit - 100f) > 0.1f) { importer.spritePixelsPerUnit = 100f; dirty = true; }
                if (importer.maxTextureSize != targetMax) { importer.maxTextureSize = targetMax; dirty = true; }

                if (dirty)
                {
                    importer.SaveAndReimport();
                }
            }
        }

        public static void GenerateWavAudioBank()
        {
            Directory.CreateDirectory("Assets/Audio/Music");
            Directory.CreateDirectory("Assets/Audio/SoundEffects");
            Directory.CreateDirectory("Assets/Resources/Audio/Music");
            Directory.CreateDirectory("Assets/Resources/Audio/SoundEffects");

            WriteWavPair("Music/SnackParlorBGM.wav", ProceduralSoundBank.GenerateCheerfulBgmSamples());
            WriteWavPair("SoundEffects/UiClick.wav", ProceduralSoundBank.GenerateUiClickSamples());
            WriteWavPair("SoundEffects/DiceRoll.wav", ProceduralSoundBank.GenerateDiceRollSamples());
            WriteWavPair("SoundEffects/DiceLand.wav", ProceduralSoundBank.GenerateDiceLandSamples());
            WriteWavPair("SoundEffects/TokenHop.wav", ProceduralSoundBank.GenerateTokenHopSamples());
            WriteWavPair("SoundEffects/LadderClimb.wav", ProceduralSoundBank.GenerateLadderClimbSamples());
            WriteWavPair("SoundEffects/SnakeSlide.wav", ProceduralSoundBank.GenerateSnakeSlideSamples());
            WriteWavPair("SoundEffects/Overshoot.wav", ProceduralSoundBank.GenerateOvershootSamples());
            WriteWavPair("SoundEffects/TurnChime.wav", ProceduralSoundBank.GenerateTurnChimeSamples());
            WriteWavPair("SoundEffects/WinFanfare.wav", ProceduralSoundBank.GenerateWinFanfareSamples());
        }

        private static void WriteWavPair(string relativePath, float[] samples)
        {
            WriteWavFile(Path.Combine("Assets/Audio", relativePath), samples, ProceduralSoundBank.SampleRate);
            WriteWavFile(Path.Combine("Assets/Resources/Audio", relativePath), samples, ProceduralSoundBank.SampleRate);
        }

        private static void WriteWavFile(string path, float[] samples, int sampleRate)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                int byteRate = sampleRate * 2;
                int dataSize = samples.Length * 2;
                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                bw.Write(36 + dataSize);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
                bw.Write(16);
                bw.Write((short)1); // PCM
                bw.Write((short)1); // Mono
                bw.Write(sampleRate);
                bw.Write(byteRate);
                bw.Write((short)2);
                bw.Write((short)16);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
                bw.Write(dataSize);

                for (int i = 0; i < samples.Length; i++)
                {
                    short val = (short)Mathf.Clamp(Mathf.RoundToInt(samples[i] * 32767f), -32768, 32767);
                    bw.Write(val);
                }
            }
        }

        private static BoardConfigSO CreateOrUpdateBoardConfig()
        {
            const string path = "Assets/ScriptableObjects/BoardConfigurations/DefaultBoardConfig.asset";
            BoardConfigSO asset = AssetDatabase.LoadAssetAtPath<BoardConfigSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<BoardConfigSO>();
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.PopulateClassicDefaults();
            EditorUtility.SetDirty(asset);

            // Mirror to Resources for standalone runtime fallback
            const string resPath = "Assets/Resources/DefaultBoardConfig.asset";
            BoardConfigSO resAsset = AssetDatabase.LoadAssetAtPath<BoardConfigSO>(resPath);
            if (resAsset == null)
            {
                resAsset = ScriptableObject.CreateInstance<BoardConfigSO>();
                AssetDatabase.CreateAsset(resAsset, resPath);
            }
            resAsset.PopulateClassicDefaults();
            EditorUtility.SetDirty(resAsset);
            return asset;
        }

        private static GameSettingsSO CreateOrUpdateGameSettings()
        {
            const string path = "Assets/ScriptableObjects/GameSettings/DefaultGameSettings.asset";
            GameSettingsSO asset = AssetDatabase.LoadAssetAtPath<GameSettingsSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<GameSettingsSO>();
                AssetDatabase.CreateAsset(asset, path);
            }
            EditorUtility.SetDirty(asset);

            const string resPath = "Assets/Resources/DefaultGameSettings.asset";
            GameSettingsSO resAsset = AssetDatabase.LoadAssetAtPath<GameSettingsSO>(resPath);
            if (resAsset == null)
            {
                resAsset = ScriptableObject.CreateInstance<GameSettingsSO>();
                AssetDatabase.CreateAsset(resAsset, resPath);
            }
            EditorUtility.SetDirty(resAsset);
            return asset;
        }

        private static List<CharacterConfigSO> CreateOrUpdateCharacters()
        {
            Directory.CreateDirectory("Assets/Resources/Characters");
            var list = new List<CharacterConfigSO>(4);

            list.Add(CreateCharacter("BurgerBuddy", SnackCharacterId.BurgerBuddy, "Burger Buddy", "Sizzling & Unstoppable!",
                SnackPalette.CoralRed, SnackPalette.CoralRedDark,
                "Assets/Art/Characters/BurgerBuddy_Portrait.jpg", "Assets/Art/Characters/BurgerBuddy_Token.png"));

            list.Add(CreateCharacter("DonutDude", SnackCharacterId.DonutDude, "Donut Dude", "Sweet & Speedy Sprinkles!",
                SnackPalette.SkyBlue, SnackPalette.SkyBlueDark,
                "Assets/Art/Characters/DonutDude_Portrait.jpg", "Assets/Art/Characters/DonutDude_Token.png"));

            list.Add(CreateCharacter("FrenchFry", SnackCharacterId.FrenchFry, "French Fry", "Crispy Golden Sprinter!",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark,
                "Assets/Art/Characters/FrenchFry_Portrait.jpg", "Assets/Art/Characters/FrenchFry_Token.png"));

            list.Add(CreateCharacter("PizzaPop", SnackCharacterId.PizzaPop, "Pizza Pop", "Extra Cheese, Extra Luck!",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark,
                "Assets/Art/Characters/PizzaPop_Portrait.jpg", "Assets/Art/Characters/PizzaPop_Token.png"));

            return list;
        }

        private static CharacterConfigSO CreateCharacter(
            string fileBase, SnackCharacterId id, string displayName, string tagline,
            Color primary, Color accent, string portraitPath, string tokenPath)
        {
            string mainPath = $"Assets/ScriptableObjects/Characters/{fileBase}.asset";
            string resPath = $"Assets/Resources/Characters/{fileBase}.asset";
            Sprite portrait = AssetDatabase.LoadAssetAtPath<Sprite>(portraitPath);
            Sprite token = AssetDatabase.LoadAssetAtPath<Sprite>(tokenPath);

            CharacterConfigSO main = UpsertCharacterAsset(mainPath, id, displayName, tagline, primary, accent, portrait, token);
            UpsertCharacterAsset(resPath, id, displayName, tagline, primary, accent, portrait, token);
            return main;
        }

        private static CharacterConfigSO UpsertCharacterAsset(
            string path, SnackCharacterId id, string displayName, string tagline,
            Color primary, Color accent, Sprite portrait, Sprite token)
        {
            CharacterConfigSO asset = AssetDatabase.LoadAssetAtPath<CharacterConfigSO>(path);
            if (asset == null)
            {
                asset = ScriptableObject.CreateInstance<CharacterConfigSO>();
                AssetDatabase.CreateAsset(asset, path);
            }
            asset.CharacterId = id;
            asset.DisplayName = displayName;
            asset.Tagline = tagline;
            asset.PrimaryColor = primary;
            asset.AccentColor = accent;
            asset.PortraitSprite = portrait;
            asset.TokenSprite = token;
            EditorUtility.SetDirty(asset);
            return asset;
        }

        private static BoardCell CreateOrUpdateBoardCellPrefab()
        {
            const string path = "Assets/Prefabs/Board/BoardCell.prefab";
            var temp = new GameObject("BoardCell");
            var cell = temp.AddComponent<BoardCell>();
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, path);
            UnityEngine.Object.DestroyImmediate(temp);
            return saved.GetComponent<BoardCell>();
        }

        private static PlayerToken CreateOrUpdatePlayerTokenPrefab()
        {
            const string path = "Assets/Prefabs/Players/PlayerToken.prefab";
            var temp = new GameObject("PlayerToken");
            temp.AddComponent<PlayerToken>();
            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, path);
            UnityEngine.Object.DestroyImmediate(temp);
            return saved.GetComponent<PlayerToken>();
        }

        private static ServerMatchAuthority CreateOrUpdateServerAuthorityPrefab(BoardConfigSO boardConfig, GameSettingsSO gameSettings)
        {
            // Keep ONE single canonical prefab asset so Host & Client always share identical GlobalObjectIdHash
            const string legacyDuplicate = "Assets/Prefabs/Board/ServerMatchAuthority.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(legacyDuplicate) != null)
            {
                AssetDatabase.DeleteAsset(legacyDuplicate);
            }

            const string canonicalPath = "Assets/Resources/ServerMatchAuthority.prefab";
            var temp = new GameObject("ServerMatchAuthority");
            temp.AddComponent<NetworkObject>();
            var auth = temp.AddComponent<ServerMatchAuthority>();
            auth.SetConfigReferences(boardConfig, gameSettings);

            GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, canonicalPath);
            UnityEngine.Object.DestroyImmediate(temp);
            return saved.GetComponent<ServerMatchAuthority>();
        }

        private static NetworkPrefabsList CreateOrUpdateNetworkPrefabsList(GameObject authorityPrefab)
        {
            const string path = "Assets/ScriptableObjects/GameSettings/SnackNetworkPrefabs.asset";
            NetworkPrefabsList list = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>(path);
            if (list == null)
            {
                list = ScriptableObject.CreateInstance<NetworkPrefabsList>();
                AssetDatabase.CreateAsset(list, path);
            }
            // Clear any stale entries and add only the single canonical ServerMatchAuthority prefab
            for (int i = list.PrefabList.Count - 1; i >= 0; i--)
            {
                var entry = list.PrefabList[i];
                if (entry.Prefab == null || entry.Prefab != authorityPrefab)
                {
                    list.Remove(entry);
                }
            }
            if (!list.Contains(authorityPrefab))
            {
                list.Add(new NetworkPrefab { Prefab = authorityPrefab });
            }
            EditorUtility.SetDirty(list);
            return list;
        }

        private static TMP_FontAsset CreateOrUpdateGameFontAsset()
        {
            Directory.CreateDirectory("Assets/Resources/Fonts");
            const string outPath = "Assets/Resources/Fonts/SnackGameFont SDF.asset";
            TMP_FontAsset existing = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(outPath);
            if (existing != null && existing.atlasTexture != null && existing.material != null)
            {
                return existing;
            }

            Font sourceTtf = AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Baloo2-ExtraBold.ttf")
                ?? AssetDatabase.LoadAssetAtPath<Font>("Assets/Fonts/Fredoka-Bold.ttf");
            if (sourceTtf == null)
            {
                return SnackUiFactory.GetSafeFont();
            }

            TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
                sourceTtf,
                90,
                9,
                UnityEngine.TextCore.LowLevel.GlyphRenderMode.SDFAA,
                1024,
                1024,
                AtlasPopulationMode.Dynamic,
                enableMultiAtlasSupport: false);

            if (fontAsset == null)
            {
                return SnackUiFactory.GetSafeFont();
            }

            fontAsset.name = "SnackGameFont SDF";
            // Pre-populate full ASCII printable set + UI symbols so Android IL2CPP builds never miss a glyph
            const string preloadChars =
                "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789" +
                " !@#$%^&*()-_=+[]{}|;:'\",.<>/?~`—•★";
            fontAsset.TryAddCharacters(preloadChars, out _);

            if (existing != null)
            {
                AssetDatabase.DeleteAsset(outPath);
            }

            AssetDatabase.CreateAsset(fontAsset, outPath);
            if (fontAsset.atlasTexture != null)
            {
                fontAsset.atlasTexture.name = "SnackGameFont SDF Atlas";
                AssetDatabase.AddObjectToAsset(fontAsset.atlasTexture, fontAsset);
            }
            if (fontAsset.material != null)
            {
                fontAsset.material.name = "SnackGameFont SDF Material";
                AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
            }
            EditorUtility.SetDirty(fontAsset);
            AssetDatabase.SaveAssets();
            return fontAsset;
        }

        private static void BuildBootScene()
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Camera cam = Create2DCamera("Main Camera", SnackPalette.CreamWarm);
            CreateInputSystemEventSystem();

            Canvas canvas = CreateMobileCanvas("BootCanvas", cam, new Vector2(1080f, 1920f));
            AddBackdropImage(canvas.transform, "Assets/Art/Backgrounds/SnackTabletopBackdrop.jpg");

            var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(SafeAreaFitter));
            safeGo.transform.SetParent(canvas.transform, false);
            SnackUiFactory.StretchFull(safeGo.GetComponent<RectTransform>());

            Sprite emblemSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/AppLogoEmblem.png")
                ?? AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/AppLogoEmblem.jpg");
            Sprite titleLogo = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/GameTitleLogo.png");

            var controller = canvas.gameObject.AddComponent<SplashScreenController>();
            controller.SetSprites(emblemSprite, titleLogo);
            controller.BuildSplashUi(landscape: true);

            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Boot/Boot.unity");
        }

        private static void BuildMainMenuScene(List<CharacterConfigSO> characters)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Camera cam = Create2DCamera("Main Camera", SnackPalette.CreamWarm);
            CreateInputSystemEventSystem();

            Canvas canvas = CreateMobileCanvas("MainMenuCanvas", cam, new Vector2(1080f, 1920f));
            AddBackdropImage(canvas.transform, "Assets/Art/Backgrounds/SnackTabletopBackdrop.jpg");

            var flow = canvas.gameObject.AddComponent<MainMenuFlowController>();
            flow.SetArtReferences(
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Backgrounds/SnackTabletopBackdrop.jpg"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/AppLogoEmblem.png")
                    ?? AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/AppLogoEmblem.jpg"),
                characters,
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/GameTitleLogo.png"));

            EditorSceneManager.SaveScene(scene, "Assets/Scenes/MainMenu/MainMenu.unity");
        }

        private static void BuildCharacterSelectionScene(List<CharacterConfigSO> characters)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Camera cam = Create2DCamera("Main Camera", SnackPalette.CreamWarm);
            CreateInputSystemEventSystem();

            Canvas canvas = CreateMobileCanvas("CharacterSelectionCanvas", cam, new Vector2(1080f, 1920f));
            AddBackdropImage(canvas.transform, "Assets/Art/Backgrounds/SnackTabletopBackdrop.jpg");

            var flow = canvas.gameObject.AddComponent<CharacterSetupFlowController>();
            flow.SetCharacters(characters);

            EditorSceneManager.SaveScene(scene, "Assets/Scenes/CharacterSelection/CharacterSelection.unity");
        }

        private static void BuildOnlineLobbyScene(NetworkPrefabsList networkPrefabs)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Camera cam = Create2DCamera("Main Camera", SnackPalette.CreamWarm);
            CreateInputSystemEventSystem();

            // Persistent NGO NetworkManager + UnityTransport + MultiplayerManager
            var netGo = new GameObject("NetworkAndMultiplayerRoot");
            var transport = netGo.AddComponent<UnityTransport>();
            var netManager = netGo.AddComponent<NetworkManager>();
            netManager.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport,
                EnableSceneManagement = true
            };
            if (networkPrefabs != null)
            {
                netManager.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(networkPrefabs);
            }
            netGo.AddComponent<MultiplayerManager>();

            Canvas canvas = CreateMobileCanvas("LobbyCanvas", cam, new Vector2(1080f, 1920f));
            AddBackdropImage(canvas.transform, "Assets/Art/Backgrounds/SnackTabletopBackdrop.jpg");
            canvas.gameObject.AddComponent<OnlineLobbyFlowController>();

            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Lobby/Lobby.unity");
        }

        private static void BuildGameplayScene(
            BoardConfigSO boardConfig,
            GameSettingsSO gameSettings,
            List<CharacterConfigSO> characters,
            BoardCell cellPrefab,
            PlayerToken tokenPrefab,
            ServerMatchAuthority authorityPrefab,
            TMP_FontAsset gameFont)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            Camera cam = Create2DCamera("Main Camera", SnackPalette.CreamWarm);
            cam.orthographicSize = 6.8f;
            var camFitter = cam.gameObject.AddComponent<BoardCameraFitter>();

            CreateInputSystemEventSystem();

            // Tabletop Backdrop behind the 2.5D board in World Space
            Sprite bgSprite = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Backgrounds/SnackTabletopBackdrop.jpg");
            if (bgSprite != null)
            {
                var bgGo = new GameObject("TabletopBackdrop");
                bgGo.transform.position = new Vector3(0f, 0f, 4f);
                var bgSr = bgGo.AddComponent<SpriteRenderer>();
                bgSr.sprite = bgSprite;
                bgSr.sortingOrder = -50;
                float scale = 34f / Mathf.Max(1f, bgSprite.bounds.size.x);
                bgGo.transform.localScale = Vector3.one * scale;
            }

            // World Board Hierarchy
            var worldRoot = new GameObject("BoardWorld");
            var boardManager = worldRoot.AddComponent<BoardManager>();

            var laddersGo = new GameObject("LadderManager");
            laddersGo.transform.SetParent(worldRoot.transform, false);
            var ladderManager = laddersGo.AddComponent<LadderManager>();
            ladderManager.SetLadderSprite(AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Ladders/WoodenLadder.png"));

            var snakesGo = new GameObject("SnakeManager");
            snakesGo.transform.SetParent(worldRoot.transform, false);
            var snakeManager = snakesGo.AddComponent<SnakeManager>();
            Sprite[] snakeHeads =
            {
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Snakes/SnakeHead_Emerald.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Snakes/SnakeHead_Purple.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Snakes/SnakeHead_Coral.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Snakes/SnakeHead_Teal.png"),
                AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/Snakes/SnakeHead_Orange.png")
            };
            snakeManager.SetSnakeHeadSprites(snakeHeads);

            TMP_FontAsset safeFont = gameFont
                ?? AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Resources/Fonts/SnackGameFont SDF.asset")
                ?? AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset")
                ?? SnackUiFactory.GetSafeFont();
            boardManager.SetReferences(boardConfig, cellPrefab, ladderManager, snakeManager, null, null, safeFont);

            // Gameplay Systems Container
            var systemsGo = new GameObject("GameplaySystems");
            var playerManager = systemsGo.AddComponent<PlayerManager>();
            var tokensContainer = new GameObject("PlayerTokens");
            tokensContainer.transform.SetParent(worldRoot.transform, false);
            playerManager.SetReferences(characters, tokenPrefab, tokensContainer.transform);

            var diceManager = systemsGo.AddComponent<DiceManager>();
            var turnManager = systemsGo.AddComponent<TurnManager>();
            var aiController = systemsGo.AddComponent<AIPlayerController>();
            systemsGo.AddComponent<AnimationManager>();
            var localController = systemsGo.AddComponent<LocalGameController>();
            var onlineController = systemsGo.AddComponent<OnlineGameController>();

            // Landscape Gameplay HUD Canvas (ScreenSpaceCamera renders cleanly in all captures!)
            Canvas hudCanvas = CreateMobileCanvas("GameplayHUDCanvas", cam, new Vector2(1920f, 1080f));
            hudCanvas.planeDistance = 5f;
            hudCanvas.sortingOrder = 100;
            var hudController = hudCanvas.gameObject.AddComponent<GameplayHudController>();

            Sprite[] diceSprites = new Sprite[6];
            for (int i = 0; i < 6; i++)
            {
                diceSprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>($"Assets/Art/Dice/DiceFace_{i + 1}.png");
            }

            var bootstrapper = systemsGo.AddComponent<GameplaySceneBootstrapper>();
            bootstrapper.SetReferences(
                boardManager, snakeManager, ladderManager, playerManager,
                diceManager, turnManager, aiController, localController,
                onlineController, authorityPrefab,
                hudController, camFitter, gameSettings, diceSprites);

            // Pre-build board in Edit Mode so the Scene View shows the full 10x10 board immediately!
            boardManager.BuildBoard();

            EditorSceneManager.SaveScene(scene, "Assets/Scenes/Gameplay/Gameplay.unity");
        }

        private static void RegisterBuildScenes()
        {
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene("Assets/Scenes/Boot/Boot.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/MainMenu/MainMenu.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/CharacterSelection/CharacterSelection.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/Lobby/Lobby.unity", true),
                new EditorBuildSettingsScene("Assets/Scenes/Gameplay/Gameplay.unity", true)
            };
        }

        private static Camera Create2DCamera(string camName, Color bgColor)
        {
            var camGo = new GameObject(camName);
            camGo.tag = "MainCamera";
            camGo.transform.position = new Vector3(0f, 0f, -10f);
            var cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6.0f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = bgColor;
            camGo.AddComponent<AudioListener>();
            return cam;
        }

        private static void CreateInputSystemEventSystem()
        {
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        private static Canvas CreateMobileCanvas(string canvasName, Camera cam, Vector2 referenceResolution)
        {
            var canvasGo = new GameObject(canvasName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 6f;

            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = referenceResolution;
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            scaler.matchWidthOrHeight = 0.5f;
            return canvas;
        }

        private static void AddBackdropImage(Transform canvasTransform, string spritePath)
        {
            var bgGo = new GameObject("BackdropImage", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(AspectRatioFitter));
            bgGo.transform.SetParent(canvasTransform, false);
            SnackUiFactory.StretchFull(bgGo.GetComponent<RectTransform>());
            var img = bgGo.GetComponent<UnityEngine.UI.Image>();
            Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(spritePath);
            img.sprite = sp;
            img.preserveAspect = false;
            img.color = Color.white;
            img.raycastTarget = false;
            var arf = bgGo.GetComponent<AspectRatioFitter>();
            arf.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            arf.aspectRatio = (sp != null && sp.rect.height > 0f) ? (sp.rect.width / sp.rect.height) : (16f / 9f);
        }
    }
}
