# 00 — Project Memory Map (`THE SNACK & LADDER`)

## Core Architecture Index
- **Project Path:** `D:\Snakes and ladders\The Snack & Ladder`
- **Unity Version:** `6000.3.29f1` (URP 17.3.0, uGUI 2.0.0/TMP, Input System 1.20.1)
- **Cloud Project:** `cb50a1cf-309b-4c49-a801-6e04d8421c0c` (`emperorsmartsolutions`)
- **Bundle ID:** `com.emperorsmartsolutions.snackandladder`

## 5 Scenes → 15 Screens Mapping
1. `Assets/Scenes/Boot/Boot.unity` (Portrait): **1. Splash Screen**
2. `Assets/Scenes/MainMenu/MainMenu.unity` (Portrait): **2. Welcome**, **3. Guest Login**, **4. Main Lobby**, **5. Mode Selection**, **14. Profile**, **15. Settings**
3. `Assets/Scenes/CharacterSelection/CharacterSelection.unity` (Portrait): **6. Character Selection**, **7. Local Multiplayer Setup**
4. `Assets/Scenes/Lobby/Lobby.unity` (Portrait): **8. Online Room Creation**, **9. Join Room**, **10. Waiting Lobby**
5. `Assets/Scenes/Gameplay/Gameplay.unity` (Landscape): **11. Gameplay**, **12. Pause Menu**, **13. Winner Screen**

## 20 Core Systems (`Assets/Scripts/`)
| System | Folder | Responsibility |
| :--- | :--- | :--- |
| `GameManager` | `Scripts/Core/` | Persistent app lifecycle, active `MatchConfig`, scene routing |
| `BoardManager` | `Scripts/Board/` | Generates & manages 100 dynamic `BoardCell` prefabs from `BoardConfigSO` |
| `BoardCell` | `Scripts/Board/` | Individual square tile component (number, color, highlight, occupants) |
| `SnakeManager` | `Scripts/Board/` | Generates 5 Bezier 2.5D animated snakes from `BoardConfigSO` |
| `LadderManager` | `Scripts/Board/` | Generates 5 modular 2.5D wooden/candy ladders from `BoardConfigSO` |
| `PlayerManager` | `Scripts/Players/` | Tracks 2–4 active players & multi-token grouping per square |
| `PlayerController` | `Scripts/Players/` | Animates step-by-step hops, ladder climbs, snake slides, win jumps |
| `PlayerToken` | `Scripts/Players/` | 2.5D visual token sprite, rim ring, shadow, idle & win animations |
| `DiceManager` | `Scripts/Dice/` | 2.5D rolling animation, CSPRNG roll helper, face display |
| `TurnManager` | `Scripts/Gameplay/` | Turn order, FSM phase transitions, turn timer & UI events |
| `GameRules` | `Scripts/Gameplay/` | Pure C# deterministic resolver (exact 100, overshoot stays, max 1 slide/climb, no extra turn on 6) |
| `AIPlayerController` | `Scripts/AI/` | Easy/Medium/Hard offline AI controller with bounded difficulty curves |
| `LocalGameController` | `Scripts/Gameplay/` | Offline Local PvP + AI match coordinator + auto-save hooks |
| `OnlineGameController` | `Scripts/Multiplayer/` | Client/Host NGO match controller synced to `ServerMatchAuthority` |
| `MultiplayerManager` | `Scripts/Multiplayer/` | UGS Auth + Sessions + Relay + Room Codes + QuickJoin + Reconnect |
| `UIManager` | `Scripts/UI/` | Screen router, safe area, modals, 0.3s fade transitions |
| `AudioManager` | `Scripts/Audio/` | Music & SFX gain/mixer routing, pitch jitter, mute state |
| `AnimationManager` | `Scripts/Core/` | Coroutine tweens, parabolic arcs, confetti & VFX pool |
| `SaveManager` | `Scripts/Saving/` | Atomic JSON save/resume & schema integrity validation |
| `SettingsManager` | `Scripts/Settings/` | `PlayerPrefs` persistence for audio, haptics, animation speed |

## Single-Source Board Configuration (`DefaultBoardConfig.asset`)
- **Grid:** `10 × 10` zigzag (1 bottom-left `(0,0)`, 10 `(9,0)`, 11 `(9,1)`, 100 top-left `(0,9)`).
- **Ladders (5):** `4 → 18`, `21 → 42`, `38 → 59`, `51 → 72`, `71 → 91`.
- **Snakes (5):** `17 → 7`, `54 → 34`, `62 → 19`, `87 → 49`, `95 → 75`.
- **Characters (4):** `Burger Buddy` (`#FF5E57`), `Donut Dude` (`#38B6FF`), `French Fry` (`#FFBE2E`), `Pizza Pop` (`#32C766`).
