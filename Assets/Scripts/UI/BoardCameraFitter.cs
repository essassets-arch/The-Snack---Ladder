using UnityEngine;
using SnackAndLadder.Board;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Frames the 2D orthographic gameplay camera so the 10x10 board sits large, centered,
    /// and completely unobstructed inside the landscape HUD's central safe viewport across
    /// every mobile aspect ratio (16:9, 19.5:9, 20:9, 4:3) and Editor preview window.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class BoardCameraFitter : MonoBehaviour
    {
        [SerializeField] private BoardManager boardManager;
        [SerializeField] private RectTransform boardViewportRect;
        [SerializeField] private Canvas hudCanvas;
        [SerializeField] private float paddingMargin = 0.36f;

        private Camera _cam;
        private int _lastW;
        private int _lastH;
        private float _lastAspect;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
        }

        public void Bind(BoardManager board, RectTransform viewportRect, Canvas canvas)
        {
            boardManager = board;
            boardViewportRect = viewportRect;
            hudCanvas = canvas;
            FitBoard();
        }

        private void LateUpdate()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            float currentAspect = GetSafeAspect();
            if (Screen.width != _lastW || Screen.height != _lastH || Mathf.Abs(currentAspect - _lastAspect) > 0.01f)
            {
                FitBoard();
            }
        }

        public void FitBoard()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            if (_cam == null) return;

            _lastW = Screen.width;
            _lastH = Screen.height;
            float aspect = GetSafeAspect();
            _lastAspect = aspect;
            _cam.orthographic = true;

            Vector2 boardSize = boardManager != null
                ? boardManager.GetOuterBoardWorldSize()
                : BoardGeometry.GetOuterFrameDimensions();
            float boardW = boardSize.x + paddingMargin * 2f;
            float boardH = boardSize.y + paddingMargin * 2f;

            // Read exact normalized anchors from BoardViewportRect (independent of Editor 10x10 collapsed tabs)
            float normMinX = 0.235f;
            float normMaxX = 0.765f;
            float normMinY = 0.025f;
            float normMaxY = 0.865f;

            if (boardViewportRect != null)
            {
                Vector2 aMin = boardViewportRect.anchorMin;
                Vector2 aMax = boardViewportRect.anchorMax;

                // Intersect with SafeArea normalized bounds when on a real mobile screen
                float safeMinX = 0f, safeMaxX = 1f, safeMinY = 0f, safeMaxY = 1f;
                if (Screen.width >= 64 && Screen.height >= 64)
                {
                    Rect safe = Screen.safeArea;
                    safeMinX = Mathf.Clamp01(safe.xMin / Screen.width);
                    safeMaxX = Mathf.Clamp01(safe.xMax / Screen.width);
                    safeMinY = Mathf.Clamp01(safe.yMin / Screen.height);
                    safeMaxY = Mathf.Clamp01(safe.yMax / Screen.height);
                }

                float safeW = Mathf.Max(0.5f, safeMaxX - safeMinX);
                float safeH = Mathf.Max(0.5f, safeMaxY - safeMinY);
                float computedMinX = safeMinX + aMin.x * safeW;
                float computedMaxX = safeMinX + aMax.x * safeW;
                float computedMinY = safeMinY + aMin.y * safeH;
                float computedMaxY = safeMinY + aMax.y * safeH;

                if ((computedMaxX - computedMinX) > 0.25f && (computedMaxY - computedMinY) > 0.25f)
                {
                    normMinX = computedMinX;
                    normMaxX = computedMaxX;
                    normMinY = computedMinY;
                    normMaxY = computedMaxY;
                }
            }

            float availW = Mathf.Max(0.28f, normMaxX - normMinX);
            float availH = Mathf.Max(0.28f, normMaxY - normMinY);

            float orthoByHeight = (boardH * 0.5f) / availH;
            float orthoByWidth = (boardW * 0.5f) / (availW * aspect);
            float orthoSize = Mathf.Max(orthoByHeight, orthoByWidth);
            _cam.orthographicSize = orthoSize;

            // Center the 10x10 board cleanly at the center of the safe viewport rect
            float centerNormX = (normMinX + normMaxX) * 0.5f;
            float centerNormY = (normMinY + normMaxY) * 0.5f;
            float worldSpanH = orthoSize * 2f;
            float worldSpanW = worldSpanH * aspect;

            // Screen center is (0.5, 0.5); if viewport center is below 0.5, move camera UP so board shifts DOWN into viewport
            float camX = -(centerNormX - 0.5f) * worldSpanW;
            float camY = -(centerNormY - 0.5f) * worldSpanH;

            Vector3 boardOrigin = boardManager != null ? boardManager.transform.position : Vector3.zero;
            transform.position = new Vector3(boardOrigin.x + camX, boardOrigin.y + camY, -10f);
        }

        private float GetSafeAspect()
        {
            if (Screen.width >= 64 && Screen.height >= 64)
            {
                return (float)Screen.width / Screen.height;
            }
            if (_cam != null && _cam.pixelWidth >= 64 && _cam.pixelHeight >= 64)
            {
                return (float)_cam.pixelWidth / _cam.pixelHeight;
            }
            return 16f / 9f;
        }
    }
}
