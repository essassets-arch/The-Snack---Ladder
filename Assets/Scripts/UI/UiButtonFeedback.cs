using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using SnackAndLadder.Audio;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Tactile 2.5D squash/pop button press feedback + cheerful click audio on every menu &amp; HUD button.
    /// Runs on unscaled time so Pause &amp; Settings menus feel snappy while Time.timeScale == 0.
    /// </summary>
    public sealed class UiButtonFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        [SerializeField] private float pressedScale = 0.93f;
        [SerializeField] private float tweenDuration = 0.09f;
        [SerializeField] private bool playClickSound = true;

        private Vector3 _initialScale = Vector3.one;
        private Coroutine _scaleRoutine;
        private bool _isPressed;

        private void Awake()
        {
            _initialScale = transform.localScale;
        }

        private void OnDisable()
        {
            _isPressed = false;
            transform.localScale = _initialScale;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            var selectable = GetComponent<UnityEngine.UI.Selectable>();
            if (selectable != null && !selectable.interactable) return;

            _isPressed = true;
            if (playClickSound) AudioManager.Instance?.PlayUiClick();
            AnimateTo(_initialScale * pressedScale);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (!_isPressed) return;
            _isPressed = false;
            AnimateTo(_initialScale);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            if (!_isPressed) return;
            _isPressed = false;
            AnimateTo(_initialScale);
        }

        private void AnimateTo(Vector3 target)
        {
            if (!gameObject.activeInHierarchy)
            {
                transform.localScale = target;
                return;
            }
            if (_scaleRoutine != null) StopCoroutine(_scaleRoutine);
            _scaleRoutine = StartCoroutine(ScaleRoutine(target));
        }

        private IEnumerator ScaleRoutine(Vector3 target)
        {
            Vector3 start = transform.localScale;
            float elapsed = 0f;
            while (elapsed < tweenDuration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.01f, tweenDuration));
                transform.localScale = Vector3.Lerp(start, target, t);
                yield return null;
            }
            transform.localScale = target;
            _scaleRoutine = null;
        }
    }
}
