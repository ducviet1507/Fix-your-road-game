using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    public class CellRef : MonoBehaviour { public Vector2Int pos; }

    /// <summary>Gentle flutter for the finish flag's pennant (swings around the pole, waves a little).</summary>
    /// <summary>Keeps a flag's broad side towards the camera (yaw only), so it reads from every map rotation.</summary>
    public class FaceView : MonoBehaviour
    {
        void LateUpdate()
        {
            var cam = Camera.main;
            if (cam) transform.rotation = Quaternion.Euler(0f, cam.transform.eulerAngles.y - 25f, 0f);
        }
    }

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
    /// <summary>An animal waiting on the trail: breathes, shifts its weight and now and then lowers its head to graze.</summary>
    public class AnimalIdle : MonoBehaviour
    {
        Transform model; Vector3 basePos; Quaternion baseRot; Vector3 baseScale; float seed;
        public bool moving;
        /// <summary>Gait phase in bounds (one unit = one leap), driven by the runner.</summary>
        public float stride;
        static readonly string[] LegNames = { "LegFL", "LegFR", "LegBL", "LegBR" };
        static readonly float[] LegOff = { 0f, 0.07f, 0.03f, 0.1f };
        readonly Transform[] legs = new Transform[4];
        readonly Quaternion[] legRot = new Quaternion[4];
        float run;
        void Start()
        {
            model = transform.Find("Model");
            if (model)
            {
                basePos = model.localPosition; baseRot = model.localRotation; baseScale = model.localScale;
                for (int i = 0; i < 4; i++) { legs[i] = model.Find(LegNames[i]); if (legs[i]) legRot[i] = legs[i].localRotation; }
            }
            seed = Random.value * 20f;
        }
        void Update()
        {
            if (!model) return;
            float t = Time.time + seed;
            run = Mathf.MoveTowards(run, moving ? 1f : 0f, Time.deltaTime * 6f);
            // bounding gallop: legs gather under the body on landing, stretch fore and aft mid-leap
            for (int i = 0; i < 4; i++)
            {
                if (!legs[i]) continue;
                float f = (stride + LegOff[i]) * Mathf.PI * 2f;
                float gallop = i < 2 ? Mathf.Cos(f) * 34f : -Mathf.Cos(f) * 30f;
                float idle = Mathf.Sin(t * 0.9f + i * 1.7f) * 2.5f;
                legs[i].localRotation = Quaternion.Euler(Mathf.Lerp(idle, gallop, run), 0f, 0f) * legRot[i];
            }
            if (moving) return;
            float breathe = 1f + Mathf.Sin(t * 3.2f) * 0.025f;
            float graze = Mathf.Max(0f, Mathf.Sin(t * 0.55f)) ; graze = graze * graze * graze;
            model.localScale = new Vector3(baseScale.x, baseScale.y * breathe, baseScale.z);
            model.localRotation = Quaternion.Euler(graze * 14f, Mathf.Sin(t * 0.4f) * 6f, 0f) * baseRot;
            model.localPosition = basePos;
        }
    }

    /// <summary>Car idling: the body bobs and rocks a little on its suspension (wheels stay put).</summary>
    public class CarIdle : MonoBehaviour
    {
        readonly List<Transform> body = new List<Transform>();
        readonly List<Vector3> basePos = new List<Vector3>();
        readonly List<Quaternion> baseRot = new List<Quaternion>();
        float seed;
        void Start()
        {
            seed = Random.value * 10f;
            foreach (Transform ch in transform)
                if (!ch.name.ToLower().Contains("wheel")) { body.Add(ch); basePos.Add(ch.localPosition); baseRot.Add(ch.localRotation); }
        }
        void Update()
        {
            float t = Time.time * 9f + seed;
            float bob = Mathf.Sin(t) * 0.012f + Mathf.Sin(t * 2.3f) * 0.006f;
            var roll = Quaternion.Euler(Mathf.Sin(t * 0.7f) * 1.2f, 0f, Mathf.Sin(t * 1.1f) * 1.5f);
            for (int i = 0; i < body.Count; i++)
                if (body[i]) { body[i].localPosition = basePos[i] + Vector3.up * bob; body[i].localRotation = roll * baseRot[i]; }
        }
    }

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
        // cells whose whole block is lifted out: the island has a hole there (you see the background through it)
        readonly HashSet<Vector2Int> holes = new HashSet<Vector2Int>();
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
            recolorShade.Clear();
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
            System.Func<Vector2Int, float> dipAt = null, System.Func<Vector2Int, int> trueHeightAt = null,
            System.Func<Vector2Int, float> softDip = null)
        {
            var shared = TerrainBuilder.Colors;
            TerrainBuilder.Colors = palette;
            TerrainBuilder.SoftDip = dirtRoad ? (softDip ?? (System.Func<Vector2Int, float>)RoadDipAt) : null;
            try { return TerrainBuilder.Build(heightAt, cells, offset, mesh, dipAt, trueHeightAt); }
            finally { TerrainBuilder.Colors = shared; TerrainBuilder.SoftDip = null; }
        }

        // ------------------------------------------------------------ coordinates
        public static Vector3 CellPos(Vector2Int p) => new Vector3(p.x, 0f, p.y);
        public static float TopY(Cell c) => c.height > 0 ? c.height * HeightUnit : TerrainBuilder.WaterLevel;
        public Vector3 CellTop(Vector2Int p) => CellPos(p) + Vector3.up * (TopY(board[p]) - RoadDip(board[p]) + (board[p].isRamp ? HeightUnit * 0.5f : 0f));

        /// <summary>How far a sunken dirt road's floor lies below the tile's ground.</summary>
        public const float DirtDepth = 0.035f;
        public float RoadDip(Cell c) => dirtRoad && c.height > 0 && c.HasRoad && !c.isRamp ? DirtDepth : 0f;
        /// <summary>Where things drive / stand on a tile: its top, or the floor of its sunken road.</summary>
        public float SurfaceTop(Cell c) => TopY(c) - RoadDip(c);

        /// <summary>Terrain sink under a dirt-road tile whose road view is in place (not lifted / cut out).</summary>
        /// <summary>Sunken road for a block that is drawn on its own (a falling / lifted tile carries its road with it).</summary>
        System.Func<Vector2Int, float> OwnDip(Vector2Int p, Cell c) => q => q == p ? RoadDip(c) : 0f;

        float RoadDipAt(Vector2Int p)
        {
            if (!dirtRoad || shown == null || !shown.InBounds(p) || sockets.Contains(p) || (detached.Contains(p) && !keepDip.Contains(p))) return 0f;
            return RoadDip(shown[p]);
        }
        public Vector3 BoardCenter => new Vector3((board.W - 1) * 0.5f, 0f, (board.H - 1) * 0.5f);

        public Bounds GetBounds()
        {
            float top = board.MaxGroundHeight() * HeightUnit + 0.6f; // include most of the trees
            float ring = borderH.Count > 0 ? BorderRing : 0f;
            var b = new Bounds();
            b.SetMinMax(new Vector3(-0.55f - ring, TerrainBuilder.Bottom, -0.55f - ring), new Vector3(board.W - 0.45f + ring, top, board.H - 0.45f + ring));
            return b;
        }

        /// <summary>Only the playable cells (plus a sliver): the camera fits this, the decorative forest ring may run off screen.</summary>
        public Bounds GetPlayBounds()
        {
            float top = board.MaxGroundHeight() * HeightUnit + 0.3f;
            var b = new Bounds();
            b.SetMinMax(new Vector3(-0.6f, TerrainBuilder.Bottom, -0.6f), new Vector3(board.W - 0.4f, top, board.H - 0.4f));
            return b;
        }

        // ------------------------------------------------------------ decorative border (forest around the playable area)
        const int BorderRing = 0;   // like the original, the island is just the board (no decorative forest ring)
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
            var prof = BorderProfile(p);
            int roadDist = prof.roadDist;
            if (roadDist >= 2 && set.lockedDecor != null && set.lockedDecor.Length > 0 && rnd.NextDouble() < 0.22)
            {
                RockCluster(root.transform, top, rnd);
            }
            if (trees != null && trees.Length > 0)
                SpawnTrees(root.transform, top, rnd, trees, roadDist, 1f, prof.away, border: true);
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
            foreach (var r in routes) if (r.anim != null) StopCoroutine(r.anim);
            routes.Clear();   // their line objects were children and are gone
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
            // a lifted block leaves a see-through hole; an ice floe leaves the frozen pond it sat on
            if (holes.Contains(p)) return shown[p].ice ? 0 : -1;
            if (shown[p].IsEmpty) return -1;            // no tile: a hole in the island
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
            BuildTerrain(ShownHeight, AllCells(), Vector3.zero, terrainMesh, sockets.Count > 0 || kickLift.Count > 0 ? TerrainDip : (System.Func<Vector2Int, float>)null);
        }

        // cells whose surface is lifted: their ground top is sunk by the slab's thickness (a socket the slab fits back into)
        readonly HashSet<Vector2Int> sockets = new HashSet<Vector2Int>();

        float SocketDepth(Vector2Int p) => sockets.Contains(p) ? SlabThickness : 0f;

        /// <summary>Island mesh dip per cell: lifted-tile sockets, minus the goal block's kick lift (negative dip = raised).</summary>
        float TerrainDip(Vector2Int p)
        {
            float d = SocketDepth(p);
            float lift;
            if (kickLift.TryGetValue(p, out lift)) d -= lift;
            return d;
        }

        void SetSocket(Vector2Int p, bool on)
        {
            if (on ? sockets.Add(p) : sockets.Remove(p)) { RebuildTerrain(); RefreshDirtAround(p); }
        }

        // ------------------------------------------------------------ goal kick: the whole finish block flings the car
        readonly Dictionary<Vector2Int, float> kickLift = new Dictionary<Vector2Int, float>();   // goal block raised / sunk in the island mesh
        readonly HashSet<Vector2Int> keepDip = new HashSet<Vector2Int>();   // detached but still showing its sunken road

        /// <summary>Cuts the goal block out of the island so it can move on its own (its road / flag ride with it).</summary>
        public void KickBegin(Vector2Int p)
        {
            if (!board.InBounds(p)) return;
            keepDip.Add(p);
            kickLift[p] = 0f;
        }

        /// <summary>Moves the goal block: dy lifts (or sinks) its top; the island mesh itself grows / shrinks the column
        /// (walls appear only while it sticks out, and fade to nothing as it settles) so nothing is cut out or snapped back.
        /// squash flattens the block's road / flag a touch.</summary>
        public void KickSet(Vector2Int p, float dy, float squash)
        {
            if (!board.InBounds(p)) return;
            var v = views[p.x, p.y];
            if (v)
            {
                v.transform.localPosition = CellPos(p) + Vector3.up * dy;
                v.transform.localScale = new Vector3(1f + squash, 1f, 1f + squash);
            }
            float old;
            if (!kickLift.TryGetValue(p, out old) || Mathf.Abs(old - dy) > 0.0004f)
            {
                kickLift[p] = dy;
                RebuildTerrain();
            }
        }

        /// <summary>Puts the goal block back to rest.</summary>
        public void KickEnd(Vector2Int p)
        {
            if (!board.InBounds(p)) return;
            var v = views[p.x, p.y];
            if (v) { v.transform.localPosition = CellPos(p); v.transform.localScale = Vector3.one; }
            keepDip.Remove(p);
            if (kickLift.Remove(p)) RebuildTerrain();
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
                BuildTerrain(q => q == p ? h : -1, new[] { p }, new Vector3(-p.x, 0f, -p.y), softDip: OwnDip(p, shown[p]));
        }

        /// <summary>
        /// Brings every cell view up to date after a tool / undo. Views whose tile did not change (and that sit at
        /// rest in their cell) are kept as they are: re-creating the whole forest every time made the trees around
        /// a just-placed block flicker. Only changed / moved / lifted cells are rebuilt.
        /// </summary>
        public void RebuildAll()
        {
            var old = shown;
            var keep = new bool[board.W, board.H];
            for (int x = 0; x < board.W; x++)
                for (int y = 0; y < board.H; y++)
                {
                    var p = new Vector2Int(x, y);
                    var v = views[x, y];
                    keep[x, y] = v && v.activeSelf && old != null && old.W == board.W && old.H == board.H
                        && old[p].Equals(board[p]) && !detached.Contains(p) && !holes.Contains(p) && !lifted.ContainsKey(p)
                        && (v.transform.localPosition - CellPos(p)).sqrMagnitude < 1e-6f
                        && Quaternion.Angle(v.transform.localRotation, Quaternion.identity) < 0.01f;   // (a landing squash may still run: it ends on its own)
                }
            shown = board.Clone();
            ClearLiftFx();
            detached.Clear();
            holes.Clear();
            var changed = new List<Vector2Int>();
            for (int x = 0; x < board.W; x++)
                for (int y = 0; y < board.H; y++)
                {
                    if (keep[x, y]) continue;
                    if (views[x, y]) Destroy(views[x, y]);
                    views[x, y] = CreateCell(new Vector2Int(x, y));
                    changed.Add(new Vector2Int(x, y));
                }
            RebuildTerrain();
            // a kept dirt-road neighbour's trench ends follow the changed tile
            foreach (var p in changed) RefreshDirtAround(p);
        }

        /// <summary>Squash-and-stretch on the freshly built view of a just-landed tile.</summary>
        void SquashCell(Vector2Int p)
        {
            if (!board.InBounds(p)) return;
            var v = views[p.x, p.y];
            if (v && v.activeSelf) StartCoroutine(LandSquash(v.transform));
        }

        public void RebuildCell(Vector2Int p, bool pop)
        {
            if (views[p.x, p.y]) Destroy(views[p.x, p.y]);
            shown[p] = board[p];
            views[p.x, p.y] = CreateCell(p);
            detached.Remove(p);
            holes.Remove(p);
            RefreshDirtAround(p);
            if (pop)
            {
                Detach(p);
                RebuildTerrain();
                StartCoroutine(Pop(views[p.x, p.y].transform, p));
            }
            else RebuildTerrain();
        }

        // ------------------------------------------------------------ rocks like the original's: a heap of grey, faceted
        // low-poly boulders (one big one with smaller ones leaning on it). Built here: the Kenney rocks are mossy / sandy.
        static readonly Dictionary<int, Mesh> rockMeshes = new Dictionary<int, Mesh>();

        static Mesh RockMesh(int variant)
        {
            if (rockMeshes.TryGetValue(variant, out var have) && have) return have;
            var rnd = new System.Random(9173 + variant * 31);
            // icosahedron, jittered, bottom flattened, flat-shaded with vertex colours (the terrain shader uses them)
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            var v = new List<Vector3>
            {
                new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
                new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
                new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
            };
            int[] f = { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8,
                        3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 };
            for (int i = 0; i < v.Count; i++)
            {
                var p = v[i].normalized * (0.85f + (float)rnd.NextDouble() * 0.3f);
                p.y = Mathf.Max(p.y * 0.8f, -0.25f) + 0.25f;   // squat, sitting on a flat base
                v[i] = p;
            }
            var verts = new List<Vector3>(); var cols = new List<Color>(); var tris = new List<int>();
            var dark = new Color(0.27f, 0.28f, 0.32f, 0f); var light = new Color(0.5f, 0.51f, 0.55f, 0f);   // (alpha 0: no ground pattern on rocks)
            for (int i = 0; i < f.Length; i += 3)
            {
                Vector3 a = v[f[i]], b = v[f[i + 1]], c = v[f[i + 2]];
                var n = Vector3.Cross(b - a, c - a).normalized;
                var col = Color.Lerp(dark, light, Mathf.Clamp01(n.y * 0.8f + 0.35f + (float)rnd.NextDouble() * 0.12f));
                int k = verts.Count;
                verts.Add(a); verts.Add(b); verts.Add(c);
                cols.Add(col); cols.Add(col); cols.Add(col);
                tris.Add(k); tris.Add(k + 1); tris.Add(k + 2);
            }
            var m = new Mesh { name = "Rock" + variant };
            m.SetVertices(verts); m.SetColors(cols); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            rockMeshes[variant] = m;
            return m;
        }

        GameObject Boulder(Transform parent, Vector3 pos, float size, float height, int variant, float yaw)
        {
            var go = new GameObject("Boulder", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localScale = new Vector3(size, height, size);
            go.GetComponent<MeshFilter>().sharedMesh = RockMesh(variant);
            go.GetComponent<MeshRenderer>().sharedMaterial = terrainMat;
            return go;
        }

        void RockCluster(Transform parent, float top, System.Random rnd)
        {
            var heap = new GameObject("Rocks").transform;
            heap.SetParent(parent, false);
            heap.localPosition = new Vector3(0f, top, 0f);
            heap.localRotation = Quaternion.Euler(0f, rnd.Next(360), 0f);
            Boulder(heap, new Vector3(-0.06f, 0f, 0.04f), 0.3f, 0.42f, rnd.Next(6), rnd.Next(360));
            Boulder(heap, new Vector3(0.2f, 0f, -0.15f), 0.19f, 0.24f, rnd.Next(6), rnd.Next(360));
            Boulder(heap, new Vector3(-0.22f, 0f, -0.18f), 0.15f, 0.18f, rnd.Next(6), rnd.Next(360));
            if (rnd.NextDouble() < 0.6)
                Boulder(heap, new Vector3(0.02f, 0.33f, 0.02f), 0.14f, 0.15f, rnd.Next(6), rnd.Next(360));   // one sitting on top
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
        /// <summary>Asphalt pieces use the line-free road material when the tile set provides one.</summary>
        void UseRoadMaterial(GameObject go)
        {
            if (!go || !set || !set.roadMaterial) return;
            foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] && mats[i].mainTexture && mats[i].mainTexture.name == "colormap") mats[i] = set.roadMaterial;
                r.sharedMaterials = mats;
            }
        }

        const int LeafShades = 4;
        readonly Dictionary<(Material, int), Material> recolorShade = new Dictionary<(Material, int), Material>();

        void Recolor(GameObject go) => Recolor(go, 0);

        /// <summary>Theme leaf colour; shade 1..3 are lighter / warmer / darker takes on it (a mixed forest).</summary>
        void Recolor(GameObject go, int shade)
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
                    if (!recolorShade.TryGetValue((m, shade), out var rm) || !rm)
                    {
                        rm = new Material(m) { name = m.name + "_theme" + shade };
                        rm.enableInstancing = true;   // many identical trees: draw them instanced
                        var baseCol = n.Contains("dark") ? theme.leafColor2 : theme.leafColor;
                        switch (shade)
                        {
                            case 1: baseCol = Color.Lerp(baseCol, Color.white, 0.16f); break;
                            case 2: baseCol = Color.Lerp(baseCol, new Color(1f, 0.85f, 0.25f), 0.22f); break;
                            case 3: baseCol = Color.Lerp(baseCol, Color.black, 0.18f); break;
                        }
                        rm.color = baseCol;
                        recolorShade[(m, shade)] = rm;
                        recolor[rm] = rm;   // (destroyed with the others on a theme change)
                    }
                    mats[i] = rm; changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        // ------------------------------------------------------------ decor profiles
        // How a tile is decorated (tree density, how far trees keep from the road) is decided ONCE, from the level's
        // starting layout, and then belongs to the tile: it travels with it when pushed/swapped/copied and never
        // changes when the view is rebuilt after a tool or an undo. Otherwise every rebuild re-reads the current
        // road layout and the forest visibly regrows around the road.
        struct DecorProfile { public int roadDist; public float forest; public Vector3 away; }
        readonly Dictionary<int, DecorProfile> cellDecor = new Dictionary<int, DecorProfile>();               // by Cell.decorSeed
        readonly Dictionary<Vector2Int, DecorProfile> borderDecor = new Dictionary<Vector2Int, DecorProfile>(); // border never moves
        int decorLevel = int.MinValue;

        void CheckDecorLevel()
        {
            if (decorLevel == levelSeed) return;
            decorLevel = levelSeed;
            cellDecor.Clear();
            borderDecor.Clear();
        }

        DecorProfile CellProfile(Vector2Int p, int seed)
        {
            CheckDecorLevel();
            if (!cellDecor.TryGetValue(seed, out var d))
            {
                d = new DecorProfile { roadDist = RoadDistance(p), forest = Forest(p), away = AwayFromRoad(p) };
                cellDecor[seed] = d;
            }
            return d;
        }

        DecorProfile BorderProfile(Vector2Int p)
        {
            CheckDecorLevel();
            if (!borderDecor.TryGetValue(p, out var d))
            {
                d = new DecorProfile { roadDist = RoadDistance(p), forest = 1f, away = AwayFromRoad(p) };
                borderDecor[p] = d;
            }
            return d;
        }

        static readonly Dictionary<GameObject[], GameObject[]> undergrowthCache = new Dictionary<GameObject[], GameObject[]>();

        /// <summary>The small decor without anything that is also a tree (the desert's list has palms in it).</summary>
        static GameObject[] Undergrowth(GameObject[] small, GameObject[] trees)
        {
            if (small == null) return null;
            if (undergrowthCache.TryGetValue(small, out var cached)) return cached;
            var list = new List<GameObject>();
            foreach (var g in small) if (g && (trees == null || System.Array.IndexOf(trees, g) < 0)) list.Add(g);
            var arr = list.ToArray();
            undergrowthCache[small] = arr;
            return arr;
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
        /// <summary>
        /// Woodland like the original's: a packed wall of tall, narrow pines over every tile away from the road, set on a
        /// jittered grid so the cones don't sink into each other; the tile beside a road keeps an open verge with a few
        /// small trees on its far half, the next one is half-filled. Tiles at the island's rim grow the tallest trees.
        /// Each tree gets one of a few leaf shades so the forest isn't a single flat colour.
        /// </summary>
        void SpawnTrees(Transform parent, float top, System.Random rnd, GameObject[] trees, int roadDist, float forest, Vector3 away, bool border = false, bool rim = false)
        {
            int grid; float keep, s0, s1, area;
            Vector3 shift = Vector3.zero;
            if (roadDist <= 1) { grid = 2; keep = 0.45f; s0 = 0.32f; s1 = 0.45f; area = 0.42f; shift = away * 0.27f; }
            else if (roadDist == 2) { grid = 3; keep = 0.75f; s0 = 0.4f; s1 = 0.62f; area = 0.84f; shift = away * 0.08f; }
            else { grid = 4; keep = forest > 0.25f || border ? 1f : 0.9f; s0 = 0.5f; s1 = 0.82f; area = 0.96f; }
            if (rim && roadDist > 1) { s0 *= 1.12f; s1 *= 1.18f; }
            float cell = area / grid;
            for (int gx = 0; gx < grid; gx++)
                for (int gz = 0; gz < grid; gz++)
                {
                    if (rnd.NextDouble() > keep) continue;
                    var pos = shift + new Vector3(
                        -area * 0.5f + cell * (gx + 0.5f) + ((float)rnd.NextDouble() - 0.5f) * cell * 0.7f, top,
                        -area * 0.5f + cell * (gz + 0.5f) + ((float)rnd.NextDouble() - 0.5f) * cell * 0.7f);
                    var t = Spawn(trees[rnd.Next(trees.Length)], parent, pos, rnd.Next(360));
                    if (!t) continue;
                    float k = Mathf.Lerp(s0, s1, (float)rnd.NextDouble());
                    // a touch taller than wide: the original's spruces are slim
                    t.transform.localScale = new Vector3(k * 0.92f, k * 1.12f, k * 0.92f);
                    Recolor(t, rnd.Next(LeafShades));
                }
        }

        GameObject CreateCell(Vector2Int p) => CreateCellView(p, board[p]);

        /// <summary>A cell's decoration (road piece, trees, house, ...) for a given tile; also used for card ghosts.</summary>
        GameObject CreateCellView(Vector2Int p, Cell c)
        {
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

            if (c.IsEmpty) return root;   // a hole: nothing to draw (the island mesh leaves it open)
            if (c.IsWater)
            {
                if (set.waterDecor != null && set.waterDecor.Length > 0 && rnd.NextDouble() < 0.45)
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
                UseRoadMaterial(Spawn(set.roadRamp, root.transform, new Vector3(0f, top, 0f), k * 90f));
            }
            else if (GroundMask(c) != 0)
            {
                bool dirt = trail;
                GameObject[] prefabs = dirt
                    ? new[] { set.pathStraight, set.pathBend, set.pathEnd, set.pathT, set.pathCross }
                    : new[] { set.roadStraight, set.roadBend, set.roadEnd, set.roadT, set.roadCross };
                for (int i = 0; i < BaseMasks.Length; i++)
                {
                    int m = BaseMasks[i];
                    bool found = false;
                    for (int k = 0; k < 4; k++)
                    {
                        if (m == GroundMask(c))
                        {
                            if (dirt) TrailPiece(root.transform, GroundMask(c), top);
                            else if (dirtRoad)
                            {
                                DirtRoadPiece(root.transform, p, c, top);
                                if (!c.Bare) DirtRoadPlants(root.transform, p, c, top, new System.Random(c.decorSeed * 3 + 1));
                                if (routeStyle == RouteStyle.Canal) CanalPiece(root.transform, GroundMask(c), top);
                            }
                            else if (routeStyle == RouteStyle.Rail) RailPiece(root.transform, GroundMask(c), top);
                            else UseRoadMaterial(Spawn(prefabs[i], root.transform, new Vector3(0f, top, 0f), k * 90f));
                            found = true; break;
                        }
                        m = DirUtil.RotateMaskCW(m);
                    }
                    if (found) break;
                }
            }
            else if (c.house != 0) HouseDecor(root.transform, c, top);
            else if (!c.isStart && !c.isGoal && !c.Bare)
            {
                // woodland in patches; the road stays the clearest thing on the map because the trees beside it
                // are small and keep to the far side of their tile. Rock / locked tiles look like any other ground
                // (the tiles a bomb has to clear are not marked); boulders are scenery, scattered away from the road.
                var prof = CellProfile(p, c.decorSeed);
                var rockRnd = new System.Random(c.decorSeed * 7 + 5);
                if (prof.roadDist >= 2 && set.lockedDecor != null && set.lockedDecor.Length > 0 && rockRnd.NextDouble() < 0.12)
                    RockCluster(root.transform, top, rockRnd);
                if (trees != null && trees.Length > 0)
                    SpawnTrees(root.transform, top, rnd, trees, prof.roadDist, prof.forest, prof.away,
                        rim: p.x == 0 || p.y == 0 || p.x == board.W - 1 || p.y == board.H - 1);
                // undergrowth: reeds, flowers, mushrooms, logs between the trees (never trees: the desert lists palms there)
                small = Undergrowth(small, trees);
                int nSmall = small != null && small.Length > 0 ? (prof.roadDist <= 1 ? rnd.Next(2) : 1 + rnd.Next(3)) : 0;
                for (int si = 0; si < nSmall; si++)
                {
                    var pos = new Vector3((float)rnd.NextDouble() * 0.8f - 0.4f, top, (float)rnd.NextDouble() * 0.8f - 0.4f);
                    if (prof.roadDist <= 1) pos = new Vector3((float)rnd.NextDouble() * 0.3f - 0.15f, top, (float)rnd.NextDouble() * 0.3f - 0.15f) + prof.away * 0.3f;
                    var s = Spawn(small[rnd.Next(small.Length)], root.transform, pos, rnd.Next(360));
                    if (s) { s.transform.localScale = Vector3.one * (0.6f + (float)rnd.NextDouble() * 0.35f); Recolor(s); }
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

            MechanicDecor(root.transform, p, c, top);

            if (c.crossing && c.HasRoad && !c.isRamp)
                CrossingStripes(root.transform, top - RoadDip(c) + (dirtRoad ? 0.008f : 0.014f));

            if (c.isGoal)
            {
                // planted at the end of the road (just off the car's path), leaning away from the road like the original
                var back = -DirUtil.World(FirstDir(c.roadMask));
                GoalFlag(root.transform, new Vector3(back.x * 0.33f, top - RoadDip(c), back.z * 0.33f) + Side(c.roadMask) * 0.16f, c.vehicle, back);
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
        static readonly Material[] vehicleFlagMats = new Material[4];

        static Material woodMat, knobMat;

        /// <summary>
        /// Finish marker after the original: a tall thin wooden pole planted at the end of the road, leaning a little,
        /// with a big swallow-tail flag in the vehicle's colour at the very top, so it stands out above the trees.
        /// </summary>
        void GoalFlag(Transform parent, Vector3 pos, int vehicle = 0, Vector3 lean = default(Vector3))
        {
            var root = new GameObject("GoalFlag").transform;
            root.SetParent(parent, false);
            root.localPosition = pos;
            if (lean.sqrMagnitude > 0.001f) root.localRotation = Quaternion.AngleAxis(7f, Vector3.Cross(Vector3.up, lean.normalized));
            const float H = 1.36f;
            var wood = Lit(ref woodMat, new Color32(196, 128, 70, 255), 0.2f);
            Prim(PrimitiveType.Cylinder, root, new Vector3(0f, H * 0.5f, 0f), new Vector3(0.042f, H * 0.5f, 0.042f), wood);
            Prim(PrimitiveType.Sphere, root, new Vector3(0f, H + 0.02f, 0f), Vector3.one * 0.07f, Lit(ref knobMat, new Color32(255, 214, 90, 255), 0.5f));
            // the flag always shows its broad side to the player (flying to the right of the screen), whatever the view
            var pivot = new GameObject("FlagPivot").transform;
            pivot.SetParent(root, false);
            pivot.localPosition = new Vector3(0f, H - 0.02f, 0f);
            pivot.gameObject.AddComponent<FaceView>();
            var cloth = new GameObject("Pennant", typeof(MeshFilter), typeof(MeshRenderer));
            cloth.transform.SetParent(pivot, false);
            cloth.GetComponent<MeshFilter>().sharedMesh = SwallowtailMesh();
            int vi = Mathf.Clamp(vehicle, 0, 3);
            var mr = cloth.GetComponent<MeshRenderer>();
            mr.sharedMaterial = Lit(ref vehicleFlagMats[vi], VehicleColor(vi), 0.25f);
            cloth.AddComponent<FlagWave>();
        }

        static Mesh swallowtail;

        /// <summary>Big swallow-tail flag (a rectangle with a V cut into its free end), hanging down from its top edge at the pole.</summary>
        static Mesh SwallowtailMesh()
        {
            if (swallowtail) return swallowtail;
            const float len = 0.56f, h = 0.34f, notch = 0.17f, t = 0.014f;
            // outline, pole side first: top-left, top-right, notch, bottom-right, bottom-left
            var o = new[] { new Vector3(0f, 0f, 0f), new Vector3(len, 0f, 0f), new Vector3(len - notch, -h * 0.5f, 0f), new Vector3(len, -h, 0f), new Vector3(0f, -h, 0f) };
            var v = new List<Vector3>(); var tri = new List<int>();
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2) { int i = v.Count; v.Add(p0); v.Add(p1); v.Add(p2); tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); }
            var f = Vector3.forward * t; var k = Vector3.back * t;
            // faces: fan from the pole side, front and back
            int[][] tris = { new[] { 0, 1, 2 }, new[] { 0, 2, 4 }, new[] { 4, 2, 3 } };
            foreach (var q in tris) { Tri(o[q[0]] + k, o[q[1]] + k, o[q[2]] + k); Tri(o[q[0]] + f, o[q[2]] + f, o[q[1]] + f); }
            // rim
            for (int i = 0; i < o.Length; i++)
            {
                var a = o[i]; var b = o[(i + 1) % o.Length];
                Tri(a + k, a + f, b + f); Tri(a + k, b + f, b + k);
            }
            swallowtail = new Mesh { name = "Swallowtail" };
            swallowtail.SetVertices(v); swallowtail.SetTriangles(tri, 0);
            swallowtail.RecalculateNormals(); swallowtail.RecalculateBounds();
            return swallowtail;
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

            // a tile that keeps going (ice sliding over water) shows up as a chain of moves: from → to → to …
            // merge each chain into one smooth glide so the tile never jumps to its end cell
            var chains = new List<List<Board.Move>>();
            foreach (var m in moves)
            {
                List<Board.Move> into = null;
                foreach (var c in chains) if (!c[c.Count - 1].fellOff && c[c.Count - 1].to == m.from) { into = c; break; }
                if (into != null) into.Add(m); else chains.Add(new List<Board.Move> { m });
            }

            var items = new List<GlideItem>();
            float duration = 0.3f;
            foreach (var c in chains)
            {
                var v = views[c[0].from.x, c[0].from.y];
                if (!v) continue;
                var last = c[c.Count - 1];
                var it = new GlideItem
                {
                    t = v.transform,
                    a = v.transform.localPosition,
                    b = CellPos(last.to) + (last.fellOff ? Vector3.down * 2.5f : Vector3.zero),
                    steps = c.Count,
                    end = last.to,
                    ice = c.Count > 1,
                };
                it.dur = it.ice ? 0.35f + 0.16f * (c.Count - 1) : 0.3f;
                duration = Mathf.Max(duration, it.dur);
                items.Add(it);
            }

            float time = 0f, sprayAt = 0f;
            while (time < duration)
            {
                time += Time.deltaTime;
                foreach (var it in items)
                {
                    if (!it.t) continue;
                    float k = Mathf.Clamp01(time / it.dur);
                    Vector3 pos;
                    if (!it.ice)
                    {
                        float e = Mathf.SmoothStep(0f, 1f, k);
                        pos = Vector3.Lerp(it.a, it.b, e);
                        pos.y += Mathf.Sin(e * Mathf.PI) * lift;
                    }
                    else
                    {
                        // shoved off the bank (quick hop), then a long glide that eases to a stop
                        float e = 1f - Mathf.Pow(1f - k, 2.4f);
                        pos = Vector3.Lerp(it.a, it.b, e);
                        float firstCell = Mathf.Clamp01(e * it.steps);
                        pos.y += Mathf.Sin(firstCell * Mathf.PI) * lift * 0.6f;
                        // a gentle bob on the water while gliding
                        pos.y += Mathf.Sin(k * Mathf.PI * 3f) * 0.015f * (1f - k);
                        if (k < 0.95f && time >= sprayAt)
                        {
                            var dir = (it.b - it.a).normalized;
                            EmitFx(pos + Vector3.up * (TopY(board[it.end]) * 0.5f) - dir * 0.48f, (Vector3.up - dir).normalized, new Color(0.82f, 0.95f, 1f), 3, 0.12f, 0.7f, 0.35f, 0.5f, 0.25f);
                        }
                    }
                    it.t.localPosition = pos;
                    if (it.ice && k >= 1f && !it.landed)
                    {
                        it.landed = true;
                        EmitFx(CellPos(it.end) + Vector3.up * (TopY(board[it.end]) * 0.5f), Vector3.zero, new Color(0.82f, 0.95f, 1f), 10, 0.18f, 1f, 0.45f, 0.7f, 0.3f);
                    }
                }
                if (time >= sprayAt) sprayAt = time + 0.05f;
                yield return null;
            }
            RebuildAll();
        }

        class GlideItem
        {
            public Transform t;
            public Vector3 a, b;
            public int steps;
            public float dur;
            public bool ice, landed;
            public Vector2Int end;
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
        // ------------------------------------------------------------ dirt trails
        bool trail;
        public void SetTrail(bool on) => trail = on;
        bool dirtRoad;
        /// <summary>Car levels on sandy maps: a wide dirt road (like the original's desert) instead of asphalt.</summary>
        public void SetDirtRoad(bool on) => dirtRoad = on;
        readonly Dictionary<string, Mesh> dirtRoadMeshes = new Dictionary<string, Mesh>();

        // Sunken dirt road, after the original's desert: the tile's ground is cut away (TerrainBuilder.SoftDip) and this
        // low-poly piece rebuilds it — flat sand at ground level, angular faceted banks dropping to a packed-dirt floor,
        // a scatter of dry chips. Neighbours are read so the trench runs on into the next road tile, is closed off where
        // the road stops, and the island rim keeps its bevelled edge.
        const float DirtFloor = 0.25f, DirtWallEnd = 0.345f;
        const int DirtGrid = 16;

        /// <summary>Distance from a tile-local point to the road's centre line for the given road mask.</summary>
        static float RoadDistance(Vector3 p, int mask)
        {
            int n = 0; Vector3 d0 = Vector3.zero, d1 = Vector3.zero;
            for (int d = 0; d < 4; d++) if ((mask & (1 << d)) != 0) { if (n == 0) d0 = DirUtil.World((Dir)d); else d1 = DirUtil.World((Dir)d); n++; }
            if (n == 2 && Vector3.Dot(d0, d1) > -0.5f)
            {
                var corner = (d0 + d1) * 0.5f;
                var q = p - corner; q.y = 0f;
                return Mathf.Abs(q.magnitude - 0.5f);
            }
            if (n == 2) return DistSeg(p, d0 * 0.5f, d1 * 0.5f);
            float best = float.MaxValue;
            for (int d = 0; d < 4; d++)
                if ((mask & (1 << d)) != 0) best = Mathf.Min(best, DistSeg(p, Vector3.zero, DirUtil.World((Dir)d) * 0.5f));
            return best;
        }

        static float DistSeg(Vector3 p, Vector3 a, Vector3 b)
        {
            var ab = b - a; ab.y = 0f; var ap = p - a; ap.y = 0f;
            float t = Mathf.Clamp01(Vector3.Dot(ap, ab) / Mathf.Max(1e-5f, ab.sqrMagnitude));
            var c = a + ab * t; c.y = 0f; var pp = p; pp.y = 0f;
            return Vector3.Distance(pp, c);
        }

        static float Hash01(int a, int b, int c)
        {
            unchecked
            {
                int h = a * 73856093 ^ b * 19349663 ^ c * 83492791;
                h = (h << 13) ^ h;
                return ((h * (h * h * 15731 + 789221) + 1376312589) & 0x7fffffff) / 2147483647f;
            }
        }

        // edge states of a dirt tile: 0 plain ground, 1 trench runs on, 2 lower neighbour (rim), 3 trench closed off
        int[] DirtEdges(Vector2Int p, Cell c)
        {
            var e = new int[4];
            for (int s = 0; s < 4; s++)
            {
                var q = p + DirUtil.Delta[s];
                int qh = ShownHeight(q);
                bool road = (c.Mask & DirUtil.Bit((Dir)s)) != 0;
                if (qh < c.height) { e[s] = 2; continue; }
                if (!road) { e[s] = 0; continue; }
                bool cont = shown.InBounds(q) && qh == c.height && RoadDip(shown[q]) > 0f && (shown[q].Mask & DirUtil.Bit(DirUtil.Opp((Dir)s))) != 0;
                e[s] = cont ? 1 : 3;
            }
            return e;
        }

        // ---- the original's desert road: a wide, flat, muted channel with a polygonal outline and steep low banks,
        //      cut into faceted sand mounds; dry leaf litter gathers in clumps along the bank tops

        /// <summary>Half width of the channel at q: wide, varying per tile, pinned to a fixed width at the tile border so tiles join.</summary>
        static float DirtHalfWidth(Vector3 q, int seed)
        {
            float bd = Mathf.Min(0.5f - Mathf.Abs(q.x), 0.5f - Mathf.Abs(q.z));
            float pin = Mathf.Clamp01(bd / 0.18f);
            // coarse value noise (cells of 0.25) with linear blending: straight runs and sharp corners in the outline
            // zigzag edge, like the original: value noise on a fine lattice blended linearly, so the outline runs in
            // short straight stretches that kink in and out at irregular corners
            // long straight runs (lattice of ~0.33 tile), only a few kinks per tile, like the original
            float gx = (q.x + 0.5f) * 3f, gz = (q.z + 0.5f) * 3f;
            int ix = Mathf.FloorToInt(gx), iz = Mathf.FloorToInt(gz);
            float fx = gx - ix, fz = gz - iz;
            float n00 = Hash01(seed, ix, iz), n10 = Hash01(seed, ix + 1, iz), n01 = Hash01(seed, ix, iz + 1), n11 = Hash01(seed, ix + 1, iz + 1);
            float n = Mathf.Lerp(Mathf.Lerp(n00, n10, fx), Mathf.Lerp(n01, n11, fx), fz) - 0.5f;
            // a slower swell on top so the width also wanders a little
            float swell = Mathf.Sin(seed * 0.7f + q.x * 4.1f + q.z * 2.3f) * 0.5f;
            return 0.33f + (n * 0.11f + swell * 0.02f) * pin;
        }

        /// <summary>Negative inside the channel floor, positive on the sand.</summary>
        static float DirtField(Vector3 q, int mask, int seed) => RoadDistance(q, mask) - DirtHalfWidth(q, seed);

        static int DirtSeed(Vector2Int p, int mask) => mask * 31 + ((p.x * 7 + p.y * 13) & 3) * 7 + 3;

        Mesh DirtRoadMesh(Vector2Int p, Cell c)
        {
            int mask = c.Mask;
            var edges = DirtEdges(p, c);
            int parity = (p.x + p.y) & 1;
            int variant = ((p.x * 7 + p.y * 13) & 3);
            string key = mask + "_" + parity + "_" + variant + "_" + edges[0] + edges[1] + edges[2] + edges[3] + (theme ? theme.name : "");
            if (dirtRoadMeshes.TryGetValue(key, out var cached) && cached) return cached;

            var pal = palette;
            float D = DirtDepth, B = TerrainBuilder.Bevel;
            Color ground = (parity == 0 ? pal.groundA : pal.groundB).linear;
            Color dirt = (theme ? theme.dirtColor : new Color(0.66f, 0.63f, 0.47f)).linear;
            Color crease = (theme ? theme.dirtDarkColor : new Color(0.5f, 0.42f, 0.3f)).linear;
            Color wallCol = Color.Lerp(ground, dirt, 0.15f);
            Color edgeCol = pal.edge.linear, lipCol = pal.lip.linear;
            int seed = DirtSeed(p, mask);
            float floorY = -D + 0.004f;

            const int N = 20;
            float step = 1f / N;
            var gp = new Vector3[N + 1, N + 1];
            var gf = new float[N + 1, N + 1];
            for (int z = 0; z <= N; z++)
                for (int x = 0; x <= N; x++)
                {
                    var q = new Vector3(x * step - 0.5f, 0f, z * step - 0.5f);
                    bool border = x == 0 || z == 0 || x == N || z == N;
                    float fq = DirtField(q, mask, seed);
                    // faceted sand mounds away from the channel, flat at the tile border
                    float bd = Mathf.Min(0.5f - Mathf.Abs(q.x), 0.5f - Mathf.Abs(q.z));
                    float mound = 0f;   // flat sand layer
                    float g = mound;
                    if (x == 0 && edges[3] == 2 || x == N && edges[1] == 2 || z == 0 && edges[2] == 2 || z == N && edges[0] == 2) g = -B;
                    // flush with the island at the tile edge (a raised edge shows as a hairline step between blocks),
                    // a hair above it inside so the sand never z-fights with the sunken terrain below
                    q.y = g + (border ? 0f : 0.003f);
                    gp[x, z] = q; gf[x, z] = fq;
                }

            var v = new List<Vector3>(); var col = new List<Color>(); var nrm = new List<Vector3>(); var tri = new List<int>();
            void Tri(Vector3 p0, Vector3 p1, Vector3 p2, Color cc)
            {
                var n = Vector3.Cross(p1 - p0, p2 - p0);
                if (n.sqrMagnitude < 1e-14f) return;
                n.Normalize();
                if (n.y < -0.2f) { var t = p1; p1 = p2; p2 = t; n = -n; }
                int o = v.Count;
                v.Add(p0); v.Add(p1); v.Add(p2);
                nrm.Add(n); nrm.Add(n); nrm.Add(n);
                col.Add(cc); col.Add(cc); col.Add(cc);
                tri.Add(o); tri.Add(o + 1); tri.Add(o + 2);
            }
            void Fan(List<Vector3> poly, Color cc) { for (int i = 1; i + 1 < poly.Count; i++) Tri(poly[0], poly[i], poly[i + 1], cc); }
            Color Floor(Vector3 a0)
            {
                var cc = dirt;
                cc.a = 0f; return cc;
            }
            Color Sand(Vector3 p0, Vector3 p1, Vector3 p2, bool rim)
            {
                float cy = (p0.y + p1.y + p2.y) / 3f;
                if (rim && cy < -0.01f) return edgeCol;
                var cc = ground; cc.a = 1f; return cc;
            }

            // clip each grid triangle by the channel outline: floor part, sand part, and a steep bank wall on the cut
            void ClipTri(Vector3 p0, float f0, Vector3 p1, float f1, Vector3 p2, float f2, bool rim)
            {
                var P = new[] { p0, p1, p2 }; var F = new[] { f0, f1, f2 };
                var inside = new List<Vector3>(); var outside = new List<Vector3>(); var cut = new List<Vector3>();
                for (int i = 0; i < 3; i++)
                {
                    int j = (i + 1) % 3;
                    Vector3 a0 = P[i], a1 = P[j]; float fa = F[i], fb = F[j];
                    if (fa < 0f) inside.Add(new Vector3(a0.x, floorY, a0.z)); else outside.Add(a0);
                    if ((fa < 0f) != (fb < 0f))
                    {
                        float t = fa / (fa - fb);
                        var x = Vector3.Lerp(a0, a1, t);          // y = interpolated sand height
                        inside.Add(new Vector3(x.x, floorY, x.z));
                        outside.Add(x);
                        cut.Add(x);
                    }
                }
                if (inside.Count >= 3) { var c0 = (inside[0] + inside[1] + inside[2]) / 3f; Fan(inside, Floor(c0)); }
                if (outside.Count >= 3)
                    for (int i = 1; i + 1 < outside.Count; i++) Tri(outside[0], outside[i], outside[i + 1], Sand(outside[0], outside[i], outside[i + 1], rim));
                if (cut.Count == 2)
                {
                    Vector3 a0 = cut[0], a1 = cut[1];
                    var wc = wallCol; wc.a = 0f;
                    // the sand layer's edge is tucked in a little at its foot: the step reads as one flat layer laid over the road
                    var midA = (a0 + a1) * 0.5f;
                    var outDir = (new Vector3(midA.x, 0f, midA.z) - ClosestOnRoad(midA, mask)).normalized;
                    var fa0 = new Vector3(a0.x, floorY, a0.z) + outDir * 0.014f; var fa1 = new Vector3(a1.x, floorY, a1.z) + outDir * 0.014f;
                    // wall: sand edge down to the floor
                    int o = v.Count;
                    var n = Vector3.Cross(a1 - a0, fa0 - a0); if (n.sqrMagnitude > 1e-12f) n.Normalize(); else n = Vector3.up;
                    v.Add(a0); v.Add(a1); v.Add(fa1); v.Add(fa0);
                    for (int k = 0; k < 4; k++) { nrm.Add(n); col.Add(wc); }
                    tri.Add(o); tri.Add(o + 1); tri.Add(o + 2); tri.Add(o); tri.Add(o + 2); tri.Add(o + 3);
                    tri.Add(o); tri.Add(o + 2); tri.Add(o + 1); tri.Add(o); tri.Add(o + 3); tri.Add(o + 2);
                    // thin dark crease along the foot of the bank
                    var inward = -outDir * 0.026f;
                    fa0 = new Vector3(a0.x, floorY, a0.z); fa1 = new Vector3(a1.x, floorY, a1.z);
                    var cc = crease; cc.a = 0f;
                    var k0 = fa0 + Vector3.up * 0.001f; var k1 = fa1 + Vector3.up * 0.001f;
                    Tri(k0, k1, k1 + inward, cc); Tri(k0, k1 + inward, k0 + inward, cc);
                    // floor continues in under the overhang
                    var u0 = k0 + outDir * 0.016f; var u1 = k1 + outDir * 0.016f;
                    Tri(k0, u1, k1, cc); Tri(k0, u0, u1, cc);
                }
            }

            for (int z = 0; z < N; z++)
                for (int x = 0; x < N; x++)
                {
                    bool rim = x == 0 && edges[3] == 2 || x == N - 1 && edges[1] == 2 || z == 0 && edges[2] == 2 || z == N - 1 && edges[0] == 2;
                    Vector3 p00 = gp[x, z], p10 = gp[x + 1, z], p01 = gp[x, z + 1], p11 = gp[x + 1, z + 1];
                    float f00 = gf[x, z], f10 = gf[x + 1, z], f01 = gf[x, z + 1], f11 = gf[x + 1, z + 1];
                    if (((x + z + variant) & 1) == 0)
                    {
                        ClipTri(p00, f00, p01, f01, p11, f11, rim);
                        ClipTri(p00, f00, p11, f11, p10, f10, rim);
                    }
                    else
                    {
                        ClipTri(p00, f00, p01, f01, p10, f10, rim);
                        ClipTri(p10, f10, p01, f01, p11, f11, rim);
                    }
                }

            // border: skirts on every side (hidden in place, close the piece when lifted / on the rim), caps where the channel stops
            for (int sd = 0; sd < 4; sd++)
            {
                Vector3 outward = DirUtil.World((Dir)sd);
                for (int i = 0; i < N; i++)
                {
                    Vector3 e0, e1; float h0, h1;
                    if (sd == 0) { e0 = gp[i, N]; e1 = gp[i + 1, N]; h0 = gf[i, N]; h1 = gf[i + 1, N]; }
                    else if (sd == 2) { e0 = gp[i + 1, 0]; e1 = gp[i, 0]; h0 = gf[i + 1, 0]; h1 = gf[i, 0]; }
                    else if (sd == 1) { e0 = gp[N, i + 1]; e1 = gp[N, i]; h0 = gf[N, i + 1]; h1 = gf[N, i]; }
                    else { e0 = gp[0, i]; e1 = gp[0, i + 1]; h0 = gf[0, i]; h1 = gf[0, i + 1]; }
                    // split the border segment where the channel outline crosses it
                    var pieces = new List<(Vector3 a, Vector3 b, bool inFloor)>();
                    if ((h0 < 0f) == (h1 < 0f)) pieces.Add((e0, e1, h0 < 0f));
                    else
                    {
                        float t = h0 / (h0 - h1); var m = Vector3.Lerp(e0, e1, t);
                        pieces.Add((e0, m, h0 < 0f)); pieces.Add((m, e1, h1 < 0f));
                    }
                    foreach (var pc in pieces)
                    {
                        // skirts stop a hair below the surface so their dark lip colour never peeks out (or casts a
                        // hairline shadow) between this tile and its neighbour
                        float ya = pc.inFloor ? floorY : pc.a.y - 0.004f, yb = pc.inFloor ? floorY : pc.b.y - 0.004f;
                        var ta = new Vector3(pc.a.x, ya, pc.a.z); var tb = new Vector3(pc.b.x, yb, pc.b.z);
                        float bot = -D - B - 0.01f;
                        AddWall(ta, tb, new Vector3(tb.x, bot, tb.z), new Vector3(ta.x, bot, ta.z), outward, lipCol, v, col, nrm, tri);
                        if (edges[sd] == 3 && pc.inFloor)
                        {
                            var wc = wallCol; wc.a = 0f;
                            AddWall(new Vector3(ta.x, 0.003f, ta.z), new Vector3(tb.x, 0.003f, tb.z), tb, ta, -outward, wc, v, col, nrm, tri);
                        }
                    }
                }
            }

            // dry leaf litter: dense clumps of pale chips along the bank tops, a few loose ones on the sand
            var rnd = new System.Random(seed * 101 + parity * 7 + variant);
            int clumps = 2 + rnd.Next(2);
            for (int ci = 0; ci < clumps; ci++)
            {
                // find a spot just outside the channel
                Vector3 centre = Vector3.zero; bool found = false;
                for (int tries = 0; tries < 20 && !found; tries++)
                {
                    var q = new Vector3((float)rnd.NextDouble() - 0.5f, 0f, (float)rnd.NextDouble() - 0.5f) * 0.9f;
                    float fq = DirtField(q, mask, seed);
                    if (fq > 0.07f && fq < 0.3f) { centre = q; found = true; }
                }
                if (!found) continue;
                int chips = 12 + rnd.Next(10);
                for (int k = 0; k < chips; k++)
                {
                    float r = (float)rnd.NextDouble(); r *= r;
                    float ang0 = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    var q = centre + new Vector3(Mathf.Cos(ang0), 0f, Mathf.Sin(ang0)) * r * 0.1f;
                    if (Mathf.Abs(q.x) > 0.48f || Mathf.Abs(q.z) > 0.48f) continue;
                    bool onFloor = DirtField(q, mask, seed) < 0f;
                    float y = (onFloor ? floorY : 0.003f) + 0.006f + (float)rnd.NextDouble() * 0.012f;
                    float sz = 0.02f + (float)rnd.NextDouble() * 0.028f;
                    float ang = (float)rnd.NextDouble() * Mathf.PI * 2f;
                    var c0 = q + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * sz;
                    var c1 = q + new Vector3(Mathf.Cos(ang + 2.5f), 0f, Mathf.Sin(ang + 2.5f)) * sz * 0.5f;
                    var c2 = q + new Vector3(Mathf.Cos(ang + 3.8f), 0f, Mathf.Sin(ang + 3.8f)) * sz * 0.6f;
                    c0.y = y + (float)rnd.NextDouble() * 0.018f; c1.y = y; c2.y = y + (float)rnd.NextDouble() * 0.01f;
                    double pick = rnd.NextDouble();
                    Color cc = pick < 0.4 ? new Color(0.99f, 0.95f, 0.84f) : pick < 0.75 ? new Color(0.95f, 0.84f, 0.62f) : pick < 0.93 ? new Color(0.88f, 0.68f, 0.42f) : new Color(0.85f, 0.42f, 0.22f);
                    cc = cc.linear; cc.a = 0f;
                    Tri(c0, c1, c2, cc);
                }
            }

            var mesh = new Mesh { name = "DirtRoad_" + key };
            mesh.SetVertices(v); mesh.SetNormals(nrm); mesh.SetColors(col); mesh.SetTriangles(tri, 0);
            mesh.RecalculateBounds();
            dirtRoadMeshes[key] = mesh;
            return mesh;
        }

        /// <summary>Nearest point on the road's centre line (for the crease's inward direction).</summary>
        static Vector3 ClosestOnRoad(Vector3 p, int mask)
        {
            int n = 0; Vector3 d0 = Vector3.zero, d1 = Vector3.zero;
            for (int d = 0; d < 4; d++) if ((mask & (1 << d)) != 0) { if (n == 0) d0 = DirUtil.World((Dir)d); else d1 = DirUtil.World((Dir)d); n++; }
            var pp = new Vector3(p.x, 0f, p.z);
            if (n == 2 && Vector3.Dot(d0, d1) > -0.5f)
            {
                var corner = (d0 + d1) * 0.5f;
                var dir = (pp - corner); if (dir.sqrMagnitude < 1e-8f) dir = -corner;
                return corner + dir.normalized * 0.5f;
            }
            Vector3 best = Vector3.zero; float bd = float.MaxValue;
            System.Action<Vector3, Vector3> Seg = (a0, a1) =>
            {
                var ab = a1 - a0; float t = Mathf.Clamp01(Vector3.Dot(pp - a0, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                var cpt = a0 + ab * t; float dd = (pp - cpt).sqrMagnitude;
                if (dd < bd) { bd = dd; best = cpt; }
            };
            if (n == 2) Seg(d0 * 0.5f, d1 * 0.5f);
            else for (int d = 0; d < 4; d++) if ((mask & (1 << d)) != 0) Seg(Vector3.zero, DirUtil.World((Dir)d) * 0.5f);
            return best;
        }

        /// <summary>Small palms / ferns growing right at the edge of the channel, casting shade onto it.</summary>
        void DirtRoadPlants(Transform parent, Vector2Int p, Cell c, float top, System.Random rnd)
        {
            var treeSet = theme && theme.trees != null && theme.trees.Length > 0 ? theme.trees : set.trees;
            // low undergrowth only (no palms crowding the road), at most one per tile
            var trees = Undergrowth(theme && theme.smallDecor != null && theme.smallDecor.Length > 0 ? theme.smallDecor : set.smallDecor, treeSet);
            if (trees == null || trees.Length == 0) return;
            int seed = DirtSeed(p, c.Mask);
            int want = rnd.NextDouble() < 0.4 ? 1 : 0;
            for (int i = 0, tries = 0; i < want && tries < 24; tries++)
            {
                var q = new Vector3((float)rnd.NextDouble() - 0.5f, 0f, (float)rnd.NextDouble() - 0.5f) * 0.86f;
                float fq = DirtField(q, c.Mask, seed);
                if (fq < 0.05f || fq > 0.2f) continue;
                var t = Spawn(trees[rnd.Next(trees.Length)], parent, new Vector3(q.x, top, q.z), rnd.Next(360));
                if (t) { t.name = "Plant"; t.transform.localScale = Vector3.one * (0.5f + (float)rnd.NextDouble() * 0.2f); Recolor(t); }
                i++;
            }
        }

        static void AddWall(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n, Color cc,
                            List<Vector3> v, List<Color> col, List<Vector3> nrm, List<int> tri)
        {
            int o = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (int i = 0; i < 4; i++) { nrm.Add(n); col.Add(cc); }
            tri.Add(o); tri.Add(o + 1); tri.Add(o + 2); tri.Add(o); tri.Add(o + 2); tri.Add(o + 3);
            tri.Add(o); tri.Add(o + 2); tri.Add(o + 1); tri.Add(o); tri.Add(o + 3); tri.Add(o + 2);
        }

        void DirtRoadPiece(Transform parent, Vector2Int p, Cell c, float top)
        {
            var go = new GameObject("road-dirt", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, top, 0f);
            go.GetComponent<MeshFilter>().sharedMesh = DirtRoadMesh(p, c);
            var mr = go.GetComponent<MeshRenderer>();
            // the island's own material: same shading and sand pattern (vertex alpha keeps the pattern off the dirt)
            mr.sharedMaterial = terrainMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            mr.receiveShadows = true;
        }

        /// <summary>A dirt tile's trench ends and rim skirts depend on its neighbours: rebuild the pieces around p.</summary>
        void RefreshDirtAround(Vector2Int p)
        {
            if (!dirtRoad || views == null) return;
            for (int sd = 0; sd < 4; sd++)
            {
                var q = p + DirUtil.Delta[sd];
                if (!shown.InBounds(q) || !views[q.x, q.y]) continue;
                var cellT = views[q.x, q.y].transform;
                // every current piece goes (Destroy is deferred: a second refresh in the same frame must not find the
                // dying piece and leave the one built a moment ago — with stale edges — behind)
                var olds = new List<Transform>();
                foreach (Transform ch in cellT) if (ch.name == "road-dirt") olds.Add(ch);
                if (olds.Count == 0) continue;
                var c = shown[q];
                var top = olds[0].localPosition.y;
                var sc = olds[0].localScale;
                foreach (var ot in olds) { ot.name = "road-dirt-old"; ot.gameObject.SetActive(false); Destroy(ot.gameObject); }
                DirtRoadPiece(cellT, q, c, top);
                // keep the pop-in scale if the intro is still running
                foreach (Transform ch in cellT) if (ch.name == "road-dirt") ch.localScale = sc;
            }
        }
        public bool IsTrail => trail;
        static readonly Dictionary<Mesh, Mesh> trailMeshes = new Dictionary<Mesh, Mesh>();
        readonly Dictionary<string, Material> trailMats = new Dictionary<string, Material>();

        /// <summary>A Kenney path tile without its own grass (the island's ground shows instead), dirt in the theme's colours.</summary>
        void MakeTrail(GameObject go)
        {
            if (!go) return;
            foreach (var mf in go.GetComponentsInChildren<MeshFilter>())
            {
                var mr = mf.GetComponent<MeshRenderer>();
                var src = mf.sharedMesh;
                if (!src || !mr) continue;
                var mats = mr.sharedMaterials;
                if (!trailMeshes.TryGetValue(src, out var m))
                {
                    m = Instantiate(src);
                    for (int i = 0; i < m.subMeshCount && i < mats.Length; i++)
                        if (mats[i] && mats[i].name.ToLowerInvariant().Contains("grass")) m.SetTriangles(new int[0], i);
                    trailMeshes[src] = m;
                }
                mf.sharedMesh = m;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (!mats[i]) continue;
                    string n = mats[i].name.ToLowerInvariant();
                    if (!n.Contains("dirt")) continue;
                    string key = n + (theme ? theme.name : "");
                    if (!trailMats.TryGetValue(key, out var tm))
                    {
                        tm = new Material(mats[i]) { name = mats[i].name + "_trail" };
                        tm.color = theme ? (n.Contains("dark") ? theme.dirtDarkColor : theme.dirtColor) : mats[i].color;
                        tm.enableInstancing = true;
                        trailMats[key] = tm;
                    }
                    mats[i] = tm;
                }
                mr.sharedMaterials = mats;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // a soft dirt trail drawn along the same centre line the animal walks: lighter dirt over a darker edge,
        // straight through, a quarter circle on bends, rounded at dead ends and junctions
        static readonly Dictionary<int, Mesh> trailPieceMeshes = new Dictionary<int, Mesh>();

        /// <param name="t0">Exact direction at the first point (a curve's end must meet the tile edge square on, or wide
        /// ribbons leave a wedge-shaped gap to the next tile); same for t1 at the last point.</param>
        static void Ribbon(List<Vector3> line, float w, float y, List<Vector3> v, List<int> tri, Vector3? t0 = null, Vector3? t1 = null)
        {
            for (int i = 0; i < line.Count - 1; i++)
            {
                var a = line[i]; var b = line[i + 1];
                var ta = (i > 0 ? b - line[i - 1] : (t0 ?? b - a)); ta.y = 0f; ta.Normalize();
                var tb = (i + 2 < line.Count ? line[i + 2] - a : (t1 ?? b - a)); tb.y = 0f; tb.Normalize();
                var na = new Vector3(-ta.z, 0f, ta.x) * (w * 0.5f);
                var nb = new Vector3(-tb.z, 0f, tb.x) * (w * 0.5f);
                int o = v.Count;
                v.Add(a - na + Vector3.up * y); v.Add(a + na + Vector3.up * y); v.Add(b + nb + Vector3.up * y); v.Add(b - nb + Vector3.up * y);
                tri.Add(o); tri.Add(o + 1); tri.Add(o + 2); tri.Add(o); tri.Add(o + 2); tri.Add(o + 3);
                tri.Add(o); tri.Add(o + 2); tri.Add(o + 1); tri.Add(o); tri.Add(o + 3); tri.Add(o + 2);   // double-sided
            }
        }

        static void Disc(float r, float y, List<Vector3> v, List<int> tri)
        {
            int o = v.Count; v.Add(Vector3.up * y);
            const int n = 14;
            for (int i = 0; i <= n; i++) { float a = i / (float)n * Mathf.PI * 2f; v.Add(new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r)); }
            for (int i = 0; i < n; i++) { tri.Add(o); tri.Add(o + 1 + i); tri.Add(o + 2 + i); tri.Add(o); tri.Add(o + 2 + i); tri.Add(o + 1 + i); }
        }

        static Mesh TrailMesh(int mask)
        {
            if (trailPieceMeshes.TryGetValue(mask, out var cached)) return cached;
            var dirs = new List<Vector3>();
            for (int d = 0; d < 4; d++) if ((mask & (1 << d)) != 0) dirs.Add(DirUtil.World((Dir)d));
            var lines = new List<List<Vector3>>();
            bool disc = false;
            Vector3? arcIn = null, arcOut = null;   // exact end directions of a bend
            if (dirs.Count == 2 && Vector3.Dot(dirs[0], dirs[1]) < -0.5f) lines.Add(new List<Vector3> { dirs[0] * 0.5f, dirs[1] * 0.5f });
            else if (dirs.Count == 2)
            {
                var corner = (dirs[0] + dirs[1]) * 0.5f;
                Vector3 s0 = dirs[0] * 0.5f - corner, s1 = dirs[1] * 0.5f - corner;
                var arc = new List<Vector3>();
                for (int k = 0; k <= 16; k++) arc.Add(corner + Vector3.Slerp(s0, s1, k / 16f));
                lines.Add(arc);
                arcIn = -dirs[0]; arcOut = dirs[1];
            }
            else { foreach (var d in dirs) lines.Add(new List<Vector3> { Vector3.zero, d * 0.5f }); disc = true; }
            var mesh = new Mesh { name = "Trail_" + mask };
            var v = new List<Vector3>(); var dark = new List<int>(); var light = new List<int>();
            // as wide as the asphalt road (it was a narrow footpath)
            foreach (var l in lines) Ribbon(l, 0.86f, 0.006f, v, dark, arcIn, arcOut);
            if (disc) Disc(0.43f, 0.006f, v, dark);
            foreach (var l in lines) Ribbon(l, 0.72f, 0.012f, v, light, arcIn, arcOut);
            if (disc) Disc(0.36f, 0.012f, v, light);
            mesh.SetVertices(v);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(dark, 0); mesh.SetTriangles(light, 1);
            var nrm = new Vector3[v.Count]; for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
            mesh.normals = nrm;
            mesh.RecalculateBounds();
            trailPieceMeshes[mask] = mesh;
            return mesh;
        }

        Material TrailMat(bool darkEdge)
        {
            string key = (darkEdge ? "dark" : "dirt") + (theme ? theme.name : "");
            if (!trailMats.TryGetValue(key, out var m))
            {
                m = new Material(terrainMat.shader.name.Contains("VertexColor") && false ? terrainMat : new Material(Shader.Find("Standard"))) { name = "Trail_" + key };
                m.color = theme ? (darkEdge ? theme.dirtDarkColor : theme.dirtColor) : new Color(0.6f, 0.45f, 0.3f);
                m.SetFloat("_Glossiness", 0.05f);
                m.enableInstancing = true;
                trailMats[key] = m;
            }
            return m;
        }

        void TrailPiece(Transform parent, int mask, float top)
        {
            var go = new GameObject("road-trail", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, top, 0f);
            go.GetComponent<MeshFilter>().sharedMesh = TrailMesh(mask);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { TrailMat(true), TrailMat(false) };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------ intro: decor appears after the map
        class PopItem { public Transform t; public Vector3 scale, pos; public int cat; public Vector2Int cell; }
        readonly List<PopItem> popItems = new List<PopItem>();

        /// <summary>Hides every object standing on the map (roads, signs, flag, car, trees...) so the bare island shows first.</summary>
        /// <param name="keepScenery">Level change: the trees and the road ride in on their tiles (as in the original) and only
        /// the flags / signs and the vehicles pop in once the island has landed.</param>
        public void HideDecor(bool keepScenery = false)
        {
            popItems.Clear();
            foreach (var p in DrawnCells())
            {
                var v = ViewAt(p);
                if (!v) continue;
                foreach (Transform ch in v.transform)
                {
                    string n = ch.name;
                    if (n == "Slab" || n == "Piece" || n == "Block" || n == "Blades" || n == "Car") continue;
                    int cat = n.StartsWith("road") ? 0 : (n.Contains("Flag") || n.Contains("sign") || n.Contains("Sign")) ? 1 : 3;
                    if (keepScenery && (cat == 0 || cat == 3)) continue;
                    popItems.Add(new PopItem { t = ch, scale = ch.localScale, pos = ch.localPosition, cat = cat, cell = p });
                    ch.localScale = Vector3.zero;
                }
            }
            foreach (var car in FindCars())
            {
                var cc = new Vector2Int(Mathf.RoundToInt(car.localPosition.x), Mathf.RoundToInt(car.localPosition.z));
                popItems.Add(new PopItem { t = car, scale = car.localScale, pos = car.localPosition, cat = 2, cell = cc });
                car.localScale = Vector3.zero;
            }
        }

        /// <summary>
        /// The original's level build-up: the road is laid tile by tile from the start, then the sign, flag and car
        /// drop in, while the forest grows outward from the middle of the map.
        /// </summary>
        public IEnumerator PopInDecor()
        {
            if (popItems.Count == 0) yield break;
            Vector2Int start = Vector2Int.zero;
            board.FindStartGoal(out start, out _);
            var center = new Vector2(board.W - 1, board.H - 1) * 0.5f;
            float roadEnd = 0f;
            var rnd = new System.Random(levelSeed * 7 + 1);
            var delays = new float[popItems.Count];
            for (int i = 0; i < popItems.Count; i++)
                if (popItems[i].cat == 0)
                {
                    var d = popItems[i].cell - start;
                    delays[i] = (Mathf.Abs(d.x) + Mathf.Abs(d.y)) * 0.05f;
                    roadEnd = Mathf.Max(roadEnd, delays[i]);
                }
            for (int i = 0; i < popItems.Count; i++)
            {
                var it = popItems[i];
                if (it.cat == 1) delays[i] = roadEnd + 0.12f;
                else if (it.cat == 2) delays[i] = roadEnd + 0.22f;
                else if (it.cat == 3) delays[i] = 0.1f + Vector2.Distance(it.cell, center) * 0.06f + (float)rnd.NextDouble() * 0.18f;
            }
            float total = 0f;
            for (int i = 0; i < popItems.Count; i++) total = Mathf.Max(total, delays[i] + 0.4f);
            bool carLanded = false;
            for (float time = 0f; time < total;)
            {
                time += Mathf.Min(Time.deltaTime, 1f / 30f);
                for (int i = 0; i < popItems.Count; i++)
                {
                    var it = popItems[i];
                    if (!it.t) continue;
                    float dur = it.cat == 3 ? 0.32f : it.cat == 2 ? 0.36f : 0.24f;
                    float k = Mathf.Clamp01((time - delays[i]) / dur);
                    if (k <= 0f) { it.t.localScale = Vector3.zero; continue; }
                    float e = EaseOutBack(k);
                    if (it.cat == 3)
                    {
                        // trees grow up out of the ground with a little overshoot
                        it.t.localScale = new Vector3(it.scale.x * Mathf.Min(1f, k * 1.6f), it.scale.y * e, it.scale.z * Mathf.Min(1f, k * 1.6f));
                    }
                    else
                    {
                        // road tiles, signs and the car drop in from above and settle
                        it.t.localScale = it.scale * Mathf.Min(1f, k * 1.8f);
                        float drop = (1f - k) * (1f - k) * (it.cat == 2 ? 1.4f : 0.6f);
                        it.t.localPosition = it.pos + Vector3.up * drop;
                        if (it.cat == 2 && !carLanded && k >= 1f) { carLanded = true; SfxPlayer.Play(Sfx.ToolLand); SpawnRing(it.pos + Vector3.up * 0.03f, new Color(1f, 1f, 1f, 0.6f), 1.6f, 0.35f); }
                    }
                }
                yield return null;
            }
            foreach (var it in popItems) if (it.t) { it.t.localScale = it.scale; it.t.localPosition = it.pos; }
            popItems.Clear();
        }

        static Dir DirBetween(Vector2Int from, Vector2Int to)
        {
            var d = to - from;
            for (int k = 0; k < 4; k++) if (DirUtil.Delta[k] == d) return (Dir)k;
            return Dir.N;
        }

        /// <summary>
        /// Points along the road through the given cells, following the road pieces themselves: straight through
        /// straight tiles, a quarter circle around the inner corner on bends (the old centre-to-edge polyline cut
        /// across every bend).
        /// </summary>
        public List<Vector3> RoutePoints(List<Vector2Int> path)
        {
            var pts = new List<Vector3>();
            for (int i = 0; i < path.Count; i++)
            {
                var c = board[path[i]];
                var cp = CellPos(path[i]);
                float dip = RoadDip(c);
                float cy = TopY(c) - dip + (c.isRamp ? HeightUnit * 0.5f : 0f) + 0.02f;
                // a tunnel hop joins two cells that are not neighbours: treat it as a break in the road line
                bool hasIn = i > 0 && (path[i] - path[i - 1]).sqrMagnitude == 1, hasOut = i < path.Count - 1 && (path[i + 1] - path[i]).sqrMagnitude == 1;
                Dir din = hasIn ? DirBetween(path[i], path[i - 1]) : Dir.N;
                Dir dout = hasOut ? DirBetween(path[i], path[i + 1]) : Dir.N;
                // over an overpass's bridge the road runs one level up
                if (c.overpass != 0 && hasIn && ((int)din % 2 == 0) == (c.overpass == 1)) cy = (c.height + 1) * HeightUnit + 0.02f;
                // the route stops on this tile but its road piece carries on (a bend / straight leading nowhere yet):
                // keep following the piece's own centre line to its far edge instead of cutting to the cell centre
                if (hasIn && !hasOut && !c.isGoal && c.HasRoad)
                {
                    int others = 0; Dir only = Dir.N;
                    for (int d = 0; d < 4; d++)
                        if ((Dir)d != din && (c.Mask & DirUtil.Bit((Dir)d)) != 0) { others++; only = (Dir)d; }
                    if (others == 1) { hasOut = true; dout = only; }
                    else if (others > 1 && (c.Mask & DirUtil.Bit(DirUtil.Opp(din))) != 0) { hasOut = true; dout = DirUtil.Opp(din); }
                }
                Vector3 a = hasIn ? DirUtil.World(din) : Vector3.zero, b = hasOut ? DirUtil.World(dout) : Vector3.zero;
                float ya = hasIn ? c.EdgeHeight(din) * HeightUnit - dip + 0.02f : cy;
                float yb = hasOut ? c.EdgeHeight(dout) * HeightUnit - dip + 0.02f : cy;
                if (hasIn && hasOut && Vector3.Dot(a, b) > -0.5f)
                {
                    // bend: arc of radius 0.5 around the corner between the two open edges
                    var corner = cp + (a + b) * 0.5f;
                    Vector3 s0 = cp + a * 0.5f - corner, s1 = cp + b * 0.5f - corner;
                    const int seg = 6;
                    for (int k = 1; k <= seg; k++)
                    {
                        float t = k / (float)seg;
                        var v = Vector3.Slerp(s0, s1, t);
                        var q = corner + v;
                        pts.Add(new Vector3(q.x, Mathf.Lerp(ya, yb, t), q.z));
                    }
                    continue;
                }
                if (!hasIn) pts.Add(new Vector3(cp.x, cy, cp.z));
                else pts.Add(new Vector3(cp.x, cy, cp.z));
                if (hasOut) { var e = cp + b * 0.5f; pts.Add(new Vector3(e.x, yb, e.z)); }
            }
            return pts;
        }
    }
}
