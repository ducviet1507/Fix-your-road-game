using UnityEngine;

namespace RoadPuzzle
{
    public enum Sfx
    {
        UIButton, ToolSelect, TileSelect, Invalid,
        Rotate, Push, Swap, Copy, Destroy, Raise, Lower,
        Undo, Restart, LevelStart, PopupOpen, OutOfTools,
        CarLaunch, CarExplode, Win, AllComplete,
        ToolLand, ToolDone,
        Transition, TransitionLand
    }

    /// <summary>Maps game events to audio clips. A random clip is picked per play, with slight pitch variation.</summary>
    [CreateAssetMenu(menuName = "Road Puzzle/Sound Set")]
    public class SoundSet : ScriptableObject
    {
        [System.Serializable]
        public class Entry
        {
            public Sfx id;
            public AudioClip[] clips;
            [Range(0f, 1f)] public float volume = 0.8f;
            [Range(0f, 0.3f)] public float pitchJitter = 0.05f;
        }

        public Entry[] entries;

        [Header("Car engine loop (while driving)")]
        public AudioClip engineLoop;
        [Range(0f, 1f)] public float engineVolume = 0.3f;
        public float enginePitch = 1.2f;

        [Header("Background music (loops, under everything)")]
        public AudioClip music;
        [Tooltip("Played one after another (random start), with a short pause between tracks. Overrides 'music' when set.")]
        public AudioClip[] musicTracks;
        [Range(0f, 1f)] public float musicVolume = 0.28f;

        public Entry Get(Sfx id)
        {
            if (entries == null) return null;
            foreach (var e in entries) if (e.id == id) return e;
            return null;
        }
    }
}
