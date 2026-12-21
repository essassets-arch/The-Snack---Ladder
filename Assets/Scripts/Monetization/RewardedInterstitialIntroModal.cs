using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.UI;

namespace SnackAndLadder.Monetization
{
    /// <summary>
    /// Policy-compliant Rewarded Interstitial opt-out intro screen.
    /// Google AdMob policy requires displaying a clear intro dialog explaining the exact reward
    /// and giving the player an unambiguous opt-out option ("NO THANKS") before presenting a
    /// Rewarded Interstitial ad.
    /// </summary>
    public sealed class RewardedInterstitialIntroModal : MonoBehaviour
    {
        private GameObject _rootCanvasObj;
        private TextMeshProUGUI _countdownLabel;
        private Coroutine _countdownRoutine;
        private Action _onAccept;
        private Action _onDecline;
        private bool _resolved;

        public void Show(int countdownSeconds, Action onAccept, Action onDecline)
        {
            DismissImmediate();
            _onAccept = onAccept;
            _onDecline = onDecline;
            _resolved = false;

            BuildModalUi(Mathf.Clamp(countdownSeconds, 3, 10));
            _countdownRoutine = StartCoroutine(CountdownRoutine(Mathf.Clamp(countdownSeconds, 3, 10)));
        }

        public void DismissImmediate()
        {
            if (_countdownRoutine != null)
            {
                StopCoroutine(_countdownRoutine);
                _countdownRoutine = null;
            }
            if (_rootCanvasObj != null)
            {
                Destroy(_rootCanvasObj);
                _rootCanvasObj = null;
            }
        }

        private void OnDestroy()
        {
            DismissImmediate();
        }

        private void BuildModalUi(int countdownSeconds)
        {
            bool landscape = Screen.width > Screen.height;

            _rootCanvasObj = new GameObject("RewardedInterstitialIntroCanvas");
            _rootCanvasObj.transform.SetParent(transform, false);

            var canvas = _rootCanvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 950;

            var scaler = _rootCanvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = landscape ? new Vector2(1920f, 1080f) : new Vector2(1080f, 1920f);
            scaler.matchWidthOrHeight = 0.5f;

            _rootCanvasObj.AddComponent<GraphicRaycaster>();

            var scrim = new GameObject("Scrim", typeof(RectTransform), typeof(UnityEngine.UI.Image));
            scrim.transform.SetParent(_rootCanvasObj.transform, false);
            SnackUiFactory.StretchFull(scrim.GetComponent<RectTransform>());
            var scrimImg = scrim.GetComponent<UnityEngine.UI.Image>();
            scrimImg.color = SnackPalette.OverlayScrim;
            scrimImg.raycastTarget = true;

            var plaque = SnackUiFactory.CreateWoodPlaque(scrim.transform, "IntroCard", SnackPalette.CreamLight, 10f);
            SetAnchored(plaque.root,
                landscape ? new Vector2(0.24f, 0.16f) : new Vector2(0.07f, 0.24f),
                landscape ? new Vector2(0.76f, 0.84f) : new Vector2(0.93f, 0.76f));
            RectTransform face = plaque.face;

            var ribbon = SnackUiFactory.CreateHeaderRibbon(face, "OfferRibbon", "AD-FREE NEXT MATCH",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, landscape ? 32f : 34f);
            SetAnchored(ribbon, new Vector2(0.08f, 0.78f), new Vector2(0.92f, 0.94f));

            var body = SnackUiFactory.CreateText(face, "OfferDesc",
                "Watch a short sponsor video to play your next match with ZERO ads!\nYou can skip anytime right now.",
                landscape ? 24f : 26f, SnackPalette.InkBrown);
            SetAnchored(body.rectTransform, new Vector2(0.08f, 0.48f), new Vector2(0.92f, 0.74f));

            var countdownPill = SnackUiFactory.CreatePill(face, "CountdownPill", SnackPalette.CreamWarm);
            SetAnchored(countdownPill, new Vector2(0.22f, 0.31f), new Vector2(0.78f, 0.44f));
            _countdownLabel = SnackUiFactory.CreateText(countdownPill, "CountdownText",
                $"Starting in {countdownSeconds}s...", landscape ? 24f : 26f, SnackPalette.WarmOrangeDark);
            SnackUiFactory.StretchFull(_countdownLabel.rectTransform, 8f);

            var watchBtn = SnackUiFactory.CreateCartoonButton(face, "WatchOfferBtn", "WATCH NOW",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, landscape ? 28f : 30f);
            SetAnchored(watchBtn.GetComponent<RectTransform>(), new Vector2(0.07f, 0.08f), new Vector2(0.48f, 0.25f));
            watchBtn.onClick.AddListener(HandleAccept);

            var skipBtn = SnackUiFactory.CreateCartoonButton(face, "SkipOfferBtn", "NO THANKS",
                SnackPalette.CoralRed, SnackPalette.CoralRedDark, Color.white, landscape ? 28f : 30f);
            SetAnchored(skipBtn.GetComponent<RectTransform>(), new Vector2(0.52f, 0.08f), new Vector2(0.93f, 0.25f));
            skipBtn.onClick.AddListener(HandleDecline);
        }

        private IEnumerator CountdownRoutine(int seconds)
        {
            for (int remaining = seconds; remaining > 0; remaining--)
            {
                if (_countdownLabel != null)
                {
                    _countdownLabel.text = $"Starting in {remaining}s...";
                }
                yield return new WaitForSecondsRealtime(1f);
            }

            HandleAccept();
        }

        private void HandleAccept()
        {
            if (_resolved) return;
            _resolved = true;
            Action callback = _onAccept;
            DismissImmediate();
            callback?.Invoke();
        }

        private void HandleDecline()
        {
            if (_resolved) return;
            _resolved = true;
            Action callback = _onDecline;
            DismissImmediate();
            callback?.Invoke();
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
