using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Look of one world: ground/side colours, surface pattern, water, background gradient, light,
    /// tree/leaf colours and decor sets. Kenney leaf/grass materials are recoloured per theme.
    /// </summary>
    [CreateAssetMenu(menuName = "Road Puzzle/Map Theme")]
    public class MapTheme : ScriptableObject
    {
        public string displayName = "Meadow";

        [Header("Ground")]
        public Color groundA = new Color32(128, 198, 98, 255);
        public Color groundB = new Color32(119, 189, 92, 255);
        public Color groundEdge = new Color32(148, 212, 112, 255);
        public Color groundLip = new Color32(88, 152, 76, 255);
        public Color sideTop = new Color32(214, 148, 96, 255);
        public Color sideBottom = new Color32(150, 96, 66, 255);
        [Tooltip("Tileable pattern drawn on the ground tops (alpha = strength).")]
        public Texture2D groundPattern;
        public Color patternColor = new Color(1f, 1f, 1f, 0.35f);
        public float patternScale = 0.5f;

        [Header("Grass blades")]
        public Color bladeColor = new Color32(98, 170, 78, 255);
        public Color bladeTip = new Color32(170, 226, 120, 255);
        [Range(0, 40)] public int bladesPerCell = 14;

        [Header("Water")]
        public Color waterColor = new Color32(140, 205, 240, 255);
        public Color waterLines = new Color(1f, 1f, 1f, 0.8f);
        public Texture2D waterPattern;

        [Header("Background + light")]
        public Color backgroundTop = new Color32(120, 200, 245, 255);
        public Color backgroundBottom = new Color32(200, 235, 255, 255);
        public Color sunColor = new Color(1f, 0.96f, 0.88f);
        public float sunIntensity = 1.1f;
        public Color ambientSky = new Color(0.75f, 0.85f, 0.95f);
        public Color ambientGround = new Color(0.5f, 0.5f, 0.45f);

        [Header("Decor")]
        public Color leafColor = new Color32(110, 200, 140, 255);
        public Color leafColor2 = new Color32(90, 170, 120, 255);
        public GameObject[] trees;
        public GameObject[] smallDecor;

        [Header("Trail levels (dirt path + an animal instead of road + car)")]
        public GameObject animal;
        public Color dirtColor = new Color(0.66f, 0.47f, 0.3f);
        public Color dirtDarkColor = new Color(0.52f, 0.36f, 0.22f);
        [Tooltip("Car levels on this map drive on a wide dirt road instead of asphalt (levels without ramps).")]
        public bool dirtRoads;
        [Range(0f, 1f)] public float treeDensity = 0.55f;
    }
}
