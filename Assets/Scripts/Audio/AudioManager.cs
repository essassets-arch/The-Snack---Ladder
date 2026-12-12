using System;
using UnityEngine;
using UnityEngine.Audio;

namespace SnackAndLadder.Audio
{
    /// <summary>
    /// Persistent audio manager routing Music and SFX through exposed gain controls (MusicVol / SFXVol),
    /// subtle pitch variation on repeated gameplay sounds, and pause ducking.
    /// </summary>
    public sealed class AudioManager : MonoBehaviour
    {
        public static AudioManager Instance { get; private set; }

        [Header("Optional Audio Mixer (Exposed: MusicVol, SFXVol)")]
        [SerializeField] private AudioMixer audioMixer;
        [SerializeField] private AudioMixerGroup musicGroup;
        [SerializeField] private AudioMixerGroup sfxGroup;

        [Header("Audio Sources")]
        [SerializeField] private AudioSource musicSource;
        [SerializeField] private AudioSource sfxSource;

        [Header("Sound Bank Clips")]
        [SerializeField] private AudioClip bgmClip;
        [SerializeField] private AudioClip uiClickClip;
        [SerializeField] private AudioClip diceRollClip;
        [SerializeField] private AudioClip diceLandClip;
        [SerializeField] private AudioClip tokenHopClip;
        [SerializeField] private AudioClip ladderClimbClip;
        [SerializeField] private AudioClip snakeSlideClip;
        [SerializeField] private AudioClip overshootClip;
        [SerializeField] private AudioClip turnChimeClip;
        [SerializeField] private AudioClip winFanfareClip;

        public float MusicVolume { get; private set; } = 0.55f;
        public float SfxVolume { get; private set; } = 0.85f;
        public bool IsMusicMuted { get; private set; }
        public bool IsSfxMuted { get; private set; }
        public bool IsPausedDucked { get; private set; }

        public bool IsAllMuted => IsMusicMuted && IsSfxMuted;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            EnsureAudioSources();
            LoadOrSynthesizeMissingClips();
            ApplyVolumes();
            StartMusicIfReady();
        }

        public void SetClips(
            AudioClip bgm, AudioClip uiClick, AudioClip diceRoll, AudioClip diceLand,
            AudioClip tokenHop, AudioClip ladderClimb, AudioClip snakeSlide,
            AudioClip overshoot, AudioClip turnChime, AudioClip winFanfare)
        {
            bgmClip = bgm;
            uiClickClip = uiClick;
            diceRollClip = diceRoll;
            diceLandClip = diceLand;
            tokenHopClip = tokenHop;
            ladderClimbClip = ladderClimb;
            snakeSlideClip = snakeSlide;
            overshootClip = overshoot;
            turnChimeClip = turnChime;
            winFanfareClip = winFanfare;
            StartMusicIfReady();
        }

        public void SetMusicVolume(float normalized)
        {
            MusicVolume = Mathf.Clamp01(normalized);
            ApplyVolumes();
        }

        public void SetSfxVolume(float normalized)
        {
            SfxVolume = Mathf.Clamp01(normalized);
            ApplyVolumes();
        }

        public void SetMusicMuted(bool muted)
        {
            IsMusicMuted = muted;
            ApplyVolumes();
        }

        public void SetSfxMuted(bool muted)
        {
            IsSfxMuted = muted;
            ApplyVolumes();
        }

        public void ToggleMasterMute()
        {
            bool targetMute = !IsAllMuted;
            IsMusicMuted = targetMute;
            IsSfxMuted = targetMute;
            ApplyVolumes();
        }

        public void SetPauseDucking(bool ducked)
        {
            IsPausedDucked = ducked;
            ApplyVolumes();
        }

        public void PlayUiClick() => PlaySfx(uiClickClip, 0.70f, 0.05f);
        public void PlayDiceRoll() => PlaySfx(diceRollClip, 0.85f, 0.06f);
        public void PlayDiceLand() => PlaySfx(diceLandClip, 0.90f, 0.04f);
        public void PlayTokenHop() => PlaySfx(tokenHopClip, 0.75f, 0.08f);
        public void PlayLadderClimb() => PlaySfx(ladderClimbClip, 0.92f, 0.02f);
        public void PlaySnakeSlide() => PlaySfx(snakeSlideClip, 0.90f, 0.03f);
        public void PlayOvershoot() => PlaySfx(overshootClip, 0.85f, 0.04f);
        public void PlayTurnChime() => PlaySfx(turnChimeClip, 0.65f, 0.03f);
        public void PlayWinFanfare() => PlaySfx(winFanfareClip, 1.0f, 0.0f);

        private void PlaySfx(AudioClip clip, float volumeScale, float pitchJitter)
        {
            if (IsSfxMuted || clip == null || sfxSource == null) return;
            sfxSource.pitch = 1f + UnityEngine.Random.Range(-pitchJitter, pitchJitter);
            sfxSource.PlayOneShot(clip, Mathf.Clamp01(volumeScale * SfxVolume));
        }

        private void ApplyVolumes()
        {
            float duckMult = IsPausedDucked ? 0.45f : 1f;
            float effectiveMusic = IsMusicMuted ? 0f : MusicVolume * duckMult;
            float effectiveSfx = IsSfxMuted ? 0f : SfxVolume;

            bool hasMixerMusic = audioMixer != null && audioMixer.GetFloat("MusicVol", out _);
            bool hasMixerSfx = audioMixer != null && audioMixer.GetFloat("SFXVol", out _);

            if (hasMixerMusic)
            {
                audioMixer.SetFloat("MusicVol", LinearToDb(effectiveMusic));
            }
            if (hasMixerSfx)
            {
                audioMixer.SetFloat("SFXVol", LinearToDb(effectiveSfx));
            }

            if (musicSource != null)
            {
                musicSource.volume = hasMixerMusic ? duckMult : effectiveMusic;
                musicSource.mute = IsMusicMuted;
            }
            if (sfxSource != null)
            {
                sfxSource.volume = hasMixerSfx ? 1f : effectiveSfx;
                sfxSource.mute = IsSfxMuted;
            }
        }

        private static float LinearToDb(float linear)
        {
            return linear <= 0.0001f ? -80f : Mathf.Log10(linear) * 20f;
        }

        private void EnsureAudioSources()
        {
            if (musicSource == null)
            {
                musicSource = gameObject.AddComponent<AudioSource>();
                musicSource.loop = true;
                musicSource.playOnAwake = false;
                musicSource.spatialBlend = 0f;
                if (musicGroup != null) musicSource.outputAudioMixerGroup = musicGroup;
            }

            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.loop = false;
                sfxSource.playOnAwake = false;
                sfxSource.spatialBlend = 0f;
                if (sfxGroup != null) sfxSource.outputAudioMixerGroup = sfxGroup;
            }
        }

        private void StartMusicIfReady()
        {
            if (musicSource == null || bgmClip == null) return;
            if (musicSource.clip != bgmClip)
            {
                musicSource.clip = bgmClip;
            }
            if (!musicSource.isPlaying && Application.isPlaying)
            {
                musicSource.Play();
            }
        }

        private void LoadOrSynthesizeMissingClips()
        {
            bgmClip ??= Resources.Load<AudioClip>("Audio/Music/SnackParlorBGM") ?? ProceduralSoundBank.CreateCheerfulBgm();
            uiClickClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/UiClick") ?? ProceduralSoundBank.CreateUiClick();
            diceRollClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/DiceRoll") ?? ProceduralSoundBank.CreateDiceRoll();
            diceLandClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/DiceLand") ?? ProceduralSoundBank.CreateDiceLand();
            tokenHopClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/TokenHop") ?? ProceduralSoundBank.CreateTokenHop();
            ladderClimbClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/LadderClimb") ?? ProceduralSoundBank.CreateLadderClimb();
            snakeSlideClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/SnakeSlide") ?? ProceduralSoundBank.CreateSnakeSlide();
            overshootClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/Overshoot") ?? ProceduralSoundBank.CreateOvershoot();
            turnChimeClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/TurnChime") ?? ProceduralSoundBank.CreateTurnChime();
            winFanfareClip ??= Resources.Load<AudioClip>("Audio/SoundEffects/WinFanfare") ?? ProceduralSoundBank.CreateWinFanfare();
        }
    }

    /// <summary>
    /// Clean PCM sound synthesizer with 5ms anti-click fade envelopes used both at runtime fallback
    /// and by AudioBankGenerator to write real WAV assets under Assets/Audio/.
    /// </summary>
    public static class ProceduralSoundBank
    {
        public const int SampleRate = 22050;

        public static AudioClip CreateUiClick() => BuildClip("UiClick", GenerateUiClickSamples());
        public static AudioClip CreateDiceRoll() => BuildClip("DiceRoll", GenerateDiceRollSamples());
        public static AudioClip CreateDiceLand() => BuildClip("DiceLand", GenerateDiceLandSamples());
        public static AudioClip CreateTokenHop() => BuildClip("TokenHop", GenerateTokenHopSamples());
        public static AudioClip CreateLadderClimb() => BuildClip("LadderClimb", GenerateLadderClimbSamples());
        public static AudioClip CreateSnakeSlide() => BuildClip("SnakeSlide", GenerateSnakeSlideSamples());
        public static AudioClip CreateOvershoot() => BuildClip("Overshoot", GenerateOvershootSamples());
        public static AudioClip CreateTurnChime() => BuildClip("TurnChime", GenerateTurnChimeSamples());
        public static AudioClip CreateWinFanfare() => BuildClip("WinFanfare", GenerateWinFanfareSamples());
        public static AudioClip CreateCheerfulBgm() => BuildClip("SnackParlorBGM", GenerateCheerfulBgmSamples());

        public static float[] GenerateUiClickSamples()
        {
            int count = (int)(SampleRate * 0.055f);
            float[] s = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 60f);
                float freq = Mathf.Lerp(950f, 1400f, t / 0.055f);
                s[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * 0.45f;
            }
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateDiceRollSamples()
        {
            int count = (int)(SampleRate * 0.48f);
            float[] s = new float[count];
            var rng = new System.Random(101);
            float[] rattleTimes = { 0.02f, 0.09f, 0.16f, 0.24f, 0.33f, 0.41f };
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float v = 0f;
                foreach (float rt in rattleTimes)
                {
                    float dt = t - rt;
                    if (dt >= 0f && dt < 0.045f)
                    {
                        float env = Mathf.Exp(-dt * 95f);
                        float woodTone = Mathf.Sin(2f * Mathf.PI * (340f + rt * 450f) * dt);
                        float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * 0.35f;
                        v += (woodTone * 0.7f + noise) * env;
                    }
                }
                s[i] = Mathf.Clamp(v * 0.5f, -0.95f, 0.95f);
            }
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateDiceLandSamples()
        {
            int count = (int)(SampleRate * 0.14f);
            float[] s = new float[count];
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float env = Mathf.Exp(-t * 28f);
                float thud = Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(260f, 120f, t / 0.14f) * t);
                float pop = Mathf.Sin(2f * Mathf.PI * 660f * t) * Mathf.Exp(-t * 45f);
                s[i] = (thud * 0.55f + pop * 0.35f) * env;
            }
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateTokenHopSamples()
        {
            int count = (int)(SampleRate * 0.11f);
            float[] s = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float p = t / 0.11f;
                float freq = Mathf.Lerp(420f, 880f, p);
                phase += 2f * Mathf.PI * freq / SampleRate;
                float env = Mathf.Sin(p * Mathf.PI) * Mathf.Exp(-t * 14f);
                s[i] = Mathf.Sin(phase) * env * 0.55f;
            }
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateLadderClimbSamples()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f, 1318.51f };
            float noteDur = 0.11f;
            int count = (int)(SampleRate * (notes.Length * noteDur + 0.15f));
            float[] s = new float[count];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(n * noteDur * SampleRate);
                int len = (int)(0.22f * SampleRate);
                for (int i = 0; i < len && start + i < count; i++)
                {
                    float t = (float)i / SampleRate;
                    float env = Mathf.Exp(-t * 14f);
                    float tone = Mathf.Sin(2f * Mathf.PI * notes[n] * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * notes[n] * t);
                    s[start + i] += tone * env * 0.34f;
                }
            }
            ClampSamples(s);
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateSnakeSlideSamples()
        {
            int count = (int)(SampleRate * 0.65f);
            float[] s = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float p = t / 0.65f;
                float freq = Mathf.Lerp(920f, 220f, p) + Mathf.Sin(t * 28f) * 35f;
                phase += 2f * Mathf.PI * freq / SampleRate;
                float env = Mathf.Clamp01(p * 10f) * Mathf.Clamp01((1f - p) * 6f);
                s[i] = Mathf.Sin(phase) * env * 0.48f;
            }
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateOvershootSamples()
        {
            int count = (int)(SampleRate * 0.28f);
            float[] s = new float[count];
            float phase = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / SampleRate;
                float p = t / 0.28f;
                float freq = 260f + Mathf.Sin(p * Mathf.PI * 3f) * 90f;
                phase += 2f * Mathf.PI * freq / SampleRate;
                float env = Mathf.Exp(-t * 8f);
                s[i] = Mathf.Sin(phase) * env * 0.50f;
            }
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateTurnChimeSamples()
        {
            float[] notes = { 587.33f, 880f };
            int count = (int)(SampleRate * 0.24f);
            float[] s = new float[count];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(n * 0.08f * SampleRate);
                int len = (int)(0.16f * SampleRate);
                for (int i = 0; i < len && start + i < count; i++)
                {
                    float t = (float)i / SampleRate;
                    s[start + i] += Mathf.Sin(2f * Mathf.PI * notes[n] * t) * Mathf.Exp(-t * 16f) * 0.35f;
                }
            }
            ClampSamples(s);
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateWinFanfareSamples()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f, 783.99f, 1046.50f };
            float[] starts = { 0.00f, 0.11f, 0.22f, 0.34f, 0.50f, 0.62f };
            float[] durs = { 0.16f, 0.16f, 0.18f, 0.22f, 0.16f, 0.58f };
            int count = (int)(SampleRate * 1.25f);
            float[] s = new float[count];
            for (int n = 0; n < notes.Length; n++)
            {
                int start = (int)(starts[n] * SampleRate);
                int len = (int)(durs[n] * SampleRate);
                for (int i = 0; i < len && start + i < count; i++)
                {
                    float t = (float)i / SampleRate;
                    float env = Mathf.Clamp01(t * 90f) * Mathf.Exp(-t * (n == notes.Length - 1 ? 3.5f : 11f));
                    float tone = Mathf.Sin(2f * Mathf.PI * notes[n] * t)
                               + 0.30f * Mathf.Sin(4f * Mathf.PI * notes[n] * t)
                               + 0.15f * Mathf.Sin(6f * Mathf.PI * notes[n] * t);
                    s[start + i] += tone * env * 0.32f;
                }
            }
            ClampSamples(s);
            ApplyEdgeFade(s);
            return s;
        }

        public static float[] GenerateCheerfulBgmSamples()
        {
            // Light 8-second playful marimba chord progression in C major (C - G - Am - F), seamlessly looping
            float beatSec = 0.25f; // 120 BPM eighth-notes
            int totalBeats = 32;
            int count = (int)(SampleRate * (totalBeats * beatSec));
            float[] s = new float[count];

            float[] melody =
            {
                523.25f, 659.25f, 783.99f, 659.25f, 880.00f, 783.99f, 659.25f, 523.25f,
                587.33f, 783.99f, 987.77f, 783.99f, 880.00f, 783.99f, 587.33f, 493.88f,
                440.00f, 523.25f, 659.25f, 523.25f, 783.99f, 659.25f, 523.25f, 440.00f,
                349.23f, 440.00f, 523.25f, 659.25f, 587.33f, 523.25f, 440.00f, 392.00f
            };
            float[] bass = { 130.81f, 196.00f, 110.00f, 174.61f };

            for (int b = 0; b < totalBeats; b++)
            {
                int start = (int)(b * beatSec * SampleRate);
                int len = (int)(beatSec * 1.15f * SampleRate);
                float noteFreq = melody[b % melody.Length];
                for (int i = 0; i < len && start + i < count; i++)
                {
                    float t = (float)i / SampleRate;
                    float env = Mathf.Clamp01(t * 140f) * Mathf.Exp(-t * 9.5f);
                    float marimba = Mathf.Sin(2f * Mathf.PI * noteFreq * t) + 0.18f * Mathf.Sin(6f * Mathf.PI * noteFreq * t);
                    s[start + i] += marimba * env * 0.14f;
                }

                if (b % 4 == 0)
                {
                    float bassFreq = bass[(b / 8) % bass.Length];
                    int bassLen = (int)(beatSec * 3.8f * SampleRate);
                    for (int i = 0; i < bassLen && start + i < count; i++)
                    {
                        float t = (float)i / SampleRate;
                        float env = Mathf.Clamp01(t * 50f) * Mathf.Exp(-t * 3.2f);
                        s[start + i] += Mathf.Sin(2f * Mathf.PI * bassFreq * t) * env * 0.12f;
                    }
                }
            }

            ClampSamples(s);
            ApplyEdgeFade(s);
            return s;
        }

        private static AudioClip BuildClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static void ClampSamples(float[] samples)
        {
            for (int i = 0; i < samples.Length; i++)
            {
                samples[i] = Mathf.Clamp(samples[i], -0.95f, 0.95f);
            }
        }

        private static void ApplyEdgeFade(float[] samples)
        {
            int fadeSamples = Mathf.Min(samples.Length / 4, (int)(SampleRate * 0.005f));
            for (int i = 0; i < fadeSamples; i++)
            {
                float k = (float)i / Mathf.Max(1, fadeSamples);
                samples[i] *= k;
                samples[samples.Length - 1 - i] *= k;
            }
        }
    }
}
