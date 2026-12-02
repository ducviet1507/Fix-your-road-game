namespace RoadPuzzle
{
    // The first 20 levels, laid out after the original game's opening run: small islands first, one new tool or idea
    // per level, villages and towns as scenery (H = house, H1 = town block, H2 = barn), hills with ramps, and the other
    // vehicles — boats on canals and trains on railways — mixed in between the cars.
    public static partial class LevelLibrary
    {
        static readonly LevelDef[] Classic =
        {
            // 1
            new LevelDef
            {
                title = "First Turn", theme = "Meadow", difficulty = Difficulty.Easy, timeLimit = 60, vehicle = "sedan",
                newTools = new[] { ToolType.Rotate },
                tools = new[] { T(ToolType.Rotate, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 0-",
                    "12A 1a 1a 1c 1-",
                    "1- 1- 1- 15 1-",
                    "1- 1- 1- 1a 1-",
                    "0- 1- 1- 11B 0-",
                },
            },
            // 2
            new LevelDef
            {
                title = "Two Bends", theme = "Desert", difficulty = Difficulty.Easy, timeLimit = 75, vehicle = "taxi",
                tools = new[] { T(ToolType.Rotate, 2) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1-",
                    "12A 1a 1c 1- 1- 1-",
                    "1- 1- 15 1- 1- 0-",
                    "1- 1- 19 1a 16 1-",
                    "0- 1- 1- 1- 11B 1-",
                },
            },
            // 3
            new LevelDef
            {
                title = "Mind The Gap", theme = "Winter", difficulty = Difficulty.Easy, timeLimit = 75, vehicle = "van",
                newTools = new[] { ToolType.Push },
                tools = new[] { T(ToolType.Push, 1) },
                rows = new[]
                {
                    "1-H 1- 1- 1- 1-H",
                    "12A 1a 1a 0- 18B",
                    "1- 1- 1- 1- 1-",
                    "1- 1a 1- 1- 1-",
                    "0- 1- 1- 1-H2 0-",
                },
            },
            // 4
            new LevelDef
            {
                title = "Swap Shop", theme = "Autumn", difficulty = Difficulty.Easy, timeLimit = 90, vehicle = "van",
                newTools = new[] { ToolType.Swap },
                tools = new[] { T(ToolType.Swap, 2) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 0-",
                    "1- 1- 1- 1- 15 1-",
                    "12A 1a 1c 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1-",
                    "1- 1- 13 1c 1a 18B",
                    "1a 1- 1- 1- 1- 0-",
                },
            },
            // 5
            new LevelDef
            {
                title = "Copy That", theme = "Meadow", difficulty = Difficulty.Easy, timeLimit = 90, vehicle = "police",
                newTools = new[] { ToolType.Copy },
                tools = new[] { T(ToolType.Copy, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1-",
                    "14A 1- 1- 1- 1-H",
                    "13 1a 1- 1a 1c",
                    "1- 1- 1- 1- 15",
                    "1- 1-H 1- 1- 15",
                    "0- 1- 1- 1- 11B",
                },
            },
            // 6
            new LevelDef
            {
                title = "River Boat", theme = "Meadow", difficulty = Difficulty.Easy, timeLimit = 90, vehicle = "boat",
                note = "Boats sail the canals: connect the water channel from dock to dock.",
                tools = new[] { T(ToolType.Rotate, 2) },
                rows = new[]
                {
                    "0- 0- 1- 1- 1- 1-",
                    "12A 1a 1a 1c 1- 1-H",
                    "1- 1- 1- 15 1- 1-",
                    "1- 1- 1- 1a 1- 1-",
                    "1- 1-H2 1- 13 15 18B",
                    "1- 1- 0- 0- 1- 1-",
                },
            },
            // 7
            new LevelDef
            {
                title = "Up The Hill", theme = "Desert", difficulty = Difficulty.Easy, timeLimit = 90, vehicle = "sedan",
                newTools = new[] { ToolType.Raise },
                tools = new[] { T(ToolType.Raise, 1) },
                rows = new[]
                {
                    "1- 1- 2- 2- 2- 2-",
                    "12A 1a 1E 2a 1a 28B",
                    "1- 1- 2- 2- 2- 2-",
                    "1- 1- 1- 1- 2- 2-",
                    "0- 1- 1- 1- 1- 1-",
                },
            },
            // 8
            new LevelDef
            {
                title = "Snow Village", theme = "Winter", difficulty = Difficulty.Normal, timeLimit = 100, vehicle = "ambulance",
                newTools = new[] { ToolType.Destroy },
                tools = new[] { T(ToolType.Destroy, 1), T(ToolType.Push, 1) },
                rows = new[]
                {
                    "1- 1-H 1- 1- 1-H 1-",
                    "1- 1- 1- 1- 1- 1-",
                    "12A 1a 1a 1- 1a 18B",
                    "1- 1- 1- 1- 1- 1-",
                    "1-H 1a 1- 1-H 1- 1-H",
                    "1- 1- 1- 1- 1- 1-",
                },
            },
            // 9
            new LevelDef
            {
                title = "Steam Line", theme = "Autumn", difficulty = Difficulty.Normal, timeLimit = 110, vehicle = "train",
                note = "All aboard! Trains run on rails: lay the track from station to station.",
                tools = new[] { T(ToolType.Rotate, 2), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1-",
                    "14A 1- 1- 1- 1- 1a 1-",
                    "15 1- 16 1- 1c 1- 1-",
                    "13 15 19 1- 1a 1- 1-",
                    "1- 1- 1- 1- 13 1a 18B",
                    "1-H2 1-H2 1- 1- 1- 1- 0-",
                },
            },
            // 10
            new LevelDef
            {
                title = "Desert River", theme = "Desert", difficulty = Difficulty.Normal, timeLimit = 110, vehicle = "ambulance",
                tools = new[] { T(ToolType.Push, 1), T(ToolType.Rotate, 1) },
                rows = new[]
                {
                    "1- 1- 0- 0- 1- 1- 1-",
                    "12A 1a 0- 1a 1c 1- 1-",
                    "1- 1- 0- 1- 15 1- 1-",
                    "1- 1- 0- 1- 1a 1- 1-",
                    "1- 1- 0- 1- 13 1a 18B",
                    "1- 1a 0- 0- 1- 1- 1-",
                },
            },
            // 11
            new LevelDef
            {
                title = "Town Square", theme = "Meadow", difficulty = Difficulty.Normal, timeLimit = 120, vehicle = "taxi",
                tools = new[] { T(ToolType.Copy, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1-H 1-H 1- 1- 1- 1-H 1-H",
                    "1-H 1- 16 1- 1c 1- 1-H",
                    "1- 1- 15 1-H 1- 1- 1-",
                    "12A 1a 19 1-H 13 1a 18B",
                    "1- 1- 1- 1-H1 1- 1- 1-",
                    "1-H 15 1- 1- 1a 1- 1-H",
                    "1-H 1-H 1- 0- 0- 1-H 1-H",
                },
            },
            // 12
            new LevelDef
            {
                title = "Switchback", theme = "Autumn", difficulty = Difficulty.Normal, timeLimit = 120, vehicle = "van",
                newTools = new[] { ToolType.Lower },
                tools = new[] { T(ToolType.Lower, 1), T(ToolType.Rotate, 1) },
                rows = new[]
                {
                    "3- 3- 3- 3- 2- 1- 1-",
                    "3- 32A 35 2W 3a 1W 18B",
                    "3- 3- 3- 2- 2- 1- 1-",
                    "2- 2- 2- 2- 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1- 0-",
                    "0- 1- 1-H 1- 1- 0- 0-",
                },
            },
            // 13
            new LevelDef
            {
                title = "Frozen Canal", theme = "Winter", difficulty = Difficulty.Normal, timeLimit = 120, vehicle = "boat",
                tools = new[] { T(ToolType.Push, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "0- 0- 1- 1- 1- 1- 1-",
                    "0- 12A 1a 1c 1- 1-H 1-",
                    "1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 1- 13 0- 1a 18B",
                    "1- 1a 1- 1- 1- 1- 1-",
                    "0- 1- 1-H 1- 1- 15 0-",
                },
            },
            // 14
            new LevelDef
            {
                title = "Autumn Loop", theme = "Autumn", difficulty = Difficulty.Normal, timeLimit = 140, vehicle = "sedan",
                tools = new[] { T(ToolType.Rotate, 2), T(ToolType.Push, 1), T(ToolType.Copy, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1a",
                    "1- 1- 1- 1- 1- 1- 1-",
                    "1- 1- 13 1a 0- 1c 1-",
                    "1- 1- 15 1- 1- 1- 1-",
                    "1- 1- 1a 1- 1- 15 1-",
                    "12A 1a 19 1- 1- 11B 1-",
                    "0- 1- 1- 1- 1- 1- 0-",
                },
            },
            // 15
            new LevelDef
            {
                title = "Freight Yard", theme = "Desert", difficulty = Difficulty.Hard, timeLimit = 150, vehicle = "train",
                tools = new[] { T(ToolType.Rotate, 2), T(ToolType.Copy, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 1- 1- 1-",
                    "12A 1a 15 1c 1- 1- 1-",
                    "1- 1- 1- 1- 1- 1- 0-",
                    "1- 1- 1- 13 1- 16 0-",
                    "1a 1- 1- 1- 1- 15 1-",
                    "1-H 1-H1 1- 1- 1- 11B 1-",
                },
            },
            // 16
            new LevelDef
            {
                title = "Lake Crossing", theme = "Meadow", difficulty = Difficulty.Hard, timeLimit = 140, vehicle = "police",
                tools = new[] { T(ToolType.Lower, 1), T(ToolType.Push, 1) },
                rows = new[]
                {
                    "1- 1- 0- 0- 1- 1-",
                    "1- 1- 0- 0- 1- 1-H",
                    "12A 1a 2a 0- 1c 1-",
                    "1- 1- 0- 0- 15 1-",
                    "1-H 1- 1- 0- 11B 1-",
                    "1a 1-H2 1- 1- 1- 1-",
                },
            },
            // 17
            new LevelDef
            {
                title = "Uptown", theme = "Meadow", difficulty = Difficulty.Hard, timeLimit = 160, vehicle = "taxi",
                tools = new[] { T(ToolType.Raise, 1), T(ToolType.Rotate, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 2-H1 2-H1 2-H1 2-",
                    "1- 1- 1- 2- 2- 2a 2-H1",
                    "12A 1a 1E 1a 2c 2- 2-H1",
                    "1- 1- 1- 2-H1 2a 2- 2-",
                    "1- 1- 1- 2- 23 2- 28B",
                    "0- 1- 1- 2-H1 2- 2-H1 2-",
                    "0- 0- 1- 1- 1- 1- 1-",
                },
            },
            // 18
            new LevelDef
            {
                title = "Oasis Ferry", theme = "Desert", difficulty = Difficulty.Hard, timeLimit = 160, vehicle = "boat",
                tools = new[] { T(ToolType.Rotate, 3), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "0- 0- 1- 1- 1- 1- 1-",
                    "12A 1a 16 1- 1- 1- 1-",
                    "1- 1- 15 1- 1- 1- 0-",
                    "1- 1- 19 1a 1- 1c 0-",
                    "1- 1- 1- 1- 1- 15 1-",
                    "1a 1- 1- 1- 1- 19 18B",
                    "0- 0- 1- 1- 1- 1- 1-",
                },
            },
            // 19
            new LevelDef
            {
                title = "Crossroads", theme = "Meadow", difficulty = Difficulty.Hard, timeLimit = 170,
                note = "Two cars this time: each one needs its own way to its own flag.",
                tools = new[] { T(ToolType.Rotate, 2), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 14A1 1- 1- 1-",
                    "1- 1-H 1- 15 1- 1-H 1-",
                    "1- 1- 1- 15 1- 1- 1-",
                    "12A 15 1a 1fX 1a 1- 18B",
                    "1- 1- 1- 15 1- 1- 1-",
                    "0- 1-H 1- 1a 1- 1-H 1-",
                    "0- 0- 1- 11B1 1- 1- 1a",
                },
            },
            // 20
            new LevelDef
            {
                title = "Alpine Express", theme = "Winter", difficulty = Difficulty.Expert, timeLimit = 200, vehicle = "train",
                tools = new[] { T(ToolType.Rotate, 2), T(ToolType.Push, 1), T(ToolType.Copy, 1), T(ToolType.Swap, 1) },
                rows = new[]
                {
                    "1- 1- 1- 1- 2- 2- 2- 1a",
                    "12A 1a 15 1c 2- 2- 2- 1-",
                    "1- 1- 1- 15 1- 1- 1- 1-",
                    "1-H 1- 1- 13 1a 0- 16 1-",
                    "1-H 1- 1- 1- 1- 1- 15 1-",
                    "1- 1- 1- 1- 16 1- 19 1-",
                    "0- 1a 1- 1- 1- 1- 1- 0-",
                    "0- 0- 1- 1- 11B 1- 1- 0-",
                },
            },
        };
    }
}
