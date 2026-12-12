using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Persistent UI transition &amp; toast coordinator providing smooth 0.25s screen fades
    /// across Portrait &lt;-&gt; Landscape scene switches and non-intrusive status toasts.
    /// </summary>
    public sealed class UIManager : MonoBehaviour
    {
        public static UIManager Instance { get; private set; }

        private Canvas _overlayCanvas;
        private CanvasGroup _fadeGroup;
        private CanvasGroup _toastGroup;
        private TextMeshProUGUI _toastLabel;
        private Coroutine _toastRoutine;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            BuildTransitionOverlay();
        }

        public static UIManager EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("UIManager");
            return go.AddComponent<UIManager>();
        }

        public IEnumerator FadeOutTransition(float duration = 0.22f)
        {
            if (_fadeGroup == null) yield break;
            _fadeGroup.blocksRaycasts = true;
            yield return FadeGroup(_fadeGroup, _fadeGroup.alpha, 1f, duration);
        }

        public IEnumerator FadeInTransition(float duration = 0.24f)
        {
            if (_fadeGroup == null) yield break;
            yield return FadeGroup(_fadeGroup, _fadeGroup.alpha, 0f, duration);
            _fadeGroup.blocksRaycasts = false;
        }

        public void ShowToast(string message, float duration = 2.2f)
        {
            if (_toastGroup == null || _toastLabel == null || string.IsNullOrWhiteSpace(message)) return;
            _toastLabel.text = message;
            if (_toastRoutine != null) StopCoroutine(_toastRoutine);
            _toastRoutine = StartCoroutine(ToastRoutine(duration));
        }

        private IEnumerator ToastRoutine(float holdDuration)
        {
            yield return FadeGroup(_toastGroup, _toastGroup.alpha, 1f, 0.16f);
            yield return new WaitForSecondsRealtime(holdDuration);
            yield return FadeGroup(_toastGroup, _toastGroup.alpha, 0f, 0.22f);
            _toastRoutine = null;
        }

        private static IEnumerator FadeGroup(CanvasGroup group, float from, float to, float duration)
        {
            float elapsed = 0f;
            group.alpha = from;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration));
                group.alpha = Mathf.Lerp(from, to, t);
                yield return null;
            }
            group.alpha = to;
        }

        private void BuildTransitionOverlay()
        {
            var canvasGo = new GameObject("TransitionCanvas");
            canvasGo.transform.SetParent(transform, false);
            _overlayCanvas = canvasGo.AddComponent<Canvas>();
            _overlayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _overlayCanvas.sortingOrder = 999;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            // Fade Curtain (warm chocolate ink instead of harsh black)
            var fadeGo = new GameObject("FadeCurtain");
            fadeGo.transform.SetParent(canvasGo.transform, false);
            var fadeRt = fadeGo.AddComponent<RectTransform>();
            fadeRt.anchorMin = Vector2.zero;
            fadeRt.anchorMax = Vector2.one;
            fadeRt.offsetMin = Vector2.zero;
            fadeRt.offsetMax = Vector2.zero;
            var fadeImg = fadeGo.AddComponent<UnityEngine.UI.Image>();
            fadeImg.color = SnackPalette.InkBrown;
            fadeImg.raycastTarget = false;
            _fadeGroup = fadeGo.AddComponent<CanvasGroup>();
            _fadeGroup.alpha = 0f;
            _fadeGroup.blocksRaycasts = false;

            // Top Toast Pill
            var toastGo = new GameObject("ToastPill");
            toastGo.transform.SetParent(canvasGo.transform, false);
            var toastRt = toastGo.AddComponent<RectTransform>();
            toastRt.anchorMin = new Vector2(0.5f, 1f);
            toastRt.anchorMax = new Vector2(0.5f, 1f);
            toastRt.pivot = new Vector2(0.5f, 1f);
            toastRt.anchoredPosition = new Vector2(0f, -86f);
            toastRt.sizeDelta = new Vector2(720f, 76f);
            var toastImg = toastGo.AddComponent<UnityEngine.UI.Image>();
            toastImg.color = SnackPalette.InkBrown;
            toastImg.raycastTarget = false;
            _toastGroup = toastGo.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toastGroup.blocksRaycasts = false;

            var labelGo = new GameObject("ToastText");
            labelGo.transform.SetParent(toastGo.transform, false);
            var labelRt = labelGo.AddComponent<RectTransform>();
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(20f, 8f);
            labelRt.offsetMax = new Vector2(-20f, -8f);
            _toastLabel = labelGo.AddComponent<TextMeshProUGUI>();
            _toastLabel.alignment = TextAlignmentOptions.Center;
            _toastLabel.fontSize = 28f;
            _toastLabel.fontStyle = FontStyles.Bold;
            _toastLabel.color = SnackPalette.CreamLight;
            _toastLabel.raycastTarget = false;
        }
    }
}
