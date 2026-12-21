using System.Collections.Generic;
using SnackAndLadder.Core;
using UnityEngine;

namespace SnackAndLadder.Analytics
{
    /// <summary>
    /// Persistent Google Analytics (Firebase Analytics / GA4) coordinator for The Snack &amp; Ladder Multiplayer.
    /// Automatically logs sanitized, consent-gated gameplay, screen, ad-impression (AdMob vs Unity fallback),
    /// rewarded Ad-Free Pass, and push-open events with zero PII.
    /// </summary>
    public sealed class AnalyticsManager : MonoBehaviour
    {
        public static AnalyticsManager Instance { get; private set; }

        private FirebaseAnalyticsService _service;
        private MatchConfig _activeMatch;
        private int _matchLaddersClimbed;
        private int _matchSnakesSlid;

        public FirebaseAnalyticsService Service => _service;
        public bool IsConsentGranted => _service != null && _service.AnalyticsConsentGranted;

        public static AnalyticsManager EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("AnalyticsManager");
            return go.AddComponent<AnalyticsManager>();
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
            _service = new FirebaseAnalyticsService(enabled: true);

            GameEvents.OnMatchStarted += HandleMatchStarted;
            GameEvents.OnLinkTraversalStarted += HandleLinkTraversal;
            GameEvents.OnMatchWon += HandleMatchWon;
        }

        private void OnDestroy()
        {
            GameEvents.OnMatchStarted -= HandleMatchStarted;
            GameEvents.OnLinkTraversalStarted -= HandleLinkTraversal;
            GameEvents.OnMatchWon -= HandleMatchWon;
            if (Instance == this) Instance = null;
        }

        public void ApplyConsent(bool analyticsGranted, bool adsGranted, bool adPersonalizationGranted)
        {
            if (_service == null) return;
            _service.ApplyConsent(analyticsGranted, adsGranted, adPersonalizationGranted);
            if (analyticsGranted)
            {
                _service.SetUserProperty("app_version", Application.version);
                _service.LogAppOpenOnce();
            }
        }

        public void TrackScreenView(string screenName)
        {
            _service?.LogScreenView(screenName);
        }

        public void TrackAdImpression(string format, string network)
        {
            _service?.LogEvent("ad_shown", new Dictionary<string, object>
            {
                ["ad_format"] = format ?? "unknown",
                ["ad_network"] = network ?? "unknown"
            });
        }

        public void TrackRewardedAdFreeEarned(int minutes, string network)
        {
            _service?.LogEvent("rewarded_ad_free_earned", new Dictionary<string, object>
            {
                ["duration_minutes"] = minutes,
                ["ad_network"] = network ?? "unknown"
            });
        }

        public void TrackPushOpened(string campaignId)
        {
            _service?.LogEvent("push_notification_open", new Dictionary<string, object>
            {
                ["has_campaign_id"] = !string.IsNullOrWhiteSpace(campaignId),
                ["campaign_id"] = string.IsNullOrWhiteSpace(campaignId) ? "none" : campaignId.Trim()
            });
        }

        private void HandleMatchStarted(MatchConfig config)
        {
            _activeMatch = config;
            _matchLaddersClimbed = 0;
            _matchSnakesSlid = 0;

            if (config == null) return;
            int playerCount = config.Players != null ? config.Players.Count : 0;
            string aiDifficulty = "none";
            if (config.Players != null)
            {
                for (int i = 0; i < config.Players.Count; i++)
                {
                    if (config.Players[i] != null && config.Players[i].IsAI)
                    {
                        aiDifficulty = config.Players[i].Difficulty.ToString().ToLowerInvariant();
                        break;
                    }
                }
            }

            _service?.LogEvent("match_start", new Dictionary<string, object>
            {
                ["game_mode"] = config.Mode.ToString().ToLowerInvariant(),
                ["player_count"] = playerCount,
                ["ai_difficulty"] = aiDifficulty
            });
        }

        private void HandleLinkTraversal(int playerIndex, LinkType linkType, int fromSquare, int toSquare)
        {
            if (linkType == LinkType.Ladder) _matchLaddersClimbed++;
            else if (linkType == LinkType.Snake) _matchSnakesSlid++;
        }

        private void HandleMatchWon(int winnerIndex, int totalMoves)
        {
            bool winnerIsAi = false;
            string mode = "unknown";
            int playerCount = 0;

            if (_activeMatch != null)
            {
                mode = _activeMatch.Mode.ToString().ToLowerInvariant();
                playerCount = _activeMatch.Players != null ? _activeMatch.Players.Count : 0;
                if (_activeMatch.Players != null && winnerIndex >= 0 && winnerIndex < _activeMatch.Players.Count)
                {
                    winnerIsAi = _activeMatch.Players[winnerIndex].IsAI;
                }
            }

            _service?.LogEvent("match_complete", new Dictionary<string, object>
            {
                ["game_mode"] = mode,
                ["player_count"] = playerCount,
                ["total_moves"] = totalMoves,
                ["winner_is_ai"] = winnerIsAi,
                ["ladders_climbed"] = _matchLaddersClimbed,
                ["snakes_slid"] = _matchSnakesSlid
            });
        }
    }
}
