using System.Collections.Generic;
using UnityEngine;
using SnackAndLadder.Board;
using SnackAndLadder.Core;
using SnackAndLadder.Gameplay;

namespace SnackAndLadder.Players
{
    /// <summary>
    /// Spawns and manages all 2-4 PlayerControllers and coordinates non-overlapping multi-token
    /// grouping whenever multiple players share a square.
    /// </summary>
    public sealed class PlayerManager : MonoBehaviour
    {
        [Header("Catalog & Prefabs")]
        [SerializeField] private List<CharacterConfigSO> characterCatalog = new List<CharacterConfigSO>();
        [SerializeField] private PlayerToken tokenPrefab;
        [SerializeField] private Transform tokensContainer;

        private readonly List<PlayerController> _players = new List<PlayerController>(4);
        private BoardManager _board;
        private SnakeManager _snakes;
        private GameSettingsSO _settings;

        public IReadOnlyList<PlayerController> Players => _players;
        public int PlayerCount => _players.Count;

        public void SetReferences(List<CharacterConfigSO> catalog, PlayerToken prefab, Transform container)
        {
            characterCatalog = catalog ?? new List<CharacterConfigSO>();
            tokenPrefab = prefab;
            tokensContainer = container;
        }

        public CharacterConfigSO GetCharacterConfig(SnackCharacterId id)
        {
            if (characterCatalog == null || characterCatalog.Count == 0)
            {
                LoadCatalogFromResources();
            }

            for (int i = 0; i < characterCatalog.Count; i++)
            {
                if (characterCatalog[i] != null && characterCatalog[i].CharacterId == id)
                {
                    return characterCatalog[i];
                }
            }

            // Runtime fallback so tests never hit null
            var fallback = ScriptableObject.CreateInstance<CharacterConfigSO>();
            fallback.CharacterId = id;
            switch (id)
            {
                case SnackCharacterId.BurgerBuddy:
                    fallback.DisplayName = "Burger Buddy";
                    fallback.PrimaryColor = SnackPalette.CoralRed;
                    fallback.AccentColor = SnackPalette.CoralRedDark;
                    break;
                case SnackCharacterId.DonutDude:
                    fallback.DisplayName = "Donut Dude";
                    fallback.PrimaryColor = SnackPalette.SkyBlue;
                    fallback.AccentColor = SnackPalette.SkyBlueDark;
                    break;
                case SnackCharacterId.FrenchFry:
                    fallback.DisplayName = "French Fry";
                    fallback.PrimaryColor = SnackPalette.GoldenYellow;
                    fallback.AccentColor = SnackPalette.GoldenYellowDark;
                    break;
                default:
                    fallback.DisplayName = "Pizza Pop";
                    fallback.PrimaryColor = SnackPalette.BrightGreen;
                    fallback.AccentColor = SnackPalette.BrightGreenDark;
                    break;
            }
            return fallback;
        }

        public void SpawnPlayers(MatchConfig matchConfig, BoardManager board, SnakeManager snakes, GameSettingsSO settings)
        {
            _board = board;
            _snakes = snakes;
            _settings = settings;
            ClearPlayers();
            EnsureContainer();

            if (matchConfig == null || matchConfig.Players == null || matchConfig.Players.Count < 2)
            {
                matchConfig = MatchConfig.CreateQuickDemo(4, withBots: true);
            }

            for (int i = 0; i < matchConfig.Players.Count; i++)
            {
                PlayerSetupEntry entry = matchConfig.Players[i];
                entry.PlayerIndex = i;
                CharacterConfigSO charConfig = GetCharacterConfig(entry.CharacterId);

                PlayerToken token;
                if (tokenPrefab != null)
                {
                    token = Instantiate(tokenPrefab, tokensContainer);
                }
                else
                {
                    var go = new GameObject($"Token_P{i + 1}");
                    go.transform.SetParent(tokensContainer, false);
                    token = go.AddComponent<PlayerToken>();
                }
                token.Initialize(i, charConfig);

                var controllerGo = new GameObject($"PlayerController_{i + 1}");
                controllerGo.transform.SetParent(transform, false);
                var controller = controllerGo.AddComponent<PlayerController>();
                controller.Initialize(entry, token, board, snakes, settings);
                _players.Add(controller);
            }

            RefreshAllSquareLayouts(immediate: true);
        }

        public PlayerController GetPlayer(int index)
        {
            if (index < 0 || index >= _players.Count) return null;
            return _players[index];
        }

        public void SetActiveTurnVisual(int activePlayerIndex)
        {
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i] != null && _players[i].Token != null)
                {
                    _players[i].Token.SetActiveTurnHighlight(i == activePlayerIndex);
                }
            }
        }

        public void RefreshSquareLayout(int square, bool immediate = false)
        {
            if (_board == null) return;
            var occupants = new List<PlayerController>(4);
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i] != null && _players[i].CurrentSquare == square)
                {
                    occupants.Add(_players[i]);
                }
            }

            int count = occupants.Count;
            for (int slot = 0; slot < count; slot++)
            {
                Vector3 pos = _board.GetTokenSlotWorldPosition(square, slot, count, out float scaleMult);
                if (immediate || !gameObject.activeInHierarchy)
                {
                    occupants[slot].SetSquareImmediate(square, pos, scaleMult);
                }
                else
                {
                    StartCoroutine(occupants[slot].AnimateSlotAdjust(pos, scaleMult));
                }
            }
        }

        public void RefreshAllSquareLayouts(bool immediate = true)
        {
            var uniqueSquares = new HashSet<int>();
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i] != null) uniqueSquares.Add(_players[i].CurrentSquare);
            }
            foreach (int sq in uniqueSquares)
            {
                RefreshSquareLayout(sq, immediate);
            }
        }

        public void ClearPlayers()
        {
            for (int i = 0; i < _players.Count; i++)
            {
                if (_players[i] == null) continue;
                if (_players[i].Token != null)
                {
                    if (Application.isPlaying) Destroy(_players[i].Token.gameObject);
                    else DestroyImmediate(_players[i].Token.gameObject);
                }
                if (Application.isPlaying) Destroy(_players[i].gameObject);
                else DestroyImmediate(_players[i].gameObject);
            }
            _players.Clear();
        }

        private void EnsureContainer()
        {
            if (tokensContainer == null)
            {
                var go = new GameObject("PlayerTokens");
                go.transform.SetParent(transform, false);
                tokensContainer = go.transform;
            }
        }

        private void LoadCatalogFromResources()
        {
            CharacterConfigSO[] loaded = Resources.LoadAll<CharacterConfigSO>("Characters");
            if (loaded != null && loaded.Length > 0)
            {
                characterCatalog = new List<CharacterConfigSO>(loaded);
            }
        }
    }
}
