# 01 — Scope & SOP (`THE SNACK & LADDER`)

## Locked Scope (v1.0)
- Native Unity 6 LTS (`6000.3.29f1`) mobile game targeting Android and iOS.
- One classic 10×10 snack-themed Snakes & Ladders board generated dynamically from 100 `BoardCell` prefabs.
- Traditional rules: 2–4 players, start at square 1, 6-sided dice, automatic hop movement, exact landing on 100 wins, overshoot stays put, no extra turn on 6, multiple tokens on one square with non-overlapping offsets, max one snake or ladder per turn.
- 3 Game Modes: Local Multiplayer (2–4 humans, offline, save/resume), Play vs AI (Easy/Medium/Hard bounded offline curves), Online Multiplayer (NGO + UGS Sessions & Relay, Dedicated-Server-Ready authority, Private Room + Code, Invite Share, Quick Random Matchmaking, Reconnection, Disconnect handling).
- All 15 screens mapped cleanly across 5 scenes with Portrait menus ↔ Landscape gameplay.

## Explicit Non-Goals (Section 18 Simplicity)
- No web/browser build target for gameplay release.
- No power-ups, currencies, coin shops, spinners, loot chests, or pay-to-win mechanics.
- No fake client-trusted online multiplayer or hardcoded credentials.
