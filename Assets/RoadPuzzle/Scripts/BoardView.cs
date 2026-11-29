using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    public class CellRef : MonoBehaviour { public Vector2Int pos; }

    /// <summary>Gentle flutter for the finish flag's pennant (swings around the pole, waves a little).</summary>
    public class FlagWave : MonoBehaviour
    {
        float phase;
        void Awake() { phase = Random.value * 10f; }
        void Update()
        {
            float t = Time.time * 2.2f + phase;
            transform.localRotation = Quaternion.Euler(0f, Mathf.Sin(t) * 14f, Mathf.Sin(t * 1.7f) * 4f);
        }
    }

    /// <summary>
    /// Draws a Board: one terrain mesh (ground + water tiles) plus per-cell objects for roads, trees and grass blades.
    /// During tile animations the moving cells are "detached": cut out of the terrain and given their own
    /// temporary ground block, then merged back when the animation ends.
    /// </summary>
    public partial class BoardView : MonoBehaviour
    {
        public const float HeightUnit = TerrainBuilder.HeightUnit;

        TileSet set;
        MapTheme theme;
        Board board;          // live game state
        Board shown;          // what the terrain currently displays
        GameObject[,] views;
        MeshFilter terrainFilter;
        Mesh terrainMesh;
        readonly HashSet<Vector2Int> detached = new HashSet<Vector2Int>();
        readonly GameObject[] highlights = new GameObject[2];
        Material highlightMat0, highlightMat1, terrainMat, waterMat;
        readonly Dictionary<Material, Material> recolor = new Dictionary<Material, Material>();
        readonly Dictionary<int, Mesh> bladeCache = new Dictionary<int, Mesh>();

        static readonly int[] BaseMasks = { 0xA, 0x3, 0x8, 0xB, 0xF }; // straight, bend, end, T, cross

        public void Init(TileSet tileSet)
        {
            set = tileSet;
            highlightMat0 = MakeFlatMat(new Color(1f, 0.85f, 0.1f, 1f));
            highlightMat1 = MakeFlatMat(new Color(0.2f, 0.95f, 1f, 1f));
            terrainMat = new Material(set.terrain ? set.terrain : new Material(Shader.Find("RoadPuzzle/VertexColorLit")));
            waterMat = new Material(Shader.Find("RoadPuzzle/Water"));
        }

        public void SetTheme(MapTheme t)
        {
            theme = t;
            TerrainBuilder.SetTheme(t);
            palette = TerrainBuilder.Colors;
            foreach (var m in recolor.Values) Destroy(m);
            recolor.Clear();
            foreach (var m in bladeCache.Values) Destroy(m);
            bladeCache.Clear();
            if (!t) return;
            terrainMat.SetTexture("_PatternTex", t.groundPattern);
            terrainMat.SetColor("_PatternColor", t.patternColor);
            terrainMat.SetFloat("_PatternScale", t.patternScale);
            waterMat.SetColor("_Color", t.waterColor);
            waterMat.SetColor("_LineColor", t.waterLines);
            waterMat.SetTexture("_LineTex", t.waterPattern);
        }

        static Material MakeFlatMat(Color c) => new Material(Shader.Find("Sprites/Default")) { color = c };

        // This island's own ground colours. TerrainBuilder's palette is global, and during a level change the next
        // island's theme is applied while this one is still flying away — so every mesh is built with our copy.
        TerrainBuilder.Palette palette = TerrainBuilder.Colors;

        Mesh BuildTerrain(System.Func<Vector2Int, int> heightAt, IEnumerable<Vector2Int> cells, Vector3 offset, Mesh mesh = null,
            System.Func<Vector2Int, float> dipAt = null)
        {
            var shared = TerrainBuilder.Colors;
            TerrainBuilder.Colors = palette;
            try { return TerrainBuilder.Build(heightAt, cells, offset, mesh, dipAt); }
            finally { TerrainBuilder.Colors = shared; }
        }

        // ------------------------------------------------------------ coordinates
        public static Vector3 CellPos(Vector2Int p) => new Vector3(p.x, 0f, p.y);
        public static float TopY(Cell c) => c.height > 0 ? c.height * HeightUnit : TerrainBuilder.WaterLevel;
        public Vector3 CellTop(Vector2Int p) => CellPos(p) + Vector3.up * (TopY(board[p]) + (board[p].isRamp ? HeightUnit * 0.5f : 0f));
        public Vector3 BoardCenter => new Vector3((board.W - 1) * 0.5f, 0f, (board.H - 1) * 0.5f);

        public Bounds GetBounds()
        {
            float top = board.MaxGroundHeight() * HeightUnit + 0.6f; // include most of the trees
            float ring = borderH.Count > 0 ? BorderRing : 0f;
            var b = new Bounds();
            b.SetMinMax(new Vector3(-0.55f - ring, TerrainBuilder.Bottom, -0.55f - ring), new Vector3(board.W - 0.45f + ring, top, board.H - 0.45f + ring));
            return b;
        }

        // ------------------------------------------------------------ decorative border (forest around the playable area)
        const int BorderRing = 1;
        readonly Dictionary<Vector2Int, int> borderH = new Dictionary<Vector2Int, int>();
        readonly Dictionary<Vector2Int, GameObject> borderViews = new Dictionary<Vector2Int, GameObject>();
        int levelSeed, borderSeed = int.MinValue;

        /// <summary>Set once per level so the border looks the same after undo/restart.</summary>
        public void SetLevelSeed(int seed) => levelSeed = seed;

        /// <summary>
        /// A ring of non-playable cells around the board, like the original's forest edges: same height as the
        /// board cell next to it (so the island reads as one piece), corners sometimes missing for a rounder shape.
        /// </summary>
        void BuildBorderHeights()
        {
            borderSeed = levelSeed;
            borderH.Clear();
            var rnd = new System.Random(levelSeed * 9176 + 17);
            for (int x = -BorderRing; x < board.W + BorderRing; x++)
                for (int y = -BorderRing; y < board.H + BorderRing; y++)
                {
                    var p = new Vector2Int(x, y);
                    if (board.InBounds(p)) continue;
                    bool corner = (x < 0 || x >= board.W) && (y < 0 || y >= board.H);
                    if (corner && rnd.NextDouble() < 0.5) continue;
                    var n = new Vector2Int(Mathf.Clamp(x, 0, board.W - 1), Mathf.Clamp(y, 0, board.H - 1));
                    if (board[n].height <= 0) continue;   // water at the board edge stays an open bay, not a walled pond
                    borderH[p] = board[n].height;
                }
        }

        bool IsBorder(Vector2Int p) => borderH.ContainsKey(p);

        /// <summary>The object that draws a cell: playable cell view or border decor.</summary>
        public GameObject ViewAt(Vector2Int p)
        {
            if (board.InBounds(p)) return views[p.x, p.y];
            return borderViews.TryGetValue(p, out var v) ? v : null;
        }

        GameObject CreateBorderCell(Vector2Int p, int h)
        {
            var root = new GameObject($"Border_{p.x}_{p.y}");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = CellPos(p);
            float top = h * HeightUnit;
            var rnd = new System.Random(levelSeed * 131 + p.x * 7919 + p.y * 104729);
            var trees = theme && theme.trees != null && theme.trees.Length > 0 ? theme.trees : set.trees;
            var small = theme && theme.smallDecor != null && theme.smallDecor.Length > 0 ? theme.smallDecor : set.smallDecor;

            // dense little forest and a boulder now and then — but kept low next to a road leaving the board
            int roadDist = RoadDistance(p);
            if (roadDist >= 2 && set.lockedDecor != null && set.lockedDecor.Length > 0 && rnd.NextDouble() < 0.22)
            {
                var rock = Spawn(set.lockedDecor[rnd.Next(set.lockedDecor.Length)], root.transform,
                    new Vector3((float)rnd.NextDouble() * 0.4f - 0.2f, top, (float)rnd.NextDouble() * 0.4f - 0.2f), rnd.Next(360));
                if (rock) rock.transform.localScale = Vector3.one * (0.9f + (float)rnd.NextDouble() * 0.6f);
            }
            if (trees != null && trees.Length > 0)
                SpawnTrees(root.transform, top, rnd, trees, roadDist, 1f, AwayFromRoad(p), border: true);
            if (small != null && small.Length > 0 && rnd.NextDouble() < 0.6)
            {
                var s = Spawn(small[rnd.Next(small.Length)], root.transform,
                    new Vector3((float)rnd.NextDouble() * 0.6f - 0.3f, top, (float)rnd.NextDouble() * 0.6f - 0.3f), rnd.Next(360));
                if (s) { s.transform.localScale = Vector3.one * (0.7f + (float)rnd.NextDouble() * 0.3f); Recolor(s); }
            }
            if (theme && theme.bladesPerCell > 0)
            {
                var blades = new GameObject("Blades", typeof(MeshFilter), typeof(MeshRenderer));
                blades.transform.SetParent(root.transform, false);
                blades.transform.localPosition = new Vector3(0f, top, 0f);
                blades.GetComponent<MeshFilter>().sharedMesh = BladeMesh(rnd.Next(1 << 20));
                var mr = blades.GetComponent<MeshRenderer>();
                mr.sharedMaterial = terrainMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            return root;
        }

        // ------------------------------------------------------------ build
        public void Build(Board b)
        {
            board = b;
            shown = b.Clone();
            ClearLiftFx();
            detached.Clear();
            for (int i = transform.childCount - 1; i >= 0; i--) Destroy(transform.GetChild(i).gameObject);
            for (int i = 0; i < highlights.Length; i++) highlights[i] = null;
            foreach (var s in rowSlabs) if (s) Destroy(s.GetComponent<MeshFilter>().sharedMesh);
            rowSlabs.Clear();
            pieces.Clear();

            var terrainGo = new GameObject("Terrain", typeof(MeshFilter), typeof(MeshRenderer));
            terrainGo.transform.SetParent(transform, false);
            terrainFilter = terrainGo.GetComponent<MeshFilter>();
            terrainGo.GetComponent<MeshRenderer>().sharedMaterials = new[] { terrainMat, waterMat };
            if (terrainMesh == null) terrainMesh = new Mesh { name = "Terrain" };
            terrainFilter.sharedMesh = terrainMesh;

            views = new GameObject[b.W, b.H];
            for (int x = 0; x < b.W; x++)
                for (int y = 0; y < b.H; y++)
                    views[x, y] = CreateCell(new Vector2Int(x, y));

            if (borderSeed != levelSeed || borderH.Count == 0) BuildBorderHeights();
            borderViews.Clear();
            foreach (var kv in borderH) borderViews[kv.Key] = CreateBorderCell(kv.Key, kv.Value);

            RebuildTerrain();
            CreateIslandShadow();
        }

        public void SetBoard(Board b) { board = b; }

        int ShownHeight(Vector2Int p)
        {
            if (!shown.InBounds(p)) return borderH.TryGetValue(p, out var bh) ? bh : -1;
            if (detached.Contains(p)) return 0;
            return Mathf.Max(0, shown[p].height);
        }

        IEnumerable<Vector2Int> AllCells()
        {
            for (int x = 0; x < shown.W; x++)
                for (int y = 0; y < shown.H; y++)
                    yield return new Vector2Int(x, y);
            foreach (var p in borderH.Keys) yield return p;
        }

        void RebuildTerrain()
        {
            BuildTerrain(ShownHeight, AllCells(), Vector3.zero, terrainMesh, sockets.Count > 0 ? SocketDepth : null);
        }

        // cells whose surface is lifted: their ground top is sunk by the slab's thickness (a socket the slab fits back into)
        readonly HashSet<Vector2Int> sockets = new HashSet<Vector2Int>();

        float SocketDepth(Vector2Int p) => sockets.Contains(p) ? SlabThickness : 0f;

        void SetSocket(Vector2Int p, bool on)
        {
            if (on ? sockets.Add(p) : sockets.Remove(p)) RebuildTerrain();
        }

        /// <summary>Cuts a cell out of the terrain and gives its view a standalone ground block (from the displayed state).</summary>
        void Detach(Vector2Int p)
        {
            if (!detached.Add(p)) return;
            var v = views[p.x, p.y];
            int h = shown[p].height;
            if (!v || h <= 0) return;
            var block = new GameObject("Block", typeof(MeshFilter), typeof(MeshRenderer));
            block.transform.SetParent(v.transform, false);
            block.GetComponent<MeshRenderer>().sharedMaterials = new[] { terrainMat, waterMat };
            block.GetComponent<MeshFilter>().sharedMesh =
                BuildTerrain(q => q == p ? h : -1, new[] { p }, new Vector3(-p.x, 0f, -p.y));
        }

        public void RebuildAll()
        {
            shown = board.Clone();
            ClearLiftFx();
            detached.Clear();
            for (int x = 0; x < board.W; x++)
                for (int y = 0; y < board.H; y++)
                {
                    if (views[x, y]) Destroy(views[x, y]);
                    views[x, y] = CreateCell(new Vector2Int(x, y));
                }
            RebuildTerrain();
        }

        public void RebuildCell(Vector2Int p, bool pop)
        {
            if (views[p.x, p.y]) Destroy(views[p.x, p.y]);
            shown[p] = board[p];
            views[p.x, p.y] = CreateCell(p);
            detached.Remove(p);
            if (pop)
            {
                Detach(p);
                RebuildTerrain();
                StartCoroutine(Pop(views[p.x, p.y].transform, p));
            }
            else RebuildTerrain();
        }

        GameObject Spawn(GameObject prefab, Transform parent, Vector3 localPos, float yaw)
        {
            if (!prefab) return null;
            var go = Instantiate(prefab, parent);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return go;
        }

        /// <summary>Swaps Kenney leaf materials for theme-coloured copies (pink winter trees, orange autumn trees, ...).</summary>
        void Recolor(GameObject go)
        {
            if (!go || !theme) return;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (!m) continue;
                    string n = m.name.ToLowerInvariant();
                    if (!n.Contains("leaf")) continue;
                    if (!recolor.TryGetValue(m, out var rm))
                    {
                        rm = new Material(m) { name = m.name + "_theme" };
                        rm.color = n.Contains("dark") ? theme.leafColor2 : theme.leafColor;
                        recolor[m] = rm;
                    }
                    mats[i] = rm; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>Chebyshev distance (diagonals count as 1) from p to the nearest road cell; 3 means "3 or more".</summary>
        int RoadDistance(Vector2Int p)
        {
            int best = 3;
            for (int dx = -2; dx <= 2; dx++)
                for (int dy = -2; dy <= 2; dy++)
                {
                    var q = new Vector2Int(p.x + dx, p.y + dy);
                    if (q == p || !board.InBounds(q)) continue;
                    var c = board[q];
                    if (c.HasRoad || c.isStart || c.isGoal) best = Mathf.Min(best, Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)));
                }
            return best;
        }

        /// <summary>Where the forests are: smooth noise over the map, so trees grow in patches like the original.</summary>
        float Forest(Vector2Int p) => Mathf.PerlinNoise(p.x * 0.38f + levelSeed * 3.17f, p.y * 0.38f + levelSeed * 1.71f);

        /// <summary>Unit offset pointing away from the road cells around p (zero when there are none).</summary>
        Vector3 AwayFromRoad(Vector2Int p)
        {
            var away = Vector3.zero;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                {
                    var q = new Vector2Int(p.x + dx, p.y + dy);
                    if ((dx == 0 && dy == 0) || !board.InBounds(q)) continue;
                    var c = board[q];
                    if (c.HasRoad || c.isStart || c.isGoal) away -= new Vector3(dx, 0f, dy);
                }
            return away.sqrMagnitude > 0.01f ? away.normalized : Vector3.zero;
        }

        /// <summary>
        /// Many small trees like the original's forests (instead of a few big ones): it reads as woodland and the
        /// trees stay below the road's line of sight. Next to a road they are smaller still and keep to the far side.
        /// </summary>
        void SpawnTrees(Transform parent, float top, System.Random rnd, GameObject[] trees, int roadDist, float forest, Vector3 away, bool border = false)
        {
            int count; float s0, s1, spread;
            if (roadDist <= 1) { count = rnd.NextDouble() < 0.7 ? 1 + rnd.Next(2) : 0; s0 = 0.3f; s1 = 0.42f; spread = 0.36f; }
            else if (roadDist == 2) { count = 3 + rnd.Next(2); s0 = 0.36f; s1 = 0.52f; spread = 0.74f; }
            else if (forest > 0.4f || border) { count = 6 + rnd.Next(3) + (border ? 1 : 0); s0 = 0.4f; s1 = 0.64f; spread = 0.88f; }
            else { count = 2 + rnd.Next(3); s0 = 0.4f; s1 = 0.6f; spread = 0.84f; }
            var shift = roadDist <= 1 ? away * 0.26f : Vector3.zero;
            for (int i = 0; i < count; i++)
            {
                var pos = shift + new Vector3((float)rnd.NextDouble() * spread - spread * 0.5f, top, (float)rnd.NextDouble() * spread - spread * 0.5f);
                var t = Spawn(trees[rnd.Next(trees.Length)], parent, pos, rnd.Next(360));
                if (!t) continue;
                t.transform.localScale = Vector3.one * Mathf.Lerp(s0, s1, (float)rnd.NextDouble());
                Recolor(t);
            }
        }

        GameObject CreateCell(Vector2Int p)
        {
            var c = board[p];
            var root = new GameObject($"Cell_{p.x}_{p.y}");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = CellPos(p);
            root.AddComponent<CellRef>().pos = p;

            float top = TopY(c);
            var col = root.AddComponent<BoxCollider>();
            float colH = Mathf.Max(top, 0.2f) + (c.isRamp ? HeightUnit : 0f);
            col.center = new Vector3(0f, colH * 0.5f, 0f);
            col.size = new Vector3(1f, colH, 1f);

            var rnd = new System.Random(c.decorSeed);

            if (c.IsWater)
            {
                if (set.waterDecor != null && set.waterDecor.Length > 0 && rnd.NextDouble() < 0.3)
                    Spawn(set.waterDecor[rnd.Next(set.waterDecor.Length)], root.transform,
                        new Vector3((float)rnd.NextDouble() * 0.4f - 0.2f, top + 0.01f, (float)rnd.NextDouble() * 0.4f - 0.2f), rnd.Next(360));
                return root;
            }

            var trees = theme && theme.trees != null && theme.trees.Length > 0 ? theme.trees : set.trees;
            var small = theme && theme.smallDecor != null && theme.smallDecor.Length > 0 ? theme.smallDecor : set.smallDecor;

            if (c.isRamp)
            {
                int k = 0; var d = Dir.W;
                while (d != c.rampUp && k < 4) { d = DirUtil.CW(d); k++; }
                Spawn(set.roadRamp, root.transform, new Vector3(0f, top, 0f), k * 90f);
            }
            else if (c.roadMask != 0)
            {
                GameObject[] prefabs = { set.roadStraight, set.roadBend, set.roadEnd, set.roadT, set.roadCross };
                for (int i = 0; i < BaseMasks.Length; i++)
                {
                    int m = BaseMasks[i];
                    bool found = false;
                    for (int k = 0; k < 4; k++)
                    {
                        if (m == c.roadMask) { Spawn(prefabs[i], root.transform, new Vector3(0f, top, 0f), k * 90f); found = true; break; }
                        m = DirUtil.RotateMaskCW(m);
                    }
                    if (found) break;
                }
            }
            else if (c.locked && !c.isStart && !c.isGoal && set.lockedDecor != null && set.lockedDecor.Length > 0)
            {
                var rock = Spawn(set.lockedDecor[rnd.Next(set.lockedDecor.Length)], root.transform, new Vector3(0f, top, 0f), rnd.Next(4) * 90f);
                if (rock) rock.transform.localScale = Vector3.one * 1.4f;
            }
            else if (!c.isStart && !c.isGoal)
            {
                // woodland in patches; the road stays the clearest thing on the map because the trees beside it
                // are small and keep to the far side of their tile
                int roadDist = RoadDistance(p);
                if (trees != null && trees.Length > 0)
                    SpawnTrees(root.transform, top, rnd, trees, roadDist, Forest(p), AwayFromRoad(p));
                if (rnd.NextDouble() < 0.45 && small != null && small.Length > 0)
                {
                    var pos = new Vector3((float)rnd.NextDouble() * 0.5f - 0.25f, top, (float)rnd.NextDouble() * 0.5f - 0.25f);
                    var s = Spawn(small[rnd.Next(small.Length)], root.transform, pos, rnd.Next(360));
                    if (s) { s.transform.localScale = Vector3.one * (0.7f + (float)rnd.NextDouble() * 0.3f); Recolor(s); }
                }
            }

            // grass blades on open ground
            if (theme && theme.bladesPerCell > 0 && !c.HasRoad)
            {
                var blades = new GameObject("Blades", typeof(MeshFilter), typeof(MeshRenderer));
                blades.transform.SetParent(root.transform, false);
                blades.transform.localPosition = new Vector3(0f, top, 0f);
                blades.GetComponent<MeshFilter>().sharedMesh = BladeMesh(c.decorSeed);
                var mr = blades.GetComponent<MeshRenderer>();
                mr.sharedMaterial = terrainMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            if (c.isGoal)
            {
                var back = -DirUtil.World(FirstDir(c.roadMask)) * 0.3f;
                GoalFlag(root.transform, new Vector3(back.x, top, back.z) + Side(c.roadMask) * 0.32f);
            }
            if (c.isStart && set.startSign)
                Spawn(set.startSign, root.transform, new Vector3(0f, top, 0f) + Side(c.roadMask) * 0.38f, 0f);

            return root;
        }

        // ------------------------------------------------------------ goal flag
        static Material flagMat, poleMat;

        static Material Lit(ref Material m, Color c, float gloss = 0.15f)
        {
            if (!m) { m = new Material(Shader.Find("Standard")) { color = c }; m.SetFloat("_Glossiness", gloss); }
            return m;
        }

        GameObject Prim(PrimitiveType type, Transform parent, Vector3 pos, Vector3 scale, Material mat, Quaternion? rot = null)
        {
            var go = GameObject.CreatePrimitive(type);
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = rot ?? Quaternion.identity;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            return go;
        }

        /// <summary>
        /// Finish flag: a pole with a solid (two-sided) pennant, so it reads from every camera angle while the
        /// map is rotated; it flutters gently.
        /// </summary>
        void GoalFlag(Transform parent, Vector3 pos)
        {
            var root = new GameObject("GoalFlag").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            var pole = Lit(ref poleMat, new Color32(240, 240, 246, 255), 0.4f);
            Prim(PrimitiveType.Cylinder, root, new Vector3(0f, 0.45f, 0f), new Vector3(0.05f, 0.45f, 0.05f), pole);
            Prim(PrimitiveType.Sphere, root, new Vector3(0f, 0.92f, 0f), Vector3.one * 0.08f, pole);
            var cloth = new GameObject("Pennant", typeof(MeshFilter), typeof(MeshRenderer));
            cloth.transform.SetParent(root, false);
            cloth.transform.localPosition = new Vector3(0f, 0.74f, 0f);
            cloth.GetComponent<MeshFilter>().sharedMesh = PennantMesh();
            cloth.GetComponent<MeshRenderer>().sharedMaterial = Lit(ref flagMat, new Color32(238, 72, 72, 255), 0.25f);
            cloth.AddComponent<FlagWave>();
        }

        static Mesh pennant;

        /// <summary>Thin triangular wedge (closed, so it has a front and a back).</summary>
        static Mesh PennantMesh()
        {
            if (pennant) return pennant;
            const float len = 0.42f, half = 0.12f, t = 0.012f;
            var a = new Vector3(0f, half, 0f); var b = new Vector3(0f, -half, 0f); var c = new Vector3(len, 0f, 0f);
            var v = new List<Vector3>(); var tri = new List<int>();
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2) { int i = v.Count; v.Add(p0); v.Add(p1); v.Add(p2); tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); }
            void Quad(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3) { Tri(p0, p1, p2); Tri(p0, p2, p3); }
            var f = Vector3.forward * t; var k = Vector3.back * t;
            Tri(a + k, c + k, b + k);           // front
            Tri(a + f, b + f, c + f);           // back
            Quad(a + k, a + f, c + f, c + k);   // top edge
            Quad(b + f, b + k, c + k, c + f);   // bottom edge
            Quad(a + f, a + k, b + k, b + f);   // pole edge
            pennant = new Mesh { name = "Pennant" };
            pennant.SetVertices(v); pennant.SetTriangles(tri, 0);
            pennant.RecalculateNormals(); pennant.RecalculateBounds();
            return pennant;
        }

        /// <summary>A few dozen thin grass blades scattered over one tile (cached per seed).</summary>
        Mesh BladeMesh(int seed)
        {
            if (bladeCache.TryGetValue(seed, out var cached)) return cached;
            var rnd = new System.Random(seed * 7 + 3);
            // fuller grass than before, with a share of tall reeds like the original's meadows
            int n = Mathf.RoundToInt(theme.bladesPerCell * 1.6f) + 4;
            var v = new List<Vector3>(); var col = new List<Color>(); var nor = new List<Vector3>(); var tri = new List<int>();
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Color baseC = linear ? theme.bladeColor.linear : theme.bladeColor;
            Color tipC = linear ? theme.bladeTip.linear : theme.bladeTip;
            for (int i = 0; i < n; i++)
            {
                var c = new Vector3((float)rnd.NextDouble() * 0.9f - 0.45f, 0f, (float)rnd.NextDouble() * 0.9f - 0.45f);
                float rr = (float)rnd.NextDouble();
                float h = rnd.NextDouble() < 0.22 ? 0.24f + rr * 0.18f : 0.06f + rr * rr * 0.22f;
                float w = 0.018f + (float)rnd.NextDouble() * 0.018f;
                float yaw = (float)rnd.NextDouble() * Mathf.PI;
                var side = new Vector3(Mathf.Cos(yaw), 0f, Mathf.Sin(yaw)) * w;
                var lean = new Vector3((float)rnd.NextDouble() - 0.5f, 0f, (float)rnd.NextDouble() - 0.5f) * 0.05f;
                int k = v.Count;
                v.Add(c - side); v.Add(c + side); v.Add(c + lean + Vector3.up * h);
                col.Add(baseC); col.Add(baseC); col.Add(tipC);
                var nn = new Vector3(-side.z, 0.6f, side.x).normalized;
                nor.Add(nn); nor.Add(nn); nor.Add(nn);
                tri.Add(k); tri.Add(k + 1); tri.Add(k + 2);
            }
            var mesh = new Mesh { name = "Blades" };
            mesh.SetVertices(v); mesh.SetColors(col); mesh.SetNormals(nor); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            bladeCache[seed] = mesh;
            return mesh;
        }

        static Dir FirstDir(int mask)
        {
            for (int i = 0; i < 4; i++) if ((mask & (1 << i)) != 0) return (Dir)i;
            return Dir.E;
        }

        static Vector3 Side(int mask) => DirUtil.World(DirUtil.CW(FirstDir(mask)));

        // ------------------------------------------------------------ highlight (outline frame)
        public void SetHighlight(int slot, Vector2Int? p)
        {
            if (!highlights[slot])
            {
                var h = new GameObject("Highlight" + slot);
                h.transform.SetParent(transform, false);
                var mat = slot == 0 ? highlightMat0 : highlightMat1;
                for (int i = 0; i < 4; i++)
                {
                    var bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(bar.GetComponent<Collider>());
                    bar.transform.SetParent(h.transform, false);
                    bool alongX = i < 2;
                    float off = (i % 2 == 0 ? 1f : -1f) * 0.45f;
                    bar.transform.localPosition = alongX ? new Vector3(0f, 0f, off) : new Vector3(off, 0f, 0f);
                    bar.transform.localScale = alongX ? new Vector3(1f, 1f, 0.1f) : new Vector3(0.1f, 1f, 1f);
                    bar.GetComponent<Renderer>().sharedMaterial = mat;
                }
                highlights[slot] = h;
            }
            var go = highlights[slot];
            go.SetActive(p.HasValue);
            if (!p.HasValue) return;
            var c = board[p.Value];
            float y = TopY(c) + (c.isRamp ? HeightUnit * 0.5f : 0f);
            go.transform.localPosition = CellPos(p.Value) + Vector3.up * (y + 0.04f);
            go.transform.localScale = new Vector3(1f, 0.06f, 1f);
        }

        void Update()
        {
            float pulse = 0.94f + Mathf.Sin(Time.time * 6f) * 0.04f;
            foreach (var h in highlights)
                if (h && h.activeSelf) h.transform.localScale = new Vector3(pulse, 0.06f, pulse);
        }

        // ------------------------------------------------------------ animations
        static float EaseOutBack(float t) { const float c1 = 1.70158f, c3 = c1 + 1f; return 1f + c3 * Mathf.Pow(t - 1f, 3) + c1 * Mathf.Pow(t - 1f, 2); }

        IEnumerator Pop(Transform t, Vector2Int p)
        {
            float k = 0f;
            while (k < 1f && t)
            {
                k += Time.deltaTime / 0.25f;
                float s = Mathf.LerpUnclamped(0.6f, 1f, EaseOutBack(Mathf.Clamp01(k)));
                t.localScale = new Vector3(s, s, s);
                yield return null;
            }
            if (t) t.localScale = Vector3.one;
            MergeBack(p);
        }

        void MergeBack(Vector2Int p)
        {
            if (!detached.Remove(p)) return;
            var v = views[p.x, p.y];
            if (v) { var blk = v.transform.Find("Block"); if (blk) Destroy(blk.gameObject); }
            RebuildTerrain();
        }

        /// <summary>Slides the given cells (with their ground), then rebuilds everything from the game state.</summary>
        public IEnumerator AnimateMoves(List<Board.Move> moves, float lift)
        {
            foreach (var m in moves) Detach(m.from);
            RebuildTerrain();

            var items = new List<(Transform t, Vector3 a, Vector3 b)>();
            foreach (var m in moves)
            {
                var v = views[m.from.x, m.from.y];
                if (!v) continue;
                var target = CellPos(m.to) + (m.fellOff ? Vector3.down * 2.5f : Vector3.zero);
                items.Add((v.transform, v.transform.localPosition, target));
            }
            float k = 0f;
            while (k < 1f)
            {
                k += Time.deltaTime / 0.3f;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k));
                foreach (var it in items)
                {
                    if (!it.t) continue;
                    var p = Vector3.Lerp(it.a, it.b, e);
                    p.y += Mathf.Sin(e * Mathf.PI) * lift;
                    it.t.localPosition = p;
                }
                yield return null;
            }
            RebuildAll();
        }

        public IEnumerator AnimateSwap(Vector2Int a, Vector2Int b)
        {
            var moves = new List<Board.Move>
            {
                new Board.Move { from = a, to = b },
                new Board.Move { from = b, to = a },
            };
            yield return AnimateMoves(moves, 0.8f);
        }

        public IEnumerator AnimateDestroy(Vector2Int p)
        {
            var v = views[p.x, p.y];
            if (v)
            {
                Detach(p);
                RebuildTerrain();
                SpawnPoof(CellPos(p) + Vector3.up * 0.4f, new Color(1f, 0.6f, 0.2f), 1.1f);
                float k = 0f;
                while (k < 1f && v)
                {
                    k += Time.deltaTime / 0.18f;
                    v.transform.localScale = Vector3.one * (1f - k);
                    yield return null;
                }
            }
            RebuildCell(p, false);
        }

        public void SpawnPoof(Vector3 localPos, Color color, float size)
        {
            var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(s.GetComponent<Collider>());
            s.transform.SetParent(transform, false);
            s.transform.localPosition = localPos;
            var mat = MakeFlatMat(color);
            s.GetComponent<Renderer>().sharedMaterial = mat;
            StartCoroutine(PoofRoutine(s, mat, size));
        }

        static Texture2D ringTex;

        static Texture2D RingTex()
        {
            if (ringTex) return ringTex;
            const int n = 64;
            ringTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[n * n];
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(n * 0.5f, n * 0.5f)) / (n * 0.5f);
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.14f);   // soft band near the edge
                    px[y * n + x] = new Color32(255, 255, 255, (byte)(a * a * 255));
                }
            ringTex.SetPixels32(px); ringTex.Apply();
            return ringTex;
        }

        /// <summary>Flat ring that expands and fades: dust when a tile lands, a shockwave for the explosion.</summary>
        public void SpawnRing(Vector3 localPos, Color color, float size, float duration = 0.4f)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = "Ring";
            q.transform.SetParent(transform, false);
            q.transform.localPosition = localPos;
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var r = q.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            var mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = RingTex(), color = color };
            r.sharedMaterial = mat;
            StartCoroutine(RingRoutine(q, mat, size, duration));
        }

        IEnumerator RingRoutine(GameObject q, Material mat, float size, float duration)
        {
            var c = mat.color;
            for (float k = 0f; k < 1f && q;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / duration);
                float e = 1f - (1f - k) * (1f - k);
                q.transform.localScale = Vector3.one * Mathf.Lerp(0.6f, size, e);
                mat.color = new Color(c.r, c.g, c.b, c.a * (1f - k));
                yield return null;
            }
            if (q) Destroy(q);
            Destroy(mat);
        }

        IEnumerator PoofRoutine(GameObject s, Material mat, float size)
        {
            float k = 0f;
            var c = mat.color;
            while (k < 1f)
            {
                k += Time.deltaTime / 0.35f;
                s.transform.localScale = Vector3.one * Mathf.Lerp(0.2f, size, k);
                mat.color = new Color(c.r, c.g, c.b, (1f - k) * 0.85f);
                yield return null;
            }
            Destroy(s);
            Destroy(mat);
        }

        // ------------------------------------------------------------ car route
        /// <summary>Points the car follows: cell centers plus shared edge midpoints (handles ramps).</summary>
        public List<Vector3> RoutePoints(List<Vector2Int> path)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i < path.Count; i++)
            {
                var c = board[path[i]];
                float cy = TopY(c) + (c.isRamp ? HeightUnit * 0.5f : 0f) + 0.02f;
                pts.Add(CellPos(path[i]) + Vector3.up * cy);
                if (i < path.Count - 1)
                {
                    var delta = path[i + 1] - path[i];
                    Dir d = Dir.N;
                    for (int k = 0; k < 4; k++) if (DirUtil.Delta[k] == delta) d = (Dir)k;
                    float ey = c.EdgeHeight(d) * HeightUnit + 0.02f;
                    var mid = (CellPos(path[i]) + CellPos(path[i + 1])) * 0.5f;
                    pts.Add(new Vector3(mid.x, ey, mid.z));
                }
            }
            return pts;
        }
    }
}
