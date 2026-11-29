# Handoff – continue development on a new device

_Last updated: 2026-11-27_ (dev machine: `D:\Games\Fix-your-road-game`, opened directly in Unity)

## Set up a new machine
1. Install **Unity 6000.4.0f1** (or newer 6000.4.x) with **Android Build Support**.
2. Install Git (with Git Credential Manager), then:
   ```
   git clone https://github.com/ducviet1507/Fix-your-road-game.git
   cd Fix-your-road-game
   git config user.name ducviet1507
   git config user.email buiducviet03756@gmail.com
   ```
3. Open the folder in Unity Hub. The first import takes a while (Library is not committed).
4. Open `Assets/Scenes/Puzzle Scene.unity`. Set the Game view to portrait **1080x2400**, then press Play.
5. Optional (to keep working with Claude in the Unity editor):
   - The `com.coplaydev.unity-mcp` package is already in `Packages/manifest.json`.
   - Install `uv` (e.g. `winget install astral-sh.uv`).
   - Register the server in Claude Code as a **stdio** server for this project:
     ```
     claude mcp add -s local -t stdio unityMCP -- <path-to>/uvx.exe --from mcpforunityserver==10.1.0 mcp-for-unity --transport stdio
     ```
   - Keep the Unity Editor open. The server finds the Editor's bridge port by itself via `~/.unity-mcp/` (it was 64000 on the last machine).
6. On first open after a pull, Unity re-resolves packages and regenerates `Packages/packages-lock.json`; this takes a minute.
7. GitHub sign-in: the first `git push` on a new machine opens a Git Credential Manager window (it can hide behind Unity). Sign in as **ducviet1507**.

## Current state

### Project cleanup (2026-11-27)
- **Built-in render pipeline only.** HDRP, URP and Shader Graph were removed, together with the pipeline default assets they generated. Don't re-add them; the game's shaders are built-in RP.
- **Legacy Input Manager only** (`activeInputHandler: 0`). The game uses `UnityEngine.Input` and a `StandaloneInputModule`. The Input System package was removed. The console notice "Input Manager is marked for deprecation" is expected.
- **Other removed packages:** Visual Scripting, Timeline, AI Assistant/Inference, Multiplayer Center, Collab, VS Code.
- **Remaining packages:** Unity MCP, UGUI, Rider/Visual Studio, Test Framework and the built-in modules.
- **Kenney assets:** only the 81 models used by `TileSet_Kenney.asset`, the themes and the scene are kept, plus each kit's `Textures/colormap.png` and `License.txt`. Kenney went from 26 MB to 3.5 MB.
  - To add a model, copy it from the original Kenney pack together with its `.meta`.
  - To find unused assets again, compare `AssetDatabase.GetDependencies` of `Assets/RoadPuzzle` + `Assets/Scenes` against `Assets/Kenney`.
- **Ignored:** `Assets/Screenshots/` (MCP test captures).
- **Platform:** Android, portrait only. UI is built in code at 1080x1920 reference (`GameUI.cs`).
- **Tools:** Push, Rotate, Swap, Copy, Destroy, Raise, Lower.
- **Levels:** 55, all generated into `GeneratedLevels.cs` by `Editor/LevelGenerator.cs` (menu *RoadPuzzle > Generate Levels*, seed 20261129). `LevelLibrary.Handmade` is empty; hand-made levels listed there would be played first.
  - **Layout after the original:**
    - Square-ish islands: 5×5 for the tutorials, 6×6 to 7×8 later.
    - One long winding road from coast to coast. Bends are kept a cell apart, so it always reads as one road.
    - Rivers the road fords, ponds, bays bitten out of corners, and plateaus reached by a ramp.
  - **Plan:** set per level in `PlanFor`.
    - Worlds of 5 levels cycle Meadow → Winter → Desert → Autumn.
    - Levels 1–7 introduce Rotate, Push, Swap, Copy, Destroy, then Raise/Lower.
    - Breaks grow from 2 to 6.
  - **Verification:** each level breaks a solved road with inverse tool moves, and the forward fix is replayed on the parsed board.
    - Levels with 2–3 cards are also rejected if `LevelSolver.MinMoves` finds a shorter fix within 0.5 s.
    - One known spare-card level remains: #14 *Camel Crossing* is solvable with 2 of its 3 cards.
  - `Editor/LevelSolver.cs` is a brute-force checker (`Solve(levelIndex, …)`, `MinMoves(board, …)`).
- **Difficulty / timer / loading:** colored difficulty badge, per-level countdown (`LevelDef.TimeLimit`), loading splash on launch.
- **Audio/haptics:** `SoundSet_Kenney.asset`, procedural engine (`EngineSynth.cs`), Android vibration (`Haptics.cs`).
- **Progress:** PlayerPrefs (`RP_*` keys). `RoadGameManager.startLevel` should stay `-1` for normal play.

### UI/UX (reworked after studying the original "Please, Fix The Road")
- **Bottom bar:** Undo (left) · tool buttons · Restart (right).
  - Each tool shows a chunky round **count badge**. The selected tool's badge uses the tool colour; it turns grey "0" when used up.
- **Top bar:** Levels · level title · Settings, with ⟲ ⟳ map-rotate buttons beside the difficulty/timer row.
- **Step hint** above the bar: tool chip + instruction + step pips (for 2-step tools). A ✕ button puts a lifted tile back.
- **Selecting a tile** (Push/Swap/Copy):
  - The tile lifts high (`BoardView.LiftHeight` = 2.1) with a ground shadow.
  - Tool-coloured **dashed lines** drop straight down from its 4 corners, ending in small diamonds. No colour frames.
- **Targets (step 2):** tool-coloured marker tiles with the tool icon, gently bobbing. They become lighter and smaller when there are more than 6.
- **Touch-down preview:** a tool tile on a valid cell, a red frame on an invalid one.
- **Overlay shader** `Resources/RoadPuzzleOverlay.shader`: markers stay faintly visible through trees. Dashed lines do not show through the lifted tile.
- **Background:** spotlight in `Shaders/Backdrop.shader`, so the map is bright and the screen edges are darker.

### Map view and visuals
- **Map rotation (yaw only, pitch fixed):**
  - Drag horizontally, twist with two fingers, or tap the ⟲ ⟳ buttons.
  - On release it snaps to the nearest diagonal (45° + k·90°). It resets on level load and restart.
  - Marker icons stay upright; push arrows keep their world direction.
- **Forest border:** one ring of non-playable cells around the board (`BoardView.borderH` / `borderViews`), with dense trees and boulders.
  - Some corners are dropped for a rounder island.
  - The border is fixed per level via `SetLevelSeed`, so it stays the same after undo/restart.
- **Roads come first:** trees are placed by distance to the nearest road (`RoadDistance`, Chebyshev).
  - 1 cell from a road: no trees.
  - 2 cells: at most one small tree.
  - 3 or more: full clusters.
  - Rocks appear only on the border, because on playable cells a rock means "locked".

### Level transitions (`BoardViewTransition.cs`)
- **4 styles from the original**, cycling by level index (`RoadGameManager.StyleFor`):
  - **Rows:** strips slide along their length.
  - **Vortex:** tiles whirl out and shrink.
  - **Wave:** a diagonal sink, then the new tiles rise like piano keys.
  - **Rain:** tiles tumble down; new tiles drop from the sky with a dust ring.
- **Overlapped morph** (`RoadGameManager.TransitionTo`):
  - The old `BoardView` is cut into pieces and a new `BoardView` is built in the first frame.
  - The new island starts arriving 0.35 s after the old one starts leaving (0.3 s for Rows). Its sweep follows right behind the leaving one instead of piling on top of it.
  - Camera pose, sky gradient, sun and ambient light blend over 1.2 s. The old view is then destroyed.
  - The whole change settles in about 1.3 s.
- **Smoothing pass (2026-11-27):**
  - Every per-cell style sweeps in a readable order. Wave and Rain go diagonally; Vortex goes from the centre outwards. There is only a little random jitter.
  - Pieces that haven't started arriving are hidden, so nothing hovers in the sky on the first frame. Pieces that have finished leaving are hidden too.
  - Leaving tiles shrink to 0; arriving Rain tiles fall straight down, growing in, with no tumble.
  - Rain height is 4.5 and Wave depth 3.5. Vortex spins less.
  - Each step is clamped to 1/30 s (`MaxStep`, and in `Blend`), so a hitch frame never makes pieces jump.
  - To check visually, render `Camera.main` into a RenderTexture every ~0.12 s during `GoToLevel` and tile the frames into a contact sheet.
- Used for Next (after a win), level select, and the first island after the loading splash. Restart/Retry reload instantly.

### FX
- Dust ring when a tile lands (drop, swap, copy).
- Sparkle trail behind the launched car.
- Explosion with a bright flash, a shockwave ring and sparks.

## Key files
| File | Purpose |
|---|---|
| `Scripts/RoadGameManager.cs` | Game flow, input (tap / swipe-push / spin / twist), tools, undo, timer, win sequence, transitions, camera fit + view rotation |
| `Scripts/GameUI.cs` | All UI (top bar, tool bar with badges, step hint, panels, level select, loading) |
| `Scripts/Board.cs` | Board model and tool rules |
| `Scripts/BoardView.cs` | Island mesh, cell decor, forest border, road-aware tree placement, FX rings/poofs |
| `Scripts/BoardViewLift.cs` | Lift/drop, dashed guides, markers, hover preview, tool animations |
| `Scripts/BoardViewTransition.cs` | Split/join into pieces and the 4 transition styles |
| `Scripts/TerrainBuilder.cs` | Builds the flat-shaded island mesh from a height grid |
| `Scripts/LevelLibrary.cs`, `GeneratedLevels.cs` | Level data. Token: `<height><road>[A/B/L]`; rows north to south |
| `Resources/RoadPuzzleOverlay.shader`, `Shaders/Backdrop.shader` | Overlay markers; sky gradient with spotlight |
| `Editor/LevelGenerator.cs`, `Editor/LevelSolver.cs` | Level tools |

## Known notes / ideas for next steps
- **Build risk:** `Backdrop`, `Water` and `VertexColorLit` shaders are loaded with `Shader.Find` but are not in `Resources` or *Always Included Shaders*. Fix this before the Android build (the overlay shader is already in `Resources`).
- **Untested on a real phone:** touch rotation, the two-finger twist and transition smoothness have only been checked in the Editor.
- **Win sequence:** the car still launches straight up from the goal tile. In the original it drives off the edge of the map first, then flies away.
- **Push off the edge:** the tile slides into the forest border and sinks, and can clip through border trees.
- **Generated levels** are verified solvable. On large maps they may have a shorter solution than intended, so play-test and hand-tune them if needed.
- **Possible next features:**
  - Star rating by time left
  - Background music
  - Hint button
  - App icon and splash
  - Android build and signing
  - Ads / IAP
- Unity MCP screenshots of the Screen Space Overlay UI can look washed out or come back black; `ScreenCapture.CaptureScreenshot` into `Temp/` is more reliable.
