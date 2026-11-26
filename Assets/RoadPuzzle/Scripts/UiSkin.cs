using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Font, icons and colours for the runtime-built UI.</summary>
    [CreateAssetMenu(menuName = "Road Puzzle/UI Skin")]
    public class UiSkin : ScriptableObject
    {
        public Font font;

        [Header("Top bar")]
        public Sprite iconLevels;
        public Sprite iconUndo;
        public Sprite iconRestart;
        public Sprite iconSoundOn;
        public Sprite iconSoundOff;
        public Sprite iconSettings;

        [Header("Tools")]
        public Sprite iconPush;
        public Sprite iconRotate;   // drawn mirrored (clockwise)
        public Sprite iconSwap;
        public Sprite iconCopy;
        public Sprite iconDestroy;
        public Sprite iconRaise;
        public Sprite iconLower;

        [Header("Misc")]
        public Sprite iconArrow;    // points up; rotated for push arrows
        public Sprite iconCheck;
        public Sprite iconClose;
        public Sprite iconStar;
        public Sprite iconLocked;
        public Sprite iconNext;

        [Header("Colours")]
        public Color ink = new Color32(44, 52, 74, 255);
        public Color paper = new Color32(255, 255, 255, 255);
        public Color paperShade = new Color32(196, 208, 226, 255);
        public Color primary = new Color32(84, 160, 255, 255);
        public Color success = new Color32(76, 196, 104, 255);
        public Color highlight = new Color32(255, 214, 64, 255);
    }
}
