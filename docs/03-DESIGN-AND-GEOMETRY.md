# 03 — Design, Art Bible & BoardGeometry (`THE SNACK & LADDER`)

## Visual Direction (2.5D Vinyl-Cartoon Snack World)
- Warm sunlit snack-parlor tabletop aesthetic with soft drop shadows and rounded vinyl-toy depth.
- Board remains the visual hero at center screen with calm alternating warm cream (`#FFF8E7`) & peach (`#FFE4B8`) tiles and high-contrast ink brown (`#3A1F0D`) typography.

## Color Tokens (`SnackPalette`)
- Warm Orange `#FF8A2B` · Golden Yellow `#FFBE2E` · Cream `#FFF8E7` · Warm Peach `#FFE4B8`
- Wood Frame `#9B5A2E` · Wood Dark `#633517` · Ink Brown `#3A1F0D`
- Burger Buddy Coral `#FF5E57` · Donut Dude Sky `#38B6FF` · French Fry Gold `#FFBE2E` · Pizza Pop Green `#32C766`

## Canonical `BoardGeometry` Constants
- `Columns = 10`, `Rows = 10`, `TotalSquares = 100`
- `CellSize = 1.0f`, `CellSpacing = 0.05f`, `BoardPitch = 1.05f`
- Origin centered at `(0, 0)` so grid spans `[-5.25, +5.25]` in world units (`10.5 × 10.5` inner board + wooden bevel frame `11.2 × 11.2`).
- Token multi-occupant offsets (`GetTokenSlotOffset`):
  - 1 player: `(0, 0)`, scale `1.0`
  - 2 players: `(-0.22, +0.04)`, `(+0.22, -0.04)`, scale `0.82`
  - 3 players: `(-0.22, -0.18)`, `(+0.22, -0.18)`, `(0, +0.20)`, scale `0.74`
  - 4 players: `(-0.22, +0.20)`, `(+0.22, +0.20)`, `(-0.22, -0.20)`, `(+0.22, -0.20)`, scale `0.70`
