using Unity.Netcode;
using UnityEngine;
using SnackAndLadder.AI;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Dice;
using SnackAndLadder.Gameplay;
using SnackAndLadder.Monetization;
using SnackAndLadder.Multiplayer;
using SnackAndLadder.Players;

namespace SnackAndLadder.UI
{
    /// <summary>
    /// Scene entry bootstrapper for Gameplay.unity.
    /// Routes seamlessly to LocalGameController (Local PvP / Play vs AI) or OnlineGameController (Online Multiplayer),
    /// and works standalone if Gameplay.unity is launched directly in Editor Play Mode.
    /// </summary>
    public sealed class GameplaySceneBootstrapper : MonoBehaviour
    {
        [SerializeField] private BoardManager boardManager;
        [SerializeField] private SnakeManager snakeManager;
        [SerializeField] private LadderManager ladderManager;
        [SerializeField] private PlayerManager playerManager;
        [SerializeField] private DiceManager diceManager;
        [SerializeField] private TurnManager turnManager;
        [SerializeField] private AIPlayerController aiController;
        [SerializeField] private LocalGameController localGameController;
        [SerializeField] private OnlineGameController onlineGameController;
        [SerializeField] private ServerMatchAuthority serverMatchAuthority;
        [SerializeField] private GameplayHudController hudController;
        [SerializeField] private BoardCameraFitter cameraFitter;
        [SerializeField] private GameSettingsSO gameSettings;
        [SerializeField] private Sprite[] diceFaceSprites = new Sprite[6];

        public IMatchController ActiveMatchController { get; private set; }
        public LocalGameController LocalController => localGameController;
        public OnlineGameController OnlineController => onlineGameController;
        public ServerMatchAuthority Authority => onlineGameController != null ? onlineGameController.ActiveAuthority : ServerMatchAuthority.Instance;
        public GameplayHudController HudController => hudController;
        public BoardManager Board => boardManager;
        public PlayerManager Players => playerManager;

        public void SetReferences(
            BoardManager board,
            SnakeManager snakes,
            LadderManager ladders,
            PlayerManager players,
            DiceManager dice,
            TurnManager turns,
            AIPlayerController ai,
            LocalGameController localCtrl,
            OnlineGameController onlineCtrl,
            ServerMatchAuthority authority,
            GameplayHudController hud,
            BoardCameraFitter fitter,
            GameSettingsSO settings,
            Sprite[] diceFaces)
        {
            boardManager = board;
            snakeManager = snakes;
            ladderManager = ladders;
            playerManager = players;
            diceManager = dice;
            turnManager = turns;
            aiController = ai;
            localGameController = localCtrl;
            onlineGameController = onlineCtrl;
            serverMatchAuthority = authority;
            hudController = hud;
            cameraFitter = fitter;
            gameSettings = settings;
            if (diceFaces != null && diceFaces.Length == 6) diceFaceSprites = diceFaces;
        }

        private void Start()
        {
            GameManager gm = GameManager.EnsureExists();
            UIManager.EnsureExists();
            if (OrientationManager.Instance != null && !OrientationManager.Instance.IsLandscapeMode)
            {
                OrientationManager.Instance.SetLandscapeMode();
            }
            AdMobManager.Instance?.SetSurface(AdPlacementSurface.ActiveGameplay);

            MatchConfig config = gm.ActiveMatchConfig ?? MatchConfig.CreateQuickDemo(4, withBots: true);
            bool networkListening = NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
            bool useOnline = (config.Mode == GameModeType.OnlineMultiplayer || networkListening) && onlineGameController != null;

            if (localGameController != null)
            {
                localGameController.SetReferences(boardManager, snakeManager, playerManager, diceManager, turnManager, aiController, gameSettings);
            }
            if (onlineGameController != null)
            {
                onlineGameController.SetReferences(boardManager, snakeManager, playerManager, diceManager, turnManager, serverMatchAuthority, gameSettings);
            }

            ActiveMatchController = useOnline ? (IMatchController)onlineGameController : localGameController;

            if (hudController != null)
            {
                hudController.Initialize(playerManager, diceManager, cameraFitter, ActiveMatchController, diceFaceSprites);
            }

            ActiveMatchController?.BeginMatch(config);
            StartCoroutine(PostStartRefitRoutine());
        }

        private System.Collections.IEnumerator PostStartRefitRoutine()
        {
            // Safety net for direct scene loads (e.g. Online NGO scene sync) so camera & safe area
            // always refit cleanly once Android finishes rotating into Landscape.
            yield return null;
            yield return null;
            var safeFitters = FindObjectsByType<SafeAreaFitter>(FindObjectsSortMode.None);
            for (int i = 0; i < safeFitters.Length; i++)
            {
                safeFitters[i]?.ApplySafeArea();
            }
            Canvas.ForceUpdateCanvases();
            cameraFitter?.FitBoard();
        }
    }
}
