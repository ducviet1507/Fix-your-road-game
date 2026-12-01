using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Model references used to draw the board. Road models are expected in Kenney City Kit orientation:
    /// straight = E-W, bend = N+E, end = open W, T = N+E+W, ramp rises toward W.</summary>
    [CreateAssetMenu(menuName = "Road Puzzle/Tile Set")]
    public class TileSet : ScriptableObject
    {
        [Header("Ground (bottom pivot, ~1.08 wide)")]
        public GameObject groundLow;   // 0.5 tall
        public GameObject groundHigh;  // 1.0 tall

        [Header("Roads (1x1, bottom pivot)")]
        public GameObject roadStraight;
        public GameObject roadBend;
        public GameObject roadEnd;
        public GameObject roadT;
        public GameObject roadCross;
        public GameObject roadRamp;
    [Tooltip("Optional material for the asphalt road pieces (the Kenney colormap without the painted centre line).")]
    public Material roadMaterial;

        [Header("Decor")]
        public GameObject[] trees;
        public GameObject[] smallDecor;

        [Header("Dirt trail pieces (Kenney Nature Kit ground_path*)")]
        public GameObject pathStraight, pathBend, pathEnd, pathT, pathCross;
        public float pathYaw = 0f;
        public GameObject[] waterDecor;
        public GameObject[] lockedDecor;   // shown on locked tiles (boulders)
        public GameObject goalFlag;
    [Tooltip("Animal standing in the road (blocker tiles) on maps without their own animal.")]
    public GameObject blockerAnimal;
        public GameObject startSign;

        [Header("Themes (matched by LevelDef.theme)")]
        public MapTheme[] themes;

        [Header("Car")]
        public GameObject[] cars;
        public float carScale = 0.24f;
        public float carYawOffset = 0f;
        public GameObject[] debris;

        [Header("Materials")]
        public Material water;
        public Material terrain;   // RoadPuzzle/VertexColorLit (continuous ground mesh)
        public Color background = new Color(0.62f, 0.84f, 0.95f);
    }
}
