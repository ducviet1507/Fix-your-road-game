namespace RoadPuzzle
{
    [System.Serializable]
    public struct ToolCount
    {
        public ToolType tool;
        public int count;
        public string shape;   // footprint pattern (Shapes.Parse): "1", "2", "d", "sq", "x", "3x3", "4" or rows like "#.|##"
        public string piece;   // Insert cards: the road piece, rows north→south split by '|', cells by spaces ("1a 1c")
        public ToolCount(ToolType tool, int count, string shape = "1", string piece = null) { this.tool = tool; this.count = count; this.shape = shape; this.piece = piece; }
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
        public string vehicle;           // null = default; a car model (taxi, sedan, police, van, ambulance), "boat" (canal), "train" (railway) or "animal" (dirt trail + the world's animal)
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
        static ToolCount T(ToolType t, int n, string shape = "1") => new ToolCount(t, n, shape);
        /// <summary>An Insert card: a road piece (e.g. "1a", "1a 1c", "1a|15").</summary>
        static ToolCount Road(string piece, int n = 1) => new ToolCount(ToolType.Insert, n, null, piece);

        static LevelDef[] all;

        /// <summary>How many of the built-in classic levels the game offers when there is no LevelSet asset.</summary>
        public const int DemoLevelCount = 30;

        /// <summary>The built-in levels (ClassicLevels.cs), e.g. to seed a LevelSet asset.</summary>
        public static LevelDef[] ClassicDefs => Classic;

        /// <summary>True when the levels come from the LevelSet asset (Resources/Levels/LevelSet).</summary>
        public static bool FromAsset { get; private set; }

        /// <summary>Forget the cached table (the LevelSet asset changed).</summary>
        public static void Reload() => all = null;

        /// <summary>All levels the game offers: the LevelSet asset if there is one, else the classic list.</summary>
        public static LevelDef[] Levels
        {
            get
            {
                if (all == null)
                {
                    var list = new System.Collections.Generic.List<LevelDef>();
                    var set = UnityEngine.Resources.Load<LevelSet>(LevelSet.ResourcePath);
                    FromAsset = set && set.levels.Count > 0;
                    if (FromAsset)
                    {
                        for (int i = 0; i < set.PlayableCount; i++) list.Add(set.levels[i].ToDef());
                    }
                    else
                    {
                        foreach (var d in Classic) list.Add(d);
                        if (list.Count > DemoLevelCount) list.RemoveRange(DemoLevelCount, list.Count - DemoLevelCount);
                    }
                    // a tool is introduced (popup) only the first time it appears
                    var seen = new System.Collections.Generic.HashSet<ToolType>();
                    var outList = new System.Collections.Generic.List<LevelDef>();
                    foreach (var src in list)
                    {
                        var d = src;
                        if (d.newTools != null)
                        {
                            var keep = new System.Collections.Generic.List<ToolType>();
                            foreach (var t in d.newTools) if (seen.Add(t)) keep.Add(t);
                            d.newTools = keep.Count > 0 ? keep.ToArray() : null;
                        }
                        outList.Add(d);
                    }
                    all = outList.ToArray();
                }
                return all;
            }
        }

    }
}
