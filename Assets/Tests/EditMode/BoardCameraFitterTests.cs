using NUnit.Framework;
using UnityEngine;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.UI;

namespace SnackAndLadder.Tests.EditMode
{
    /// <summary>
    /// Regression tests proving the 10x10 board and wooden tabletop backdrop fit completely
    /// inside the landscape HUD's central safe viewport across 4:3, 16:9, 19.5:9, 20:9, 21:9,
    /// and 22:9 screens with realistic Android 15/16 punch-hole notch &amp; gesture-bar Screen.safeArea insets.
    /// </summary>
    public sealed class BoardCameraFitterTests
    {
        private static readonly Vector2 BoardOuterSize = BoardGeometry.GetOuterFrameDimensions();
        private const float PaddingMargin = 0.36f;

        [TestCase(1920, 1080, 0, 0, 1920, 1080, TestName = "16_9_FullScreen")]
        [TestCase(2340, 1080, 96, 48, 2244, 1032, TestName = "19_5_9_LeftNotchAndNavBar")]
        [TestCase(2400, 1080, 112, 48, 2240, 1032, TestName = "20_9_NotchedAndroidPhone")]
        [TestCase(2520, 1080, 120, 56, 2280, 1024, TestName = "21_9_UltraWideNotchedPhone")]
        [TestCase(2640, 1080, 128, 60, 2384, 1020, TestName = "22_9_TallFoldableCoverScreen")]
        [TestCase(2048, 1536, 0, 40, 2048, 1496, TestName = "4_3_TabletLandscape")]
        public void ComputeCameraFraming_EntireBoardFitsStrictlyInsideSafeCenterViewport(
            int screenW,
            int screenH,
            float safeX,
            float safeY,
            float safeW,
            float safeH)
        {
            var safeArea = new Rect(safeX, safeY, safeW, safeH);
            float aspect = (float)screenW / screenH;

            BoardCameraFitter.ComputeCameraFraming(
                BoardOuterSize,
                PaddingMargin,
                screenW,
                screenH,
                safeArea,
                BoardCameraFitter.DefaultViewportMin,
                BoardCameraFitter.DefaultViewportMax,
                aspect,
                out float orthoSize,
                out Vector2 camOffset);

            Assert.Greater(orthoSize, 4.0f, "Camera orthographic size must be valid and positive.");

            // Compute expected viewport bounds in normalized [0..1] screen coordinates
            float safeMinX = safeArea.xMin / screenW;
            float safeMaxX = safeArea.xMax / screenW;
            float safeMinY = safeArea.yMin / screenH;
            float safeMaxY = safeArea.yMax / screenH;

            float vpMinX = safeMinX + BoardCameraFitter.DefaultViewportMin.x * (safeMaxX - safeMinX);
            float vpMaxX = safeMinX + BoardCameraFitter.DefaultViewportMax.x * (safeMaxX - safeMinX);
            float vpMinY = safeMinY + BoardCameraFitter.DefaultViewportMin.y * (safeMaxY - safeMinY);
            float vpMaxY = safeMinY + BoardCameraFitter.DefaultViewportMax.y * (safeMaxY - safeMinY);

            // Project all 4 outer corners of the wooden board frame into normalized viewport coordinates
            float halfW = BoardOuterSize.x * 0.5f;
            float halfH = BoardOuterSize.y * 0.5f;
            float viewSpanH = orthoSize * 2f;
            float viewSpanW = viewSpanH * aspect;

            float boardLeftNorm = 0.5f + (-halfW - camOffset.x) / viewSpanW;
            float boardRightNorm = 0.5f + (halfW - camOffset.x) / viewSpanW;
            float boardBottomNorm = 0.5f + (-halfH - camOffset.y) / viewSpanH;
            float boardTopNorm = 0.5f + (halfH - camOffset.y) / viewSpanH;

            Assert.GreaterOrEqual(boardLeftNorm, vpMinX - 0.001f, $"Board left edge ({boardLeftNorm:F4}) clipped into LeftPlayerRail ({vpMinX:F4}).");
            Assert.LessOrEqual(boardRightNorm, vpMaxX + 0.001f, $"Board right edge ({boardRightNorm:F4}) clipped into RightDiceDock ({vpMaxX:F4}).");
            Assert.GreaterOrEqual(boardBottomNorm, vpMinY - 0.001f, $"Board bottom edge ({boardBottomNorm:F4}) clipped below safe bottom ({vpMinY:F4}).");
            Assert.LessOrEqual(boardTopNorm, vpMaxY + 0.001f, $"Board top edge ({boardTopNorm:F4}) clipped into TopBar ({vpMaxY:F4}).");

            // Confirm tabletop backdrop covers 100% of camera span with overscan
            var sampleSpriteSize = new Vector2(10.24f, 5.76f); // 16:9 1024x576 backdrop at 100 PPU
            float bgScale = BoardCameraFitter.ComputeBackdropUniformScale(sampleSpriteSize, orthoSize, aspect, 1.12f);
            Assert.GreaterOrEqual(sampleSpriteSize.x * bgScale, viewSpanW * 1.10f, "Tabletop backdrop width must exceed camera width with overscan.");
            Assert.GreaterOrEqual(sampleSpriteSize.y * bgScale, viewSpanH * 1.10f, "Tabletop backdrop height must exceed camera height with overscan.");
        }

        [Test]
        public void ComputeCameraFraming_AdaptsOffsetWhenAndroidSafeAreaUpdatesPostRotation()
        {
            const int w = 2400;
            const int h = 1080;
            float aspect = (float)w / h;

            // Frame 1: raw full-screen safe area before Android insets dispatch
            BoardCameraFitter.ComputeCameraFraming(
                BoardOuterSize, PaddingMargin, w, h, new Rect(0, 0, w, h),
                BoardCameraFitter.DefaultViewportMin, BoardCameraFitter.DefaultViewportMax,
                aspect, out float orthoBefore, out Vector2 offsetBefore);

            // Frame 4: left punch-hole notch (120px) + bottom gesture bar (60px) applied
            BoardCameraFitter.ComputeCameraFraming(
                BoardOuterSize, PaddingMargin, w, h, new Rect(120, 60, w - 120, h - 60),
                BoardCameraFitter.DefaultViewportMin, BoardCameraFitter.DefaultViewportMax,
                aspect, out float orthoAfter, out Vector2 offsetAfter);

            Assert.Greater(orthoAfter, orthoBefore, "Camera must zoom out slightly when SafeArea reduces usable viewport height.");
            Assert.AreNotEqual(offsetBefore.x, offsetAfter.x, "Camera X offset must shift away from asymmetric left camera notch.");
            Assert.AreNotEqual(offsetBefore.y, offsetAfter.y, "Camera Y offset must shift up above bottom gesture bar.");
        }

        [Test]
        public void SafeAreaFitter_RejectsStalePortraitSafeAreaInsideLandscapeFrame_AndPreventsHalfScreenCut()
        {
            const int landW = 2400;
            const int landH = 1080;

            // Simulate Android reporting a stale Portrait SafeArea (1080x2400) inside a Landscape (2400x1080) frame
            var stalePortraitSafe = new Rect(0f, 0f, 1080f, 2400f);
            Assert.IsFalse(SafeAreaFitter.IsSafeAreaPlausible(stalePortraitSafe, landW, landH));

            Rect sanitized = SafeAreaFitter.SanitizeSafeArea(stalePortraitSafe, landW, landH);
            Assert.AreEqual(new Rect(0f, 0f, landW, landH), sanitized, "Stale Portrait safeArea must fall back to full Landscape screen.");

            // Confirm ComputeCameraFraming centers the board normally instead of squeezing into the left 45%
            float aspect = (float)landW / landH;
            BoardCameraFitter.ComputeCameraFraming(
                BoardOuterSize, PaddingMargin, landW, landH, stalePortraitSafe,
                BoardCameraFitter.DefaultViewportMin, BoardCameraFitter.DefaultViewportMax,
                aspect, out float orthoStale, out Vector2 offsetStale);

            BoardCameraFitter.ComputeCameraFraming(
                BoardOuterSize, PaddingMargin, landW, landH, new Rect(0f, 0f, landW, landH),
                BoardCameraFitter.DefaultViewportMin, BoardCameraFitter.DefaultViewportMax,
                aspect, out float orthoFull, out Vector2 offsetFull);

            Assert.AreEqual(orthoFull, orthoStale, 0.001f);
            Assert.AreEqual(offsetFull.x, offsetStale.x, 0.001f);
            Assert.AreEqual(offsetFull.y, offsetStale.y, 0.001f);

            // Real notched Landscape SafeArea MUST still be accepted cleanly
            var realNotchSafe = new Rect(112f, 48f, 2240f, 1032f);
            Assert.IsTrue(SafeAreaFitter.IsSafeAreaPlausible(realNotchSafe, landW, landH));
            Assert.AreEqual(realNotchSafe, SafeAreaFitter.SanitizeSafeArea(realNotchSafe, landW, landH));
        }

        [Test]
        public void OrientationManager_MatchesExpectedOrientation_ValidatesPortraitAndLandscape()
        {
            Assert.IsTrue(OrientationManager.MatchesExpectedOrientation(2400, 1080, expectLandscape: true));
            Assert.IsFalse(OrientationManager.MatchesExpectedOrientation(1080, 2400, expectLandscape: true));
            Assert.IsTrue(OrientationManager.MatchesExpectedOrientation(1080, 2400, expectLandscape: false));
            Assert.IsFalse(OrientationManager.MatchesExpectedOrientation(2400, 1080, expectLandscape: false));
            Assert.IsFalse(OrientationManager.MatchesExpectedOrientation(0, 0, expectLandscape: true));
        }
    }
}
