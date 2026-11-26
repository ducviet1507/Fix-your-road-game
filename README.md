# Fix Your Road

A casual mobile road-fixing puzzle game (portrait, Android) inspired by *Please Fix The Road*, made in Unity 6.

Each level gives a few one-use tools. Lift tiles and rebuild the road so the car can drive from the start to the flag.

## Tools
| Tool | What it does |
|---|---|
| Push | Slide a tile (and the line in front of it) one step; tiles fill the first water gap |
| Rotate | Turn a tile 90° clockwise |
| Swap | Swap two tiles |
| Copy | Paste a copy of one tile onto another |
| Destroy | Blow a tile up, leaving water |
| Raise / Lower | Change a tile's height (ramps join levels) |

## Content
- 55 levels in 4 worlds (Meadow, Winter, Desert, Autumn): 15 handmade + 40 generated
- 5 difficulty tiers (Easy to Master) with a per-level countdown timer
- Loading screen, scrollable level select
- Lift-and-place controls with target markers, undo, restart, level select
- Procedural island terrain, themed grass/snow/sand/leaf patterns, water tiles
- Sound effects, procedural engine sound, haptics, settings

## Open the project
1. Open the folder with Unity **6000.4** or newer.
2. Open `Assets/Scenes/Puzzle Scene.unity` and press Play (set the Game view to a portrait size, e.g. 1080×2400).

Levels are defined as text in `Assets/RoadPuzzle/Scripts/LevelLibrary.cs` (handmade) and `GeneratedLevels.cs` (generated via *RoadPuzzle > Generate Levels*); themes live in `Assets/RoadPuzzle/Themes/`.

See [HANDOFF.md](HANDOFF.md) for the current state and how to continue work on another machine.

## Credits
- 3D models, icons and sound effects: [Kenney](https://kenney.nl) (CC0)
- Font: Lilita One by Juan Montoreano (SIL Open Font License)
