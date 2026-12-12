using UnityEngine;

namespace SnackAndLadder.Core
{
    /// <summary>
    /// Manages smooth mobile orientation transitions:
    /// Portrait for menu scenes (Boot, MainMenu, CharacterSelection, Lobby)
    /// and Landscape for Gameplay (auto-rotating between LandscapeLeft and LandscapeRight).
    /// </summary>
    public sealed class OrientationManager : MonoBehaviour
    {
        public static OrientationManager Instance { get; private set; }

        public bool IsLandscapeMode { get; private set; }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        public void SetPortraitMode()
        {
            IsLandscapeMode = false;
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.orientation = ScreenOrientation.Portrait;
        }

        public void SetLandscapeMode()
        {
            IsLandscapeMode = true;
            Screen.autorotateToPortrait = false;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = true;
            Screen.autorotateToLandscapeRight = true;
            Screen.orientation = ScreenOrientation.AutoRotation;
            // Immediately nudge toward LandscapeLeft on mobile devices coming from Portrait
            if (Screen.height > Screen.width && Application.isMobilePlatform)
            {
                Screen.orientation = ScreenOrientation.LandscapeLeft;
            }
        }
    }
}
