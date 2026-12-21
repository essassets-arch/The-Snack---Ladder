using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace SnackAndLadder.Notifications
{
    /// <summary>
    /// Single source of truth for Firebase Cloud Messaging (FCM) channels, topics,
    /// and just-in-time Android 13+ notification permission behavior.
    /// </summary>
    [Serializable]
    public sealed class FirebaseNotificationConfigData
    {
        public const string DefaultAndroidPackageName = "com.emperorsmartsolutions.snackandladdermultiplayer";
        public const string DefaultFirebaseProjectId = "ess-multigame-notifications";
        public const string DefaultFirebaseProjectNumber = "403886749307";
        public const string DefaultFirebaseAndroidAppId = "1:403886749307:android:1efc5c0c0117d12e96d4de";
        public const string DefaultChannelId = "ess_snack_ladder_alerts";
        public const string DefaultChannelName = "The Snack & Ladder Multiplayer Alerts";
        public const string DefaultChannelDescription = "Daily rewards, events, and updates for The Snack & Ladder Multiplayer.";
        public const string DefaultDeepLinkScheme = "snackladder";
        public const string CentralPushApiBaseUrl = "https://push-api.emperorsmartsolutions.com";
        public const string TopicAllPlayers = "all_players";
        public const string TopicAndroidPlayers = "android_players";

        private static readonly Regex FcmTopicPattern = new Regex(@"^[a-zA-Z0-9\-_.~%]{1,900}$", RegexOptions.Compiled);
        private static readonly Regex ChannelIdPattern = new Regex(@"^[a-z0-9_]{3,64}$", RegexOptions.Compiled);

        [Header("Master Notification Settings")]
        public bool NotificationsFeatureEnabled = true;
        public bool EnabledByDefault = true;

        [Header("Android Notification Channel")]
        public string AndroidChannelId = DefaultChannelId;
        public string AndroidChannelName = DefaultChannelName;
        public string AndroidChannelDescription = DefaultChannelDescription;

        [Header("Firebase Cloud Messaging Topics")]
        public List<string> DefaultTopics = new List<string>
        {
            TopicAllPlayers,
            TopicAndroidPlayers
        };

        [Header("Just-In-Time Permission Anti-Nag Rules")]
        [Min(0)] public int PromptAfterCompletedMatches = 1;
        [Min(1)] public int PromptCooldownDays = 14;
        [Range(1, 5)] public int MaxPromptAttempts = 2;

        public static FirebaseNotificationConfigData CreateDefault() => new FirebaseNotificationConfigData();

        public bool ValidateConfig(out List<string> errors)
        {
            errors = new List<string>();

            string chId = string.IsNullOrWhiteSpace(AndroidChannelId) ? string.Empty : AndroidChannelId.Trim();
            if (!ChannelIdPattern.IsMatch(chId))
            {
                errors.Add($"Invalid Android notification channel ID '{chId}'. Use lowercase letters, digits, or underscores (3-64 chars).");
            }
            if (string.IsNullOrWhiteSpace(AndroidChannelName))
            {
                errors.Add("Android notification channel name must not be empty.");
            }

            if (DefaultTopics == null || DefaultTopics.Count == 0)
            {
                errors.Add("At least one Firebase Messaging topic (e.g. 'all_players') should be configured.");
                return false;
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < DefaultTopics.Count; i++)
            {
                string topic = string.IsNullOrWhiteSpace(DefaultTopics[i]) ? string.Empty : DefaultTopics[i].Trim();
                if (!FcmTopicPattern.IsMatch(topic))
                {
                    errors.Add($"Invalid Firebase topic name '{topic}'.");
                    continue;
                }
                if (!seen.Add(topic))
                {
                    errors.Add($"Duplicate Firebase topic detected: '{topic}'.");
                }
            }

            return errors.Count == 0;
        }
    }

    [CreateAssetMenu(fileName = "DefaultNotificationConfig", menuName = "Snack & Ladder/Firebase Notification Config")]
    public sealed class FirebaseNotificationConfigSO : ScriptableObject
    {
        public FirebaseNotificationConfigData Config = FirebaseNotificationConfigData.CreateDefault();

        public void PopulateDefaults()
        {
            Config = FirebaseNotificationConfigData.CreateDefault();
        }
    }
}
