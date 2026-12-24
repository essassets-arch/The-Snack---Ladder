using System.Collections;
using UnityEngine;

namespace SnackAndLadder.Core
{
    /// <summary>
    /// Manages smooth mobile orientation transitions:
    /// Portrait for menu scenes (Boot, MainMenu, CharacterSelection, Lobby)
    /// and Landscape for Gameplay (auto-rotating cleanly between LandscapeLeft and LandscapeRight
    /// once the rotation and Screen.safeArea settle).
    /// </summary>
    public sealed class OrientationManager : MonoBehaviour
    {
        public static OrientationManager Instance { get; private set; }

        public bool IsLandscapeMode { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public static bool MatchesExpectedOrientation(int width, int height, bool expectLandscape)
        {
            if (width <= 0 || height <= 0) return false;
            return expectLandscape ? (width > height) : (height >= width);
        }

        public void SetPortraitMode()
        {
            IsLandscapeMode = false;
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.orientation = ScreenOrientation.Portrait;
        }

        public void SetLandscapeMode()
        {
            IsLandscapeMode = true;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;

            // Immediately nudge toward LandscapeLeft on mobile devices coming from Portrait;
            // WaitForOrientationAndSafeAreaSettle unlocks AutoRotation (Left + Right) once settled.
            if (Application.isMobilePlatform && Screen.height > Screen.width)
            {
                Screen.orientation = ScreenOrientation.LandscapeLeft;
            }
            else
            {
                Screen.orientation = ScreenOrientation.AutoRotation;
            }
        }

        /// <summary>
        /// Waits while the transition fade curtain is opaque until the mobile OS finishes rotating
        /// to the target orientation AND Screen.safeArea is plausible and stable for 3 consecutive frames.
        /// Prevents Gameplay from revealing mid-rotation inside a Portrait frame or with stale cutout insets.
        /// </summary>
        public IEnumerator WaitForOrientationAndSafeAreaSettle(bool expectLandscape, float maxWaitSeconds = 1.1f)
        {
            if (!Application.isMobilePlatform)
            {
                // Desktop / Editor: allow two layout frames for Canvas & SafeAreaFitter to refresh cleanly.
                yield return null;
                yield return null;
                yield break;
            }

            float elapsed = 0f;
            int stableFrames = 0;
            int prevW = -1;
            int prevH = -1;
            Rect prevSafe = Rect.zero;

            while (elapsed < maxWaitSeconds)
            {
                int w = Screen.width;
                int h = Screen.height;
                Rect safe = Screen.safeArea;

                bool oriented = MatchesExpectedOrientation(w, h, expectLandscape);
                bool plausibleSafe = UI.SafeAreaFitter.IsSafeAreaPlausible(safe, w, h);
                bool unchanged = (w == prevW && h == prevH && ApproximatelyEqualRect(safe, prevSafe));

                if (oriented && plausibleSafe && unchanged)
                {
                    stableFrames++;
                    if (stableFrames >= 3)
                    {
                        break;
                    }
                }
                else
                {
                    stableFrames = 0;
                }

                prevW = w;
                prevH = h;
                prevSafe = safe;
                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            // Once settled in Landscape, unlock AutoRotation so players can comfortably hold either
            // LandscapeLeft or LandscapeRight (e.g., charging cable on left or right).
            if (expectLandscape && IsLandscapeMode && Screen.width > Screen.height)
            {
                Screen.autorotateToPortrait = false;
                Screen.autorotateToPortraitUpsideDown = false;
                Screen.autorotateToLandscapeLeft = true;
                Screen.autorotateToLandscapeRight = true;
                Screen.orientation = ScreenOrientation.AutoRotation;
            }
        }

        private static bool ApproximatelyEqualRect(Rect a, Rect b)
        {
            return Mathf.Abs(a.x - b.x) < 0.5f &&
                   Mathf.Abs(a.y - b.y) < 0.5f &&
                   Mathf.Abs(a.width - b.width) < 0.5f &&
                   Mathf.Abs(a.height - b.height) < 0.5f;
        }
    }
}
