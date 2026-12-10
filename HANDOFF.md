# Handoff – continue development (new device or new Claude session)

_Last updated: 2026-12-03 (50 levels after the original, 4 new worlds)_ · dev machine: `D:\Games\Fix-your-road-game` (opened directly in Unity)

> **Rule:** every commit also updates this file (date, state, open items). Read it first when starting a new session.

## 1. Set up a new machine
1. Install **Unity 6000.4.0f1** (or newer 6000.4.x) with **Android Build Support** (SDK/NDK/JDK modules).
2. Install Git (with Git Credential Manager), then:
   ```
   git clone https://github.com/ducviet1507/Fix-your-road-game.git
   cd Fix-your-road-game
   git config user.name ducviet1507
   git config user.email buiducviet03756@gmail.com
   ```
3. Open the folder in Unity Hub (first import is slow; `Library/` is not committed).
4. Open `Assets/Scenes/Puzzle Scene.unity`, set the Game view to portrait **1080x2400**, press Play.
5. Optional – work with Claude in the editor:
   - `com.coplaydev.unity-mcp` is already in `Packages/manifest.json`.
   - Install `uv` (`winget install astral-sh.uv`) and register the stdio server:
     ```
     claude mcp add -s local -t stdio unityMCP -- <path-to>/uvx.exe --from mcpforunityserver==10.1.0 mcp-for-unity --transport stdio
     ```
   - Keep the Unity Editor open; the server finds the bridge port via `~/.unity-mcp/`.
6. The first `git push` opens a Git Credential Manager window (may hide behind Unity). Sign in as **ducviet1507**.

## 2. Working rules (for Claude sessions)
- Commit as **ducviet1507 / buiducviet03756@gmail.com** with the local repo config only. Never change the global git config; never type passwords.
- Commit messages end with the Claude `Co-Authored-By` and `Claude-Session` lines.
- **Commit `HANDOFF.md` together with every commit.** Push only when the user asks.
- The cloud sandbox cannot push to this repo. Run git on the user's machine through Unity MCP `execute_code` + `System.Diagnostics.Process("git", ...)` (needs `safety_checks=false`). Run `git push` detached (`cmd /c git push > Temp/push.log 2>&1`) so Unity doesn't block on the sign-in window.
- Unity MCP tips:
  - codedom = C# 6. Avoid reusing variable names inside lambdas; `ZipArchive` is not available.
  - Long jobs (builds, captures over time): schedule via a one-shot `EditorApplication.update` callback that writes results to `Temp/*.txt`, then poll. Unity stops answering during `BuildPipeline.BuildPlayer`.
  - Screenshots: `ScreenCapture.CaptureScreenshot` (includes UI) into `Temp/`; world-only shots via `cam.Render()` into a RenderTexture.
- Softer SFX (2026-12-03): Copy, Raise, Lower, Rotate, ToolSelect and Invalid use warm low synthesised clips `Audio/sfx_*.wav` (marimba-like notes, wooden taps, low thumps/sweeps, low-passed ~3 kHz; generator: `Tools/sfx_generate.py`, numpy only). UI ticks are no longer pitched up (1.05–1.1 instead of 1.45–1.6).
- Audio and music must be **original/synthesised or public domain** – never copy the original game's sounds or melodies.

## 3. Current state

### Ads + Analytics (2026-12-03)
- **Google Mobile Ads Unity plugin 11.7.0** (Assets/GoogleMobileAds, includes UMP) and **Firebase Unity SDK 14.2** Analytics (Assets/Firebase). One EDM4U: `Assets/ExternalDependencyManager` 1.2.190. The GMA setting *Enable External Dependency Manager* is **off** so the plugin does not add the UPM `com.unity.external-dependency-manager` package (two EDMs conflict). Custom Gradle templates in Assets/Plugins/Android.
- AdMob App ID `ca-app-pub-4375620462738637~6732340866` (Assets → Google Mobile Ads → Settings). Interstitial unit `ca-app-pub-4375620462738637/5091956131` in `AdsManager.cs`; **Editor and Development builds use Google's test unit**, release builds the real one. Never tap real ads on your own phone – add its hashed id to *Test Device Hashed Ids* in the GMA settings (printed in logcat) to see test-labelled ads in release builds.
- `AdsManager`: UMP consent (Update → LoadAndShowConsentFormIfRequired) → MobileAds.Initialize → preload; retry 2→60 s. `ShowAfterLevel` in `WinSequence` after the car reaches the flag, before the win panel: from level 5 (`FirstAdLevel` = index 4), ≥ 75 s apart (`Cooldown`), only when loaded; audio paused while open. Settings panel has **PRIVACY OPTIONS** (shown only when UMP requires it).
- `GameAnalytics`: level_start, level_complete (seconds, tools_used, undos, stars), level_fail (time_up / restart), tool_used, interstitial_show / interstitial_skip (reason), user property max_level. Consent: the UMP TCF strings are read by Analytics itself.
- `google-services.json` (and the generated Firebase files) are **git-ignored**: on a new machine download it again from Firebase console → Project settings → Your apps.
- AdMob: GDPR message published, privacy policy https://sites.google.com/view/... (Google Sites "Fix Your Road – Privacy Policy"), impression-level ad revenue on, linked to Firebase. Still to do in AdMob: frequency cap on the app, store listing once on Google Play.

### Camera zoom, lift height, crash, landing haptic (2026-12-03)
- `FitCamera` fits `BoardView.GetPlayBounds()` (playable cells only); the decorative forest ring may run off screen, so tiles are bigger on phones. Pan is clamped to the play bounds.
- `BoardView.LiftHeight` 3.1 (was 2.5): picked / carried tiles float higher.
- Car launch at the goal: the landing spot is the farthest / deepest one still on screen (`OnScreen`, between the top bar and the tool bar); if none is, the car explodes in the air before it leaves the view.
- `LandDust` (every tile landing: drop, move, swap, copy, raise) gives a firm haptic tap (32 ms), at most once per 80 ms.
- Builds: only when the owner asks.

### Ground colour
- The island top is one colour per theme: `TerrainBuilder.SetTheme` uses `groundA` for both checker colours (the old A/B checker drew a grid of lines between blocks). Variation comes from the theme's ground pattern texture, which is in world space and seamless.

### Project basics
- **Company / package (2026-12-03):** company `minantgame`, Android + iOS id `com.minantgame.Fixyourroad` (was `com.viet34.Fixyourroad`). It is a new app id: an old install stays on the phone beside it and its saved progress is not carried over. Firebase and AdMob apps must be registered with this id.
- **Built-in render pipeline only**, **legacy Input Manager only** (`activeInputHandler: 0`). Don't re-add URP/HDRP/Input System.
- Remaining packages: Unity MCP, UGUI, Rider/VS, Test Framework, built-in modules.
- Kenney assets trimmed to what is used (models + `colormap.png` + `License.txt`). To add a model, copy it with its `.meta` from the original pack.
- Ignored: `Assets/Screenshots/`, `/Builds/`, `/.utmp/` (Android native build cache).
- **Platform:** Android, portrait. UI is built in code at 1080x1920 reference (`GameUI.cs`).
- **Progress:** PlayerPrefs `RP_*` keys. `RoadGameManager.startLevel` must stay `-1` for normal play. Editor window **Tools ▸ Player Prefs** (Ctrl+Shift+P) shows/edits them.

### Levels (50, after the original game – 2026-12-03)
- **`ClassicLevels.cs` holds the only 50 levels**, laid out after levels 1–50 of *Please Fix The Road* (walkthrough video `9WQcTWxkuhE`, level starts at 0:29 … 15:42). Each level keeps the original's order, world colour (theme), vehicle (car / animal / boat / train), island shape, lakes and road layout as closely as our grid allows. The original's tools are converted to ours: insert cards → spare road pieces lying on the island that you **Move** into water gaps (or **Copy**), bomb → **Destroy**, hand / slide → **Move**, rotate / swap / raise / lower → same. Tools are introduced in the original's order: Move L1, Destroy L5, Copy L12, Rotate L26, Swap L30, Raise L44, Lower L47.
- Source of truth: **`Tools/levels.py`** (writes `ClassicLevels.cs`; `python levels.py out.cs`). All 50 verified solvable with exactly the given tools (a small Python BFS solver used in the session; levels 22 and 25 checked by replaying the intended moves).
- The old 20 classic levels, the mechanic showcase (`Handmade`) and the 60 generated levels were deleted (`GeneratedLevels.cs` removed; `Editor/LevelGenerator.cs` still regenerates it if ever needed, but `LevelLibrary.Levels` no longer reads `Generated`).
- **Animal (trail) levels are explicit now:** `vehicle = "animal"` (L4, 5, 7, 11, 13, 18, 23, 36, 44). `UsesTrail` no longer picks every third level. Trail levels must stay flat (no ramps). Desert got an animal (the autumn Stag).
- **New themes** (`Themes/Theme_*.asset`, added to `TileSet_Kenney.themes`): **Blossom** (pink world, cyan ground, pink trees), **Tropical** (green world, palms), **Night** (navy world, moonlit), **Crimson** (red world, red/orange trees). World colours per original: blue → Meadow, red → Crimson, navy → Night, yellow → Autumn, orange → Desert, pink → Blossom, green → Tropical, snow → Winter.
- Editor AUTO SOLVE (beam search, `AutoSolver.Solve`) is slow on the bigger Copy / Swap levels; running it for all 50 levels in one Editor call froze Unity for many minutes – solve one level at a time.
- `LevelDef.vehicle`: a Car Kit model name (`sedan`, `taxi`, `police`, `van`, `ambulance`), `boat` or `train`. Boat levels draw the route as a **canal** (sunken dirt channel + water ribbon, `CanalPiece`), train levels as a **railway** (ballast, sleepers, two rails, `RailPiece`); boat (tugboat) / locomotive are built from low-poly parts (`BoardView.BuildBoat/BuildTrain`, `BoardViewStyles.cs`). The canal has no centre line (it clashed with the route line). `VehicleFx.cs`: boat wake foam, bow spray, funnel smoke and rocking; train chimney smoke (chuffs spread by distance, so the fast win drive leaves an even trail) and wheel steam. Pieces are pooled low-poly puffs/discs that grow and shrink (no transparency), drawn with `Resources/RoadPuzzleFx.mat` (Standard + emission, colour via MaterialPropertyBlock). The pieces live in a `VehicleFx` object under the board; when the board clears its children (level change) `CheckRoot` drops the dead pieces and makes a new root (fixes a MissingReferenceException). Rules are the same as roads. Avoid ramps on boat/train levels (ramps still use the asphalt model).
- New flag `H` (house, locked tile): `H` cottage, `H1` town block (tall), `H2` barn. Written after the road char, e.g. `1-H`, `2-H1`.
- A tool's "new tool" popup is shown only the first time it appears in the level list (`LevelLibrary.Levels`).
- Raise does not work on water (Board.Shift) – "raising water makes new land" in the description is not implemented.
- Mechanic flags (gates, one-way, seesaw, tunnel, ice, blocker, star) still work in the engine but no level uses them now.
- Multi-vehicle levels, crossings and dirt roads are supported. Editor **AUTO SOLVE** (`AutoSolver.cs`, `RoadGameManagerAutoSolve.cs`) and `Editor/LevelSolver.cs` verify solvability.
- Token format: `<height><road>[flags]`, rows north to south. Mechanic flags (rules in `Board.cs`, visuals in `BoardViewMechanics.cs`):
  - `G<v>` colour gate · `>N/E/S/W` one-way · `K<n>` linked tiles · `Q<n>` seesaw (no sign on the tile any more: the coloured plank looked like debris on the road)
  - `P<1|2>` overpass/bridge · `T<n>` tunnel pair · `I` ice (slides when pushed) · `Z` animal blocker · `S` star
- **Linked (`K`) level is postponed** (user wants a UX upgrade first); the code is kept.
- Driving: no U-turns (`Board.CanDrive`). Route line skips tunnel hops (split LineRenderers in `BoardViewRoutes.cs`) and is hidden under bridges/trees (`_HiddenAlpha` = 0).

### Raise = pull on a rope (2026-12-03 – `RoadGameManagerPull.cs`, `BoardViewPull.cs`)
- With Raise active, press a tile and drag **up**: an eye bolt appears on the tile, a rope runs to a green T-handle under the finger, the block's column stretches with growing resistance (lift = 0.92·(1−e^(−pull/0.85)) levels, pull in on-screen tile sizes) and a green frame marks the level it will reach. The rope sags when slack, thins and trembles when tight.
- Past `PullMark` (0.9 tile of finger travel) the rope turns green; letting go raises the tile (rope whips up and reels in, block springs up). Letting go earlier drops it back with a wobble, and no card is used. A tile that can't go higher only strains (red rope) and shows the reason.
- Sideways drags still aim / turn the map. Tap + tap / ✓ / dragging the card use the same rope, pulled automatically (`AnimateRaisePull`), instead of the old slam.

### Tools and input (touch-first, 2026-12-02 – `RoadGameManagerAim.cs`, `BoardViewAim.cs`)
- Tools: Push, Rotate, Swap, Copy, Destroy, Raise, Lower, with count badges in the bottom bar (Undo left, Restart right).
- **Swap / Copy / Move (carry):** drag a tile (or tap it first): it lifts high (`LiftHeight` 2.5) and is carried under the finger (`BeginCarry` / `CarryTo`; Copy carries a copy, the original stays up). The carried tile follows the finger 1:1 on the ground plane from where the drag began (`CarryFollow`: `GroundPoint` delta, light SmoothDamp 0.035 s), so it never jumps from cell to cell; past the island's edge it only gives 30 % (rubber band) instead of snapping home. Its target is the cell under it (with a little stickiness); pulled > 0.55 cell past the edge there is none. Letting go with no target glides it home (still picked, no tool used). The lift itself eases out with only a hint of spring. No markers on the ground at all: on every cell under it a **see-through preview of the block** stands exactly on that cell, tinted **green** where it can land and **red** where it can't (`_Tint` set per renderer with a MaterialPropertyBlock) (`SetPreview`: a clone of the carried view drawn with `Resources/RoadPuzzleGhost.shader` – depth pre-pass so it reads as one clean silhouette; it respects depth like a real block – trees and blocks in front of it hide it (ZTest LEqual, Offset −1 so it wins against the block already on that cell); block alpha 0.72, decor 0.9, tint 0.62 / 0.66; block first, then road / dirt / trees, keeping each material's texture and colour), like the original (`SetFootprint` now only drives the preview; the old frame / footprint code is `SetFootprintMarks`, unused). Let go on green = swap (`AnimateSwapCarry`: carried tile drops in, the other arcs over) / copy (`AnimateCopyLift` takes the carried copy); on red = reason toast and it floats home, still picked. Tapping a target still works.
- **Move (the `ToolType.Push` card, shown as MOVE, 2026-12-02):** pick up any land tile and drop it on **any water gap** (`Board.MoveTile`; `CanPick(Push, p, second)` = land first, water second). Where it stood becomes water. Same carry + green / red footprint as Swap; `AnimateMoveCarry`. The old one-step `Board.Push` is kept but unused by the game. AutoSolver / LevelSolver / LevelGenerator use MoveTile (generator breaks were always one tile pushed into the water right in front, which is exactly a Move, so every existing level keeps its intended solution).
- **Rotate / Destroy / Raise / Lower:** drag the tool card out of the bar (`ToolCardDrag` → `BeginCardDrag` / `CardDragMove` / `EndCardDrag`) onto a tile and let go = used at once (the card ghost shrinks over a valid tile, flies back if dropped off the map). Or tap a tile to aim, drag to move the aim, then tap it again or press ✓ in the step hint (`ConfirmArmed`).
- **Markers, after the original:** no target markers while picking (hint squares are no longer shown); push / card aims get (the white crosshair is gone: the mark on the aimed cell is now the tool's own marker – rounded plate in the tool colour with the white icon – only fainter, `AddReticle` / `TintSoftMarks`; a miss is a red outline) a white crosshair reticle with the tool's rounded plate + white icon over it (`SetAim`; one-tap tools: plate hovering at `ArmedHeight` on dashed lines, `ShowArmed`; all guide lines are plain dashes in the tool colour – the dark hazard stripes were removed). Aim markers glide between cells (`AimGlide`), the reticle pops on each new cell (`ReticlePulse`), each new cell gives a soft tick + light haptic.
- The aim point sits above the finger (`DragLift` 3.5 % of screen height, card `CardLift` 6 %) so the finger never hides the target.
- Gestures: dragging on a usable tile or while something is picked/armed steers the tool; dragging elsewhere turns the map; two fingers twist / pinch / pan; ⟲ ⟳ buttons. The old swipe shortcuts (swipe up = raise etc.) were removed.
- Ice push: chained slides merge into one glide (`BoardView.AnimateMoves`).
- Map rotation: drag / two-finger twist / ⟲ ⟳ buttons, snapping to diagonals.
- Zoom: pinch or mouse wheel up to `maxUserZoom` 2.2; two-finger or right/middle-drag pans, clamped to the map; reset each level.

### Visuals
- **Finish flag after the original** (checked in the walkthrough video): a tall thin wooden pole (1.36) planted at the end of the goal road, leaning 7° away from it, gold knob, big swallow-tail flag in the vehicle's colour at the top (`GoalFlag`, `SwallowtailMesh`); the flag turns its broad side to the camera (`FaceView`) and flutters (`FlagWave`).
- **Thin island:** `TerrainBuilder.Bottom` = 0 (was −0.32). The island sits right on the floor: the shadow catcher is at `Bottom - 0.01` under it (was 2.4 below), so its shadow starts at its foot.
- **Whole-block lift:** a picked tile lifts its full column (`LiftBlock` builds a standalone "Block" mesh on the view) and the island gets a hole there (`holes`, `ShownHeight` = −1) – you see the background through it. `PutBlockBack` closes it on drop; an **ice floe** leaves the frozen pond (water) under it instead of a hole; `ClearLiftFx` clears all holes / carry state, so undo / restart while a tile is up never leaves a hole behind; swap / copy / move no longer reshape columns (blocks carry their own height). Copy opens a hole at the target for the copy to drop into.
- Island mesh from `TerrainBuilder.Build(heightAt, cells, offset, mesh, dipAt, trueHeightAt)`. Bevels are clamped to the step height; rims only where the real island steps down.
- Goal kick: the goal block springs up and sinks inside the island mesh (`kickLift` → `TerrainDip`), no detach/merge seam.
- Dirt roads: `RefreshDirtAround` removes every `road-dirt` child; dirt border is flush (fixes desert hairlines and post-rotate seams).
- Forest border ring, backdrop spotlight shader.
- **Trees after the original (2026-12-02):** the road runs through open ground. Tiles next to a road (Chebyshev 1) get at most one small tree (30 %) on the far side and at most one low undergrowth item; 2 away 3–5 trees; further out the dense woods. Undergrowth never uses prefabs that are also trees (`Undergrowth` – the desert's small-decor list contains palms). Dirt-road tiles only get 0–1 low plant on the bank (no palms).
- Animal trails (`BoardView.TrailMesh`) are as wide as the asphalt road: dark edge 0.86, dirt 0.72 of a cell (were 0.5 / 0.36). Bends use 16 segments and exact end directions (`Ribbon` t0 / t1), so wide ribbons meet the next tile square on with no wedge gap.
- **Shadows (fixed for phones, 2026-12-02):** `RoadGameManager.SetupShadows()` forces the same shadow setup on every device – all shadows, High (VeryHigh with ≥3 GB GPU memory) resolution, close fit, 1 cascade. `FitCamera` sets `shadowDistance = 40 + map extents + 8` (the camera sits 40 units back; Android's default quality level had no shadows or a 20-unit distance, so the map showed none).
- **Sun:** pitch 36°, yaw = view yaw − 150° (`AimSun`, called from `FitCamera`), so tree and island shadows always fall long towards the lower left like the original; soft, strength 0.9.
- **Colours:** theme ground, sides, grass, leaves and water are ~18 % more saturated (Winter 12 %) and slightly brighter; every theme's sun is +0.12 intensity.

### Level transitions (`BoardViewTransition.cs`)
- 11 styles, `StyleFor = index % 11`: Rows, Vortex, Wave, Rain, Ripple, Scroll, Tilt, Fold, Shuffle, Checker, Spin.
- Trees and road ride in on their tiles (`HideDecor(keepScenery: true)`); only flags/vehicles pop in after landing.
- Wave/Rain/Shuffle/Checker use a shared world-space sweep (`SetSweep`, `Hash01`, `RetimeSweep`) so old and new tiles on one spot morph together.
- Nothing freezes then vanishes: Rows travel 16 and shrink away, Scroll's roll shrinks, Tilt/Fold use `ScaleAbout`.
- Cinematic blend (1.4–2.0 s): camera pulls back ~12 % and orbits up to 8°, backdrop washes lighter; arrivals ease out (quart). `TransitionTo` waits for the blend. Measured max frame ~25–35 ms in editor.

### Audio (`SfxPlayer.cs`, `SoundSet.cs`, `SoundSet_Kenney.asset`)
- All new sounds are synthesised in C# (biquad filters, Schroeder reverb, WAV writer) – see `Assets/RoadPuzzle/Audio/`:
  - brick_break_00–02 (destroy), car_boom_00–01, ui_pop_00–01, win_jingle_00, all_complete_00, transition_whoosh_00–01, transition_land_00.
- BGM playlist of public-domain Christmas tunes (own arrangements): Jingle Bells, Silent Night, We Wish You a Merry Christmas, Deck the Halls. Vorbis, streaming.
- `musicVolume` 0.07 – about half as loud as the effects (measured: music ≈ −41 dBFS gated vs. gameplay SFX ≈ −20…−27 dBFS peak). Destroy 0.7, Transition 0.5, TransitionLand 0.42 so the quiet effects stay above the music; 1.8 s gap between tracks; `MusicDuck(seconds, level)` on win/all-complete and level change. Procedural engine (`EngineSynth.cs`, mix 0.65), Android haptics (`Haptics.cs`).

### UI
- Bottom bar is 236 high with a 26 px pad above the cards (`GameUI.BarTopPad`), so the uses-left dots of the selected (popped-up) card stay clear of the bar's top edge.
- Top bar: Levels · title · Settings; status row (difficulty, timer, ⟲ ⟳) aligned with the turn buttons (`top - size - 28`).
- Toast in the safe area (y −330, 860×120, wraps, best-fit); `Toast(text, seconds, info)` – info = dark blue-grey, otherwise error colour.

### App icon and build
- `Assets/RoadPuzzle/Icons/AppIcon.png` (1024², render of level 11) + transparent `AppIcon_AdaptiveFg.png`; set as default, Android legacy, round and adaptive icons.
- **Always Included Shaders**: RoadPuzzle/VertexColorLit, Water, Backdrop, Overlay, ShadowCatcher + Standard (required because they are loaded with `Shader.Find`).
- Last build: `Builds/FixYourRoad-0.17.apk` (~26 MB, version 0.17 / code 17) – Android ARM64, IL2CPP, release, **debug keystore**.

## 4. Key files
| File | Purpose |
|---|---|
| `Scripts/RoadGameManager.cs` | Game flow, input, tools, undo, timer, win, transitions, camera fit/zoom/pan/rotation |
| `Scripts/GameUI.cs` | All UI (bars, badges, step hint, panels, level select, toast, loading) |
| `Scripts/Board.cs`, `RoadTypes.cs` | Board model, tool and driving rules, mechanics |
| `Scripts/BoardView.cs` | Island, decor, forest border, dirt roads, kick, move animations |
| `Scripts/BoardViewLift.cs` | Lift/drop, guides, markers, previews, tool FX |
| `Scripts/BoardViewAim.cs`, `Scripts/RoadGameManagerAim.cs` | Target hints, aim reticle/plate, drag-to-aim input, tool card drag |
| `Scripts/BoardViewMechanics.cs` | Gate/one-way/seesaw/bridge/tunnel/ice/animal/star visuals |
| `Scripts/BoardViewRoutes.cs` | Floating route lines |
| `Scripts/BoardViewTransition.cs` | Level transition styles |
| `Scripts/TerrainBuilder.cs` | Flat-shaded island mesh |
| `Scripts/SfxPlayer.cs`, `SoundSet.cs`, `EngineSynth.cs` | SFX, music playlist/ducking, engine sound |
| `Scripts/LevelLibrary.cs`, `ClassicLevels.cs`, `Tools/levels.py` | Level data (50 levels after the original) |
| `Scripts/AutoSolver.cs`, `Editor/LevelSolver.cs`, `Editor/LevelGenerator.cs` | Solvers and generator |
| `Editor/PlayerPrefsWindow.cs` | PlayerPrefs viewer/editor |

## 5. Open items / next steps
- Check APK 0.17 on the phone (Move, whole-block lift, thinner island): drag-to-use tools, card drag, aim offset/snap radius, shadows, colours, music/SFX balance.
- Possible next UX steps: auto-zoom when cells are tiny, first-time hand demo per tool, swap preview (target tile peeks up).
- Release signing: replace the debug keystore before publishing; bump version/bundle code.
- Linked tiles: improve UX, then bring the level back.
- Winter theme: roads are pale and hard to read.
- Win sequence: the car launches straight up; the original drives off the map edge first.
- Push off the edge can clip through border trees.
- Not built: close-up camera fly-in intro from the start tile.
- Ideas: rotate both ways, merge Raise/Lower, Move/Slide-row/Bridge tools, hint button, star rating, ads/IAP.

## 6. Session log
- **2026-12-03 (levels):** levels 1–50 rebuilt after the original game (video walkthrough), everything else removed; new themes Blossom / Tropical / Night / Crimson; explicit animal levels. APK `Builds/FixYourRoad-0.24.apk` (version 0.24, code 24, real ads).
- **2026-12-02 (q):** new finish flag after the original (tall wooden pole, big swallow-tail flag in the vehicle colour, always facing the player); APK 0.17.
- **2026-12-02 (p):** guide lines are plain tool-coloured dashes for every tool (no black stripes); APK 0.16.
- **2026-12-02 (o):** placement preview stronger and occluded by what stands in front of it (no see-through); APK 0.15.
- **2026-12-02 (n):** carried-block preview has no ground marks; the see-through block itself is tinted green (can land) or red (can't); APK 0.14.
- **2026-12-02 (m):** far fewer trees along roads (clear road-side tiles, no palms on dirt-road banks), forests further out; APK 0.13.
- **2026-12-02 (l):** white crosshair on the aimed tile replaced by a faint copy of the tool's marker (tool colour + icon); APK 0.12.
- **2026-12-02 (k):** trail bends close the gap to the next tile (exact end tangents, finer arc); APK 0.11.
- **2026-12-02 (j):** animal trails widened to the asphalt road's width; APK 0.10.
- **2026-12-02 (i):** island sits on the floor (no floating gap); see-through placement preview of the carried block on valid cells, red footprint on invalid ones; APK 0.9.
- **2026-12-02 (h):** carried tile follows the finger 1:1 with a rubber-band edge (no snapping home mid-drag), smoother lift at drag start; APK 0.8.
- **2026-12-02 (g):** carried tile targets the cell straight under the aim point; dragged off the island it flies home instead of sticking to the edge; APK 0.7.
- **2026-12-02 (f):** lifted ice floe leaves ice (water) under it; holes cleared on every rebuild (undo while a tile was up left one); APK 0.6.
- **2026-12-02 (e):** Push replaced by Move (any land tile → any water gap, drag & drop); whole block lifts out leaving a see-through hole; thinner island; APK 0.5. AutoSolver needs longer on some big Move levels (#41, #42, #47–49, #54 not found in 20 s) – solutions exist (see Move note).
- **2026-12-02 (d):** taller bottom bar so the tool dots don't touch its top edge (not in an APK yet).
- **2026-12-02 (c):** Swap / Copy carry the tile (copy) under the finger with a green / red footprint, no target markers, higher lift (2.5); APK 0.4.
- **2026-12-02 (b):** touch-first tool controls – drag tiles to push/swap/copy, drag tool cards onto tiles, snapping aim with reticle + tool plate like the original, ✓ confirm; APK 0.3.
- **2026-12-02:** music at half the SFX loudness, phone shadow fix (runtime shadow settings + fitted distance), lower view-relative sun with long lower-left shadows, more saturated themes, APK 0.2.
- **2026-12-01** (`6e5cc8a`): mechanic levels, 11 transitions + cinematic blend, synthesised SFX + Christmas BGM, zoom/pan, marker/UI polish, PlayerPrefs window, app icon, shaders included, first APK.
- 2026-11-27 and earlier: original-style levels and generator, tool UX rework, map rotation, multi-vehicle/crossings/dirt roads, route line, goal kick, AUTO SOLVE, asset cleanup.

## Stable forest after tools (no rebuild of untouched tiles)
- `BoardView.RebuildAll()` now keeps every cell view whose tile is unchanged (same `Cell`, active, not detached / in a hole / lifted, at rest at `CellPos`, no rotation). Only changed / moved tiles are re-created; `RefreshDirtAround` runs for each rebuilt tile so kept dirt-road neighbours update their trench ends. Before, every Move / Swap / Copy re-created the whole forest the moment the block landed, which read as the trees around the block jumping.
- The landing squash now runs on the freshly built view (`SquashCell(p)` after `RebuildAll`) in `AnimateSwapLift`, `AnimateSwapCarry`, `AnimateMoveCarry` and `AnimateCopyLift`; before, RebuildAll destroyed the squashing view on the same frame so the block snapped.
- Verified in Play mode (L3 Move, L4 Swap, L5 Copy): only the target tiles get new GameObjects; all others keep their instance IDs. No console errors.

## Original tools: cards with footprints (2026-12-07, in progress)
- Rules doc: project doc `claude/original-tool-rules.md` (approved by the user).
- `ToolType` now: Push (= HAND), Rotate, Swap, Copy, Destroy (= BOMB), Raise, Lower, **Insert** (road piece card), **Slide** (= PUSH, slides a row).
- `Cards.cs`: `Card` (tool, uses, footprint `shape`, Insert `piece`), `Shapes` (pattern codes `1 2 3 4 d sq x 3x3 L T ...` or rows like `#.|##`, turning / flipping offsets and tiles).
- `LevelLibrary`: `T(tool, n, shape)` and `Road(piece, n)` (piece rows split by `|`, cells by spaces, e.g. `"1a 1c"`).
- Empty cells: token `_` (height -1). Bomb and Hand leave them; Insert / Copy / Hand put tiles on empty cells or plain ground (`Board.Buildable`). The island mesh leaves them open (`ShownHeight` -1). The decorative border ring is off (`BorderRing = 0`): the island is just the board, like the original.
- `BoardCards.cs`: `Board.UseCard(card, a, b, rot, flip, turn)` = Insert / Bomb / CarryArea (Copy, Hand) / RotateArea (turns the block round its middle) / SwapArea / SlideArea (direction = turn) / ShiftArea. All-or-nothing.
- `RoadGameManagerCards.cs`: card selection, the plate under the finger (green / red, road piece drawn on it), tap the same spot again or ✓ to use, ⟲ ⟳ and flip buttons above the hint, two-step Copy / Hand / Swap, undo + **redo**. Old drag-to-use / rope-pull input (`RoadGameManagerAim.cs`, `RoadGameManagerPull.cs`) and `Editor/LevelGenerator.cs` were deleted.
- `BoardViewCards.cs`: preview plates, picked-area lift, one animation per card (drop-in, blast, carry, turn, slide with fall-off, column shift).
- `GameUI`: card bar (tool icon + pattern dots; Insert cards draw their road piece), uses dots above, Undo + Redo left, Restart right.
- `AutoSolver` works on cards (Editor AUTO SOLVE + `EditorTools.LevelSolver`).
- **Levels:** `ClassicLevels.cs` is generated by `Tools/levels2.py` (50 levels after the original: order, worlds, vehicles, the original's card set per level, maps turned for portrait). `Tools/cardsim.py` is a Python twin of the card rules; `python levels2.py check [n]` solves levels (some big ones time out there and were checked by replaying the intended moves; levels 1, 19, 28, 33, 41, 45, 48 were also replayed in C#). Layouts follow the video's structure (roads, lakes, rocks, holes, card list) but are not tile-for-tile copies.
- Rocks: flag `O` (e.g. `2-O`): nothing can be built on them, the bomb clears them (drawn with the tile set's locked decor).
- Rotate with a line pattern (not mapping onto itself) turns each tile on its own spot; squares turn as one block.
- Checked in Play mode: L1 (insert preview, turn, drop-in, win), L5 / L42 new-tool popups, L45 push preview + slide. No console errors. Not built yet.

### Fix: "I can not play" — drag cards onto the island (2026-12-07)
- The user couldn't play: tapping the island needed two taps (one shows the plate, a second on the same spot uses it), and dragging a card did nothing.
- Added `CardDrag` (GameUI.cs). It lets you drag a card from the bar: the card ghost follows the finger, and the plate shows just above it on the island.
- Letting go uses the card if the spot is valid (green). For Copy / Hand / Swap, letting go picks the area.
- If the spot is invalid, the red plate stays so you can move or turn it.
- New methods in `RoadGameManagerCards.cs`: `BeginCardDrag`, `CardDragMove`, `EndCardDrag`, `PreviewValid`. The hint texts now say "Drag the card onto ...".
- Tap-to-aim + tap again / ✓ still works.
- Checked in Play mode with reflection: drag → plate → release used the card (uses 1→0). No console errors. Not built.

### Card bar + board preview restyled like the original (2026-12-07)
- **Cards** (`GameUI.BuildCards`):
  - Dark square tiles (no tool-coloured fill). Non-road cards show a white tool icon with the footprint as white tiles at an angle (`DrawPattern`, a squashed 45° grid).
  - Insert cards show their road piece as a small 3D block. `BoardView.PieceThumb` renders it to a RenderTexture with an off-screen orthographic camera (cached per theme and piece); `DrawPiece` is the fallback.
  - Uses are small blue diamonds above each card. The selected card gets a lighter tile and a blue underline with a notch.
- **Board preview** (`BoardViewCards.ShowCardPreview`):
  - The footprint floats above the island as a dark see-through slab with a white outline (red when the card can't be used), the tool icon on the pivot, and dashed white lines down to the cells.
  - Insert / Copy / Hand pieces float there as real blocks (`PieceGhost`: island block mesh + `CreateCellView` decoration, no colliders), with a green / red glow column under them.
- `BoardView.CreateCell(p)` now calls `CreateCellView(p, cell)`.
- Not done yet: the original's tooltip over the selected card (PC hover), and restyling the ⟲ ⇋ ⟳ buttons and the hint pill (they are mobile additions).
- Checked in Play mode (screenshots of L1 and L6). Not built.

### No turn buttons, original-style hover marker (2026-12-07)
- The user pointed out that the original has no ⟲ ⇋ ⟳ buttons and no hint bubble. `GameUI.SetStep` now hides both. The old body is kept as `SetStepOld`, unused.
- **Turning:** tap the selected card again to turn its piece 90° clockwise. Cards that can't turn flip instead. Hold a card (0.55 s) to flip it (`RoadGameManager.HoldCard`).
- **Card input:** `CardDrag` handles tap, hold and drag; the card no longer has a Button. The card picture (`GameUI.DrawArt`) is redrawn turned and flipped to match the aim, and Insert thumbnails are re-rendered for the turned piece.
- **Hover marker,** after the original (video around 74 s):
  - The piece floats high (`under + 1.15`) as the real block, with a see-through green layer right under it.
  - Green dashed lines run from its corners down to the island, and a green patch marks the cells below.
  - Where the piece can't go, everything turns red and the block is tinted with the `RoadPuzzle/Ghost` shader (`RedMat`).
- Level 1's note now says "Tap the card again to turn it", in both `ClassicLevels.cs` and `Tools/levels2.py`.
- Removed the card that followed the finger while dragging (a green tile with a ✓, the Insert tool's icon); the original has none. `ShowCardGhost` / `MoveCardGhost` / `EndCardGhost` are now no-ops (the old versions are kept with an `Old` suffix). Only the 3D piece floats over the island.
- **Map rotation locked** (`RoadGameManager.LockMapRotation = true`): `Spin` and `RotateView` do nothing, so swipes and two-finger twists no longer turn the map, and the two turn-map buttons at the top are hidden. Pinch zoom and pan still work.
- Insert card thumbnails are rendered from the island camera's own angle (`viewRot`, which is part of the cache key), so the piece on the card faces the same way as on the island.
- `GoToLevel` now does nothing while the opening splash is loading. Calling it mid-splash stopped the splash coroutine and left the loading screen up forever (found while testing).
- Level 1 checked in Play mode. Solution: straight card turned once into the gap next to the car's road, then the bend card turned twice into the corner under the flag's road. `won` becomes true.
- The first tap on a card that was picked automatically (at level start, or after the previous card ran out) now only confirms it; it no longer turns it (`cardPicked`). Before, the first tap already turned the piece, so following Auto Solve's "r1 / r2" gave one turn too many and the user put pieces down wrong.
- The preview piece now hovers only slightly above its cell (`under + 0.18`, was 1.15). Floating high, it appeared over the cell behind its target and looked turned the wrong way next to the roads around it, though the model rotation was right. Now it visibly lines up with the roads it joins.

### No turning at all; demo = levels 1–10 (2026-12-07)
- The user decided to drop turning completely: cards go down exactly as printed.
  - Tapping the selected card does nothing; the push card (Slide) is the exception and still turns its arrow.
  - Holding a card no longer flips it.
  - Copy / Hand no longer turn the copy.
- `AutoSolver` only tries cards as printed (`orients = (0, false)`, carry turn = 0). Slide still tries 4 directions.
- `cardsim.py`: new flag `FIXED`; when set, a carried copy is not turned.
- **Levels 1–10:** the card orientations a solution needs are now written into the cards (`Tools/levels2.py`):
  - L1 `1a`, `13`
  - L2 three `15` and one `1a`
  - L3 `1N 1W 25 19 1a`
  - L4 `2a 2a ×2, 25|25, 2a 2c`
  - L5 bomb `#|#`
  - L8 `1a 1a`, `1a`
  - L10 `16 1c 19`
  - L6, L7, L9 unchanged
  - `Tools/check10.py` verifies all 10 without turning: all OK. The C# AutoSolver also solves all 10 (19 ms – 3 s).
- **Demo build:** `LevelLibrary.DemoLevelCount = 10` keeps only the first 10 levels; the HUD shows "LEVEL x OF 10". Levels 11–50 stay in `ClassicLevels.cs` and still need their orientations written into the cards if they come back. Partial results from the interrupted `Tools/bake.py`-style run: L15 needs its copy pattern vertical (`#|#`); L33 had no solution even with turning in the Python solver.
- Level 1's note is now just "Drag the road piece onto the gap."
- **L1 and L2 redone after the video** (re-read at 0:31–0:46 and 0:51–1:06):
  - L1 is 8×7. The car's road comes in from the east edge, the flag road comes down from the north edge, and the corner and the cell before it are gaps. A channel of holes runs south from the corner to the lake in the south-west.
  - L2 is 8×8. A big lake fills the west and middle; the road runs south down its east side and jogs east to the car on the south edge; four N-S straight gaps, four straight cards.
  - L3–L10 were already built from the same frames (route shape, terrain, rocks, holes, card set). Tile positions are approximate, because the video's camera hides cells behind trees.
- Fix: `RoadGameManager.MultiVehicle` crashed (ArgumentOutOfRange in `IndexOf('A', 2)`) on one-character tokens such as the `_` hole; it now skips tokens of two characters or fewer. All 10 levels load in Play mode with no errors.

### Pointy trees, grey boulders, higher preview (2026-12-08)
- **Trees:** every pine-forest theme now uses only the narrow, pointy Kenney pine models, like the original's spiky forest. The round bushes were removed from the small decor (theme and tile-set lists).
- **Rocks:** rock / locked tiles and the occasional boulder show a heap of grey, faceted low-poly boulders (`BoardView.RockMesh` / `Boulder` / `RockCluster`, built in code) instead of the mossy / sandy Kenney `rock_large*`.
- **Preview height:** the preview floats high again, like the original (`under + 1.2` for pieces, `+ 1.0` for pattern slabs). It was lowered to 0.18 while pieces could still be turned; with turning gone there is nothing to misread.
- Checked in Play mode on L1 (preview) and L5 (boulders on the rock tiles); no console errors.
- `Temp/` was cleared when Unity restarted, so `Temp/commit.bat` was re-created: `git add` of Assets, Tools, HANDOFF.md, ProjectSettings and Packages, then `git commit -F Temp\commitmsg.txt`. It uses the repo's local `user.name` / `user.email` (ducviet1507).
- **Dense forest like the original** (`BoardView.SpawnTrees`, 2026-12-09):
  - **Placement:** tiles away from the road get a 4×4 jittered grid of pines (about 14–16), so the forest is packed without the cones sinking into each other.
  - **Near the road:** the tile beside a road keeps an open verge with a few small trees on its far half; the second tile out is half-filled on a 3×3 grid.
  - **Shape:** trees are slim (scaled a little taller than wide), and rim tiles grow the tallest.
  - **Colour:** `Recolor(go, shade)` gives each tree one of 4 leaf shades (theme colour, lighter, warmer, darker), all instanced, so the forest isn't one flat colour.
  - **Check:** L2 has about 290 trees and the Editor ran at about 60 fps.

### Preview glides, bomb plate back, aim above the finger (2026-12-09)
- **Smooth preview:** `ShowCardPreview` no longer rebuilds everything on every cell change.
  - The floating part (piece / plates, glow, icon) is built once for each card + footprint + validity, then glides to the aimed cell (`TickCardPreview`, called from `BoardView.LateUpdate`).
  - Guide-line dashes and ground patches are re-laid every frame under the moving piece, from a reusable pool, so nothing blinks out and back in.
  - When the key changes (for example valid → invalid), the new preview starts where the old one was.
- **Bomb / pattern plates:** solid plates in a darker tool colour; the bomb plate is dark purple, like the original. White frame, a bigger tool icon on the pivot.
- **Height:** pieces float at `under + 1.75`, plates at `+ 1.55`.
- **Aim above the finger:** `DragLift = 8 %` of the screen height. It applies to the first touch on the island, to dragging on the island and to dragging a card from the bar, so the piece doesn't jump when the finger starts to move and the hand doesn't cover it.
- Checked in Play mode on L5 by dragging the bomb card across the island. Screenshots mid-drag show the plates gliding with their guide lines.
- Every cell of a pattern plate now shows the tool icon; before, only the pivot cell did, so the second bomb plate had none.
- **Bomb slam + faceted shards** (2026-12-09):
  - `RoadGameManager.UseCard` calls `view.KeepPreviewForSlam()` for the bomb. The floating plate isn't removed; `Blast` first drops it onto the tiles (`SlamPlate`: 0.16 s, accelerating, squash), then the tiles blow up.
  - `SpawnShards` now throws flat-shaded fragments (tetrahedra, wedges, leaning pyramids; `ShardMesh`, 8 cached variants) with convex mesh colliders instead of cubes, 3×3 per layer.
  - Checked in Play mode on L5: the plate slams onto the rock tiles, then they burst into shards.

### Flying car on top, smoother transitions, corner transition (2026-12-09)
- **Car never hidden by trees in flight:** `RoadGameManager.SetOnTop` puts the launched car on layer 31. A child camera `OnTopCamera` draws only that layer over the finished frame: `clearFlags = Depth`, synced from the main camera every frame by `SyncOnTopCamera`. The main camera no longer draws layer 31. The UI is Screen Space Overlay, so it stays on top.
- **Smoother per-tile transitions:**
  - The island mesh used to be rebuilt every frame while tiles took off or landed. It is now rebuilt at most every 0.09 s (`RestRebuildEvery`), with a final flush after each loop. Each tile keeps showing its own block until the rebuild, so there are no gaps.
  - Less random jitter between the small blocks (Rain 0.12→0.05 per cell and 0.06→0.02 per small block; Shuffle 0.12→0.05).
  - Arrivals are longer (0.6→0.72 s by default, Checker 0.75 s).
- **New `TransitionStyle.Corner`, like the original:**
  - Leaving: the island's front 2×2 corner breaks off, lifts and turns half a turn, while the rest sinks from the far side towards it.
  - Arriving: the turned piece lands as the new island's corner, turning back into place, and the new island grows out from that corner.
  - The corner is shared through a static world point (`cornerWorld`); `CornerDelay` gives the timing and `Pose` the motion.
- **Style order:** `RoadGameManager.StyleOrder` replaces the enum-index cycle: Rows, Corner, Ripple, Wave, Scroll, Corner, Tilt, Rain, Fold, Vortex, Shuffle, Checker, Spin. The Corner style shows up early (level 1→2) and again at 5→6.
- Checked in Play mode: the L1→L2 corner transition (frame strip) and L2 auto-solve with the car flying over the forest on the left, drawn on top. No console errors.
- **No jump when letting go:** Insert and Copy also hand their floating preview to the card animation (`KeepPreviewForSlam`). `DropIn` starts the real blocks exactly where the preview floated and drops them under gravity onto their cells (`FallInto(p, delay, start)`). Before, the preview vanished and the block reappeared 2.2 units above the cell.
- **Arrivals without closing gaps:** arriving pieces reach full size early (`ArriveScale`: full size once k < 0.35) in Vortex, Wave and Rain. Checker no longer sits at 80 % and pops to 100 % at the end, so neighbouring tiles already touch while they settle.
- **Road cards in the bar:** like the original, a road card shows ONE road block (the piece's first tile, rendered in 3D) on the left and the piece's footprint pattern as white tiles on the right, laid out like the bomb card. Before, it showed the whole multi-tile piece (`GameUI.DrawArt`).
- **Arriving island = whole cells only** (`subdivideNow`, set from `startAtRest` in `Split`; `CanSubdivide` returns false when arriving).
  - The 2×2 small blocks were scaled copies of the cell mesh with their own bevels: they showed seams while settling and snapped when the island mesh took over.
  - A whole cell's block is built exactly like its part of the island mesh, so neighbours fit edge to edge and the hand-over is invisible. A leaving island still breaks into small blocks.
  - The Wave arrival no longer overshoots (ease-out cubic instead of back).
- Road cards: a one-tile piece shows only its block, full size; multi-tile pieces show a block plus the pattern.

### Levels 11–30 enabled (2026-12-09)
- `LevelLibrary.DemoLevelCount = 30`. Levels 11–30 are the earlier transcriptions after the original (same order, worlds, vehicles and card sets as the table in the project doc `original-levels-1-50.md`). They were NOT re-read tile by tile from the video this time.
- Card orientations written into the cards so every level is solvable with no turning (`Tools/levels2.py`):
  - L15 copy `#|#`
  - L18 bomb `#|#|#`
  - L19 copy ×2 (map tweaked: the corner `16` is on the map, the gaps need `1a` / `15`)
  - L20 bomb `#|#|#`
  - L21 `16` / `19`
  - L22 `15|15`, `1a 1a`, `15|15`
  - L25 `16`
  - L28 and L29 rotate `#|#`
- **Verified:** `Tools/checkr.py` (Python, no turning, 150 s per level) solves 11–16, 18, 20–24, 26, 27, 29 and 30. 17, 19, 25 and 28 time out there, so their intended moves were replayed both in Python and in C# (`Board.UseCard`). All 20 also load in Play mode with no errors.
- **AutoSolver:** new `SolveExact` (iterative deepening over cells within two steps of the broken routes, 300 k nodes), used by AUTO SOLVE when the beam search fails. The beam misses levels where the right first move looks bad (bomb, then copy into the hole). Don't run it for many levels in one Editor call: it blocked the Editor for over a minute.
- A level's note toast is cleared when the next level is set up (`GameUI.HideToast`).

### Copy tool UX like the original (2026-12-09, checked against the video at 3:47–3:55, level 12)
- Choosing what to copy: only the copy icon in a white outline floats over the tiles, with no dark plate (`ShowCardPreview(..., outline: true)`).
- Once picked, the copy appears straight away, floating above its source (`aimAt = pickA`, shown neutral, not red), then follows the finger with its guide lines and green or red glow. Letting go on a good spot drops it in from where it floated.
- General: dragging across the island and letting go on a valid spot now uses the card (the original's click). Tap the same spot twice still works.
- Checked in Play mode on L12: outline → copy floating over the source → moved to the gap (green) → drops in → road complete.

## Copy UX + block appear effect (like the original)
- Copy, step 1: a see-through cyan plate with the copy icon (no more white outline). Non-bomb plates use the tool colour at alpha 0.72; the bomb plate stays dark purple (`darkPlate = col.g < 0.35`).
- Copy pick: `ConfirmAim` keeps the plate (`KeepPreviewForSlam`) and runs `CopyPicked` → `view.SlamKept(cells)` (plate drops onto the source tiles, cyan burst), then the copy appears floating over its source and follows the finger.
- Appear effect `BoardViewCards.Materialize`: 12 white flat shards fly in and snap into the piece (0.14 s), a white shell over the piece fades out while it scales 0.88 → 1. Played whenever a floating piece appears (`pvHadPiece` tracks it).
- Tapping a card shows its piece/plate floating over the map at once: `SetAim(DefaultAimCell())` (nearest valid cell to the middle; else the middle). Re-tapping the card with no aim does the same.
- Copy "follows sometimes" fix: drags keep moving the piece when the touch began just off the island (`downCell` null but `aimAt` set), and a drag released on a valid cell uses the card even if it started off the island.
- Tested in Play mode: L12 (copy: plate → slam → flash → floating copy → moved to the gap) and L1 (card tap → shards + flash → floating road block).

## Appear effect redone as a noise dissolve (checked frame by frame against the video at 1:01.69–1:01.89)
- The original: glowing white patches appear on the piece and join into a white block, then the white breaks up in patches and shows the real colours (~0.2–0.3 s). No flying shards.
- New shader `Assets/RoadPuzzle/Resources/RoadPuzzleDissolve.shader` (`RoadPuzzle/Dissolve`): unlit white with light shading, cut out by 3D value noise (world position minus `_Origin`, so it doesn't swim while the piece glides), white edge at the dissolve front, polygon offset so it draws over the piece's own meshes.
- `BoardViewCards.Materialize`: a dissolve shell on each of the piece's meshes. Build 0.2 s (piece hidden, `_Cut` 1 → 0 as 1-k², scale 0.94 → 1), then reveal 0.32 s (piece shown, `_Cut` 0.12 → 1.02 as k^0.8).
- Play mode check uses `Time.captureFramerate = 30` and one screenshot per frame (the Editor runs at ~7 fps, so real-time captures skip most of it).

## No automatic card switching
- After a card is used: if it still has uses, it stays picked and its next piece/plate appears floating at once (`SetAim(DefaultAimCell())`, same as tapping it). If it is used up, nothing is picked (`activeCard = -1`) — the game no longer jumps to another card on its own.
- Level start and undo/redo of a used-up card also leave nothing picked until a card is tapped.
- Checked in Play mode: L2 (1-use card → nothing picked after use), L3 with a 2-use Insert card (next block appears at once after the drop).

## Dropped blocks keep their road; card tiles come bare (no trees)
- Bug: a detached/falling block was built with a flat top (`RoadDipAt` returns 0 for detached cells), so the sunken dirt road sat under the grass until the block merged back. Now `BuildTerrain(..., softDip:)` takes an override; `Detach`, the aim block (BoardViewAim) and `PieceGhost` give the block its own road dip (`OwnDip(p, cell)` / per-tile `RoadDip`). PieceGhost used to look up the island's cell at the piece's relative coordinates (random result).
- `Cell.BareBit` (bit 30 of `decorSeed`) / `Cell.Bare`: tiles made by Insert / Copy (`Board.NewSeed`) are bare: no trees, undergrowth or road-side plants (grass blades stay). The floating Insert/Copy ghost and the Insert card thumbnail are drawn bare too. Pushed/swapped tiles keep their own decor.
- Checked in Play mode on L1 at 30 fps: the road stays on the block through the whole fall and landing.

## Level 20 (Camp Road): bomb is 2 tiles
- Bomb card changed from `#|#|#` to `#|#` (user's call). Still solvable in 3 moves: bomb the two rocks on the last column (rows 4–5), then the two straight roads.
- Level config lives in `Tools/levels2.py` (source; `python Tools/levels2.py check 20` verifies, `python Tools/levels2.py ClassicLevels.cs` regenerates) → `Assets/RoadPuzzle/Scripts/ClassicLevels.cs` (generated, both edited here).

## Levels live in a ScriptableObject + Level Editor window
- **Config:** `Assets/RoadPuzzle/Resources/Levels/LevelSet.asset` (`LevelSet` SO, Scripts/LevelSet.cs): `playableCount` (0 = all) + `levels` (`LevelData`: title, theme, difficulty, timeLimit, vehicle, note, newTools, tools (ToolCount), rows). Seeded from the 50 classic levels, playableCount 30 (checked: the 30 offered levels are identical to the old ones).
- `LevelLibrary.Levels` loads Resources/Levels/LevelSet; without it (or empty) it falls back to ClassicLevels.cs + DemoLevelCount. `LevelLibrary.Reload()` drops the cache (called by the editor / LevelSet.OnValidate). `ClassicDefs` exposes the built-in list.
- **Tool:** menu Road Puzzle ▸ Level Editor (Ctrl+Shift+L), Editor/LevelEditorWindow.cs:
  - list: drag to reorder, ▲/▼, Add / Duplicate / Delete, Find by title, orange line = playable count, ✓/✗ after a check.
  - level: title, theme popup (MapTheme assets), difficulty, time, vehicle, note, "Introduces" tool toggles, cards (tool, uses, pattern with presets / Insert piece with presets, live preview).
  - map painter (top = north): modes Select (cell inspector: ground, ramp, road N/E/S/W, flags Start/Goal/Rock/House/Locked/…, raw token), Paint (brush token + quick brushes, right click = eyedropper), Road (drag to join cells, right/shift-drag to cut), Height (left +1 / right −1); add/remove rows and columns on each side; raw rows text; errors (no start/goal, bad rows/cards).
  - Check solvable / Check all: AutoSolver beams 60/250/800 then SolveExact (20 s cap) on a background thread. All 30 offered levels pass except L14 (the C# solver gives up; Python cardsim solves it — known solver limit).
  - ▶ Play: saves, enters Play mode straight on that level (`SessionState RoadPuzzle.TestLevel`, read in RoadGameManager.Start, ignores the unlock).
  - Export / Import JSON (JsonUtility; enums as numbers), Reset from classic.
- Tools/levels2.py + ClassicLevels.cs are now only the fallback / original source.

## Undo / Redo buttons hidden (logic kept)
- `GameUI.ShowUndoRedo = false`: Btn_Undo / Btn_Redo and the left separator are built but inactive, and the card row starts at the left edge (`BarLeft` = 0 when hidden, `BarLeftFull` = 236 otherwise). `RoadGameManager.Undo/Redo` are untouched. Set it to true to bring them back.

## Rotate animation matches the rule (L28)
- Bug: `TurnArea` always turned the whole area around its middle, so a 2-tile (`#|#`) rotate swung the pair around the gap between them and then snapped back, though `Board.RotateArea` turns each tile on its own spot for patterns that don't map onto themselves.
- Now `TurnArea(cells, targets)`: when every target equals its source (line / 2-tile patterns), each tile gets its own pivot and lifts/turns/drops in place; squares (2×2, 3×3) still turn as one block. Checked in Play mode on L28 at 30 fps.

## Level Editor: pattern direction
- Pattern presets now have labels with their direction (menu groups Line / Gap / Diagonal / Block / Other): e.g. "Line/2 — E-W" = `2` (`##`), "Line/2 — N-S" = `#|#`. North is the top of the editor grid (up-left on screen in the game).
- ⟳ turns a card a quarter turn clockwise (seen from above): patterns (`2` ↔ `#|#`, `d` ↔ `.#|#.`…) and Insert pieces (cells and their roads / ramps: `1a` → `15`, `1a 1c` → `15|19`, `1N` → `1E`).
- ✎ opens a 5×5 grid to draw a pattern by clicking cells (north up); it is saved as rows code, plain lines get their short names.

## Rocks are scenery, not a bomb marker
- Rock (`O`) and locked (`L`) tiles now look like any other ground (trees, undergrowth); they still can't be built on, and the bomb still clears them. Grey boulders are scattered as scenery on ~12% of plain tiles at least 2 cells from a road (own RNG from decorSeed, so tree layouts don't change). Card-made (bare) tiles never get any.
- L5 note changed (LevelSet asset) to "Something is in the way: bomb it, then lay road in the holes." The Level Editor still draws `O` as a grey dot so the designer sees it.

## Softer placing / level-complete sounds
- New synthesized clips (Tools/gen_soft_sounds.py, numpy: soft mallet/marimba tones, low-passed at 5 kHz, small room): `Audio/sfx_place_soft_00/01.wav` (two rising notes + a soft wooden knock), `sfx_done_soft_00/01.wav` (gentle two-note plink), `win_soft_00.wav` (C-E-G-C arpeggio + chord, 2 s), `all_complete_soft_00.wav` (3 s).
- SoundSet_Kenney: Copy (also used by Insert drops, stars, the car's final leap) → place_soft (vol 0.5); ToolDone → done_soft (vol 0.3, replaces the bright Kenney confirmation chimes); Win → win_soft (0.55); AllComplete → all_complete_soft (0.58). Old clips stay in Audio/ (unused) to switch back.

## Level transitions rebuilt: 8 new styles (old 12 removed)
- `TransitionStyle` (BoardViewTransition.cs, rewritten): CubeDisassembly, RollAway, Folding, Vortex, SpinningTiles, Flipping, Floating, Reassembly. Each one takes the old island out and brings the new one in (arriving = the same motion played back into place, except CubeDisassembly which arrives as Reassembly).
  - CubeDisassembly: cubes break off (outer first), fly outward in a low arc tumbling, shrink away.
  - RollAway (row slabs): a roll front runs from the near edge; rolled rows sit on a tightening spiral; past the far edge the finished roll keeps rolling and shrinks. New island unrolls (reverse).
  - Folding (row slabs): rows fold over towards the middle row like paper, outermost first, each fold carrying the rows already on it (composed hinge rotations), then the stack collapses into the middle. New island unfolds.
  - Vortex: tiles spiral into the centre (radius shrinks, angle grows), turning and shrinking; new tiles spiral out (inner first).
  - SpinningTiles: every tile spins about its own slightly tilted vertical axis (random direction, 1.5–2.5 turns), staggered diagonally, rising and shrinking.
  - Flipping: tiles tumble over an edge forward or sideways (random per tile) and roll off the board.
  - Floating: tiles drift up and apart with per-tile sine sway, small rotations, varied speeds.
  - Reassembly: tiles fly off on quadratic Bezier curves; new tiles fly in on curves and settle with a damped spring (bounce + squash).
- Shared machinery kept: per-cell blocks / row slabs, resting cells drawn by the island mesh (rebuilt ≤ every 0.09 s), MaxStep clamp, shadow fade. Removed: sub-cell blocks, shared sweep / ripple / scroll fronts (RoadGameManager no longer calls SetSweep / SetRipple).
- RoadGameManager: `StyleOrder` = the 8 styles in order (level i uses style i % 8); overlap old→new 0.38 s (Floating 0.5, Vortex 0.45, RollAway / Folding 0.95), colour/camera blend 1.5 s (2.0 for the row styles).
- Checked all 8 in Play mode (30 fps captures, levels 17–24).

## Roll Away is one continuous bent sheet (BoardViewCarpet.cs)
- No more rigid row slabs. `SplitCarpet`: the island ground is built as one mesh and sliced into 0.125-wide strips across the roll (`SliceZ` clips every triangle at constant-z planes, keeping normals / uv / colours); every flat object on a cell (roads, trails, rails, grass blades — all its meshes < 0.3 tall and ≥ 0.45 wide) is sliced the same way. Each frame `Bend` maps every vertex onto an Archimedean spiral (inner radius 0.42, one turn = sheet thickness + 0.06, deeper vertices further out) and rotates its normal, so the rolled part is a single curved surface with no gaps.
- Trees, rocks, houses, flags, vehicles ride rigidly at their foot point (rotated with the sheet) and shrink away once they are 1.5–2.4 rad round the roll (inside it).
- Timing (1.35 s): the roll front crosses the island in 80 %, then the finished roll keeps rolling 3.5 units and shrinks to nothing. Arriving = the same played backwards (unrolls). Terrain renderer off while rolling; everything restored in `RestoreCarpet` (called from Join).
- Fix during testing: once the front passes the far edge every vertex counts as rolled (the far edge's lip vertices used to stay behind and stretch a huge triangle across the screen).

## No sound while moving a tool
- `SetAim` no longer plays the UIButton tick each time the floating piece / plate moves to another cell (RoadGameManagerCards.cs). Picking a card, using it, invalid moves etc. still have their sounds.
