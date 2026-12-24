using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using SnackAndLadder.Analytics;
using SnackAndLadder.Audio;
using SnackAndLadder.Monetization;
using SnackAndLadder.Notifications;
using SnackAndLadder.Saving;
using SnackAndLadder.Settings;

namespace SnackAndLadder.Core
{
    /// <summary>
    /// Slim persistent application coordinator holding active MatchConfig, scene names,
    /// and smooth orientation/scene transitions. Contains zero gameplay rule logic.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager Instance { get; private set; }

        public const string SceneBoot = "Boot";
        public const string SceneMainMenu = "MainMenu";
        public const string SceneCharacterSelection = "CharacterSelection";
        public const string SceneLobby = "Lobby";
        public const string SceneGameplay = "Gameplay";

        public MatchConfig ActiveMatchConfig { get; private set; }
        public GameModeType PendingSelectedMode { get; set; } = GameModeType.LocalMultiplayer;
        public SnackCharacterId SelectedPrimaryCharacter { get; set; } = SnackCharacterId.BurgerBuddy;
        public AppScreenId InitialMainMenuScreen { get; set; } = AppScreenId.Welcome;

        private bool _isTransitioning;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
            EnsurePersistentServices();
        }

        public static GameManager EnsureExists()
        {
            if (Instance != null) return Instance;
            var go = new GameObject("GameManager");
            return go.AddComponent<GameManager>();
        }

        public void SetActiveMatchConfig(MatchConfig config)
        {
            ActiveMatchConfig = config;
        }

        public void LoadMainMenu(AppScreenId targetScreen = AppScreenId.MainLobby)
        {
            InitialMainMenuScreen = targetScreen;
            LoadSceneWithOrientation(SceneMainMenu, landscape: false);
        }

        public void LoadCharacterSelection(GameModeType mode)
        {
            PendingSelectedMode = mode;
            LoadSceneWithOrientation(SceneCharacterSelection, landscape: false);
        }

        public void LoadOnlineLobby()
        {
            PendingSelectedMode = GameModeType.OnlineMultiplayer;
            LoadSceneWithOrientation(SceneLobby, landscape: false);
        }

        public void StartMatchAndLoadGameplay(MatchConfig config)
        {
            ActiveMatchConfig = config ?? MatchConfig.CreateQuickDemo();
            LoadSceneWithOrientation(SceneGameplay, landscape: true);
        }

        public void LoadSceneWithOrientation(string sceneName, bool landscape)
        {
            if (_isTransitioning) return;
            StartCoroutine(LoadSceneRoutine(sceneName, landscape));
        }

        private IEnumerator LoadSceneRoutine(string sceneName, bool landscape)
        {
            _isTransitioning = true;
            Time.timeScale = 1f;
            AudioManager.Instance?.SetPauseDucking(false);
            AdMobManager.Instance?.HideAllOverlaysImmediate();
            if (sceneName == SceneGameplay)
            {
                AdMobManager.Instance?.SetSurface(AdPlacementSurface.ActiveGameplay);
            }

            // 1. Fade out to the opaque transition curtain FIRST so the outgoing screen never
            //    visibly twists or clips while Android rotates Portrait <-> Landscape.
            if (UI.UIManager.Instance != null)
            {
                yield return UI.UIManager.Instance.FadeOutTransition(0.20f);
            }

            // 2. Switch orientation while the curtain covers the viewport.
            if (landscape) OrientationManager.Instance?.SetLandscapeMode();
            else OrientationManager.Instance?.SetPortraitMode();

            // 3. Load target scene asynchronously.
            AsyncOperation op = SceneManager.LoadSceneAsync(sceneName);
            while (op != null && !op.isDone)
            {
                yield return null;
            }

            // 4. Wait until Android/iOS finishes rotating AND Screen.safeArea is plausible & stable.
            if (OrientationManager.Instance != null)
            {
                yield return OrientationManager.Instance.WaitForOrientationAndSafeAreaSettle(landscape, 1.1f);
            }
            else
            {
                yield return null;
            }

            // 5. Force URP camera viewport & attachment rebuild at full post-rotation display dimensions.
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                mainCam.rect = new Rect(0f, 0f, 1f, 1f);
                mainCam.ResetAspect();
                mainCam.enabled = false;
                yield return null;
                mainCam.enabled = true;
            }

            // 6. Force immediate SafeArea, Canvas, and BoardCameraFitter recalculation before fading in.
            var safeFitters = FindObjectsByType<UI.SafeAreaFitter>(FindObjectsSortMode.None);
            for (int i = 0; i < safeFitters.Length; i++)
            {
                safeFitters[i]?.ApplySafeArea();
            }
            Canvas.ForceUpdateCanvases();

            var camFitters = FindObjectsByType<UI.BoardCameraFitter>(FindObjectsSortMode.None);
            for (int i = 0; i < camFitters.Length; i++)
            {
                camFitters[i]?.FitBoard();
            }

            // Allow one final freshly framed render behind the curtain before revealing.
            yield return null;

            if (UI.UIManager.Instance != null)
            {
                yield return UI.UIManager.Instance.FadeInTransition(0.22f);
            }

            _isTransitioning = false;
        }

        private void EnsurePersistentServices()
        {
            if (OrientationManager.Instance == null)
            {
                new GameObject("OrientationManager").AddComponent<OrientationManager>();
            }
            if (SaveManager.Instance == null)
            {
                new GameObject("SaveManager").AddComponent<SaveManager>();
            }
            if (AudioManager.Instance == null)
            {
                new GameObject("AudioManager").AddComponent<AudioManager>();
            }
            if (SettingsManager.Instance == null)
            {
                new GameObject("SettingsManager").AddComponent<SettingsManager>();
            }
            if (AnalyticsManager.Instance == null)
            {
                AnalyticsManager.EnsureExists();
            }
            if (AdMobManager.Instance == null)
            {
                AdMobManager.EnsureExists();
            }
            if (FirebaseNotificationManager.Instance == null)
            {
                FirebaseNotificationManager.EnsureExists();
            }
        }
    }
}
