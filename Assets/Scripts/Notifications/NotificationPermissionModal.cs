using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.UI;

namespace SnackAndLadder.Notifications
{
    /// <summary>
    /// Friendly Snack &amp; Ladder pre-permission dialog shown strictly just-in-time
    /// (never on Splash or first-ever screen) before invoking Android 13+'s system
    /// POST_NOTIFICATIONS permission dialog.
    /// </summary>
    public sealed class NotificationPermissionModal : MonoBehaviour
    {
        private GameObject _rootCanvasObj;
        private Action _onAllow;
        private Action _onNotNow;
        private bool _resolved;

        public bool IsVisible => _rootCanvasObj != null;

        public void Show(Action onAllow, Action onNotNow)
        {
            DismissImmediate();
            _onAllow = onAllow;
            _onNotNow = onNotNow;
            _resolved = false;
            BuildModalUi();
        }

        public void DismissImmediate()
        {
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

        private void BuildModalUi()
        {
            bool landscape = Screen.width > Screen.height;

            _rootCanvasObj = new GameObject("NotificationPermissionCanvas");
            _rootCanvasObj.transform.SetParent(transform, false);

            var canvas = _rootCanvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 940;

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

            var plaque = SnackUiFactory.CreateWoodPlaque(scrim.transform, "NotifyCard", SnackPalette.CreamLight, 10f);
            SetAnchored(plaque.root,
                landscape ? new Vector2(0.24f, 0.14f) : new Vector2(0.07f, 0.22f),
                landscape ? new Vector2(0.76f, 0.86f) : new Vector2(0.93f, 0.78f));
            RectTransform face = plaque.face;

            var ribbon = SnackUiFactory.CreateHeaderRibbon(face, "NotifyRibbon", "STAY IN THE LOOP!",
                SnackPalette.GoldenYellow, SnackPalette.GoldenYellowDark, SnackPalette.InkBrown, landscape ? 32f : 34f);
            SetAnchored(ribbon, new Vector2(0.08f, 0.80f), new Vector2(0.92f, 0.94f));

            // Branded Snack & Ladder emblem spotlight
            Sprite emblem = Resources.Load<Sprite>("UI/AppLogoEmblem");
            if (emblem != null)
            {
                var emblemGo = new GameObject("NotifyEmblem", typeof(RectTransform), typeof(UnityEngine.UI.Image));
                emblemGo.transform.SetParent(face, false);
                SetAnchored(emblemGo.GetComponent<RectTransform>(),
                    landscape ? new Vector2(0.36f, 0.50f) : new Vector2(0.32f, 0.52f),
                    landscape ? new Vector2(0.64f, 0.77f) : new Vector2(0.68f, 0.77f));
                var eImg = emblemGo.GetComponent<UnityEngine.UI.Image>();
                eImg.sprite = emblem;
                eImg.preserveAspect = true;
                eImg.raycastTarget = false;
            }

            var body = SnackUiFactory.CreateText(face, "NotifyDesc",
                "Turn on alerts for new Snack & Ladder updates, seasonal events, and multiplayer fun.\nYou can change this anytime in Settings.",
                landscape ? 23f : 25f, SnackPalette.InkBrown);
            SetAnchored(body.rectTransform,
                emblem != null ? new Vector2(0.08f, 0.26f) : new Vector2(0.08f, 0.36f),
                emblem != null ? new Vector2(0.92f, 0.49f) : new Vector2(0.92f, 0.74f));

            var allowBtn = SnackUiFactory.CreateCartoonButton(face, "EnableAlertsBtn", "ENABLE ALERTS",
                SnackPalette.BrightGreen, SnackPalette.BrightGreenDark, Color.white, landscape ? 26f : 28f);
            SetAnchored(allowBtn.GetComponent<RectTransform>(), new Vector2(0.06f, 0.06f), new Vector2(0.52f, 0.21f));
            allowBtn.onClick.AddListener(HandleAllow);

            var laterBtn = SnackUiFactory.CreateCartoonButton(face, "NotNowBtn", "NOT NOW",
                SnackPalette.WarmOrange, SnackPalette.WarmOrangeDark, Color.white, landscape ? 26f : 28f);
            SetAnchored(laterBtn.GetComponent<RectTransform>(), new Vector2(0.56f, 0.06f), new Vector2(0.94f, 0.21f));
            laterBtn.onClick.AddListener(HandleNotNow);
        }

        private void HandleAllow()
        {
            if (_resolved) return;
            _resolved = true;
            Action cb = _onAllow;
            DismissImmediate();
            cb?.Invoke();
        }

        private void HandleNotNow()
        {
            if (_resolved) return;
            _resolved = true;
            Action cb = _onNotNow;
            DismissImmediate();
            cb?.Invoke();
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
