# 00 — Project Memory Map (`THE SNACK & LADDER`)

## Core Architecture Index
- **Project Path:** `D:\Snakes and ladders\The Snack & Ladder`
- **Unity Version:** `6000.3.29f1` (URP 17.3.0, uGUI 2.0.0/TMP, Input System 1.20.1)
- **Cloud Project:** `cb50a1cf-309b-4c49-a801-6e04d8421c0c` (`emperorsmartsolutions`)
- **Bundle ID:** `com.emperorsmartsolutions.snackandladdermultiplayer`
- **Current Release:** `v1.1.3 (versionCode 5)` — Unified 100% native Android UI-thread `SnackAdsBridge.java` (UMP 4.0 + AdMob + Unity Ads fallback, `[Preserve]` callbacks, pre-attached Edge-to-Edge banners), `OpenGLES3` primary + `vulkanEnablePreTransform=0` + stale Portrait `SafeArea` guard + URP camera rebuild, verified live on Android 15 Emulator.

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
| `AdMobConfigSO` | `Scripts/Monetization/` | Single-source Android AdMob App/Unit IDs (`~7555445285`), automatic Editor/Debug Test IDs & pacing config |
| `AdMobPacingPolicy` | `Scripts/Monetization/` | Pure C# anti-ban pacing engine (zero active-gameplay ads, non-overlap, 30m Ad-Free Pass, 4h App Open) |
| `AdMobManager` | `Scripts/Monetization/` | Persistent monetization coordinator backed on Android by unified native UI-thread `Assets/Plugins/Android/SnackAdsBridge.java` (UMP 4.0 + AdMob primary + Unity Ads 4.22 fallback), `[Preserve] public` callbacks, show watchdogs, and Debug-only QA status strip |
| `UnityAdsFallbackController` | `Scripts/Monetization/` | Compatibility facade querying `SnackAdsBridge.java` readiness states |
| `SnackAndroidIconPostProcessor` | `Scripts/Editor/` | `IPostGenerateGradleAndroidProject` hook replacing Unity 6.6's default `mipmap-mdpi/app_icon.png` cube with crisp Snack & Ladder `app_icon.png` across all 6 Android densities (`ldpi`..`xxxhdpi`) |
| `RewardedInterstitialIntroModal` | `Scripts/Monetization/` | Policy-compliant opt-out countdown intro dialog before Rewarded Interstitial offers |
| `AdMobEditorConfigurator` | `Scripts/Editor/` | Auto-syncs `GoogleMobileAdsSettings.asset`, `DefaultAdMobConfig.asset`, and Android 13+ `AD_ID` permission |
| `FirebaseNotificationConfigSO` | `Scripts/Notifications/` | Single-source FCM project (`ess-multigame-notifications`), channel (`ess_snack_ladder_alerts`), deep link (`snackladder`), topics & prompt rules |
| `NotificationPermissionPolicy` | `Scripts/Notifications/` | Pure C# anti-nag just-in-time permission engine, topic sync logic & `google-services.json` validator (package, project ID & App ID) |
| `FirebaseNotificationManager` | `Scripts/Notifications/` | Persistent FCM push coordinator, Android 8+ orange-LED channel setup, Android 13+ `POST_NOTIFICATIONS` & foreground toast banner dispatch |
| `ESSGamePushBootstrap` | `Scripts/Notifications/` | Game #9 bootstrap for `com.ess.multigame-notifications` v1.1.0 (FID registration, Play Integrity App Check, central backend sync, Settings opt-in/revocation & foreground toast bridge) |
| `ESSGamePushEditorHelper` | `Scripts/Editor/` | Generates/syncs `Assets/Resources/ESSNotificationSettings.asset` and runs strict Release `ESSNotificationValidator` checks (`BatchValidate`) |
| `NotificationPermissionModal` | `Scripts/Notifications/` | Friendly 2.5D wooden pre-permission prompt shown strictly just-in-time in Main Lobby |
| `FirebaseNotificationEditorConfigurator` | `Scripts/Editor/` | Auto-syncs `DefaultNotificationConfig.asset` + `ESSNotificationSettings.asset`, validates `Assets/Plugins/Android/google-services.json`, skips legacy `googleservices.xml` when `com.google.gms.google-services` is active, and copies JSON to `:launcher` on Android builds |
| `FirebaseAnalyticsService` | `Scripts/Analytics/` | Pure C# consent-first, zero-PII Google Analytics (GA4) service with identifier sanitization, parameter clamping, withdrawal reset & Android JNI bridge (`SnackAnalyticsBridge.java`) |
| `AnalyticsManager` | `Scripts/Analytics/` | Persistent GA4 coordinator synced to Google UMP consent, tracking `app_open`, `screen_view`, `match_start`, `match_complete`, `ad_shown` (AdMob vs Unity fallback), `rewarded_ad_free_earned`, and `push_notification_open` |

## Single-Source Android AdMob & Unity Ads Fallback Configuration (`DefaultAdMobConfig.asset`)
- **Primary SDK:** `com.google.ads.mobile@11.7.0` via OpenUPM (`Packages/manifest.json`) + Unity EDM4U (`2.1.1`)
- **Unity Ads Mediation & Fallback Native Deps:** `Assets/Scripts/Editor/UnityAdsMediationDependencies.xml` (`com.google.ads.mediation:unity:4.22.0.0` + `com.unity3d.ads:unity-ads:4.22.0` — zero duplicate-class conflict with standalone `com.unity.ads`)
- **Android AdMob App ID:** `ca-app-pub-9661048212416719~7555445285` (iOS disabled until separate iOS IDs are supplied)
- **Android AdMob Units (Streamlined Play-Session Timeline):** Banner `.../3420438352` (bottom of Lobby/Mode/CharSelect/OnlineLobby/Profile — zero on launch splash/gameplay/victory), Interstitial `.../6565476447` (silently preloaded on match start; plays on `BACK TO LOBBY` or `PLAY AGAIN` when 120s cooldown passed & Ad-Free off), Rewarded `.../4546138564` (opt-in on Lobby & Victory Popup → 30m Ad-Free Pass). Optional units stored & validated in `DefaultAdMobConfig.asset` but disabled by default for clean UX: App Open `.../1668372982`, Native Advanced `.../3775661577`, Rewarded Interstitial `.../4350376646`.
- **Unity Ads Android Fallback / Mediation:** Game ID `800543634`, Primary Direct Fallback (Monetization V2 unified placements): Banner `Banner_Android`, Interstitial `Interstitial_Android`, Rewarded `Rewarded_Android`; Secondary Fallback / Mediation placements: `BP_Banner_Android`, `BP_Interstitial_Android`, `BP_Rewarded_Android` *(Stats API Key kept strictly in AdMob Console, NEVER in repository)*
- **Google Analytics (Firebase Analytics / GA4 — Consent Mode v2):** `com.google.firebase:firebase-analytics` via `firebase-bom:35.3.0` (`mainTemplate.gradle`), privacy-first disabled defaults in `AndroidManifest.xml`, native `SnackAnalyticsBridge.java`, `FirebaseAnalyticsService.cs` + `AnalyticsManager.cs` synced with Google UMP consent (zero PII, resets on consent withdrawal).
- **Firebase Cloud Messaging (Android — Central ESS Multi-Game Pack, Game #9 `snack_and_ladder` — `com.ess.multigame-notifications` v1.1.0 ACTIVE):** Project `ess-multigame-notifications` (`403886749307`, App ID `1:403886749307:android:1efc5c0c0117d12e96d4de`) in `Assets/Plugins/Android/google-services.json`, UPM dependency `com.ess.multigame-notifications@1.1.0` (`file:../../../push-admin/packages/com.ess.multigame-notifications`), `Assets/Plugins/Android/AndroidManifest.xml` (`firebase_messaging_installation_id_enabled=true`, `ESSFirebaseMessagingService`, `ess_snack_ladder_alerts`, `usesCleartextTraffic="false"`), `Assets/Resources/ESSNotificationSettings.asset`, `ESSGamePushBootstrap.cs`, `ESSGamePushEditorHelper.cs`, `com.google.gms.google-services:4.6.0` (`baseProjectTemplate.gradle` + `launcherTemplate.gradle`) + `firebase-bom:35.3.0` (`firebase-messaging` + `firebase-appcheck-playintegrity` in `mainTemplate.gradle`) + branded `SnackNotificationResources.androidlib` (`ic_stat_snack_notification`, `#FF8A2B`). FID mode + Play Integrity App Check + central backend sync (`https://push-api.emperorsmartsolutions.com`) + foreground push toast banners are all active.

## Single-Source Board Configuration (`DefaultBoardConfig.asset`)
- **Grid:** `10 × 10` zigzag (1 bottom-left `(0,0)`, 10 `(9,0)`, 11 `(9,1)`, 100 top-left `(0,9)`).
- **Ladders (5):** `4 → 18`, `21 → 42`, `38 → 59`, `51 → 72`, `71 → 91`.
- **Snakes (5):** `17 → 7`, `54 → 34`, `62 → 19`, `87 → 49`, `95 → 75`.
- **Characters (4):** `Burger Buddy` (`#FF5E57`), `Donut Dude` (`#38B6FF`), `French Fry` (`#FFBE2E`), `Pizza Pop` (`#32C766`).
