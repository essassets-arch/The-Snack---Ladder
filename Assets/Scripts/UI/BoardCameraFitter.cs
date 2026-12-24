using UnityEngine;
using SnackAndLadder.Board;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Frames the 2D orthographic gameplay camera so the 10x10 board sits large, centered,
    /// and completely unobstructed inside the landscape HUD's central safe viewport across
    /// every mobile aspect ratio (4:3, 16:9, 19.5:9, 20:9, 21:9, 22:9) and notched Screen.safeArea.
    /// Also dynamically fits TabletopBackdrop edge-to-edge so ultra-wide screens never show blank borders.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class BoardCameraFitter : MonoBehaviour
    {
        public static readonly Vector2 DefaultViewportMin = new Vector2(0.235f, 0.025f);
        public static readonly Vector2 DefaultViewportMax = new Vector2(0.765f, 0.870f);

        [SerializeField] private BoardManager boardManager;
        [SerializeField] private RectTransform boardViewportRect;
        [SerializeField] private Canvas hudCanvas;
        [SerializeField] private float paddingMargin = 0.36f;
        [SerializeField] private SpriteRenderer tabletopBackdrop;

        private Camera _cam;
        private int _lastW;
        private int _lastH;
        private float _lastAspect;
        private Rect _lastSafeArea = Rect.zero;
        private float _backdropZ = 4f;

        private void Awake()
        {
            _cam = GetComponent<Camera>();
            ResolveBackdropIfNeeded();
        }

        public void Bind(BoardManager board, RectTransform viewportRect, Canvas canvas)
        {
            boardManager = board;
            boardViewportRect = viewportRect;
            hudCanvas = canvas;
            ResolveBackdropIfNeeded();
            FitBoard();
        }

        private void LateUpdate()
        {
            if (_cam == null) _cam = GetComponent<Camera>();
            float currentAspect = GetSafeAspect();
            Rect currentSafe = Screen.safeArea;
            if (Screen.width != _lastW ||
                Screen.height != _lastH ||
                Mathf.Abs(currentAspect - _lastAspect) > 0.005f ||
                !ApproximatelyEqualRect(_lastSafeArea, currentSafe))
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
            _lastSafeArea = Screen.safeArea;

            // Guarantee camera viewport & projection matrix match the current full display after rotation
            _cam.rect = new Rect(0f, 0f, 1f, 1f);
            _cam.ResetAspect();
            _cam.orthographic = true;

            Vector2 boardSize = boardManager != null
                ? boardManager.GetOuterBoardWorldSize()
                : BoardGeometry.GetOuterFrameDimensions();

            Vector2 vpMin = boardViewportRect != null ? boardViewportRect.anchorMin : DefaultViewportMin;
            Vector2 vpMax = boardViewportRect != null ? boardViewportRect.anchorMax : DefaultViewportMax;

            ComputeCameraFraming(
                boardSize,
                paddingMargin,
                Screen.width,
                Screen.height,
                Screen.safeArea,
                vpMin,
                vpMax,
                aspect,
                out float orthoSize,
                out Vector2 cameraOffset);

            _cam.orthographicSize = orthoSize;

            Vector3 boardOrigin = boardManager != null ? boardManager.transform.position : Vector3.zero;
            Vector3 newCamPos = new Vector3(boardOrigin.x + cameraOffset.x, boardOrigin.y + cameraOffset.y, -10f);
            transform.position = newCamPos;

            FitBackdropToCamera(newCamPos, orthoSize, aspect);
        }

        /// <summary>
        /// Pure, deterministic camera-framing calculation shared by runtime and EditMode regression tests.
        /// Guarantees the entire 10x10 wooden board + padding fits strictly inside the HUD's central
        /// safe viewport across every screen aspect ratio and notch/gesture-bar Screen.safeArea inset.
        /// </summary>
        public static void ComputeCameraFraming(
            Vector2 boardOuterSize,
            float paddingMargin,
            int screenWidth,
            int screenHeight,
            Rect safeArea,
            Vector2 viewportAnchorMin,
            Vector2 viewportAnchorMax,
            float aspect,
            out float orthoSize,
            out Vector2 cameraOffsetFromBoardOrigin)
        {
            float safeAspect = Mathf.Max(0.4f, aspect);
            float boardW = Mathf.Max(1f, boardOuterSize.x) + Mathf.Max(0f, paddingMargin) * 2f;
            float boardH = Mathf.Max(1f, boardOuterSize.y) + Mathf.Max(0f, paddingMargin) * 2f;

            float normMinX = DefaultViewportMin.x;
            float normMaxX = DefaultViewportMax.x;
            float normMinY = DefaultViewportMin.y;
            float normMaxY = DefaultViewportMax.y;

            float safeMinX = 0f, safeMaxX = 1f, safeMinY = 0f, safeMaxY = 1f;
            if (screenWidth >= 64 && screenHeight >= 64)
            {
                Rect sanitizedSafe = SafeAreaFitter.SanitizeSafeArea(safeArea, screenWidth, screenHeight);
                safeMinX = Mathf.Clamp01(sanitizedSafe.xMin / screenWidth);
                safeMaxX = Mathf.Clamp01(sanitizedSafe.xMax / screenWidth);
                safeMinY = Mathf.Clamp01(sanitizedSafe.yMin / screenHeight);
                safeMaxY = Mathf.Clamp01(sanitizedSafe.yMax / screenHeight);
            }

            float safeW = Mathf.Max(0.45f, safeMaxX - safeMinX);
            float safeH = Mathf.Max(0.45f, safeMaxY - safeMinY);
            float computedMinX = safeMinX + Mathf.Clamp01(viewportAnchorMin.x) * safeW;
            float computedMaxX = safeMinX + Mathf.Clamp01(viewportAnchorMax.x) * safeW;
            float computedMinY = safeMinY + Mathf.Clamp01(viewportAnchorMin.y) * safeH;
            float computedMaxY = safeMinY + Mathf.Clamp01(viewportAnchorMax.y) * safeH;

            if ((computedMaxX - computedMinX) > 0.25f && (computedMaxY - computedMinY) > 0.25f)
            {
                normMinX = computedMinX;
                normMaxX = computedMaxX;
                normMinY = computedMinY;
                normMaxY = computedMaxY;
            }

            float availW = Mathf.Max(0.28f, normMaxX - normMinX);
            float availH = Mathf.Max(0.28f, normMaxY - normMinY);

            float orthoByHeight = (boardH * 0.5f) / availH;
            float orthoByWidth = (boardW * 0.5f) / (availW * safeAspect);
            orthoSize = Mathf.Max(orthoByHeight, orthoByWidth);

            // Screen center is (0.5, 0.5); if viewport center is shifted, offset camera in opposite direction.
            float centerNormX = (normMinX + normMaxX) * 0.5f;
            float centerNormY = (normMinY + normMaxY) * 0.5f;
            float worldSpanH = orthoSize * 2f;
            float worldSpanW = worldSpanH * safeAspect;

            float camX = -(centerNormX - 0.5f) * worldSpanW;
            float camY = -(centerNormY - 0.5f) * worldSpanH;
            cameraOffsetFromBoardOrigin = new Vector2(camX, camY);
        }

        public static float ComputeBackdropUniformScale(Vector2 spriteLocalSize, float orthoSize, float aspect, float overscan = 1.12f)
        {
            float safeW = Mathf.Max(0.1f, spriteLocalSize.x);
            float safeH = Mathf.Max(0.1f, spriteLocalSize.y);
            float viewH = Mathf.Max(1f, orthoSize * 2f);
            float viewW = viewH * Mathf.Max(0.4f, aspect);
            float scaleX = viewW / safeW;
            float scaleY = viewH / safeH;
            return Mathf.Max(scaleX, scaleY) * Mathf.Max(1.0f, overscan);
        }

        private void ResolveBackdropIfNeeded()
        {
            if (tabletopBackdrop != null) return;
            GameObject bgGo = GameObject.Find("TabletopBackdrop");
            if (bgGo != null)
            {
                tabletopBackdrop = bgGo.GetComponent<SpriteRenderer>();
                _backdropZ = bgGo.transform.position.z;
            }
        }

        private void FitBackdropToCamera(Vector3 camPos, float orthoSize, float aspect)
        {
            ResolveBackdropIfNeeded();
            if (tabletopBackdrop == null || tabletopBackdrop.sprite == null) return;

            Vector2 spriteSize = tabletopBackdrop.sprite.bounds.size;
            float uniformScale = ComputeBackdropUniformScale(spriteSize, orthoSize, aspect, 1.12f);
            tabletopBackdrop.transform.position = new Vector3(camPos.x, camPos.y, _backdropZ);
            tabletopBackdrop.transform.localScale = Vector3.one * uniformScale;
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

        private static bool ApproximatelyEqualRect(Rect a, Rect b)
        {
            return Mathf.Abs(a.x - b.x) < 0.5f &&
                   Mathf.Abs(a.y - b.y) < 0.5f &&
                   Mathf.Abs(a.width - b.width) < 0.5f &&
                   Mathf.Abs(a.height - b.height) < 0.5f;
        }
    }
}
