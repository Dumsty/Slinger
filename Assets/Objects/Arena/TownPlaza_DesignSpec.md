# Town Plaza — 1v1 Circular Arena Blockout Spec

## 1. Player & Gameplay Scale Calibration
Calibrated directly against `Player 1.prefab`, `PlayerMovement.cs`, `PlayerCameraSetup.cs`, `LightningCard.cs`, and `DynamicsManager.asset`:

| Metric | Value | Design Impact |
|---|---|---|
| Player world capsule | `0.80 m` dia × `1.35 m` tall (`scale = 0.8`) | Minimum flank/doorway lane `>= 2.5 m`; viaduct archways `2.90 m W × 2.52 m H`. |
| Player eye height | `~0.80 m` standing / `~0.63 m` crouch / `~0.40 m` slide | Low benches (`0.76 m`) = standing-peekable, crouch-shielded. Mid cover (`1.20 m`) = blocks standing LOS, vaultable. Hard walls (`2.35–2.40 m`) = blocks single-jump peeks. |
| Movement speed | `10 m/s` run (`12+ m/s` slope slide) | `56 m` diameter (`R = 28 m`) = `5.6 s` full cross, `2.0 s` spawn-to-center. |
| Jump height | `~1.83 m` single (`jumpForce = 6`) / `~3.1 m` double jump | Mid cover (`1.20 m`) & market tables (`1.05 m`) are jumpable; North overlook (`3.2 m`) requires stairs (or skilled double-jump contest). |
| Slope / step limit | `maxSlopeAngle = 50°`, `maxClimbSpeed = 1.5 m/s` | NW/NE stairs use smooth `25.3°` `BoxCollider` ramps (non-colliding visual steps). Central 3-tier dais uses a `26°` beveled walkable `MeshCollider`. |
| Hitscan range | `LightningCard.range = 50 m` | `56 m` diameter prevents wall-to-wall hitscan sniping; center/overlook stays in lethal range. |

## 2. Arena Footprint & Verticality
- **Playable Diameter**: `56.0 m` (`R = 28.0 m`), circular stone plaza floor at `Y = 0.0 m` (seam-free `BoxCollider`).
- **Outer Perimeter Wall**: `4.6 m` visual masonry wall + coping (`1.2 m` thick), backed by 32 tangent `BoxCollider`s extending to `Y = 8.5 m` to prevent void escapes.
- **North Elevated V-Overlook**:
  - Deck at **`Y = 3.2 m`** (slab `Y = 2.8–3.2 m`), projecting south to a V-tip prow at `(0, 3.2, +10.5)`.
  - Supported by **8 passable semicircular viaduct arches** (4 West arm, 4 East arm) opening into a **`4.2 m`-deep arched undercroft gallery** for low-ground flanks and cover from high-ground fire.
  - Accessed via **symmetrical NW & NE perimeter staircases** (`3.6 m` wide, `25.3°` smooth ramp collider, 14 visual steps).

## 3. Landmark & Cover Breakdown
- **Central Plaza (`0, 0`)**: 3-tier circular stepped pedestal (`R = 5.2 / 3.8 / 2.4 m`, `Y = 0.22 / 0.44 / 0.66 m`) + heroic **Wizard Statue** (`Y = 5.1 m` to staff orb, facing South) + **4 curved low cover benches** (`R = 8.0–9.1 m`, `H = 0.76 m`) + crate beside SW bench.
- **West District**: **Medieval House** (`5.4 × 9.0 m`, ridge `6.0 m`, chimney `7.0 m`, terracotta roof) with `~4 m` rear flank alley, 2 NW mid-cover blocks (`1.20 m`), 2 house crates, SW upper barrel pair, and **SW tall cover wall** (`6.6 × 2.40 m`) + lower barrel pair.
- **East District**: **Medieval Chapel** (`5.0 × 8.4 m`, ridge `6.6 m`, slate roof, arched windows) + **SE Bell Tower & Spire** (`3.0 × 3.0 m`, apex **`11.8 m`** — tallest compass landmark), NE mid-cover block, NE barrel+crate pair, front chapel cover barrier, and 2 flanking crates.
- **Southeast Market Courtyard**: Curved flush border curb with 2 timber posts (`2.35 m`), **3 wooden market stalls/tables** (`3.5 × 2.0 × 1.05 m` with tucked benches & 3 crates), and **West Market Divider Wall** (`4.6 × 2.35 m`) + outer crate.
- **South Open Lane**: 2 staggered `1.20 m` mid-cover blocks breaking direct SW-to-SE and center-to-south sightlines.

## 4. Sightlines, Spawns & Contested Pickups (`Markers/`)
- **4 Equidistant 1v1 Spawns (`Markers/Spawns/`)** — two symmetric opposing pairs across all 4 quadrants (`Y = 1.0 m` local height to clear `Player 1` capsule bottom `-0.80 m`):
  - **Pair 0 (South Flanks — Plaza / Market Duel):**
    - `SpawnPoint_1` (SW Courtyard): `(-19.0, 1.0, -6.8)` yaw `68°` — south of West House (`20.2 m` to center, `18.2 m` to NW stair foot).
    - `SpawnPoint_2` (SE Courtyard): `(+19.0, 1.0, -6.8)` yaw `-68°` — south of East Chapel / Market entrance (`20.2 m` to center, `18.2 m` to NE stair foot).
    - Separation: `38.0 m` (facing inward toward center dais; broken by benches & cover).
  - **Pair 1 (North Avenues — Fast High-Ground / Viaduct Duel):**
    - `SpawnPoint_3` (NW Avenue): `(-18.0, 1.0, +10.5)` yaw `118°` — between NW Staircase & West House (`20.8 m` to center, `5.9 m` to NW stair foot).
    - `SpawnPoint_4` (NE Avenue): `(+18.0, 1.0, +10.5)` yaw `-118°` — between NE Staircase & East Chapel (`20.8 m` to center, `5.9 m` to NE stair foot).
    - Separation: `36.0 m`, 100% LOS-blocked by the `3.2 m` Viaduct Center Apex Pier at `(0, +10.5)`.
- **`MatchManager` Selection**: `arenaSpawnPoints` (`Transform[4]`) randomly selects between opposing pairs `[0,1]` and `[2,3]` (favoring alternating pairs across rounds) and randomizes which player gets each side; falls back to `spawnPointA`/`spawnPointB` if fewer than 2 entries are assigned.
- **Suggested `ManaRefillPickup` Anchors** (`Markers/ManaPickups/`):
  - `ManaPickup_NorthOverlook` `(0, 4.0, +12.2)` — primary high-ground V-tip reward.
  - `ManaPickup_CenterDais` `(0, 1.46, -3.1)` — mid-plaza brawl contest.
  - `ManaPickup_SouthLane` `(-1.8, 0.8, -17.2)` — low-ground counter-rotation reward.
  - `ManaPickup_MarketCourtyard` `(+13.5, 0.8, -14.2)` — optional SE flank pickup.
  - `ManaPickup_NorthUndercroft` `(0, 0.8, +13.4)` — optional under-viaduct flank pickup.

## 5. How to Run the Generator & Swap Into `Game.unity`
1. Let Unity compile `Assets/Editor/TownPlazaArenaBuilder.cs` and `Assets/Script/Structures/MatchManager.cs`.
2. Choose a menu command under the top menu bar **`Slinger`**:
   - **`Slinger > Swap Placeholder Arena With Town Plaza (In Game Scene)`** *(recommended to go live in `Game.unity`)* — rebuilds `TownPlazaArena.prefab` with all 4 spawns, opens `Assets/Scenes/Game.unity`, non-destructively disables `Map/Arena1` (keeping `Map/Lobby`, shop, cards, UI, and lighting 100% untouched), instantiates `TownPlazaArena` under `Map` at world `(20, 0, 0)` (`40.8 m` clear of Lobby), wires `MatchManager.arenaSpawnPoints` (`SpawnPoint_1..4`) + `spawnPointA/B`, verifies `voidKillY` (`-20`), and marks the scene dirty (`Ctrl+S` to save, `Ctrl+Z` to undo cleanly).
   - **`Slinger > Save Town Plaza Arena Prefab Only`** — rebuilds `Assets/Objects/Arena/TownPlazaArena.prefab`, meshes, and URP materials without modifying any open scene.
   - **`Slinger > Build Town Plaza Arena Blockout`** — idempotently builds/rebuilds `TownPlazaArena` in the active scene (with Undo) and updates the prefab.
   - **`Slinger > Create Town Plaza Test Scene`** — creates standalone `Assets/Scenes/TownPlazaBlockout.unity` with sun lighting and the arena prefab instantiated.

## 6. Visual Art Direction & Performance Budget (PERMANENT MAP STANDARD)
- **Art Direction — Whimsical *Adventure Time* (Land of Ooo) Cartoon Style (Low-Noise Per Texture, Distinct Color Per Surface):**
  - Matches Slinger's cozy shopkeeper room wood palette (`Log.fbx` warm russet `#AE663A` / `#895232`, `Wood Boards.fbx` warm amber `#90661D`) and stylized Wizard/card aesthetic.
  - **Low-noise per texture rule:** Each individual texture MUST stay **monochromatic / very close analogous tones** (~5–8% gentle lightness variation within one calm color family — NO multicolored speckled tiles/stones inside a single texture, NO gritty RPG grime/cracks).
  - **Distinct color per surface/object:** Visual separation and combat readability come from assigning cohesive, contrasting matte cartoon colors across distinct architectural layers (`Mat_PlazaFloor` warm sunlit sand, `Mat_FloorAccent` cool slate-blue trim, `Mat_PerimeterWall` cool castle blue-grey, `Mat_ViaductStone` sunlit sandstone, `Mat_CoverStone` muted taupe-plum cover, `Mat_HouseWall` buttercream / terracotta roof, `Mat_ChapelWall` pale lavender-white / slate-blue roof, `Mat_WoodProp` chestnut / `Mat_WoodDark` cocoa, `Mat_StatueStone` pale mint-ivory).
  - **Textures (`Assets/Textures/TownPlaza/`, `512×512`, `Repeat`, Bilinear, Aniso `8`):** `Tex_PlazaCobble.jpg`, `Tex_MedievalStone.jpg`, `Tex_WarmStucco.jpg`, `Tex_TerracottaRoof.jpg`, `Tex_SlateRoof.jpg`, `Tex_WoodPlanks.jpg`, `Tex_StatueStone.jpg`.
- **2-Layer Culling & Rendering Optimization:**
  - **Static Visual Combiner (`TownPlazaArenaBuilder.cs`):** All ~164 visual meshes combine per material into **13 static `MeshRenderer`s** (`CombinedVisuals/Combined_<MaterialName>`, persisted in `TownPlazaCombinedVisuals.asset`), with `BatchingStatic | OccluderStatic | OccludeeStatic` flags and `ShadowCastingMode.Off` on flat floors (`Mat_PlazaFloor`, `Mat_FloorAccent`) and `Mat_StatueOrb`.
  - **Runtime Phase-Based Zone Culling (`MatchManager.cs`):** Runs on all clients with zero per-transition GC; toggles `Renderer`, `Terrain` (`enabled` + `drawTreesAndFoliage`), `Light`, and `Animator` components under `lobbyZoneRoot` (`Map/Lobby`) and `arenaZoneRoot` (`Map/TownPlazaArena`) without `SetActive(false)` so Colliders, Transforms, and SpawnPoints stay 100% safe while dropping the inactive zone's GPU work to zero.
  - **Scene Occlusion & Lobby Terrain Optimization (`Slinger > Optimize Game Scene & Bake Occlusion Culling`):** Clamps active Lobby Terrains (`Detail <= 55`, `Tree <= 120`, `PixelError >= 12`), flags static Lobby shell (`Log Walls`, `Floor and Ceiling`, `Walls`), and bakes Unity Static Occlusion Culling (`smallestOccluder = 2.0`, `smallestHole = 0.25`, `backfaceThreshold = 100`).

## 7. Recommended Next Steps (Playtest -> Art Pass)
1. **Movement & Cover Playtest**: Drop `Player 1` into `TownPlazaBlockout.unity` or `Game.unity`, sprint/slide both NW/NE ramps, test central dais bevel traversal, and verify `0.76 m` bench peek vs. `1.20 m` cover vault feel.
2. **Wire Mana Pickups**: Attach `ManaRefillPickup` prefabs at 2–3 of the `Markers/ManaPickups/` anchors (North Overlook V-tip, Center Dais, South Lane).
3. **Footsteps**: Add a `"Stone"` surface tag/audio variant in `FootstepAudio` (currently checks `"Grass"` only) for stone plaza footsteps.
4. **Future Cartoon Prop & Map Pass**: Follow the *Adventure Time* Land of Ooo cartoon direction for any added banners, cloth market awnings, lanterns, chimneys, bushes, or new arenas — bright matte flat-shaded shapes, warm storybook silhouettes, and low draw-call combined visuals.
