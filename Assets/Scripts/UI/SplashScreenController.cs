using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Monetization;
using SnackAndLadder.Saving;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Screen 1 — Splash Screen (Boot.unity, responsive Portrait + Landscape).
    /// Displays the bouncing Snack &amp; Ladder emblem, bespoke 2.5D illustrated GameTitleLogo wordmark,
    /// wooden candy-striped loading bar, and Baloo2 status caption inside a centered wood-framed plaque.
    /// </summary>
    public sealed class SplashScreenController : MonoBehaviour
    {
        [SerializeField] private Sprite emblemSprite;
        [SerializeField] private Sprite titleLogoSprite;
        [SerializeField] private float splashDuration = 1.6f;

        private RectTransform _splashCardRect;
        private RectTransform _emblemTransform;
        private RectTransform _progressFillRect;
        private TextMeshProUGUI _statusText;
        private bool _lastLandscape;

        public void SetSprites(Sprite emblem, Sprite titleLogo)
        {
            emblemSprite = emblem;
            titleLogoSprite = titleLogo;
        }

        public void SetEmblemSprite(Sprite sprite) => emblemSprite = sprite;

        public void BuildSplashUi(bool landscape)
        {
            _lastLandscape = landscape;

            Transform safeRoot = transform.Find("SafeAreaRoot");
            if (safeRoot == null)
            {
                var safeGo = new GameObject("SafeAreaRoot", typeof(RectTransform), typeof(SafeAreaFitter));
                safeGo.transform.SetParent(transform, false);
                SnackUiFactory.StretchFull(safeGo.GetComponent<RectTransform>());
                safeRoot = safeGo.transform;
            }

            for (int i = safeRoot.childCount - 1; i >= 0; i--)
            {
                GameObject child = safeRoot.GetChild(i).gameObject;
                if (Application.isPlaying) Destroy(child);
                else DestroyImmediate(child);
            }

            if (emblemSprite == null) emblemSprite = Resources.Load<Sprite>("UI/AppLogoEmblem");
            if (titleLogoSprite == null) titleLogoSprite = Resources.Load<Sprite>("UI/GameTitleLogo");
            if (emblemSprite == null) Debug.LogWarning("[SplashScreen] Missing emblemSprite and Resources/UI/AppLogoEmblem fallback.");
            if (titleLogoSprite == null) Debug.LogWarning("[SplashScreen] Missing titleLogoSprite and Resources/UI/GameTitleLogo fallback.");

            CanvasScaler scaler = GetComponentInParent<CanvasScaler>();
            if (scaler != null)
            {
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
                scaler.referenceResolution = new Vector2(1080f, 1920f);
                scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            }

            // Centered 2.5D Wood-Framed Cream Splash Plaque
            var splashPlaque = SnackUiFactory.CreateWoodPlaque(safeRoot, "SplashCard", SnackPalette.CreamLight, 10f);
            _splashCardRect = splashPlaque.root;
            ApplyCardAnchors(landscape);
            RectTransform face = splashPlaque.face;

            // Warm Cream Spotlight Stage behind the Emblem
            var spotlight = SnackUiFactory.CreatePanel(face, "EmblemStage", SnackPalette.CreamWarm);
            SetAnchored(spotlight, new Vector2(0.07f, 0.50f), new Vector2(0.93f, 0.945f));

            var glowDisc = new GameObject("EmblemGlow", typeof(RectTransform), typeof(UnityEngine.UI.Image), typeof(AspectRatioFitter));
            glowDisc.transform.SetParent(spotlight, false);
            SnackUiFactory.StretchFull(glowDisc.GetComponent<RectTransform>(), 12f);
            glowDisc.GetComponent<AspectRatioFitter>().aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            var glowImg = glowDisc.GetComponent<UnityEngine.UI.Image>();
            glowImg.sprite = SnackUiFactory.GetCircleSprite();
            glowImg.color = new Color(SnackPalette.GoldenYellow.r, SnackPalette.GoldenYellow.g, SnackPalette.GoldenYellow.b, 0.28f);
            glowImg.raycastTarget = false;

            var emblemGo = new GameObject("SplashEmblem", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            emblemGo.transform.SetParent(spotlight, false);
            _emblemTransform = emblemGo.GetComponent<RectTransform>();
            SetAnchored(_emblemTransform, new Vector2(0.14f, 0.06f), new Vector2(0.86f, 0.94f));
            var embImg = emblemGo.GetComponent<UnityEngine.UI.Image>();
            embImg.sprite = emblemSprite;
            embImg.preserveAspect = true;
            embImg.color = Color.white;
            embImg.raycastTarget = false;

            // Bespoke 2.5D Illustrated Cartoon Wordmark ("THE SNACK & LADDER MULTIPLAYER")
            if (titleLogoSprite != null)
            {
                var wordmarkGo = new GameObject("GameTitleLogo", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                wordmarkGo.transform.SetParent(face, false);
                SetAnchored(wordmarkGo.GetComponent<RectTransform>(), new Vector2(0.05f, 0.215f), new Vector2(0.95f, 0.495f));
                var wmImg = wordmarkGo.GetComponent<UnityEngine.UI.Image>();
                wmImg.sprite = titleLogoSprite;
                wmImg.preserveAspect = true;
                wmImg.color = Color.white;
                wmImg.raycastTarget = false;
            }
            else
            {
                var fallbackTitle = SnackUiFactory.CreateText(face, "SplashTitle", SnackPalette.GameTitleTwoLine, 40f, SnackPalette.GoldenYellow, outlined: true);
                SetAnchored(fallbackTitle.rectTransform, new Vector2(0.06f, 0.24f), new Vector2(0.94f, 0.46f));
            }

            // 2.5D Wooden-Framed Candy-Striped Loading Bar
            var candyBar = SnackUiFactory.CreateCandyLoadingBar(face, "CandyLoadingBar", SnackPalette.BrightGreen);
            SetAnchored(candyBar.root, new Vector2(0.11f, 0.115f), new Vector2(0.89f, 0.185f));
            _progressFillRect = candyBar.fillRect;

            // Crisp Bubbly Baloo2 Status Text Below Loading Bar
            _statusText = SnackUiFactory.CreateText(face, "LoadingStatus", "Warming up the snacks...", 23f, SnackPalette.InkBrownMuted, TextAlignmentOptions.Center, FontStyles.Bold);
            SetAnchored(_statusText.rectTransform, new Vector2(0.08f, 0.035f), new Vector2(0.92f, 0.105f));
        }

        private void ApplyCardAnchors(bool landscape)
        {
            if (_splashCardRect == null) return;
            if (landscape)
            {
                SetAnchored(_splashCardRect, new Vector2(0.22f, 0.06f), new Vector2(0.78f, 0.94f));
            }
            else
            {
                SetAnchored(_splashCardRect, new Vector2(0.06f, 0.12f), new Vector2(0.94f, 0.88f));
            }
        }

        private void Update()
        {
            if (!Application.isPlaying) return;
            bool isLandscape = Screen.width > Screen.height;
            if (isLandscape != _lastLandscape)
            {
                _lastLandscape = isLandscape;
                ApplyCardAnchors(isLandscape);
            }
        }

        private IEnumerator Start()
        {
            GameManager gm = GameManager.EnsureExists();
            UIManager.EnsureExists();
            OrientationManager.Instance?.SetPortraitMode();
            AdMobManager.Instance?.SetSurface(AdPlacementSurface.Splash);

            BuildSplashUi(Screen.width > Screen.height);

            float elapsed = 0f;
            while (elapsed < splashDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.2f, splashDuration));

                if (_emblemTransform != null)
                {
                    float bounce = 0.88f + AnimationManager.EaseOutBack(Mathf.Clamp01(t * 1.6f)) * 0.12f;
                    _emblemTransform.localScale = Vector3.one * bounce;
                }
                if (_progressFillRect != null)
                {
                    float fillRatio = Mathf.Clamp(t, 0.10f, 1f);
                    _progressFillRect.anchorMin = Vector2.zero;
                    _progressFillRect.anchorMax = new Vector2(fillRatio, 1f);
                }
                if (_statusText != null)
                {
                    int pct = Mathf.RoundToInt(t * 100f);
                    string phase = t < 0.5f ? "Warming up the snacks..." : "Setting up the board...";
                    _statusText.text = $"{phase}  {pct}%";
                }
                yield return null;
            }

            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : null;
            AppScreenId nextScreen = (profile != null && profile.HasCompletedOnboarding)
                ? AppScreenId.MainLobby
                : AppScreenId.Welcome;

            gm.LoadMainMenu(nextScreen);
        }

        private static void SetAnchored(RectTransform rt, Vector2 min, Vector2 max)
        {
            rt.anchorMin = min;
            rt.anchorMax = max;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
    }
}
