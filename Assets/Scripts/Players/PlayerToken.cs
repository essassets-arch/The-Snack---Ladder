using System;
using System.Collections;
using UnityEngine;
using SnackAndLadder.Board;
using SnackAndLadder.Core;

namespace SnackAndLadder.Players
{
    /// <summary>
    /// Visual 2.5D board piece for a snack character:
    /// colored rim pedestal, soft shadow disc, cutout vinyl character sprite,
    /// active-turn glow ring, gentle idle bounce, and winning celebration jump loop.
    /// </summary>
    public sealed class PlayerToken : MonoBehaviour
    {
        [SerializeField] private SpriteRenderer shadowRenderer;
        [SerializeField] private SpriteRenderer pedestalRenderer;
        [SerializeField] private SpriteRenderer ringRenderer;
        [SerializeField] private SpriteRenderer characterRenderer;
        [SerializeField] private Transform visualRoot;

        public int PlayerIndex { get; private set; }
        public CharacterConfigSO CharacterConfig { get; private set; }

        private Vector3 _baseScale = Vector3.one * 0.72f;
        private bool _isActiveTurn;
        private bool _isCelebrating;
        private bool _isMoving;
        private float _idlePhase;

        public void Initialize(int playerIndex, CharacterConfigSO config)
        {
            PlayerIndex = playerIndex;
            CharacterConfig = config;
            _idlePhase = playerIndex * 1.4f;
            name = $"Token_P{playerIndex + 1}_{(config != null ? config.CharacterId.ToString() : "Snack")}";

            EnsureVisualHierarchy();

            Color primary = config != null ? config.PrimaryColor : SnackPalette.WarmOrange;
            Color accent = config != null ? config.AccentColor : SnackPalette.WarmOrangeDark;

            if (pedestalRenderer != null) pedestalRenderer.color = primary;
            if (ringRenderer != null) ringRenderer.color = SnackPalette.GoldenYellow;
            if (characterRenderer != null && config != null)
            {
                Sprite tokenArt = config.TokenSprite != null ? config.TokenSprite : config.PortraitSprite;
                if (tokenArt != null)
                {
                    characterRenderer.sprite = tokenArt;
                    characterRenderer.color = Color.white;
                    FitCharacterSpriteToToken(tokenArt);
                }
                else
                {
                    characterRenderer.color = accent;
                }
            }

            SetActiveTurnHighlight(false);
        }

        public void SetBaseScale(float scaleMultiplier)
        {
            _baseScale = Vector3.one * (0.76f * scaleMultiplier);
            if (!_isMoving)
            {
                transform.localScale = _baseScale;
            }
        }

        public Vector3 GetBaseScale() => _baseScale;

        public void SetMovingState(bool moving)
        {
            _isMoving = moving;
            if (shadowRenderer != null)
            {
                shadowRenderer.transform.localScale = moving ? Vector3.one * 0.72f : Vector3.one * 0.92f;
            }
        }

        public void SetActiveTurnHighlight(bool active)
        {
            _isActiveTurn = active;
            if (ringRenderer != null)
            {
                ringRenderer.gameObject.SetActive(active);
            }
            SetSortingBase(active ? 42 : 30 + PlayerIndex * 2);
        }

        public void StartWinCelebration()
        {
            _isCelebrating = true;
            SetActiveTurnHighlight(true);
            SetSortingBase(55);
        }

        public void StopWinCelebration()
        {
            _isCelebrating = false;
            if (visualRoot != null)
            {
                visualRoot.localPosition = Vector3.zero;
                visualRoot.localRotation = Quaternion.identity;
            }
        }

        private void Update()
        {
            if (visualRoot == null || _isMoving) return;

            if (_isCelebrating)
            {
                float t = Time.unscaledTime * 7f;
                float jump = Mathf.Abs(Mathf.Sin(t)) * 0.34f;
                float tilt = Mathf.Sin(t * 0.5f) * 14f;
                visualRoot.localPosition = new Vector3(0f, jump, 0f);
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, tilt);
                return;
            }

            // Friendly subtle breathing & idle bob (livelier when it's this player's turn)
            float speed = _isActiveTurn ? 4.8f : 2.2f;
            float amp = _isActiveTurn ? 0.08f : 0.025f;
            float bob = Mathf.Sin(Time.time * speed + _idlePhase) * amp;
            visualRoot.localPosition = new Vector3(0f, Mathf.Max(0f, bob), 0f);

            if (_isActiveTurn && ringRenderer != null)
            {
                float ringPulse = 1.08f + Mathf.Sin(Time.time * 5.2f) * 0.10f;
                ringRenderer.transform.localScale = Vector3.one * ringPulse;
            }
        }

        private void SetSortingBase(int order)
        {
            if (shadowRenderer != null) shadowRenderer.sortingOrder = order;
            if (ringRenderer != null) ringRenderer.sortingOrder = order + 1;
            if (pedestalRenderer != null) pedestalRenderer.sortingOrder = order + 2;
            if (characterRenderer != null) characterRenderer.sortingOrder = order + 3;
        }

        private void FitCharacterSpriteToToken(Sprite sprite)
        {
            if (characterRenderer == null || sprite == null) return;
            Vector2 boundsSize = sprite.bounds.size;
            float maxAxis = Mathf.Max(boundsSize.x, boundsSize.y);
            if (maxAxis > 0.001f)
            {
                float targetDiameter = 0.94f;
                float s = targetDiameter / maxAxis;
                characterRenderer.transform.localScale = new Vector3(s, s, 1f);
            }
        }

        private void EnsureVisualHierarchy()
        {
            Sprite circle = RuntimeSpriteFactory.CreateSoftCircleSprite(96, 0.10f);
            Sprite ring = RuntimeSpriteFactory.CreateRingSprite(96, 0.72f);

            if (shadowRenderer == null)
            {
                var shadowGo = new GameObject("Shadow");
                shadowGo.transform.SetParent(transform, false);
                shadowGo.transform.localPosition = new Vector3(0.04f, -0.14f, 0.03f);
                shadowGo.transform.localScale = new Vector3(0.92f, 0.52f, 1f);
                shadowRenderer = shadowGo.AddComponent<SpriteRenderer>();
                shadowRenderer.sprite = circle;
                shadowRenderer.color = SnackPalette.SoftShadow;
            }

            if (ringRenderer == null)
            {
                var ringGo = new GameObject("ActiveTurnRing");
                ringGo.transform.SetParent(transform, false);
                ringGo.transform.localPosition = new Vector3(0f, -0.04f, 0.02f);
                ringRenderer = ringGo.AddComponent<SpriteRenderer>();
                ringRenderer.sprite = ring;
                ringRenderer.color = SnackPalette.GoldenYellow;
            }

            if (visualRoot == null)
            {
                var rootGo = new GameObject("VisualRoot");
                rootGo.transform.SetParent(transform, false);
                visualRoot = rootGo.transform;
            }

            if (pedestalRenderer == null)
            {
                var pedGo = new GameObject("TokenBadge");
                pedGo.transform.SetParent(visualRoot, false);
                pedGo.transform.localPosition = new Vector3(0f, -0.02f, 0.01f);
                pedGo.transform.localScale = Vector3.one * 0.90f;
                pedestalRenderer = pedGo.AddComponent<SpriteRenderer>();
                pedestalRenderer.sprite = circle;
            }

            if (characterRenderer == null)
            {
                var charGo = new GameObject("CharacterSprite");
                charGo.transform.SetParent(visualRoot, false);
                charGo.transform.localPosition = new Vector3(0f, 0.06f, 0f);
                characterRenderer = charGo.AddComponent<SpriteRenderer>();
                characterRenderer.sprite = circle;
            }
        }
    }
}
