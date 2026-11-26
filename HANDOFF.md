# Handoff – continue development on a new device

_Last updated: 2026-11-26_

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
5. Optional (to keep working with Claude in the Unity editor): the `com.coplaydev.unity-mcp` package is already in `Packages/manifest.json`. Open *Window > MCP for Unity* and connect your Claude client.

## Current state (commit 1470e3a + this handoff)
- **Platform:** Android, portrait only. UI is built in code at 1080x1920 reference (`GameUI.cs`).
- **Tools:** Push, Rotate, Swap, Copy, Destroy, Raise, Lower. Lift-and-place steps with in-world markers.
- **Levels:** 55 total.
  - 1–15 are handmade (`LevelLibrary.cs`).
  - 16–55 are generated (`GeneratedLevels.cs`) by `Editor/LevelGenerator.cs` (menu *RoadPuzzle > Generate Levels*, seed 20261126).
  - `Editor/LevelSolver.cs` is a brute-force checker.
- **Difficulty:** Easy / Normal / Hard / Expert / Master, shown as a colored badge.
- **Timer:** per-level countdown via `LevelDef.TimeLimit`.
  - Pauses while panels are open. Undo gives no time back; Restart resets the clock.
  - At 0 a TIME'S UP panel appears with Retry.
- **Loading screen:** shown on launch (~1.8 s), with title, bouncing tool tiles, a progress bar and tips.
- **Audio/haptics:** `SoundSet_Kenney.asset`, a procedural toy engine (`EngineSynth.cs`) and Android vibration (`Haptics.cs`). Settings has Sound, Vibration and Reset Progress.
- **Progress:** stored in PlayerPrefs (`RP_*` keys). `RoadGameManager.startLevel` should stay `-1` for normal play.

## Key files
| File | Purpose |
|---|---|
| `Scripts/RoadGameManager.cs` | Game flow, input, tools, undo, timer, win sequence, camera fit |
| `Scripts/GameUI.cs` | All UI (top bar, toolbar, panels, level select, loading) |
| `Scripts/Board.cs` | Board model and tool rules |
| `Scripts/BoardView*.cs`, `TerrainBuilder.cs` | Rendering and animations |
| `Scripts/LevelLibrary.cs`, `GeneratedLevels.cs` | Level data. Token: `<height><road>[A/B/L]`; rows north to south |
| `Editor/LevelGenerator.cs`, `Editor/LevelSolver.cs` | Level tools |

## Known notes / ideas for next steps
- Generated levels are verified solvable. On large maps they may have a shorter solution than intended, so play-test and hand-tune them if needed.
- Possible next features:
  - Star rating by time left
  - Background music
  - Hint button
  - App icon and splash
  - Android build and signing
  - Ads / IAP
- Unity MCP screenshots of Screen Space Overlay UI can look washed out (an alpha artifact), but the game itself renders fine.
