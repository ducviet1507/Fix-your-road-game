namespace RoadPuzzle
{
    [System.Serializable]
    public struct ToolCount
    {
        public ToolType tool;
        public int count;
        public ToolCount(ToolType tool, int count) { this.tool = tool; this.count = count; }
    }

    public enum Difficulty { Easy, Normal, Hard, Expert, Master }

    public static class DifficultyInfo
    {
        public static string Name(Difficulty d) => d.ToString().ToUpper();

        public static UnityEngine.Color Color(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Easy: return new UnityEngine.Color32(76, 196, 104, 255);
                case Difficulty.Normal: return new UnityEngine.Color32(84, 160, 255, 255);
                case Difficulty.Hard: return new UnityEngine.Color32(255, 159, 67, 255);
                case Difficulty.Expert: return new UnityEngine.Color32(238, 82, 83, 255);
                default: return new UnityEngine.Color32(165, 94, 234, 255);
            }
        }

        /// <summary>Default countdown (seconds) when a level does not set its own.</summary>
        public static int DefaultTime(Difficulty d)
        {
            switch (d)
            {
                case Difficulty.Easy: return 90;
                case Difficulty.Normal: return 120;
                case Difficulty.Hard: return 150;
                case Difficulty.Expert: return 180;
                default: return 240;
            }
        }
    }

    public class LevelDef
    {
        public string title;
        public Difficulty difficulty = Difficulty.Normal;
        public int timeLimit;            // seconds; 0 = default for the difficulty
        public int TimeLimit => timeLimit > 0 ? timeLimit : DifficultyInfo.DefaultTime(difficulty);
        public string theme = "Meadow"; // MapTheme.displayName
        public string[] rows;            // see Board.Parse for the cell format
        public ToolCount[] tools;        // one-use tool cards available in this level
        public ToolType[] newTools;      // tools introduced (popup) in this level
        public string note;              // short line shown when the level starts (introduces a map mechanic)
        public string vehicle;           // null = default; a car model (taxi, sedan, police, van, ambulance), "boat" (canal) or "train" (railway)
    }

    /// <summary>
    /// Level list. Cell token = height(0-3) + road + flags.
    ///   height 0 = water tile
    ///   road: '-' none | hex mask (N=1 E=2 S=4 W=8, e.g. 'a' = E-W, '5' = N-S, '3' = N+E bend) | ramp N/E/S/W (uphill side)
    ///   flags: A = start, B = goal (a digit after them picks the vehicle: A1 / B1 = second vehicle), L = locked (boulder),
    ///          X = crossing (4-way tile where two roads cross: traffic goes straight over it)
    /// Rows go from the top (north) of the map to the bottom.
    /// </summary>
    public static partial class LevelLibrary
    {
        static ToolCount T(ToolType t, int n) => new ToolCount(t, n);

        static LevelDef[] all;

        /// <summary>All levels: the hand-made ones followed by the generated ones (GeneratedLevels.cs).</summary>
        public static LevelDef[] Levels
        {
            get
            {
                if (all == null)
                {
                    // the 20 classic levels first, then the mechanics showcase, then the generated run
                    var list = new System.Collections.Generic.List<LevelDef>(Classic);
                    list.AddRange(Handmade);
                    if (Generated != null) list.AddRange(Generated);
                    // a tool is introduced (popup) only the first time it appears
                    var seen = new System.Collections.Generic.HashSet<ToolType>();
                    foreach (var d in list)
                    {
                        if (d.newTools == null) continue;
                        var keep = new System.Collections.Generic.List<ToolType>();
                        foreach (var t in d.newTools) if (seen.Add(t)) keep.Add(t);
                        d.newTools = keep.Count > 0 ? keep.ToArray() : null;
                    }
                    all = list.ToArray();
                }
                return all;
            }
        }

        // Every level now comes from the generator (Editor/LevelGenerator.cs → GeneratedLevels.cs), laid out after the
        // original: square-ish islands, one long winding road, rivers / lakes / bays / plateaus and a few breaks.
        // Hand-made levels can still be listed here; they are played before the generated ones.
        // Hard multi-vehicle levels with crossings (A1/B1 = second vehicle's start / goal, X = crossing: straight over,
        // no turning). Listed first for testing.
        static readonly LevelDef[] Handmade =
        {
            // ---- mechanics showcase ----
            new LevelDef
            {
                title = "Colour Gates", theme = "Meadow", difficulty = Difficulty.Hard, timeLimit = 200,
                note = "Coloured gates: only the car of the same colour may drive through.",
                tools = new[] { T(ToolType.Swap, 1), T(ToolType.Rotate, 2), T(ToolType.Lower, 1) },
                rows = new[]
                {
                    "1- 1- 1- 14A1 1- 1- 0-",
                    "1- 1- 1- 1a 1- 13 0-",
                    "1- 1a 1- 15 1- 1- 1-",
                    "1- 1- 1- 1aG0 1- 1- 1-",
                    "1- 1- 1- 15 1- 1- 1-",
                    "12A 15 1a 1fX 1a 15G1 18B",
                    "1- 1- 1- 25 1- 1- 1-",
                    "0- 0- 1- 11B1 1- 1- 1-",
                },
            },
            new LevelDef
            {
                title = "One Way", theme = "Desert", difficulty = Difficulty.Hard, timeLimit = 200,
                note = "Arrow tiles are one-way: cars may only drive along the arrow. Rotate turns the arrow.",
                tools = new[] { T(ToolType.Rotate, 4), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 0-",
                    "12A 1a 1a>W 1c 1- 1- 0-",
                    "1- 1- 1- 15>S 1- 1- 1-",
                    "1- 1- 1- 13 1a 1- 1-",
                    "1- 1- 1- 15>N 1- 15>N 1-",
                    "1- 16 1a>W 1a 1a 19 1-",
                    "1- 15 1- 1- 1- 1- 1-",
                    "0- 11B 1- 1- 1- 1- 1c",
                },
            },
            new LevelDef
            {
                title = "Seesaw Bridge", theme = "Meadow", difficulty = Difficulty.Hard, timeLimit = 200,
                note = "Seesaw tiles: raising one lowers its partner. The bridge carries one road over the other.",
                tools = new[] { T(ToolType.Raise, 1), T(ToolType.Lower, 1), T(ToolType.Rotate, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "0- 1- 1- 24A 1- 1- 1-",
                    "1- 1- 2- 25 2- 1- 1-",
                    "1- 1-Q2 1- 15Q1 1- 3-Q1 1-",
                    "1- 1- 1- 25 1- 1- 1-",
                    "12A1 2aQ2 1a 1fP2 1a 1- 18B1",
                    "1- 1- 1- 25 1- 1- 1-",
                    "1- 1- 1- 1N 1- 1- 0-",
                    "1- 1- 1- 11B 1- 1a 0-",
                },
            },
            new LevelDef
            {
                title = "Tunnel Run", theme = "Winter", difficulty = Difficulty.Hard, timeLimit = 200,
                note = "Tunnels link two far tiles. Ice tiles keep sliding over water when pushed.",
                tools = new[] { T(ToolType.Push, 1), T(ToolType.Rotate, 2) },
                rows = new[]
                {
                    "14A 1- 1- 1- 1- 1- 1-",
                    "1a 1- 1- 1- 1- 0- 1-",
                    "13 15 18LT1 1- 1- 1aI 1-",
                    "1- 1- 1- 1- 1- 0- 1-",
                    "1- 1- 1- 1- 1- 0- 1-",
                    "1- 1- 1- 1- 12LT1 0- 1cL",
                    "1- 16 1- 1- 1- 1- 15L",
                    "1- 1- 0- 0- 1- 1- 11B",
                },
            },
            new LevelDef
            {
                title = "Deer Crossing", theme = "Meadow", difficulty = Difficulty.Hard, timeLimit = 200,
                note = "A deer is standing in the road: drive around it. Stars are a bonus for the route that passes them.",
                tools = new[] { T(ToolType.Rotate, 3) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 13 1aS 1c 1- 1-",
                    "1- 1- 1a 1- 1a 1- 1-",
                    "12A 1a 1b 1aZ 1b 1aS 18B",
                    "1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1- 0-",
                    "0- 1- 1- 1- 1- 1- 0-",
                },
            },
            new LevelDef
            {
                title = "Rush Hour", theme = "Meadow", difficulty = Difficulty.Master, timeLimit = 270,
                tools = new[] { T(ToolType.Rotate, 3), T(ToolType.Swap, 2), T(ToolType.Lower, 1) },
                rows = new[]
                {
                    "1- 1- 14A1 1- 14A2 1- 1-",
                    "12A 1a 1fX 1fX 1a 2a 18B",
                    "1- 1- 1a 1- 15 1- 1-",
                    "13 15 1fX 1a 1c 2- 2-",
                    "15 1- 15 1- 1- 1- 2-",
                    "11B2 1- 19 1a 1a 18B1 15",
                    "1- 13 1- 1- 1- 1- 0-",
                    "1- 1-L 1- 1- 1- 0- 0-",
                },
            },
            new LevelDef
            {
                title = "Dust Junction", theme = "Desert", difficulty = Difficulty.Expert, timeLimit = 230,
                tools = new[] { T(ToolType.Swap, 2), T(ToolType.Rotate, 1), T(ToolType.Copy, 1) },
                rows = new[]
                {
                    "1- 1- 14A1 1- 1- 1- 1-",
                    "12A 1a 1fX 15 1c 0- 0-",
                    "13 1- 15 1- 15 0- 1-",
                    "1- 1- 1a 1- 15 1- 1-",
                    "0- 1- 13 1a 2- 1- 18B1",
                    "0- 1- 1- 1- 15 1- 1-",
                    "1- 12B 1a 1a 1c 1- 1a",
                    "1-L 1- 1- 1- 1- 2- 1fX",
                },
            },
            new LevelDef
            {
                title = "Frozen Grid", theme = "Winter", difficulty = Difficulty.Expert, timeLimit = 250,
                tools = new[] { T(ToolType.Rotate, 2), T(ToolType.Swap, 1), T(ToolType.Lower, 1), T(ToolType.Copy, 1) },
                rows = new[]
                {
                    "2- 2- 1- 14A1 1- 2- 2-",
                    "1- 1- 1- 1- 1- 16 18B",
                    "12A 1a 1a 15 1a 1c 1-",
                    "1- 1- 1- 15 1- 1- 0-",
                    "1- 15 1- 1fX 1- 19 0-",
                    "12A2 15 1a 1fX 2a 1c 1-",
                    "1- 1- 1- 15 1- 13 18B2",
                    "0- 0- 1- 11B1 1- 1- 1-L",
                },
            },
            new LevelDef
            {
                title = "Autumn Rush", theme = "Autumn", difficulty = Difficulty.Master, timeLimit = 270,
                tools = new[] { T(ToolType.Swap, 2), T(ToolType.Rotate, 3), T(ToolType.Copy, 1) },
                rows = new[]
                {
                    "14A 1- 1- 14A1 0- 2- 2-",
                    "15 1- 1- 15 1- 1- 2-",
                    "13 1a 15 15 1a 1a 1c",
                    "1- 1- 1- 1fX 1- 1- 1a",
                    "1- 13 1a 1fX 1- 1a 1c",
                    "1- 11B 1- 15 1- 1- 1-",
                    "1a 12B1 15 19 1- 16 0-",
                    "1-L 1- 1- 1- 1- 0- 0-",
                },
            },
            new LevelDef
            {
                title = "Cross Traffic", theme = "Meadow", difficulty = Difficulty.Expert, timeLimit = 230,
                tools = new[] { T(ToolType.Rotate, 2), T(ToolType.Swap, 1), T(ToolType.Lower, 1) },
                rows = new[]
                {
                    "1- 14A1 1- 1- 1-L 1- 1-",
                    "15 13 15 1c 1- 16 18B",
                    "1- 1- 1- 15 1- 15 1-",
                    "12A 1a 1a 1- 1a 1c 1-",
                    "1- 1- 1- 15 1- 1- 2-",
                    "1- 1- 1- 23 1a 1c 2-",
                    "0- 1- 1c 1- 1fX 15 2-",
                    "0- 0- 1- 1- 1- 11B1 1-",
                },
            },
        };
    }
}
