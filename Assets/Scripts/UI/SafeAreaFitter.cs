using UnityEngine;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Adapts a RectTransform inside Screen.safeArea on notched/rounded Android &amp; iOS screens,
    /// automatically updating on Portrait &lt;-&gt; Landscape orientation transitions and rejecting
    /// stale pre-rotation Portrait SafeArea rects reported inside Landscape frames.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rectTransform;
        private Rect _lastSafeArea = Rect.zero;
        private Vector2Int _lastScreenSize = Vector2Int.zero;
        private ScreenOrientation _lastOrientation = ScreenOrientation.AutoRotation;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            ApplySafeArea();
        }

        private void Update()
        {
            if (_lastSafeArea != Screen.safeArea ||
                _lastScreenSize.x != Screen.width ||
                _lastScreenSize.y != Screen.height ||
                _lastOrientation != Screen.orientation)
            {
                ApplySafeArea();
            }
        }

        /// <summary>
        /// Returns false when Android/iOS transiently reports a stale pre-rotation Portrait
        /// Screen.safeArea (e.g. 1080x2400) inside a newly rotated Landscape frame (2400x1080),
        /// which would otherwise squeeze the entire HUD into the left ~45% of the display.
        /// </summary>
        public static bool IsSafeAreaPlausible(Rect rawSafe, int screenWidth, int screenHeight)
        {
            if (screenWidth < 64 || screenHeight < 64) return false;
            if (rawSafe.width < screenWidth * 0.65f) return false;
            if (rawSafe.height < screenHeight * 0.65f) return false;
            if (rawSafe.xMin < -1f || rawSafe.yMin < -1f) return false;
            if (rawSafe.xMax > screenWidth + 1.5f || rawSafe.yMax > screenHeight + 1.5f) return false;
            return true;
        }

        public static Rect SanitizeSafeArea(Rect rawSafe, int screenWidth, int screenHeight)
        {
            if (screenWidth <= 0 || screenHeight <= 0) return rawSafe;
            return IsSafeAreaPlausible(rawSafe, screenWidth, screenHeight)
                ? rawSafe
                : new Rect(0f, 0f, screenWidth, screenHeight);
        }

        public void ApplySafeArea()
        {
            if (_rectTransform == null) _rectTransform = GetComponent<RectTransform>();
            if (Screen.width <= 0 || Screen.height <= 0) return;

            _lastSafeArea = Screen.safeArea;
            _lastScreenSize = new Vector2Int(Screen.width, Screen.height);
            _lastOrientation = Screen.orientation;

            Rect safe = SanitizeSafeArea(Screen.safeArea, Screen.width, Screen.height);

            Vector2 anchorMin = safe.position;
            Vector2 anchorMax = safe.position + safe.size;
            anchorMin.x = Mathf.Clamp01(anchorMin.x / Screen.width);
            anchorMin.y = Mathf.Clamp01(anchorMin.y / Screen.height);
            anchorMax.x = Mathf.Clamp01(anchorMax.x / Screen.width);
            anchorMax.y = Mathf.Clamp01(anchorMax.y / Screen.height);

            _rectTransform.anchorMin = anchorMin;
            _rectTransform.anchorMax = anchorMax;
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
