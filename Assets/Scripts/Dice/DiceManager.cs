using System;
using System.Collections;
using System.Security.Cryptography;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using SnackAndLadder.Audio;
using SnackAndLadder.Core;

namespace SnackAndLadder.Dice
{
    /// <summary>
    /// Controls the interactive 2.5D dice button, rolling animation, CSPRNG offline dice generation,
    /// and crisp result display. Online mode passes server-validated results into PlayRollAnimation().
    /// </summary>
    public sealed class DiceManager : MonoBehaviour
    {
        [Header("UI Binding")]
        [SerializeField] private UnityEngine.UI.Button diceButton;
        [SerializeField] private UnityEngine.UI.Image diceFaceImage;
        [SerializeField] private TextMeshProUGUI resultValueText;
        [SerializeField] private TextMeshProUGUI promptText;
        [SerializeField] private Sprite[] faceSprites = new Sprite[6];

        public event Action OnRollRequested;

        public int LastRollValue { get; private set; } = 1;
        public bool IsRolling { get; private set; }

        private Vector3 _baseDiceScale = Vector3.one;

        private void Awake()
        {
            if (diceFaceImage != null)
            {
                _baseDiceScale = diceFaceImage.transform.localScale;
            }
            if (diceButton != null)
            {
                diceButton.onClick.AddListener(HandleDiceTapped);
            }
            ApplyFaceVisual(1);
        }

        private void OnDestroy()
        {
            if (diceButton != null)
            {
                diceButton.onClick.RemoveListener(HandleDiceTapped);
            }
        }

        public void BindUI(
            UnityEngine.UI.Button button,
            UnityEngine.UI.Image faceImage,
            TextMeshProUGUI valueText,
            TextMeshProUGUI hintText,
            Sprite[] sprites)
        {
            if (diceButton != null) diceButton.onClick.RemoveListener(HandleDiceTapped);
            diceButton = button;
            diceFaceImage = faceImage;
            resultValueText = valueText;
            promptText = hintText;
            if (sprites != null && sprites.Length == 6)
            {
                faceSprites = sprites;
            }
            if (diceFaceImage != null) _baseDiceScale = diceFaceImage.transform.localScale;
            if (diceButton != null) diceButton.onClick.AddListener(HandleDiceTapped);
            ApplyFaceVisual(LastRollValue);
        }

        public void SetInteractable(bool canRoll, string promptMessage = null)
        {
            if (diceButton != null)
            {
                diceButton.interactable = canRoll && !IsRolling;
            }
            if (!string.IsNullOrEmpty(promptMessage) && promptText != null)
            {
                promptText.text = promptMessage;
            }
        }

        /// <summary>
        /// Cryptographically unbiased 1..6 roll for local offline gameplay.
        /// </summary>
        public static int RollSecureOfflineDice()
        {
            return RandomNumberGenerator.GetInt32(1, 7);
        }

        public IEnumerator PlayRollAnimation(int finalValue, float duration = 0.62f)
        {
            finalValue = Mathf.Clamp(finalValue, 1, 6);
            IsRolling = true;
            if (diceButton != null) diceButton.interactable = false;
            if (resultValueText != null) resultValueText.text = "...";

            AudioManager.Instance?.PlayDiceRoll();

            float scaledDuration = AnimationManager.Instance != null
                ? AnimationManager.Instance.ScaleDuration(duration)
                : duration;
            float elapsed = 0f;
            float nextFaceSwap = 0f;
            int shownFace = LastRollValue;

            while (elapsed < scaledDuration)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / Mathf.Max(0.05f, scaledDuration));

                if (elapsed >= nextFaceSwap)
                {
                    shownFace = (shownFace % 6) + 1;
                    ApplyFaceVisual(shownFace, showNumberText: false);
                    nextFaceSwap = elapsed + Mathf.Lerp(0.045f, 0.11f, t);
                }

                if (diceFaceImage != null)
                {
                    float spin = Mathf.Sin(t * Mathf.PI * 6f) * Mathf.Lerp(26f, 0f, t);
                    float pulse = 1f + Mathf.Sin(t * Mathf.PI * 3f) * 0.14f;
                    diceFaceImage.transform.localRotation = Quaternion.Euler(0f, 0f, spin);
                    diceFaceImage.transform.localScale = _baseDiceScale * pulse;
                }
                yield return null;
            }

            LastRollValue = finalValue;
            ApplyFaceVisual(finalValue, showNumberText: true);

            if (diceFaceImage != null)
            {
                diceFaceImage.transform.localRotation = Quaternion.identity;
                diceFaceImage.transform.localScale = _baseDiceScale;
                if (AnimationManager.Instance != null)
                {
                    yield return AnimationManager.Instance.AnimateScalePunch(diceFaceImage.transform, _baseDiceScale, 1.24f, 0.20f);
                }
            }

            AudioManager.Instance?.PlayDiceLand();
            IsRolling = false;
        }

        private void ApplyFaceVisual(int faceValue, bool showNumberText = true)
        {
            int idx = Mathf.Clamp(faceValue - 1, 0, 5);
            if (diceFaceImage != null && faceSprites != null && faceSprites.Length == 6 && faceSprites[idx] != null)
            {
                diceFaceImage.sprite = faceSprites[idx];
                diceFaceImage.color = Color.white;
            }
            if (resultValueText != null && showNumberText)
            {
                resultValueText.text = faceValue.ToString();
            }
        }

        private void HandleDiceTapped()
        {
            if (IsRolling) return;
            AudioManager.Instance?.PlayUiClick();
            OnRollRequested?.Invoke();
        }
    }
}
