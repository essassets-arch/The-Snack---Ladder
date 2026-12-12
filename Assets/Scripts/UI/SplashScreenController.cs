using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Core;
using SnackAndLadder.Saving;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Screen 1 — Splash Screen (Boot.unity, Portrait).
    /// Boots core singletons, animates the Snack &amp; Ladder emblem + loading bar,
    /// and transitions smoothly into MainMenu (Welcome on first run, MainLobby thereafter).
    /// </summary>
    public sealed class SplashScreenController : MonoBehaviour
    {
        [SerializeField] private RectTransform emblemTransform;
        [SerializeField] private UnityEngine.UI.Image progressFill;
        [SerializeField] private TextMeshProUGUI statusText;
        [SerializeField] private float splashDuration = 1.6f;

        public void Bind(RectTransform emblem, UnityEngine.UI.Image fill, TextMeshProUGUI status)
        {
            emblemTransform = emblem;
            progressFill = fill;
            statusText = status;
        }

        private IEnumerator Start()
        {
            GameManager gm = GameManager.EnsureExists();
            UIManager.EnsureExists();
            OrientationManager.Instance?.SetPortraitMode();

            float elapsed = 0f;
            while (elapsed < splashDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.2f, splashDuration));

                if (emblemTransform != null)
                {
                    float bounce = 0.85f + AnimationManager.EaseOutBack(Mathf.Clamp01(t * 1.6f)) * 0.15f;
                    emblemTransform.localScale = Vector3.one * bounce;
                }
                if (progressFill != null)
                {
                    progressFill.fillAmount = t;
                }
                if (statusText != null)
                {
                    statusText.text = t < 0.5f ? "Warming up the snacks..." : "Setting up the board...";
                }
                yield return null;
            }

            PlayerProfileData profile = SaveManager.Instance != null ? SaveManager.Instance.LoadProfile() : null;
            AppScreenId nextScreen = (profile != null && profile.HasCompletedOnboarding)
                ? AppScreenId.MainLobby
                : AppScreenId.Welcome;

            gm.LoadMainMenu(nextScreen);
        }
    }
}
