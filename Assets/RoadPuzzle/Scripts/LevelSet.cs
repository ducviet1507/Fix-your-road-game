using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>One level as stored in a <see cref="LevelSet"/> asset (or its JSON export). Same data as LevelDef.</summary>
    [System.Serializable]
    public class LevelData
    {
        public string title = "New Level";
        [Tooltip("MapTheme.displayName: Meadow, Autumn, Blossom, Crimson, Desert, Night, Tropical, Winter")]
        public string theme = "Meadow";
        public Difficulty difficulty = Difficulty.Normal;
        [Tooltip("Seconds; 0 = the default for the difficulty.")]
        public int timeLimit;
        [Tooltip("Empty = default car; sedan, taxi, police, van, ambulance, boat (canal), train (railway), animal (dirt trail).")]
        public string vehicle = "";
        [Tooltip("Short line shown when the level starts.")]
        [TextArea] public string note = "";
        [Tooltip("Tools introduced with a popup in this level (only the first time a tool appears).")]
        public List<ToolType> newTools = new List<ToolType>();
        public List<ToolCount> tools = new List<ToolCount>();
        [Tooltip("Map rows, north (top) first. Cell tokens separated by spaces, see Board.Parse.")]
        public List<string> rows = new List<string>();

        public LevelDef ToDef()
        {
            return new LevelDef
            {
                title = title,
                theme = string.IsNullOrEmpty(theme) ? "Meadow" : theme,
                difficulty = difficulty,
                timeLimit = timeLimit,
                vehicle = string.IsNullOrEmpty(vehicle) ? null : vehicle,
                note = string.IsNullOrEmpty(note) ? null : note,
                newTools = newTools != null && newTools.Count > 0 ? newTools.ToArray() : null,
                tools = tools != null ? tools.ToArray() : new ToolCount[0],
                rows = rows != null ? rows.ToArray() : new string[0],
            };
        }

        public static LevelData FromDef(LevelDef d)
        {
            return new LevelData
            {
                title = d.title,
                theme = d.theme,
                difficulty = d.difficulty,
                timeLimit = d.timeLimit,
                vehicle = d.vehicle ?? "",
                note = d.note ?? "",
                newTools = d.newTools != null ? new List<ToolType>(d.newTools) : new List<ToolType>(),
                tools = d.tools != null ? new List<ToolCount>(d.tools) : new List<ToolCount>(),
                rows = d.rows != null ? new List<string>(d.rows) : new List<string>(),
            };
        }

        public LevelData Clone() => JsonUtility.FromJson<LevelData>(JsonUtility.ToJson(this));
    }

    /// <summary>
    /// The game's level list, edited by hand in the Level Editor window (Road Puzzle ▸ Level Editor) or the Inspector.
    /// The game loads Resources/Levels/LevelSet; without it, it falls back to the built-in ClassicLevels.cs.
    /// </summary>
    [CreateAssetMenu(menuName = "Road Puzzle/Level Set")]
    public class LevelSet : ScriptableObject
    {
        public const string ResourcePath = "Levels/LevelSet";

        [Tooltip("How many of the levels the game offers (0 = all of them).")]
        public int playableCount;
        public List<LevelData> levels = new List<LevelData>();

        public int PlayableCount => playableCount > 0 ? Mathf.Min(playableCount, levels.Count) : levels.Count;

        void OnValidate() => LevelLibrary.Reload();
    }
}
