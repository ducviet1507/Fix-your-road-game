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
    }

    /// <summary>
    /// Level list. Cell token = height(0-3) + road + flags.
    ///   height 0 = water tile
    ///   road: '-' none | hex mask (N=1 E=2 S=4 W=8, e.g. 'a' = E-W, '5' = N-S, '3' = N+E bend) | ramp N/E/S/W (uphill side)
    ///   flags: A = start, B = goal, L = locked (boulder)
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
                    var list = new System.Collections.Generic.List<LevelDef>(Handmade);
                    if (Generated != null) list.AddRange(Generated);
                    all = list.ToArray();
                }
                return all;
            }
        }

        // Every level now comes from the generator (Editor/LevelGenerator.cs → GeneratedLevels.cs), laid out after the
        // original: square-ish islands, one long winding road, rivers / lakes / bays / plateaus and a few breaks.
        // Hand-made levels can still be listed here; they are played before the generated ones.
        static readonly LevelDef[] Handmade = { };
    }
}
