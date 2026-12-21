using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UnityEngine;
using SnackAndLadder.Core;
using SnackAndLadder.Saving;
using SnackAndLadder.Settings;
using SnackAndLadder.UI;

#if UNITY_ANDROID
using UnityEngine.Android;
#endif

#if SNACK_FIREBASE_MESSAGING
using Firebase;
using Firebase.Messaging;
#endif

#if ESS_MULTIGAME_NOTIFICATIONS
using ESS.GamePush;
using ESS.MultiGameNotifications.Core;
#endif

namespace SnackAndLadder.Notifications
{
    public sealed class IncomingPushNotification
    {
        public string Title;
        public string Body;
        public Dictionary<string, string> Data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Persistent Firebase Cloud Messaging (FCM) push notification manager for The Snack &amp; Ladder Multiplayer.
    /// Features:
    /// - Creates Android 8.0+ branded notification channel (ess_snack_ladder_alerts) with Snack Orange accent
    /// - Enforces just-in-time Android 13+ (API 33+) POST_NOTIFICATIONS runtime permission (zero on-load nagging)
    /// - Syncs Settings Notifications ON/OFF toggle with FCM topic subscriptions (all_players, android_players)
    /// - Displays clean in-app toast banners when push messages arrive in foreground
    /// - Compiles and runs gracefully before FirebaseMessaging SDK or Assets/google-services.json is imported
    /// </summary>
    public sealed class FirebaseNotificationManager : MonoBehaviour
    {
        public static FirebaseNotificationManager Instance { get; private set; }

        private const string AndroidPostNotificationsPermission = "android.permission.POST_NOTIFICATIONS";
        private const string PrefKeyPromptsShown = "snl_notif_prompts_shown";
        private const string PrefKeyLastPromptUtc = "snl_notif_last_prompt_utc";
        private const string PrefKeyUserExplicitDisable = "snl_notif_user_disabled";

        [SerializeField] private FirebaseNotificationConfigSO configAsset;

#pragma warning disable 0067, 0649
        public event Action<string> OnFcmTokenUpdated;
        public event Action<IncomingPushNotification> OnNotificationReceived;
        public event Action OnNotificationStateChanged;

        private FirebaseNotificationConfigData _config;
        private NotificationPermissionPolicy _policy;
        private NotificationPermissionModal _permissionModal;
        private readonly ConcurrentQueue<Action> _mainThreadActions = new ConcurrentQueue<Action>();

        private bool _firebaseReady;
        private bool _firebaseInitializing;
        private bool _topicsSubscribed;
#pragma warning restore 0067, 0649

        public FirebaseNotificationConfigData ActiveConfig => _config;
        public string CurrentFcmToken { get; private set; } = string.Empty;
        public string CurrentRegistrationType { get; private set; } = string.Empty;
        public bool IsFirebaseReady
        {
            get
            {
#if ESS_MULTIGAME_NOTIFICATIONS
                if (ESSNotificationManager.Instance != null && ESSNotificationManager.Instance.IsInitialized)
                {
                    return true;
                }
#endif
                return _firebaseReady;
            }
        }

        public bool IsSystemPermissionGranted
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                if (GetAndroidSdkInt() >= 33)
                {
                    return Permission.HasUserAuthorizedPermission(AndroidPostNotificationsPermission);
                }
                return true;
#else
                return true;
#endif
            }
        }

        public bool AreNotificationsEffectivelyEnabled
        {
            get
            {
                bool userPref = SettingsManager.Instance == null || SettingsManager.Instance.NotificationsEnabled;
                return userPref && IsSystemPermissionGranted;
            }
        }

        public static FirebaseNotificationManager EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("FirebaseNotificationManager");
            return go.AddComponent<FirebaseNotificationManager>();
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            LoadConfiguration();
            _policy = new NotificationPermissionPolicy(_config);
            _permissionModal = gameObject.AddComponent<NotificationPermissionModal>();

            EnsureAndroidNotificationChannel();
            InitializeFirebaseMessagingAsync();
        }

        private void Update()
        {
            while (_mainThreadActions.TryDequeue(out Action action))
            {
                try
                {
                    action?.Invoke();
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[FirebaseNotifications] Main-thread action warning: {ex.Message}");
                }
            }
        }

        private void OnDestroy()
        {
#if SNACK_FIREBASE_MESSAGING
            if (_firebaseReady)
            {
                FirebaseMessaging.TokenReceived -= HandleTokenReceived;
                FirebaseMessaging.MessageReceived -= HandleMessageReceived;
            }
#endif
            if (Instance == this) Instance = null;
        }

        /// <summary>
        /// Called when entering Main Lobby. Shows a polite pre-permission modal ONLY when the
        /// player has completed onboarding + at least 1 match, permission isn't granted yet,
        /// and cooldown/max-attempt guards pass.
        /// </summary>
        public void TryPromptJustInTimeInLobby()
        {
            if (_policy == null || _permissionModal == null || _permissionModal.IsVisible) return;

#if UNITY_ANDROID && !UNITY_EDITOR
            if (GetAndroidSdkInt() < 33) return;
#endif

            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : null;
            bool onboarded = profile != null && profile.HasCompletedOnboarding;
            int completedMatches = profile != null ? profile.GamesPlayed : 0;
            bool userDisabled = PlayerPrefs.GetInt(PrefKeyUserExplicitDisable, 0) == 1
                || (SettingsManager.Instance != null && !SettingsManager.Instance.NotificationsEnabled);

            int promptsShown = PlayerPrefs.GetInt(PrefKeyPromptsShown, 0);
            long lastPromptTicks = 0L;
            long.TryParse(PlayerPrefs.GetString(PrefKeyLastPromptUtc, "0"), out lastPromptTicks);

            long nowTicks = DateTime.UtcNow.Ticks;
            if (!_policy.ShouldShowJustInTimePrompt(
                nowTicks,
                isOnMainLobby: true,
                hasCompletedOnboarding: onboarded,
                completedMatches: completedMatches,
                systemPermissionGranted: IsSystemPermissionGranted,
                userDisabledInSettings: userDisabled,
                promptsShown: promptsShown,
                lastPromptUtcTicks: lastPromptTicks))
            {
                return;
            }

            PlayerPrefs.SetInt(PrefKeyPromptsShown, promptsShown + 1);
            PlayerPrefs.SetString(PrefKeyLastPromptUtc, nowTicks.ToString());
            PlayerPrefs.Save();

            _permissionModal.Show(
                onAllow: () => RequestSystemNotificationPermission(fromUserToggle: false),
                onNotNow: () =>
                {
                    UIManager.Instance?.ShowToast("You can enable alerts anytime in Settings.");
                });
        }

        /// <summary>
        /// Called directly when the player toggles Settings -> NOTIFICATIONS ON/OFF.
        /// </summary>
        public void SetUserNotificationsEnabled(bool enabled)
        {
            PlayerPrefs.SetInt(PrefKeyUserExplicitDisable, enabled ? 0 : 1);
            PlayerPrefs.Save();

            if (SettingsManager.Instance != null && SettingsManager.Instance.NotificationsEnabled != enabled)
            {
                SettingsManager.Instance.SetNotificationsEnabled(enabled);
            }

            if (enabled)
            {
                if (!IsSystemPermissionGranted)
                {
                    RequestSystemNotificationPermission(fromUserToggle: true);
                }
                else
                {
                    SyncTopicSubscriptions();
#if ESS_MULTIGAME_NOTIFICATIONS
                    ESSGamePushBootstrap.SyncUserOptInState(true);
#endif
                    UIManager.Instance?.ShowToast("Notifications turned ON!");
                }
            }
            else
            {
                SyncTopicSubscriptions();
#if ESS_MULTIGAME_NOTIFICATIONS
                ESSGamePushBootstrap.SyncUserOptInState(false);
#endif
                UIManager.Instance?.ShowToast("Notifications turned OFF.");
            }

            OnNotificationStateChanged?.Invoke();
        }

        public void RequestSystemNotificationPermission(bool fromUserToggle)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (GetAndroidSdkInt() >= 33 && !Permission.HasUserAuthorizedPermission(AndroidPostNotificationsPermission))
            {
                var callbacks = new PermissionCallbacks();
                callbacks.PermissionGranted += _ => EnqueueMainThread(() =>
                {
                    SyncTopicSubscriptions();
#if ESS_MULTIGAME_NOTIFICATIONS
                    ESSGamePushBootstrap.NotifyPermissionGranted();
#endif
                    OnNotificationStateChanged?.Invoke();
                    UIManager.Instance?.ShowToast("Alerts enabled!");
                });
                callbacks.PermissionDenied += perm => EnqueueMainThread(() =>
                {
                    if (fromUserToggle && SettingsManager.Instance != null)
                    {
                        SettingsManager.Instance.SetNotificationsEnabled(false);
                    }
                    SyncTopicSubscriptions();
                    OnNotificationStateChanged?.Invoke();
                    bool canAskAgain = Permission.ShouldShowRequestPermissionRationale(perm);
                    UIManager.Instance?.ShowToast(canAskAgain
                        ? "Notification permission not granted."
                        : "Enable notifications in Android App Settings.");
                });

                Permission.RequestUserPermission(AndroidPostNotificationsPermission, callbacks);
                return;
            }
#endif

#if SNACK_FIREBASE_MESSAGING
            if (_firebaseReady)
            {
                FirebaseMessaging.RequestPermissionAsync().ContinueWith(task => EnqueueMainThread(() =>
                {
                    SyncTopicSubscriptions();
                    OnNotificationStateChanged?.Invoke();
                }));
                return;
            }
#endif
            SyncTopicSubscriptions();
            OnNotificationStateChanged?.Invoke();
            if (fromUserToggle)
            {
                UIManager.Instance?.ShowToast("Notifications turned ON!");
            }
        }

        private void LoadConfiguration()
        {
            if (configAsset == null)
            {
                configAsset = Resources.Load<FirebaseNotificationConfigSO>("DefaultNotificationConfig");
            }
            _config = configAsset != null && configAsset.Config != null
                ? configAsset.Config
                : FirebaseNotificationConfigData.CreateDefault();
        }

        private void EnsureAndroidNotificationChannel()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_config == null || GetAndroidSdkInt() < 26) return;
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity == null) return;
                    using (var notificationManager = activity.Call<AndroidJavaObject>("getSystemService", "notification"))
                    {
                        if (notificationManager == null) return;
                        const int importanceDefault = 3; // NotificationManager.IMPORTANCE_DEFAULT
                        using (var channel = new AndroidJavaObject(
                            "android.app.NotificationChannel",
                            _config.AndroidChannelId,
                            _config.AndroidChannelName,
                            importanceDefault))
                        {
                            channel.Call("setDescription", _config.AndroidChannelDescription);
                            channel.Call("enableLights", true);
                            channel.Call("setLightColor", unchecked((int)0xFFFF8A2B)); // SnackPalette.WarmOrange
                            channel.Call("enableVibration", true);
                            notificationManager.Call("createNotificationChannel", channel);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseNotifications] Could not create Android notification channel: {ex.Message}");
            }
#endif
        }

        private void InitializeFirebaseMessagingAsync()
        {
            if (_firebaseReady || _firebaseInitializing || _config == null || !_config.NotificationsFeatureEnabled)
            {
                return;
            }

#if ESS_MULTIGAME_NOTIFICATIONS
            // com.ess.multigame-notifications v1.1.0 manages FID registration (FirebaseMessaging.register()),
            // Play Integrity App Check attestation, central backend sync, and foreground push delivery via
            // ESSFirebaseMessagingService. NEVER invoke legacy FirebaseMessaging.getToken() while FID mode is active!
            if (ESSNotificationManager.Instance != null && ESSNotificationManager.Instance.IsInitialized)
            {
                _firebaseReady = true;
                OnNotificationStateChanged?.Invoke();
            }
#elif SNACK_FIREBASE_MESSAGING
            _firebaseInitializing = true;
            try
            {
                FirebaseApp.CheckAndFixDependenciesAsync().ContinueWith(task => EnqueueMainThread(() =>
                {
                    _firebaseInitializing = false;
                    if (task.IsFaulted || task.IsCanceled)
                    {
                        Debug.LogWarning($"[FirebaseNotifications] Firebase dependency check faulted: {task.Exception?.GetBaseException().Message}");
                        return;
                    }

                    DependencyStatus status = task.Result;
                    if (status != DependencyStatus.Available)
                    {
                        Debug.LogWarning($"[FirebaseNotifications] Firebase dependencies unavailable: {status}. Verify Assets/google-services.json.");
                        return;
                    }

                    _ = FirebaseApp.DefaultInstance;
                    _firebaseReady = true;

                    FirebaseMessaging.TokenReceived -= HandleTokenReceived;
                    FirebaseMessaging.MessageReceived -= HandleMessageReceived;
                    FirebaseMessaging.TokenReceived += HandleTokenReceived;
                    FirebaseMessaging.MessageReceived += HandleMessageReceived;

                    bool userEnabled = SettingsManager.Instance == null || SettingsManager.Instance.NotificationsEnabled;
                    FirebaseMessaging.TokenRegistrationOnInitEnabled = userEnabled;

                    SyncTopicSubscriptions();
                    OnNotificationStateChanged?.Invoke();
                }));
            }
            catch (Exception ex)
            {
                _firebaseInitializing = false;
                Debug.LogWarning($"[FirebaseNotifications] Firebase init skipped (check google-services.json): {ex.Message}");
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            // Native Android FCM bridge using com.google.firebase:firebase-messaging:26.0.3 (via EDM4U)
            // + googleservices.xml — works automatically without requiring FirebaseMessaging.unitypackage!
            try
            {
                using (var unityPlayer = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = unityPlayer.GetStatic<AndroidJavaObject>("currentActivity"))
                using (var firebaseApp = new AndroidJavaClass("com.google.firebase.FirebaseApp"))
                {
                    if (activity == null) return;
                    using (var appContext = activity.Call<AndroidJavaObject>("getApplicationContext"))
                    using (var appsList = firebaseApp.CallStatic<AndroidJavaObject>("getApps", appContext))
                    {
                        int count = appsList != null ? appsList.Call<int>("size") : 0;
                        if (count == 0)
                        {
                            firebaseApp.CallStatic<AndroidJavaObject>("initializeApp", appContext);
                        }
                    }
                }

                _firebaseReady = true;
                bool userEnabled = SettingsManager.Instance == null || SettingsManager.Instance.NotificationsEnabled;
                ApplyNativeAndroidFcmAutoInit(userEnabled);
                FetchNativeAndroidFcmToken();
                SyncTopicSubscriptions();
                OnNotificationStateChanged?.Invoke();
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseNotifications] Native Android FCM init skipped (verify EDM4U resolve & google-services.json): {ex.Message}");
            }
#endif
        }

        private void SyncTopicSubscriptions()
        {
            if (_policy == null || _config == null) return;

            bool userPref = SettingsManager.Instance == null || SettingsManager.Instance.NotificationsEnabled;
            NotificationTopicSyncAction action = _policy.DecideTopicSync(userPref, IsSystemPermissionGranted);

#if ESS_MULTIGAME_NOTIFICATIONS
            // In ESS Multi-Game Push v1.1.0 FID mode, audience targeting & opt-in state are managed centrally via
            // /api/v1/installations/register and /api/v1/installations/revoke (not legacy client topic subscriptions).
            _topicsSubscribed = action == NotificationTopicSyncAction.SubscribeAll;
#elif SNACK_FIREBASE_MESSAGING
            if (!_firebaseReady || _config.DefaultTopics == null) return;

            FirebaseMessaging.TokenRegistrationOnInitEnabled = userPref;

            if (action == NotificationTopicSyncAction.SubscribeAll && !_topicsSubscribed)
            {
                _topicsSubscribed = true;
                for (int i = 0; i < _config.DefaultTopics.Count; i++)
                {
                    string topic = _config.DefaultTopics[i];
                    if (string.IsNullOrWhiteSpace(topic)) continue;
                    string captured = topic.Trim();
                    FirebaseMessaging.SubscribeAsync(captured).ContinueWith(t =>
                    {
                        if (t.IsFaulted)
                        {
                            EnqueueMainThread(() => Debug.LogWarning($"[FirebaseNotifications] Failed subscribing to '{captured}': {t.Exception?.GetBaseException().Message}"));
                        }
                    });
                }
            }
            else if (action == NotificationTopicSyncAction.UnsubscribeAll && _topicsSubscribed)
            {
                _topicsSubscribed = false;
                for (int i = 0; i < _config.DefaultTopics.Count; i++)
                {
                    string topic = _config.DefaultTopics[i];
                    if (string.IsNullOrWhiteSpace(topic)) continue;
                    string captured = topic.Trim();
                    FirebaseMessaging.UnsubscribeAsync(captured).ContinueWith(t =>
                    {
                        if (t.IsFaulted)
                        {
                            EnqueueMainThread(() => Debug.LogWarning($"[FirebaseNotifications] Failed unsubscribing from '{captured}': {t.Exception?.GetBaseException().Message}"));
                        }
                    });
                }
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            if (!_firebaseReady || _config.DefaultTopics == null) return;
            ApplyNativeAndroidFcmAutoInit(userPref);

            if (action == NotificationTopicSyncAction.SubscribeAll && !_topicsSubscribed)
            {
                _topicsSubscribed = true;
                SyncNativeAndroidTopics(subscribe: true);
            }
            else if (action == NotificationTopicSyncAction.UnsubscribeAll && _topicsSubscribed)
            {
                _topicsSubscribed = false;
                SyncNativeAndroidTopics(subscribe: false);
            }
#else
            _topicsSubscribed = action == NotificationTopicSyncAction.SubscribeAll;
#endif
        }

#if !ESS_MULTIGAME_NOTIFICATIONS && !SNACK_FIREBASE_MESSAGING && UNITY_ANDROID && !UNITY_EDITOR
        private static void ApplyNativeAndroidFcmAutoInit(bool enabled)
        {
            try
            {
                using (var fcmClass = new AndroidJavaClass("com.google.firebase.messaging.FirebaseMessaging"))
                using (var fcm = fcmClass.CallStatic<AndroidJavaObject>("getInstance"))
                {
                    fcm?.Call("setAutoInitEnabled", enabled);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseNotifications] Could not set FCM auto-init: {ex.Message}");
            }
        }

        private void SyncNativeAndroidTopics(bool subscribe)
        {
            try
            {
                using (var fcmClass = new AndroidJavaClass("com.google.firebase.messaging.FirebaseMessaging"))
                using (var fcm = fcmClass.CallStatic<AndroidJavaObject>("getInstance"))
                {
                    if (fcm == null) return;
                    string method = subscribe ? "subscribeToTopic" : "unsubscribeFromTopic";
                    for (int i = 0; i < _config.DefaultTopics.Count; i++)
                    {
                        string topic = _config.DefaultTopics[i];
                        if (string.IsNullOrWhiteSpace(topic)) continue;
                        fcm.Call<AndroidJavaObject>(method, topic.Trim());
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseNotifications] Native FCM topic sync warning: {ex.Message}");
            }
        }

        private void FetchNativeAndroidFcmToken()
        {
            try
            {
                using (var fcmClass = new AndroidJavaClass("com.google.firebase.messaging.FirebaseMessaging"))
                using (var fcm = fcmClass.CallStatic<AndroidJavaObject>("getInstance"))
                using (var task = fcm?.Call<AndroidJavaObject>("getToken"))
                {
                    if (task == null) return;
                    var listener = new AndroidTaskCompleteListenerProxy(token => EnqueueMainThread(() =>
                    {
                        CurrentFcmToken = token ?? string.Empty;
                        if (Debug.isDebugBuild)
                        {
                            Debug.Log($"[FirebaseNotifications] Native Android FCM token ready ({NotificationPermissionPolicy.MaskTokenForDebugLog(CurrentFcmToken)}).");
                        }
                        OnFcmTokenUpdated?.Invoke(CurrentFcmToken);
                    }));
                    task.Call<AndroidJavaObject>("addOnCompleteListener", listener);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[FirebaseNotifications] Native FCM token fetch warning: {ex.Message}");
            }
        }

        private sealed class AndroidTaskCompleteListenerProxy : AndroidJavaProxy
        {
            private readonly Action<string> _onToken;

            public AndroidTaskCompleteListenerProxy(Action<string> onToken)
                : base("com.google.android.gms.tasks.OnCompleteListener")
            {
                _onToken = onToken;
            }

            public void onComplete(AndroidJavaObject task)
            {
                if (task == null) return;
                try
                {
                    if (task.Call<bool>("isSuccessful"))
                    {
                        string token = task.Call<string>("getResult");
                        _onToken?.Invoke(token);
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning($"[FirebaseNotifications] FCM token callback error: {ex.Message}");
                }
            }
        }
#endif

#if SNACK_FIREBASE_MESSAGING
        private void HandleTokenReceived(object sender, TokenReceivedEventArgs e)
        {
            string token = e != null ? e.Token : string.Empty;
            EnqueueMainThread(() =>
            {
                CurrentFcmToken = token ?? string.Empty;
                if (Debug.isDebugBuild)
                {
                    Debug.Log($"[FirebaseNotifications] FCM token updated ({NotificationPermissionPolicy.MaskTokenForDebugLog(CurrentFcmToken)}).");
                }
                OnFcmTokenUpdated?.Invoke(CurrentFcmToken);
            });
        }

        private void HandleMessageReceived(object sender, MessageReceivedEventArgs e)
        {
            if (e == null || e.Message == null) return;

            var incoming = new IncomingPushNotification
            {
                Title = e.Message.Notification != null ? e.Message.Notification.Title : string.Empty,
                Body = e.Message.Notification != null ? e.Message.Notification.Body : string.Empty
            };

            if (e.Message.Data != null)
            {
                foreach (var kv in e.Message.Data)
                {
                    incoming.Data[kv.Key] = kv.Value;
                }
            }

            EnqueueMainThread(() =>
            {
                OnNotificationReceived?.Invoke(incoming);
                string toast = NotificationPermissionPolicy.FormatForegroundToast(incoming.Title, incoming.Body);
                if (!string.IsNullOrEmpty(toast))
                {
                    UIManager.Instance?.ShowToast(toast, 3.6f);
                }
            });
        }
#endif

        /// <summary>
        /// Invoked by ESSGamePushBootstrap when com.ess.multigame-notifications v1.1.0 finishes initializing.
        /// </summary>
        public void NotifyEssSdkInitialized(bool ready)
        {
            _firebaseReady = ready;
            OnNotificationStateChanged?.Invoke();
        }

        /// <summary>
        /// Invoked by ESSGamePushBootstrap when a Firebase Installation ID (FID) or token is registered.
        /// </summary>
        public void HandleEssRegistrationUpdated(string identifier, string registrationType)
        {
            CurrentFcmToken = identifier ?? string.Empty;
            CurrentRegistrationType = registrationType ?? string.Empty;
            _firebaseReady = true;
            if (Debug.isDebugBuild)
            {
                Debug.Log($"[FirebaseNotifications] ESS {CurrentRegistrationType} registered ({NotificationPermissionPolicy.MaskTokenForDebugLog(CurrentFcmToken)}).");
            }
            OnFcmTokenUpdated?.Invoke(CurrentFcmToken);
            OnNotificationStateChanged?.Invoke();
        }

        /// <summary>
        /// Invoked by ESSGamePushBootstrap when ESSFirebaseMessagingService delivers a foreground push message.
        /// Fires OnNotificationReceived and renders a non-intrusive in-app toast banner.
        /// </summary>
        public void HandleEssForegroundNotification(string title, string body, IDictionary<string, string> data)
        {
            var incoming = new IncomingPushNotification
            {
                Title = title ?? string.Empty,
                Body = body ?? string.Empty
            };

            if (data != null)
            {
                foreach (var kv in data)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Key))
                    {
                        incoming.Data[kv.Key] = kv.Value ?? string.Empty;
                    }
                }
            }

            OnNotificationReceived?.Invoke(incoming);

            string toast = NotificationPermissionPolicy.FormatForegroundToast(incoming.Title, incoming.Body);
            if (!string.IsNullOrEmpty(toast))
            {
                UIManager.Instance?.ShowToast(toast, 3.8f);
            }
        }

        /// <summary>
        /// Invoked by ESSGamePushBootstrap when Android OS notification permission changes on resume.
        /// </summary>
        public void NotifyEssPermissionChanged()
        {
            OnNotificationStateChanged?.Invoke();
        }

        private static int GetAndroidSdkInt()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                {
                    return version.GetStatic<int>("SDK_INT");
                }
            }
            catch
            {
                return 33;
            }
#else
            return 33;
#endif
        }

        private void EnqueueMainThread(Action action)
        {
            if (action != null)
            {
                _mainThreadActions.Enqueue(action);
            }
        }
    }
}
