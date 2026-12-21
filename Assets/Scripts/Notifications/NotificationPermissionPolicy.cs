using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SnackAndLadder.Notifications
{
    public enum NotificationTopicSyncAction
    {
        None,
        SubscribeAll,
        UnsubscribeAll
    }

    /// <summary>
    /// Pure C# notification policy engine enforcing just-in-time permission etiquette (zero on-load nagging),
    /// topic subscription routing, foreground banner formatting, and google-services.json validation.
    /// </summary>
    public sealed class NotificationPermissionPolicy
    {
        private readonly FirebaseNotificationConfigData _config;

        public NotificationPermissionPolicy(FirebaseNotificationConfigData config)
        {
            _config = config ?? FirebaseNotificationConfigData.CreateDefault();
        }

        /// <summary>
        /// Just-in-time notification opt-in rule:
        /// NEVER prompts on Splash, Welcome, or during active gameplay.
        /// Prompts politely in Main Lobby only after onboarding + at least N completed matches,
        /// with a 14-day cooldown and hard max-attempt cap.
        /// </summary>
        public bool ShouldShowJustInTimePrompt(
            long nowUtcTicks,
            bool isOnMainLobby,
            bool hasCompletedOnboarding,
            int completedMatches,
            bool systemPermissionGranted,
            bool userDisabledInSettings,
            int promptsShown,
            long lastPromptUtcTicks)
        {
            if (!_config.NotificationsFeatureEnabled) return false;
            if (!isOnMainLobby || !hasCompletedOnboarding) return false;
            if (systemPermissionGranted || userDisabledInSettings) return false;
            if (completedMatches < Math.Max(0, _config.PromptAfterCompletedMatches)) return false;
            if (promptsShown >= Math.Max(1, _config.MaxPromptAttempts)) return false;

            if (lastPromptUtcTicks > 0)
            {
                double elapsedDays = TimeSpan.FromTicks(Math.Max(0L, nowUtcTicks - lastPromptUtcTicks)).TotalDays;
                if (elapsedDays < Math.Max(1, _config.PromptCooldownDays))
                {
                    return false;
                }
            }

            return true;
        }

        public NotificationTopicSyncAction DecideTopicSync(bool userPreferenceEnabled, bool systemPermissionGranted)
        {
            if (!_config.NotificationsFeatureEnabled) return NotificationTopicSyncAction.None;
            if (userPreferenceEnabled && systemPermissionGranted) return NotificationTopicSyncAction.SubscribeAll;
            return NotificationTopicSyncAction.UnsubscribeAll;
        }

        public static string FormatForegroundToast(string title, string body)
        {
            string cleanTitle = SanitizeSingleLine(title, 60);
            string cleanBody = SanitizeSingleLine(body, 110);

            if (!string.IsNullOrEmpty(cleanTitle) && !string.IsNullOrEmpty(cleanBody))
            {
                return $"{cleanTitle}: {cleanBody}";
            }
            if (!string.IsNullOrEmpty(cleanTitle)) return cleanTitle;
            return cleanBody;
        }

        public static string MaskTokenForDebugLog(string rawToken)
        {
            if (string.IsNullOrWhiteSpace(rawToken)) return "<empty>";
            string trimmed = rawToken.Trim();
            if (trimmed.Length <= 8) return "****";
            return $"****{trimmed.Substring(trimmed.Length - 6)}";
        }

        /// <summary>
        /// Validates an Android google-services.json payload for required Firebase Messaging fields
        /// and verifies the package_name matches com.emperorsmartsolutions.snackandladdermultiplayer.
        /// </summary>
        public static bool ValidateGoogleServicesJson(string jsonText, string expectedPackageName, out List<string> errors)
        {
            return ValidateGoogleServicesJson(jsonText, expectedPackageName, null, null, out errors);
        }

        public static bool ValidateGoogleServicesJson(
            string jsonText,
            string expectedPackageName,
            string expectedProjectId,
            string expectedFirebaseAppId,
            out List<string> errors)
        {
            errors = new List<string>();
            if (string.IsNullOrWhiteSpace(jsonText))
            {
                errors.Add("google-services.json is empty.");
                return false;
            }

            if (!Regex.IsMatch(jsonText, "\"project_id\"\\s*:\\s*\"[^\"]+\""))
            {
                errors.Add("google-services.json is missing a valid 'project_id'.");
            }
            if (!Regex.IsMatch(jsonText, "\"mobilesdk_app_id\"\\s*:\\s*\"[^\"]+\""))
            {
                errors.Add("google-services.json is missing a valid 'mobilesdk_app_id'.");
            }
            if (!Regex.IsMatch(jsonText, "\"current_key\"\\s*:\\s*\"[^\"]+\""))
            {
                errors.Add("google-services.json is missing a valid 'current_key'.");
            }

            string escapedPkg = Regex.Escape(expectedPackageName ?? FirebaseNotificationConfigData.DefaultAndroidPackageName);
            if (!Regex.IsMatch(jsonText, $"\"package_name\"\\s*:\\s*\"{escapedPkg}\""))
            {
                errors.Add($"google-services.json does not contain package_name '{expectedPackageName}'. Register this exact Android package ID in Firebase Console.");
            }

            if (!string.IsNullOrWhiteSpace(expectedProjectId))
            {
                string actualProjectId = ExtractJsonString(jsonText, "project_id");
                if (!string.Equals(actualProjectId, expectedProjectId.Trim(), StringComparison.Ordinal))
                {
                    errors.Add($"google-services.json project_id '{actualProjectId}' does not match expected '{expectedProjectId}'.");
                }
            }

            if (!string.IsNullOrWhiteSpace(expectedFirebaseAppId))
            {
                string actualAppId = ExtractJsonString(jsonText, "mobilesdk_app_id");
                if (!string.Equals(actualAppId, expectedFirebaseAppId.Trim(), StringComparison.Ordinal))
                {
                    errors.Add($"google-services.json mobilesdk_app_id '{actualAppId}' does not match expected '{expectedFirebaseAppId}'.");
                }
            }

            return errors.Count == 0;
        }

        /// <summary>
        /// Generates Android res/values/googleservices.xml from google-services.json so
        /// com.google.firebase.provider.FirebaseInitProvider initializes FirebaseApp cleanly
        /// on Android without needing the Gradle google-services plugin.
        /// </summary>
        public static bool TryBuildGoogleServicesXml(
            string jsonText,
            string expectedPackageName,
            out string xmlContent,
            out List<string> errors)
        {
            xmlContent = string.Empty;
            if (!ValidateGoogleServicesJson(jsonText, expectedPackageName, out errors))
            {
                return false;
            }

            string projectNumber = ExtractJsonString(jsonText, "project_number");
            string projectId = ExtractJsonString(jsonText, "project_id");
            string storageBucket = ExtractJsonString(jsonText, "storage_bucket");
            string appId = ExtractJsonString(jsonText, "mobilesdk_app_id");
            string apiKey = ExtractJsonString(jsonText, "current_key");

            if (string.IsNullOrEmpty(projectNumber))
            {
                errors.Add("google-services.json is missing 'project_number' (gcm_defaultSenderId).");
                return false;
            }

            var sb = new System.Text.StringBuilder();
            sb.AppendLine("<?xml version=\"1.0\" encoding=\"utf-8\"?>");
            sb.AppendLine("<resources>");
            sb.AppendLine($"  <string name=\"gcm_defaultSenderId\" translatable=\"false\">{EscapeXml(projectNumber)}</string>");
            sb.AppendLine($"  <string name=\"google_api_key\" translatable=\"false\">{EscapeXml(apiKey)}</string>");
            sb.AppendLine($"  <string name=\"google_app_id\" translatable=\"false\">{EscapeXml(appId)}</string>");
            sb.AppendLine($"  <string name=\"google_crash_reporting_api_key\" translatable=\"false\">{EscapeXml(apiKey)}</string>");
            if (!string.IsNullOrEmpty(storageBucket))
            {
                sb.AppendLine($"  <string name=\"google_storage_bucket\" translatable=\"false\">{EscapeXml(storageBucket)}</string>");
            }
            sb.AppendLine($"  <string name=\"project_id\" translatable=\"false\">{EscapeXml(projectId)}</string>");
            sb.AppendLine("</resources>");

            xmlContent = sb.ToString();
            return true;
        }

        private static string ExtractJsonString(string json, string key)
        {
            Match m = Regex.Match(json, $"\"{Regex.Escape(key)}\"\\s*:\\s*\"([^\"]+)\"");
            return m.Success ? m.Groups[1].Value.Trim() : string.Empty;
        }

        private static string EscapeXml(string value)
        {
            return value
                .Replace("&", "&amp;")
                .Replace("<", "&lt;")
                .Replace(">", "&gt;")
                .Replace("\"", "&quot;")
                .Replace("'", "&apos;");
        }

        private static string SanitizeSingleLine(string raw, int maxLen)
        {
            if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
            string single = Regex.Replace(raw.Trim(), @"\s+", " ");
            return single.Length <= maxLen ? single : single.Substring(0, maxLen - 1) + "…";
        }
    }
}
