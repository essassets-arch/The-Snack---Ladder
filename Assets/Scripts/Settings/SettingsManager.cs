using System;
using UnityEngine;
using SnackAndLadder.Audio;
using SnackAndLadder.Core;

namespace SnackAndLadder.Settings
{
    /// <summary>
    /// Stores simple user preferences in PlayerPrefs (Section 3) and synchronizes them live
    /// with AudioManager and AnimationManager.
    /// </summary>
    public sealed class SettingsManager : MonoBehaviour
    {
        public static SettingsManager Instance { get; private set; }

        private const string KeyMusicVolume = "snl_music_vol";
        private const string KeySfxVolume = "snl_sfx_vol";
        private const string KeyMusicMuted = "snl_music_muted";
        private const string KeySfxMuted = "snl_sfx_muted";
        private const string KeyHaptics = "snl_haptics";
        private const string KeyFastAnim = "snl_fast_anim";
        private const string KeyNotifications = "snl_notifications";

        public float MusicVolume { get; private set; } = 0.55f;
        public float SfxVolume { get; private set; } = 0.85f;
        public bool MusicMuted { get; private set; }
        public bool SfxMuted { get; private set; }
        public bool HapticsEnabled { get; private set; } = true;
        public bool FastAnimations { get; private set; }
        public bool NotificationsEnabled { get; private set; } = true;

        public event Action OnSettingsChanged;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            LoadPreferences();
        }

        public void LoadPreferences()
        {
            MusicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeyMusicVolume, 0.55f));
            SfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat(KeySfxVolume, 0.85f));
            MusicMuted = PlayerPrefs.GetInt(KeyMusicMuted, 0) == 1;
            SfxMuted = PlayerPrefs.GetInt(KeySfxMuted, 0) == 1;
            HapticsEnabled = PlayerPrefs.GetInt(KeyHaptics, 1) == 1;
            FastAnimations = PlayerPrefs.GetInt(KeyFastAnim, 0) == 1;
            NotificationsEnabled = PlayerPrefs.GetInt(KeyNotifications, 1) == 1;
            ApplyToSystems();
        }

        public void SetMusicVolume(float value)
        {
            MusicVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(KeyMusicVolume, MusicVolume);
            PlayerPrefs.Save();
            ApplyToSystems();
        }

        public void SetSfxVolume(float value)
        {
            SfxVolume = Mathf.Clamp01(value);
            PlayerPrefs.SetFloat(KeySfxVolume, SfxVolume);
            PlayerPrefs.Save();
            ApplyToSystems();
        }

        public void SetMusicMuted(bool muted)
        {
            MusicMuted = muted;
            PlayerPrefs.SetInt(KeyMusicMuted, muted ? 1 : 0);
            PlayerPrefs.Save();
            ApplyToSystems();
        }

        public void SetSfxMuted(bool muted)
        {
            SfxMuted = muted;
            PlayerPrefs.SetInt(KeySfxMuted, muted ? 1 : 0);
            PlayerPrefs.Save();
            ApplyToSystems();
        }

        public void SetHapticsEnabled(bool enabled)
        {
            HapticsEnabled = enabled;
            PlayerPrefs.SetInt(KeyHaptics, enabled ? 1 : 0);
            PlayerPrefs.Save();
            OnSettingsChanged?.Invoke();
        }

        public void SetFastAnimations(bool fast)
        {
            FastAnimations = fast;
            PlayerPrefs.SetInt(KeyFastAnim, fast ? 1 : 0);
            PlayerPrefs.Save();
            ApplyToSystems();
        }

        public void SetNotificationsEnabled(bool enabled)
        {
            NotificationsEnabled = enabled;
            PlayerPrefs.SetInt(KeyNotifications, enabled ? 1 : 0);
            PlayerPrefs.Save();
            OnSettingsChanged?.Invoke();
        }

        public void ToggleAllAudio()
        {
            bool muteBoth = !(MusicMuted && SfxMuted);
            MusicMuted = muteBoth;
            SfxMuted = muteBoth;
            PlayerPrefs.SetInt(KeyMusicMuted, muteBoth ? 1 : 0);
            PlayerPrefs.SetInt(KeySfxMuted, muteBoth ? 1 : 0);
            PlayerPrefs.Save();
            ApplyToSystems();
        }

        public void ApplyToSystems()
        {
            if (AudioManager.Instance != null)
            {
                AudioManager.Instance.SetMusicVolume(MusicVolume);
                AudioManager.Instance.SetSfxVolume(SfxVolume);
                AudioManager.Instance.SetMusicMuted(MusicMuted);
                AudioManager.Instance.SetSfxMuted(SfxMuted);
            }

            if (AnimationManager.Instance != null)
            {
                AnimationManager.Instance.SpeedMultiplier = FastAnimations ? 1.65f : 1.0f;
            }

            OnSettingsChanged?.Invoke();
        }
    }
}
