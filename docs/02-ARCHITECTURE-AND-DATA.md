# 02 — Architecture & Data Contracts (`THE SNACK & LADDER`)

## Assembly Definitions
- `SnackAndLadder.Runtime.asmdef` (`Assets/Scripts/`, references TMP, InputSystem, Netcode, Multiplayer Services)
- `SnackAndLadder.Editor.asmdef` (`Assets/Scripts/Editor/`, Editor-only)
- `SnackAndLadder.Tests.EditMode.asmdef` (`Assets/Tests/EditMode/`, Editor-only test assembly)
- `SnackAndLadder.Tests.PlayMode.asmdef` (`Assets/Tests/PlayMode/`, PlayMode test assembly)

## Online Authority Contract (`ServerMatchAuthority`)
- Stack: `com.unity.netcode.gameobjects` + `com.unity.services.multiplayer` (Sessions + Relay)
- Authority: Dedicated-Server-Ready (`IsServer` executes all CSPRNG dice rolls, turn checks, state versioning, duplicate `requestId` rejection, per-client rate limiting, turn timeout auto-roll, and disconnect grace takeover).
- Replicated state: compact `NetMatchSnapshot` (`MatchStateVersion`, `ActiveTurnIndex`, `Phase`, `WinnerSlot`, `PlayerSlots[4]`) + `BroadcastTurnResolutionClientRpc(NetTurnResult)`. Presentation (hops, slides, particles, audio) derives locally on every client.

## Persistence Contracts
- `SettingsManager` → `PlayerPrefs` (`snl_music_vol`, `snl_sfx_vol`, `snl_music_muted`, `snl_sfx_muted`, `snl_haptics`, `snl_fast_anim`).
- `SaveManager` → Atomic JSON in `Application.persistentDataPath/saves/`:
  - `active_match.json` (`SavedMatchData`, schemaVersion `1`, validated bounds before resume).
  - `player_profile.json` (`PlayerProfileData`, schemaVersion `1`).
