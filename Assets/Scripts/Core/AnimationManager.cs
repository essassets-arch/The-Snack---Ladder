using System;
using System.Collections;
using UnityEngine;

namespace SnackAndLadder.Core
{
    /// <summary>
    /// Lightweight, zero-dependency 2.5D animation &amp; particle feedback coordinator.
    /// Supports both scaled gameplay time and unscaled pause/menu transition time.
    /// </summary>
    public sealed class AnimationManager : MonoBehaviour
    {
        public static AnimationManager Instance { get; private set; }

        [Header("Optional Pooled VFX Prefabs")]
        [SerializeField] private ParticleSystem hopDustPrefab;
        [SerializeField] private ParticleSystem ladderSparklePrefab;
        [SerializeField] private ParticleSystem snakeSwirlPrefab;
        [SerializeField] private ParticleSystem confettiPrefab;

        private ObjectPool<ParticleSystem> _hopPool;
        private ObjectPool<ParticleSystem> _ladderPool;
        private ObjectPool<ParticleSystem> _snakePool;
        private ObjectPool<ParticleSystem> _confettiPool;

        public float SpeedMultiplier { get; set; } = 1f;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            InitializePools();
        }

        private void InitializePools()
        {
            _hopPool = new ObjectPool<ParticleSystem>(
                parent => hopDustPrefab != null ? Instantiate(hopDustPrefab, parent) : CreateRuntimeBurst(parent, "HopPuff", SnackPalette.CreamLight, 10, 0.35f, 1.4f),
                transform, 4);

            _ladderPool = new ObjectPool<ParticleSystem>(
                parent => ladderSparklePrefab != null ? Instantiate(ladderSparklePrefab, parent) : CreateRuntimeBurst(parent, "LadderSparkle", SnackPalette.GoldenYellow, 18, 0.55f, 2.2f),
                transform, 2);

            _snakePool = new ObjectPool<ParticleSystem>(
                parent => snakeSwirlPrefab != null ? Instantiate(snakeSwirlPrefab, parent) : CreateRuntimeBurst(parent, "SnakeSwirl", SnackPalette.CoralRed, 16, 0.50f, 1.8f),
                transform, 2);

            _confettiPool = new ObjectPool<ParticleSystem>(
                parent => confettiPrefab != null ? Instantiate(confettiPrefab, parent) : CreateConfettiSystem(parent),
                transform, 1);
        }

        public float ScaleDuration(float baseDuration)
        {
            float mult = Mathf.Clamp(SpeedMultiplier, 0.5f, 3f);
            return Mathf.Max(0.04f, baseDuration / mult);
        }

        public IEnumerator AnimateParabolicHop(
            Transform target,
            Vector3 from,
            Vector3 to,
            float duration,
            float arcHeight,
            Vector3 baseScale)
        {
            if (target == null) yield break;
            float scaledDuration = ScaleDuration(duration);
            float elapsed = 0f;

            while (elapsed < scaledDuration)
            {
                if (target == null) yield break;
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / scaledDuration);
                float eased = EaseInOutQuad(t);
                Vector3 pos = Vector3.Lerp(from, to, eased);
                pos.y += Mathf.Sin(t * Mathf.PI) * arcHeight;
                target.position = pos;

                // Cartoon squash & stretch
                float stretch = 1f + Mathf.Sin(t * Mathf.PI) * 0.14f;
                float squash = 1f / Mathf.Sqrt(stretch);
                target.localScale = new Vector3(baseScale.x * squash, baseScale.y * stretch, baseScale.z);
                yield return null;
            }

            if (target != null)
            {
                target.position = to;
                target.localScale = baseScale;
            }
        }

        public IEnumerator AnimateScalePunch(Transform target, Vector3 baseScale, float punchScale = 1.22f, float duration = 0.22f, bool unscaled = false)
        {
            if (target == null) yield break;
            float half = Mathf.Max(0.03f, duration * 0.5f);
            float elapsed = 0f;
            while (elapsed < half)
            {
                if (target == null) yield break;
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = EaseOutBack(Mathf.Clamp01(elapsed / half));
                target.localScale = Vector3.LerpUnclamped(baseScale, baseScale * punchScale, t);
                yield return null;
            }
            elapsed = 0f;
            while (elapsed < half)
            {
                if (target == null) yield break;
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = EaseInOutQuad(Mathf.Clamp01(elapsed / half));
                target.localScale = Vector3.Lerp(baseScale * punchScale, baseScale, t);
                yield return null;
            }
            if (target != null) target.localScale = baseScale;
        }

        public IEnumerator AnimateCanvasGroupAlpha(CanvasGroup group, float from, float to, float duration, bool unscaled = true)
        {
            if (group == null) yield break;
            float elapsed = 0f;
            group.alpha = from;
            while (elapsed < duration)
            {
                if (group == null) yield break;
                elapsed += unscaled ? Time.unscaledDeltaTime : Time.deltaTime;
                float t = EaseInOutQuad(Mathf.Clamp01(elapsed / Mathf.Max(0.01f, duration)));
                group.alpha = Mathf.Lerp(from, to, t);
                yield return null;
            }
            if (group != null) group.alpha = to;
        }

        public void SpawnHopDust(Vector3 worldPos)
        {
            PlayPooledBurst(_hopPool, worldPos, 0.8f);
        }

        public void SpawnLadderSparkles(Vector3 worldPos)
        {
            PlayPooledBurst(_ladderPool, worldPos, 1.1f);
        }

        public void SpawnSnakeSwirl(Vector3 worldPos)
        {
            PlayPooledBurst(_snakePool, worldPos, 1.0f);
        }

        public void SpawnWinConfetti(Vector3 worldPos)
        {
            PlayPooledBurst(_confettiPool, worldPos, 3.0f);
        }

        private void PlayPooledBurst(ObjectPool<ParticleSystem> pool, Vector3 worldPos, float releaseDelay)
        {
            if (pool == null) return;
            ParticleSystem ps = pool.Get();
            ps.transform.position = new Vector3(worldPos.x, worldPos.y, -0.6f);
            ps.Clear(true);
            ps.Play(true);
            StartCoroutine(ReleaseAfter(pool, ps, releaseDelay));
        }

        private static IEnumerator ReleaseAfter(ObjectPool<ParticleSystem> pool, ParticleSystem ps, float delay)
        {
            yield return new WaitForSeconds(delay);
            pool.Release(ps);
        }

        public static float EaseInOutQuad(float t) => t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) * 0.5f;

        public static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }

        private static ParticleSystem CreateRuntimeBurst(Transform parent, string objName, Color color, int count, float lifetime, float speed)
        {
            var go = new GameObject(objName);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.duration = lifetime;
            main.startLifetime = lifetime;
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.5f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.24f);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.16f;

            var sizeOverLifetime = ps.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sortingOrder = 60;
            Shader spriteShader = Shader.Find("Sprites/Default");
            if (spriteShader != null)
            {
                var mat = new Material(spriteShader);
                Sprite softDot = SnackAndLadder.Board.RuntimeSpriteFactory.CreateSoftCircleSprite(64, 0.40f);
                if (softDot != null && softDot.texture != null)
                {
                    mat.mainTexture = softDot.texture;
                }
                renderer.sharedMaterial = mat;
            }

            return ps;
        }

        private static ParticleSystem CreateConfettiSystem(Transform parent)
        {
            ParticleSystem ps = CreateRuntimeBurst(parent, "WinConfetti", SnackPalette.GoldenYellow, 55, 2.2f, 5.5f);
            var main = ps.main;
            main.gravityModifier = 0.65f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.30f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(SnackPalette.CoralRed, 0f),
                    new GradientColorKey(SnackPalette.GoldenYellow, 0.33f),
                    new GradientColorKey(SnackPalette.BrightGreen, 0.66f),
                    new GradientColorKey(SnackPalette.SkyBlue, 1f)
                },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
            main.startColor = new ParticleSystem.MinMaxGradient(gradient);
            return ps;
        }
    }
}
