#if ESS_MULTIGAME_NOTIFICATIONS
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ESS.MultiGameNotifications.Core;
using ESS.MultiGameNotifications.Models;
using ESS.MultiGameNotifications.Networking;
using ESS.MultiGameNotifications.Utilities;
using SnackAndLadder.Analytics;
using SnackAndLadder.Core;
using SnackAndLadder.Notifications;
using SnackAndLadder.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ESS.GamePush
{
    /// <summary>
    /// The Snack &amp; Ladder Multiplayer (Game #9) bootstrap for the shared ESS Multi-Game Push Notifications SDK
    /// (com.ess.multigame-notifications v1.1.0).
    /// Connects FID registration, Play Integrity App Check attestation, central ESS backend sync,
    /// foreground in-app toast banners, and allowlisted deep-link routing cleanly with FirebaseNotificationManager.
    /// Android only at runtime (the SDK safely no-ops in Unity Editor / non-Android platforms).
    /// </summary>
    public static class ESSGamePushBootstrap
    {
        // ======================= GAME #9 PER-GAME CONSTANTS =======================
        public const string GameDisplayName       = "The Snack & Ladder Multiplayer";
        public const string ExpectedPackageName   = FirebaseNotificationConfigData.DefaultAndroidPackageName;
        public const string ExpectedFirebaseAppId = FirebaseNotificationConfigData.DefaultFirebaseAndroidAppId;
        public const string DefaultChannelId      = FirebaseNotificationConfigData.DefaultChannelId;
        public const string DefaultChannelName    = FirebaseNotificationConfigData.DefaultChannelName;
        public const string GameDeepLinkScheme    = FirebaseNotificationConfigData.DefaultDeepLinkScheme;

        // Shared central ESS infrastructure (same across all approved ESS games)
        public const string CentralFirebaseProjectId = FirebaseNotificationConfigData.DefaultFirebaseProjectId;
        public const string CentralBackendBaseUrl    = FirebaseNotificationConfigData.CentralPushApiBaseUrl;

        private const string SettingsNotificationsPrefKey = "snl_notifications";

        private static ESSNotificationSettings _runtimeSettings;
        private static bool _initialized;

        public static ESSNotificationSettings RuntimeSettings => _runtimeSettings;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void InitializePushNotifications()
        {
#if !UNITY_ANDROID || UNITY_EDITOR
            // Push registration runs strictly on real Android devices (zero fake registrations in Editor).
            return;
#else
            if (_initialized) return;
            _initialized = true;

            _runtimeSettings = ScriptableObject.CreateInstance<ESSNotificationSettings>();
            ApplySnackAndLadderSettings(_runtimeSettings);
#if DEVELOPMENT_BUILD
            _runtimeSettings.EnableDebugLogging = true;
#endif
            // Respect the player's saved Settings -> Notifications ON/OFF choice immediately on startup.
            bool userNotificationsEnabled = PlayerPrefs.GetInt(SettingsNotificationsPrefKey, 1) == 1;
            _runtimeSettings.EnableBackendRegistration = userNotificationsEnabled;

            IESSAttestationProvider attestationProvider = null;

#if DEVELOPMENT_BUILD
            // Compiled ONLY into local Development QA builds; stripped from Play Store release AABs.
            // Never commit `ess_pilot_dev_override.json` or leave it inside Assets/Resources/.
            TextAsset devOverride = Resources.Load<TextAsset>("ess_pilot_dev_override");
            if (devOverride != null && !string.IsNullOrWhiteSpace(devOverride.text))
            {
                Dictionary<string, object> parsed = ESSJsonCodec.ParseObject(devOverride.text, out _);
                string tunnelUrl = ESSJsonCodec.GetString(parsed, "backendBaseUrl");
                string devToken  = ESSJsonCodec.GetString(parsed, "devAttestationToken");
                if (!string.IsNullOrWhiteSpace(tunnelUrl) && tunnelUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                {
                    _runtimeSettings.BackendBaseUrl = tunnelUrl.Trim();
                    ESSNotificationLogger.Info($"{GameDisplayName} [DEV]: Using QA HTTPS backend {_runtimeSettings.BackendBaseUrl}");
                }
                if (!string.IsNullOrWhiteSpace(devToken))
                {
                    attestationProvider = new DevQaAttestationProvider(devToken.Trim());
                }
            }
#endif

            ESSNotificationManager manager = ESSNotificationManager.EnsureInstance(_runtimeSettings, autoInitialize: false);

            manager.OnRegistrationUpdated += HandleRegistrationUpdated;
            manager.OnRegistrationFailed += HandleRegistrationFailed;
            manager.OnForegroundNotification += HandleForegroundNotification;
            manager.OnNotificationOpened += HandleNotificationOpened;
            manager.OnDeepLinkRequested += HandleDeepLinkRequested;
            manager.OnPermissionChanged += HandlePermissionChanged;

            // Async, non-blocking startup. Play Integrity App Check is auto-wired by SDK v1.1.0.
            _ = InitializeManagerAsync(manager, _runtimeSettings, attestationProvider);
#endif
        }

        /// <summary>
        /// Single source of truth for Game #9 push settings (used at runtime, by the Editor helper, and by EditMode tests).
        /// </summary>
        public static void ApplySnackAndLadderSettings(ESSNotificationSettings s)
        {
            if (s == null) return;

            s.GameDisplayName               = GameDisplayName;
            s.ExpectedPackageName           = ExpectedPackageName;
            s.ExpectedFirebaseProjectId     = CentralFirebaseProjectId;
            s.ExpectedFirebaseAppId         = ExpectedFirebaseAppId;

            s.BackendBaseUrl                = CentralBackendBaseUrl;
            s.RegistrationEndpointPath      = "/api/v1/installations/register";
            s.RevocationEndpointPath        = "/api/v1/installations/revoke";
            s.TelemetryEndpointPath         = "/api/v1/events/ingest";
            s.AllowCleartextHttpInDevBuilds = false;
            s.RequestTimeoutSeconds         = 15;

            s.EnableNotifications           = true;
            s.EnableBackendRegistration     = true;
            s.EnableTelemetryReporting      = true;
            s.EnableDebugLogging            = false;
            s.ProviderPreference            = ESSPushProviderPreference.NativeAndroidFidBridge;

            // Production Play Integrity App Check (zero static secrets inside APK/AAB)
            s.EnablePlayIntegrityAppCheck   = true;
            s.AllowDebugAppCheckInDevBuilds = false;

            // ManualOnly: FirebaseNotificationManager presents the polite just-in-time modal in Main Lobby
            // (after onboarding + 1 completed match) and Settings -> Notifications toggle with zero on-load nagging.
            s.PermissionPromptMode          = ESSPermissionPromptMode.ManualOnly;
            s.DefaultChannelId              = DefaultChannelId;
            s.DefaultChannelName            = DefaultChannelName;
            s.DefaultChannelDescription     = FirebaseNotificationConfigData.DefaultChannelDescription;
            s.AllowedDeepLinkSchemes        = new[] { "essgame", GameDeepLinkScheme, "https" };
            s.ReservedNonPushDeepLinkPrefixes = new[] { "carromclash://oauth" };
            s.MaxRetryAttempts              = 5;
            s.InitialRetryDelaySeconds      = 5f;
            s.MaxRetryDelaySeconds          = 300f;
        }

        /// <summary>
        /// Called by FirebaseNotificationManager when the player toggles Settings -> Notifications ON/OFF.
        /// Syncs clean FID backend registration or revocation without leaving stale device records.
        /// </summary>
        public static void SyncUserOptInState(bool enabled)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            ESSNotificationManager manager = ESSNotificationManager.Instance;
            if (manager == null) return;

            if (enabled)
            {
                if (_runtimeSettings != null)
                {
                    _runtimeSettings.EnableBackendRegistration = true;
                }
                _ = manager.RegisterInstallationAsync();
            }
            else
            {
                if (_runtimeSettings != null)
                {
                    _runtimeSettings.EnableBackendRegistration = true;
                }
                _ = RevokeThenPauseRegistrationAsync(manager);
            }
#endif
        }

        /// <summary>
        /// Called by FirebaseNotificationManager after Android 13+ POST_NOTIFICATIONS permission is granted
        /// so the central ESS push backend immediately receives permissionState = GRANTED.
        /// </summary>
        public static void NotifyPermissionGranted()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            ESSNotificationManager manager = ESSNotificationManager.Instance;
            if (manager == null || !manager.IsInitialized) return;
            if (_runtimeSettings != null)
            {
                _runtimeSettings.EnableBackendRegistration = true;
            }
            _ = manager.RegisterInstallationAsync();
#endif
        }

        public static void RequestPermissionAtGoodMoment()
        {
            ESSNotificationManager.Instance?.RequestNotificationPermission();
        }

        private static async Task InitializeManagerAsync(
            ESSNotificationManager manager,
            ESSNotificationSettings settings,
            IESSAttestationProvider attestationProvider)
        {
            ESSNotificationResult res = await manager.InitializeAsync(settings, attestationProvider);
            if (res != null && res.Success)
            {
                FirebaseNotificationManager.Instance?.NotifyEssSdkInitialized(true);
            }
            else
            {
                ESSNotificationLogger.Warn($"{GameDisplayName} push init deferred: [{res?.Code}] {res?.Message}");
            }
        }

        private static async Task RevokeThenPauseRegistrationAsync(ESSNotificationManager manager)
        {
            try
            {
                await manager.UnregisterInstallationAsync();
            }
            catch (Exception ex)
            {
                ESSNotificationLogger.Warn($"{GameDisplayName} push revocation warning: {ex.Message}");
            }
            finally
            {
                if (_runtimeSettings != null)
                {
                    _runtimeSettings.EnableBackendRegistration = false;
                }
            }
        }

        private static void HandleRegistrationUpdated(ESSProviderRegistration reg)
        {
            if (reg == null) return;
            ESSNotificationLogger.Info(
                $"{GameDisplayName} push registered ({reg.RegistrationType}, {ESSNotificationLogger.MaskIdentifier(reg.Identifier)}).");
            FirebaseNotificationManager.Instance?.HandleEssRegistrationUpdated(reg.Identifier, reg.RegistrationType.ToString());
        }

        private static void HandleRegistrationFailed(ESSNotificationResult err)
        {
            ESSNotificationLogger.Warn($"{GameDisplayName} push registration deferred: [{err?.Code}] {err?.Message}");
        }

        private static void HandleForegroundNotification(ESSNotificationPayload payload)
        {
            if (payload == null) return;
            ESSNotificationLogger.Info($"{GameDisplayName} foreground push: {payload.Title}");

            if (FirebaseNotificationManager.Instance != null)
            {
                FirebaseNotificationManager.Instance.HandleEssForegroundNotification(
                    payload.Title,
                    payload.Body,
                    payload.RawData);
                return;
            }

            string toast = NotificationPermissionPolicy.FormatForegroundToast(payload.Title, payload.Body);
            if (!string.IsNullOrEmpty(toast))
            {
                UIManager.Instance?.ShowToast(toast, 3.8f);
            }
        }

        private static void HandleNotificationOpened(ESSNotificationPayload payload)
        {
            if (payload == null) return;
            ESSNotificationLogger.Info($"{GameDisplayName} opened from push campaign '{payload.CampaignId}'.");
            AnalyticsManager.Instance?.TrackPushOpened(payload.CampaignId);
        }

        private static void HandleDeepLinkRequested(string deepLink, ESSNotificationPayload payload)
        {
            if (string.IsNullOrWhiteSpace(deepLink)) return;
            ESSNotificationLogger.Info($"{GameDisplayName} validated push deep link: {deepLink}");

            // Never interrupt an active gameplay match with a push deep-link scene switch.
            if (string.Equals(SceneManager.GetActiveScene().name, GameManager.SceneGameplay, StringComparison.Ordinal))
            {
                return;
            }

            string lower = deepLink.Trim().ToLowerInvariant();
            if (lower.Contains("://online") || lower.Contains("/online"))
            {
                GameManager.Instance?.LoadOnlineLobby();
            }
            else if (lower.Contains("://play") || lower.Contains("://lobby") || lower.Contains("/lobby"))
            {
                GameManager.Instance?.LoadMainMenu(AppScreenId.MainLobby);
            }
        }

        private static void HandlePermissionChanged(ESSNotificationPermissionState state)
        {
            FirebaseNotificationManager.Instance?.NotifyEssPermissionChanged();
        }

#if DEVELOPMENT_BUILD && UNITY_ANDROID && !UNITY_EDITOR
        private sealed class DevQaAttestationProvider : IESSAttestationProvider
        {
            private readonly string _token;

            public DevQaAttestationProvider(string token) => _token = token;

            public Task<ESSAttestationProof> GetAttestationProofAsync(string packageName, CancellationToken cancellationToken)
            {
                return Task.FromResult(new ESSAttestationProof
                {
                    HeaderName   = "X-ESS-Dev-Attestation",
                    TokenValue   = _token,
                    ProviderType = "DEV_PILOT"
                });
            }
        }
#endif
    }
}
#endif
