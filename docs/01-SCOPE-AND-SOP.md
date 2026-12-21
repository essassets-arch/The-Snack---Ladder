# 01 — Scope & SOP (`THE SNACK & LADDER`)

## Locked Scope (v1.0)
- Native Unity 6 LTS (`6000.3.29f1`) mobile game targeting Android and iOS.
- One classic 10×10 snack-themed Snakes & Ladders board generated dynamically from 100 `BoardCell` prefabs.
- Traditional rules: 2–4 players, start at square 1, 6-sided dice, automatic hop movement, exact landing on 100 wins, overshoot stays put, no extra turn on 6, multiple tokens on one square with non-overlapping offsets, max one snake or ladder per turn.
- 3 Game Modes: Local Multiplayer (2–4 humans, offline, save/resume), Play vs AI (Easy/Medium/Hard bounded offline curves), Online Multiplayer (NGO + UGS Sessions & Relay, Dedicated-Server-Ready authority, Private Room + Code, Invite Share, Quick Random Matchmaking, Reconnection, Disconnect handling).
- All 15 screens mapped cleanly across 5 scenes with Portrait menus ↔ Landscape gameplay.

## Explicit Non-Goals (Gameplay Purity)
- No web/browser build target for gameplay release.
- No power-ups, currencies, coin shops, spinners, loot chests, or pay-to-win mechanics.
- No fake client-trusted online multiplayer or hardcoded credentials.

## Monetization Scope (v1.1 — Android Policy-Safe Google AdMob)
- General Audience (13+) Android monetization using Google Mobile Ads Unity Plugin (`com.google.ads.mobile@11.7.0`) + Google UMP Consent (`ConsentInformation` / `ConsentForm`).
- Strict ZERO-ad policy during active board gameplay (`ActiveGameplay` surface).
- Non-pay-to-win Ad-Free Time Pass rewards: opt-in Rewarded Video grants `30` minutes Ad-Free; optional Rewarded Interstitial (with mandatory opt-out intro modal) grants `1` Ad-Free Next Match.
- Automatic Google Test Ad Unit IDs enforced in Unity Editor and Development Builds.
