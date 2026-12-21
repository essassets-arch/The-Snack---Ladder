# THE SNACK & LADDER MULTIPLAYER — Unity 6 LTS Project Guide (`AGENTS.md`)

- **Engine:** Unity `6000.3.29f1` (Unity 6.3 LTS), URP `17.3.0`, uGUI `2.0.0` (TextMeshPro), Input System (`activeInputHandler: 1`).
- **Targets:** Native Android (IL2CPP ARM64, Min API 25) & iOS (`com.emperorsmartsolutions.snackandladdermultiplayer`).
- **Multiplayer:** Unity Netcode for GameObjects (`com.unity.netcode.gameobjects`) + Unity Multiplayer Services (`com.unity.services.multiplayer` — Sessions & Relay), Dedicated-Server-Ready via `ServerMatchAuthority`.
- **Restore Point:** Git root commit `2bb90c6`.

## Commands (via Unity CLI)
- Recompile: `unity command script recompile --project-path "D:\Snakes and ladders\The Snack & Ladder"`
- Console check: `unity command console status --project-path "D:\Snakes and ladders\The Snack & Ladder"`
- EditMode tests: `unity command test run --mode editor --project-path "D:\Snakes and ladders\The Snack & Ladder"`
- PlayMode tests: `unity command test run --mode playmode --async-tests true --project-path "D:\Snakes and ladders\The Snack & Ladder"`

## Non-Negotiable Local Rules
1. Keep classic gameplay 100% pure & fair: zero power-ups, zero shops, zero currencies, zero pay-to-win. Android monetization uses policy-safe Google AdMob (`Assets/Scripts/Monetization/` + `DefaultAdMobConfig.asset`) with ZERO ads during active gameplay and opt-in Ad-Free Time Pass rewards only.
2. Never hardcode tile coordinates, snake/ladder links, or AdMob Unit IDs outside `BoardGeometry.cs`, `DefaultBoardConfig.asset`, and `AdMobConfigSO.cs` / `DefaultAdMobConfig.asset`.
3. Separate rules (`GameRules.cs`) from animations (`PlayerController.cs` / `AnimationManager.cs`), monetization (`AdMobManager.cs` / `AdMobPacingPolicy.cs`), and UI (`UIManager.cs`).
4. Always use `InputSystemUIInputModule` (never `StandaloneInputModule`) and fully qualify `UnityEngine.UI.Image` / `UnityEngine.UI.Button`.
5. Keep `docs/00-MEMORY-MAP.md` and `docs/04-DECISIONS-AND-FIX-LOG.md` updated whenever scenes, scripts, or contracts change.
