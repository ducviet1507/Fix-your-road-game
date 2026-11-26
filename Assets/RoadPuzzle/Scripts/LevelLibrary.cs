namespace RoadPuzzle
{
    [System.Serializable]
    public struct ToolCount
    {
        public ToolType tool;
        public int count;
        public ToolCount(ToolType tool, int count) { this.tool = tool; this.count = count; }
    }

    public class LevelDef
    {
        public string title;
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
    public static class LevelLibrary
    {
        static ToolCount T(ToolType t, int n) => new ToolCount(t, n);

        public static readonly LevelDef[] Levels =
        {
            // ---------------------------------------------------------------- World 1: Meadow
            new LevelDef
            {
                title = "Turn It", theme = "Meadow",
                newTools = new[] { ToolType.Rotate },
                tools = new[] { T(ToolType.Rotate, 2) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1-",
                    "12A 15 1a 15 18B",
                    "1- 1- 1- 1- 1-",
                },
            },
            new LevelDef
            {
                title = "Push It", theme = "Meadow",
                newTools = new[] { ToolType.Push },
                tools = new[] { T(ToolType.Push, 1), T(ToolType.Rotate, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1-",
                    "12A 1a 0- 1a 18B",
                    "1- 1- 15 1- 1-",
                    "1- 1- 1- 1- 1-",
                },
            },
            new LevelDef
            {
                title = "Swap Meet", theme = "Meadow",
                newTools = new[] { ToolType.Swap },
                tools = new[] { T(ToolType.Swap, 2) },
                rows = new[]
                {
                    "1- 1a 1- 1- 1-",
                    "12A 1- 1a 15 18B",
                    "1- 1- 1- 1a 1-",
                },
            },
            new LevelDef
            {
                title = "Copy & Boom", theme = "Meadow",
                newTools = new[] { ToolType.Copy, ToolType.Destroy },
                tools = new[] { T(ToolType.Destroy, 1), T(ToolType.Push, 1), T(ToolType.Copy, 1) },
                rows = new[]
                {
                    "1- 1- 1-L 1- 1- 1-",
                    "12A 1a 1- 1- 1a 18B",
                    "1- 1- 1a 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1-",
                },
            },
            new LevelDef
            {
                title = "Up We Go", theme = "Meadow",
                newTools = new[] { ToolType.Raise, ToolType.Lower },
                tools = new[] { T(ToolType.Rotate, 1), T(ToolType.Raise, 1), T(ToolType.Lower, 1) },
                rows = new[]
                {
                    "1- 1- 1- 2- 2- 2-",
                    "12A 1a 1N 1a 3a 28B",
                    "1- 1- 1- 2- 2- 2-",
                },
            },

            // ---------------------------------------------------------------- World 2: Winter
            new LevelDef
            {
                title = "First Snow", theme = "Winter",
                tools = new[] { T(ToolType.Rotate, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 16 1a 1- 1c 1-",
                    "1- 1- 1a 0- 0- 15 1-",
                    "12A 1a 19 0- 0- 13 18B",
                    "1- 1- 1- 1- 1a 1- 1-",
                },
            },
            new LevelDef
            {
                title = "Frozen Lake", theme = "Winter",
                tools = new[] { T(ToolType.Push, 2), T(ToolType.Rotate, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 0- 0- 0- 0- 1- 1-",
                    "12A 1a 1a 0- 0- 1a 1a 18B",
                    "1- 1- 1- 1a 15 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1- 1- 1-",
                },
            },
            new LevelDef
            {
                title = "Snow Ramp", theme = "Winter",
                tools = new[] { T(ToolType.Raise, 1), T(ToolType.Lower, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 2- 2- 2- 2a 2-",
                    "1- 1- 1- 2- 2- 2- 2- 2-",
                    "1- 1- 0- 2- 2- 26 2- 28B",
                    "1- 1- 0- 2- 2- 35 2- 2-",
                    "12A 1a 1a 1E 1a 29 2- 2-",
                    "1- 1- 1- 1- 1- 2- 2- 2-",
                },
            },
            new LevelDef
            {
                title = "Copy the Cold", theme = "Winter",
                tools = new[] { T(ToolType.Copy, 2), T(ToolType.Rotate, 2) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 1- 1a 1a 1c 1- 1-",
                    "1- 0- 15 0- 0- 15 0- 1-",
                    "12A 1a 1- 0- 0- 13 1a 18B",
                    "1- 1- 1- 1- 1- 1- 1- 1-",
                },
            },
            new LevelDef
            {
                title = "Blizzard", theme = "Winter",
                tools = new[] { T(ToolType.Push, 1), T(ToolType.Rotate, 1), T(ToolType.Raise, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 0- 2- 2- 25",
                    "12A 1a 1a 1c 1- 0- 2- 2- 2-",
                    "1- 1- 15 0- 1- 1- 2- 26 28B",
                    "1- 1- 1- 15 1- 0- 2- 2- 2-",
                    "1- 1- 1- 19 1a 1E 1a 29 2-",
                    "1- 1- 1- 1- 1- 0- 2- 2- 2-",
                },
            },

            // ---------------------------------------------------------------- World 3: Desert
            new LevelDef
            {
                title = "Dune Road", theme = "Desert",
                tools = new[] { T(ToolType.Destroy, 1), T(ToolType.Push, 1), T(ToolType.Rotate, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 1- 1-L 1- 1- 1- 1-",
                    "12A 1a 1a 1- 1a 1c 1- 1-",
                    "1- 1- 1- 15 1- 15 1- 1-",
                    "1- 0- 0- 1- 1- 13 1a 18B",
                    "1- 0- 0- 1- 1- 1- 1- 1-",
                },
            },
            new LevelDef
            {
                title = "Mirage", theme = "Desert",
                tools = new[] { T(ToolType.Copy, 1), T(ToolType.Swap, 1), T(ToolType.Lower, 1), T(ToolType.Rotate, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 2- 2- 2- 2- 2-",
                    "1- 1- 1- 1- 2- 2- 26 2a 28B",
                    "1- 0- 0- 1- 2- 2- 2- 2- 2-",
                    "12A 1a 1- 1a 1N 3a 29 2- 2-",
                    "1- 0- 0- 1- 1- 2- 2- 2- 2-",
                    "1- 1- 1- 1- 1- 2- 2- 2- 25",
                },
            },
            new LevelDef
            {
                title = "Oasis Run", theme = "Desert",
                tools = new[] { T(ToolType.Push, 2), T(ToolType.Copy, 1), T(ToolType.Lower, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1- 1- 1-",
                    "12A 1a 1c 1- 1- 1- 1- 1- 1-",
                    "1- 1- 15 1- 1- 1- 26 1- 18B",
                    "1- 15 0- 1- 0- 0- 15 1- 1-",
                    "1- 1- 13 1a 0- 1a 19 1- 1-",
                    "1- 1- 1- 0- 1a 1- 1- 1- 1-",
                    "1- 1- 1- 0- 1- 1- 1- 1- 1-",
                },
            },

            // ---------------------------------------------------------------- World 4: Autumn
            new LevelDef
            {
                title = "Falling Leaves", theme = "Autumn",
                tools = new[] { T(ToolType.Swap, 2), T(ToolType.Destroy, 1), T(ToolType.Push, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 1- 16 1a 1- 1c 1- 1-",
                    "1- 15 1- 15 0- 1-L 1- 15 1-",
                    "1- 0- 0- 1a 0- 1- 13 1a 18B",
                    "12A 1a 1a 19 1- 1- 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1a 1- 1- 1-",
                },
            },
            new LevelDef
            {
                title = "Grand Tour", theme = "Autumn",
                tools = new[] { T(ToolType.Push, 1), T(ToolType.Rotate, 2), T(ToolType.Swap, 1), T(ToolType.Copy, 1), T(ToolType.Raise, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 2- 2- 2- 2-",
                    "12A 1a 1a 1c 1- 1- 2- 2- 2- 25",
                    "1- 0- 0- 0- 15 1- 2- 2- 2- 2-",
                    "1- 1- 1- 19 1a 1- 1N 1a 2c 2-",
                    "1- 1- 0- 0- 1- 1- 2- 2- 2- 2-",
                    "1- 1- 0- 0- 1- 1- 2- 2- 23 28B",
                    "1- 1- 1- 1- 1- 1a 2- 2- 2- 2-",
                },
            },
        };
    }
}
