using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Clickable in-world target marker (dark tile with a tool icon).</summary>
    public class MarkerRef : MonoBehaviour { public Vector2Int pos; }

    /// <summary>
    /// "Lift and place" presentation, like the original game: a picked tile rises into the air with a
    /// shadow and a dashed guide line, valid targets show dark marker tiles with the tool icon,
    /// and every tool animates in clear steps (lift → act → drop).
    /// </summary>
    public partial class BoardView
    {
        public UiSkin icons;
        public const float LiftHeight = 2.1f;

        class LiftFx { public GameObject shadow, line; public float height; public bool settled; }
        readonly Dictionary<Vector2Int, LiftFx> lifted = new Dictionary<Vector2Int, LiftFx>();
        readonly List<GameObject> markers = new List<GameObject>();
        GameObject hover;
        readonly List<Transform> billboards = new List<Transform>();   // marker icons kept upright as the view turns

        static float CameraYaw => Camera.main ? Camera.main.transform.eulerAngles.y : 45f;
        Material shadowMat, dashMat, markerMat, frameMat, fillMat, iconMat, badMat;
        Texture2D roundTex, frameTex;
        Color accent = Color.white;

        void EnsureFxMats()
        {
            if (shadowMat) return;
            roundTex = MakeRoundTex(64, 16);
            frameTex = MakeFrameTex(64, 14, 5);
            var overlay = Shader.Find("RoadPuzzle/Overlay");
            if (!overlay) overlay = Shader.Find("Sprites/Default");
            shadowMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = roundTex, color = new Color(0f, 0f, 0f, 0.3f) };
            dashMat = new Material(overlay);
            dashMat.SetFloat("_HiddenAlpha", 0f);   // guide lines stop at the floating tile instead of showing through it
            markerMat = new Material(overlay) { mainTexture = roundTex };
            fillMat = new Material(overlay) { mainTexture = roundTex };
            frameMat = new Material(overlay) { mainTexture = frameTex };
            iconMat = new Material(overlay);
            badMat = new Material(overlay) { mainTexture = frameTex, color = new Color(1f, 0.32f, 0.32f, 0.95f) };
            SetAccent(accent);
        }

        /// <summary>Colour of the active tool: tints selection frames, guide lines and target markers.</summary>
        public void SetAccent(Color c)
        {
            accent = c;
            if (!shadowMat) return;
            var bright = Color.Lerp(c, Color.white, 0.25f);
            dashMat.color = new Color(bright.r, bright.g, bright.b, 0.95f);
            markerMat.color = new Color(c.r, c.g, c.b, 0.78f);
            fillMat.color = new Color(c.r, c.g, c.b, 0.42f);
            frameMat.color = new Color(bright.r, bright.g, bright.b, 1f);
        }

        /// <summary>Rounded-rectangle outline (transparent inside).</summary>
        static Texture2D MakeFrameTex(int size, int radius, int thickness)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    float outer = Mathf.Clamp01(radius - d + 0.5f);
                    float inner = Mathf.Clamp01(radius - thickness - d + 0.5f);
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(outer - inner) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        static Texture2D MakeRoundTex(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float cx = Mathf.Clamp(x + 0.5f, radius, size - radius), cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                    px[y * size + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255));
                }
            tex.SetPixels32(px); tex.Apply();
            return tex;
        }

        GameObject FlatQuad(string name, Transform parent, Material mat, float size)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Destroy(q.GetComponent<Collider>());
            q.name = name;
            q.transform.SetParent(parent, false);
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = new Vector3(size, size, 1f);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return q;
        }

        /// <summary>
        /// Selection guide under a lifted tile, like the original: dashed lines dropping straight down from the
        /// floating tile's four corners, each ending in a small diamond on the ground.
        /// </summary>
        GameObject DashedLine(Vector3 basePos, float fromY, float toY)
        {
            var root = new GameObject("DashLine");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = basePos;
            const float dash = 0.08f, gap = 0.07f, corner = 0.44f;
            for (int i = 0; i < 4; i++)
            {
                var off = new Vector3((i & 1) == 0 ? -corner : corner, 0f, (i & 2) == 0 ? -corner : corner);
                for (float y = fromY; y + dash <= toY; y += dash + gap)
                {
                    var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(c.GetComponent<Collider>());
                    c.transform.SetParent(root.transform, false);
                    c.transform.localPosition = off + new Vector3(0f, y + dash * 0.5f, 0f);
                    c.transform.localScale = new Vector3(0.03f, dash, 0.03f);
                    var r = c.GetComponent<Renderer>();
                    r.sharedMaterial = dashMat;
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                }
                var diamond = FlatQuad("Diamond", root.transform, dashMat, 0.09f);
                diamond.transform.localPosition = off + new Vector3(0f, fromY + 0.01f, 0f);
                diamond.transform.localRotation = Quaternion.Euler(90f, 45f, 0f);
            }
            return root;
        }

        public bool IsLifted(Vector2Int p) => lifted.ContainsKey(p);

        public const float SlabThickness = 0.16f;

        /// <summary>
        /// Like the original, a picked tile is only its surface: road / trees on a thin slab of ground.
        /// The slab rides under the view's decor; the ground column stays in the island.
        /// </summary>
        GameObject CreateSlab(GameObject view, Cell c)
        {
            var go = new GameObject("Slab", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(view.transform, false);
            var pal = palette;
            Color top = c.IsWater ? (theme ? theme.waterColor : new Color(0.55f, 0.8f, 0.95f)) : (((c.decorSeed & 1) == 0) ? pal.groundA : pal.groundB);
            float y1 = TopY(c), y0 = y1 - SlabThickness;
            go.GetComponent<MeshFilter>().sharedMesh = SlabMesh(y0, y1, 0.98f, top, pal.lip, pal.sideTop);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = terrainMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
        }

        static Mesh SlabMesh(float y0, float y1, float size, Color top, Color edge, Color side)
        {
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Color L(Color x) => linear ? x.linear : x;
            float h = size * 0.5f;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var col = new List<Color>(); var tri = new List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color ca, Color cd)
            {
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(c); v.Add(d);
                for (int k = 0; k < 4; k++) n.Add(normal);
                col.Add(L(ca)); col.Add(L(ca)); col.Add(L(cd)); col.Add(L(cd));
                tri.Add(i); tri.Add(i + 1); tri.Add(i + 2); tri.Add(i); tri.Add(i + 2); tri.Add(i + 3);
            }
            Quad(new Vector3(-h, y1, -h), new Vector3(-h, y1, h), new Vector3(h, y1, h), new Vector3(h, y1, -h), Vector3.up, top, top);
            Quad(new Vector3(-h, y0, -h), new Vector3(h, y0, -h), new Vector3(h, y0, h), new Vector3(-h, y0, h), Vector3.down, side, side);
            Quad(new Vector3(-h, y1, h), new Vector3(-h, y1, -h), new Vector3(-h, y0, -h), new Vector3(-h, y0, h), Vector3.left, edge, side);
            Quad(new Vector3(h, y1, -h), new Vector3(h, y1, h), new Vector3(h, y0, h), new Vector3(h, y0, -h), Vector3.right, edge, side);
            Quad(new Vector3(-h, y1, -h), new Vector3(h, y1, -h), new Vector3(h, y0, -h), new Vector3(-h, y0, -h), Vector3.back, edge, side);
            Quad(new Vector3(h, y1, h), new Vector3(-h, y1, h), new Vector3(-h, y0, h), new Vector3(h, y0, h), Vector3.forward, edge, side);
            var m = new Mesh { name = "Slab" };
            m.SetVertices(v); m.SetNormals(n); m.SetColors(col); m.SetTriangles(tri, 0);
            m.RecalculateBounds();
            return m;
        }

        void DestroySlab(GameObject view)
        {
            if (!view) return;
            var s = view.transform.Find("Slab");
            if (!s) return;
            Destroy(s.GetComponent<MeshFilter>().sharedMesh);
            Destroy(s.gameObject);
        }

        /// <summary>Raises a tile's surface (decor on a thin slab) into the air; its ground column stays put.</summary>
        public IEnumerator Lift(Vector2Int p, float height = LiftHeight)
        {
            if (lifted.ContainsKey(p) || !board.InBounds(p)) yield break;
            EnsureFxMats();
            var v = views[p.x, p.y];
            if (!v) yield break;
            var c = shown[p];            // what is drawn (the board may already hold the tool's result)
            if (!v.transform.Find("Slab")) CreateSlab(v, c);
            // the ground underneath keeps a matching socket, like the original
            if (c.height > 0) SetSocket(p, true);
            float ground = TopY(c) - (c.height > 0 ? SlabThickness : 0f);
            var fx = new LiftFx { height = height };
            var shadowRoot = new GameObject("LiftShadow");
            shadowRoot.transform.SetParent(transform, false);
            shadowRoot.transform.localPosition = CellPos(p) + Vector3.up * (ground + 0.01f);
            FlatQuad("Shadow", shadowRoot.transform, shadowMat, 0.95f);
            fx.shadow = shadowRoot;
            fx.line = DashedLine(CellPos(p), ground + 0.01f, height + TopY(c) - SlabThickness - 0.02f);
            lifted[p] = fx;

            var start = v.transform.localPosition;
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.28f;
                float e = EaseOutBack(Mathf.Clamp01(k));
                v.transform.localPosition = CellPos(p) + Vector3.up * Mathf.LerpUnclamped(start.y, height, e);
                yield return null;
            }
            fx.settled = true;
        }

        /// <summary>Stops tracking a lifted tile (removes shadow/line) without moving it; the caller animates it.</summary>
        public void ReleaseLift(Vector2Int p)
        {
            if (!lifted.TryGetValue(p, out var fx)) return;
            if (fx.shadow) Destroy(fx.shadow);
            if (fx.line) Destroy(fx.line);
            lifted.Remove(p);
        }

        /// <summary>Drops a lifted tile back into the island.</summary>
        public IEnumerator Drop(Vector2Int p)
        {
            if (!lifted.TryGetValue(p, out var fx)) yield break;
            fx.settled = false;
            var v = views[p.x, p.y];
            float from = v ? v.transform.localPosition.y : 0f;
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.2f;
                float e = Mathf.Clamp01(k);
                v.transform.localPosition = CellPos(p) + Vector3.up * Mathf.Lerp(from, 0f, e * e);
                yield return null;
            }
            ReleaseLift(p);
            DestroySlab(v);
            SetSocket(p, false);
            SpawnPoof(CellPos(p) + Vector3.up * (TopY(board[p]) + 0.05f), new Color(1f, 1f, 1f), 0.9f);
            LandDust(p);
            MergeBack(p);
        }

        /// <summary>
        /// Grows or shrinks a cell's ground column smoothly from fromTop to toHeight (0 = sink to water level).
        /// The cell is cut out of the island meanwhile; rider (the cell's decor) rides on the moving top.
        /// </summary>
        IEnumerator AnimateColumn(Vector2Int p, float fromTop, int toHeight, float duration, bool bouncy, GameObject rider = null)
        {
            detached.Add(p);
            RebuildTerrain();
            int meshH = Mathf.Max(1, toHeight);
            float meshTop = meshH * HeightUnit;
            float toTop = toHeight > 0 ? meshTop : TerrainBuilder.WaterLevel;
            float riderTop = rider ? TopY(shown[p]) : toTop;   // the rider's decor is built at this height
            var col = new GameObject("Column", typeof(MeshFilter), typeof(MeshRenderer));
            col.transform.SetParent(transform, false);
            col.transform.localPosition = CellPos(p);
            var mesh = BuildTerrain(q => q == p ? meshH : -1, new[] { p }, -CellPos(p));
            col.GetComponent<MeshFilter>().sharedMesh = mesh;
            col.GetComponent<MeshRenderer>().sharedMaterials = new[] { terrainMat, waterMat };
            float bottom = TerrainBuilder.Bottom;
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / duration);
                float e = bouncy ? EaseOutBack(k) : 1f - (1f - k) * (1f - k) * (1f - k);
                float top = Mathf.LerpUnclamped(fromTop, toTop, e);
                // scale the column about its bottom so the top sits at 'top'
                float s = Mathf.Max(0.01f, (top - bottom) / (meshTop - bottom));
                col.transform.localScale = new Vector3(1f, s, 1f);
                col.transform.localPosition = CellPos(p) + Vector3.up * (bottom * (1f - s));
                if (rider) rider.transform.localPosition = CellPos(p) + Vector3.up * (top - riderTop);
                yield return null;
            }
            Destroy(mesh);
            Destroy(col);
            if (rider) rider.transform.localPosition = CellPos(p);
            var sc = shown[p]; sc.height = toHeight; shown[p] = sc;   // island now draws the new height
            detached.Remove(p);
            RebuildTerrain();
        }

        /// <summary>Dust ring spreading over the neighbours when a tile lands.</summary>
        void LandDust(Vector2Int p)
        {
            if (!board.InBounds(p)) return;
            SpawnRing(CellPos(p) + Vector3.up * (TopY(board[p]) + 0.04f), new Color(1f, 1f, 1f, 0.75f), 2.2f, 0.45f);
        }

        public IEnumerator DropAll()
        {
            var keys = new List<Vector2Int>(lifted.Keys);
            foreach (var p in keys) StartCoroutine(Drop(p));
            yield return new WaitForSeconds(0.22f);
        }

        void LateUpdate()
        {
            float t = Time.time;
            foreach (var kv in lifted)
            {
                if (!kv.Value.settled) continue;
                var v = views[kv.Key.x, kv.Key.y];
                if (v) v.transform.localPosition = CellPos(kv.Key) + Vector3.up * (kv.Value.height + Mathf.Sin(t * 3f) * 0.05f);
            }
            // targets bob gently above their tiles so they read as "tap here"
            float bob = (Mathf.Sin(t * 4f) * 0.5f + 0.5f) * 0.08f;
            foreach (var m in markers)
                if (m) m.transform.GetChild(0).localPosition = Vector3.up * (MarkerFloat + bob);

            billboards.RemoveAll(b => !b);
            if (billboards.Count > 0)
            {
                var face = Quaternion.Euler(90f, CameraYaw, 0f);
                foreach (var b in billboards) b.localRotation = face;
            }
        }

        void ClearLiftFx()
        {
            foreach (var fx in lifted.Values) { if (fx.shadow) Destroy(fx.shadow); if (fx.line) Destroy(fx.line); }
            lifted.Clear();
            sockets.Clear();
            ClearMarkers();
            ShowHover(null, null, true);
        }

        // ------------------------------------------------------------ destroy shards
        readonly Dictionary<Color, Material> shardMats = new Dictionary<Color, Material>();

        Material ShardMat(Color c)
        {
            if (!shardMats.TryGetValue(c, out var m))
            {
                m = new Material(Shader.Find("Standard")) { color = c };
                m.SetFloat("_Glossiness", 0.1f);
                shardMats[c] = m;
            }
            return m;
        }

        /// <summary>Breaks a tile into chunks (top surface + dirt layers) that burst outwards and tumble down.</summary>
        void SpawnShards(Vector3 center, Cell c)
        {
            var pal = palette;
            float top = Mathf.Max(1, c.height) * HeightUnit;
            float bottom = TerrainBuilder.Bottom;
            const int n = 3;
            const float cell = 1f / n;
            float topThick = 0.12f;
            float bodyH = top - bottom - topThick;
            var layers = new List<(float y0, float y1, Color col)>
            {
                (top - topThick, top, c.HasRoad ? new Color(0.3f, 0.32f, 0.38f) : pal.groundA),
                (bottom + bodyH * 0.5f, top - topThick, pal.sideTop),
                (bottom, bottom + bodyH * 0.5f, pal.sideBottom),
            };
            var rnd = new System.Random(c.decorSeed + 99);
            foreach (var layer in layers)
            {
                for (int ix = 0; ix < n; ix++)
                    for (int iz = 0; iz < n; iz++)
                    {
                        float h = layer.y1 - layer.y0;
                        var local = new Vector3(-0.5f + cell * (ix + 0.5f), (layer.y0 + layer.y1) * 0.5f, -0.5f + cell * (iz + 0.5f));
                        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                        go.name = "Shard";
                        go.transform.SetParent(transform, false);
                        go.transform.localPosition = center + local;
                        go.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 10f, (float)rnd.NextDouble() * 360f, 0f);
                        float jitter = 0.85f + (float)rnd.NextDouble() * 0.25f;
                        go.transform.localScale = new Vector3(cell * jitter, h * (0.8f + (float)rnd.NextDouble() * 0.3f), cell * jitter);
                        go.GetComponent<Renderer>().sharedMaterial = ShardMat(layer.col);
                        var rb = go.AddComponent<Rigidbody>();
                        rb.mass = 0.2f;
                        var outward = new Vector3(local.x, 0f, local.z).normalized;
                        if (outward == Vector3.zero) outward = Random.insideUnitSphere.normalized;
                        rb.linearVelocity = outward * (1.5f + (float)rnd.NextDouble() * 2.5f) + Vector3.up * (2.5f + (float)rnd.NextDouble() * 3f);
                        rb.angularVelocity = Random.insideUnitSphere * 14f;
                        StartCoroutine(ShrinkAway(go.transform, 0.9f + (float)rnd.NextDouble() * 0.6f));
                    }
            }
        }

        IEnumerator ShrinkAway(Transform t, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (!t) yield break;
            var s0 = t.localScale;
            float k = 0f;
            while (k < 1f && t)
            {
                k += Time.deltaTime / 0.4f;
                t.localScale = s0 * Mathf.Max(0.001f, 1f - Mathf.Clamp01(k));
                yield return null;
            }
            if (t) Destroy(t.gameObject);
        }

        // ------------------------------------------------------------ island drop shadow (dark area around the map)
        Material islandShadowMat;

        public const float IslandShadowAlpha = 0.42f;

        /// <summary>
        /// Like the original, the island floats above a floor and casts a real shadow on it — trees and all.
        /// The floor is an invisible shadow catcher a little way below; if its shader is missing, a soft square
        /// stands in for the shadow.
        /// </summary>
        void CreateIslandShadow()
        {
            var catcher = Shader.Find("RoadPuzzle/ShadowCatcher");
            if (catcher)
            {
                if (!islandShadowMat || islandShadowMat.shader != catcher)
                    islandShadowMat = new Material(catcher) { color = new Color(0.04f, 0.05f, 0.14f, IslandShadowAlpha) };
                var floor = new GameObject("IslandShadow");
                islandShadow = floor;
                floor.transform.SetParent(transform, false);
                floor.transform.localPosition = BoardCenter + Vector3.down * 2.4f;
                var plane = FlatQuad("Floor", floor.transform, islandShadowMat, 1f);
                plane.transform.localScale = new Vector3(70f, 70f, 1f);
                var r = plane.GetComponent<Renderer>();
                r.receiveShadows = true;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return;
            }
            if (!islandShadowMat)
            {
                const int n = 64;
                var tex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                var px = new Color32[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float u = Mathf.Abs((x + 0.5f) / n * 2f - 1f), v = Mathf.Abs((y + 0.5f) / n * 2f - 1f);
                        float edge = 1f - Mathf.Max(u, v);
                        px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(edge / 0.35f)) * 255));
                    }
                tex.SetPixels32(px); tex.Apply();
                islandShadowMat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex, color = new Color(0f, 0f, 0f, 0.38f) };
            }
            const float depth = 2.4f;
            var sun = RenderSettings.sun ? RenderSettings.sun : FindAnyObjectByType<Light>();
            Vector3 dir = sun ? sun.transform.forward : new Vector3(0.4f, -1f, 0.3f).normalized;
            float t = depth / Mathf.Max(0.2f, -dir.y);
            var offset = new Vector3(dir.x * t, 0f, dir.z * t);
            var root = new GameObject("IslandShadow");
            islandShadow = root;
            root.transform.SetParent(transform, false);
            root.transform.localPosition = BoardCenter + offset + Vector3.down * depth;
            var q = FlatQuad("Shadow", root.transform, islandShadowMat, 1f);
            float ring = borderH.Count > 0 ? 2f * BorderRing : 0f;
            q.transform.localScale = new Vector3(board.W + ring + 2.2f, board.H + ring + 2.2f, 1f);
        }

        // ------------------------------------------------------------ markers
        public struct MarkerSpec
        {
            public Vector2Int pos;
            public Sprite icon;
            public float yaw;
            /// <param name="yaw">World yaw for direction icons (push arrows); NaN keeps the icon upright towards the camera.</param>
            public MarkerSpec(Vector2Int pos, Sprite icon, float yaw = float.NaN) { this.pos = pos; this.icon = icon; this.yaw = yaw; }
        }

        const float MarkerFloat = 0.18f;

        float SurfaceY(Vector2Int p) => board.InBounds(p)
            ? TopY(board[p]) + (board[p].isRamp ? HeightUnit * 0.5f : 0f) + 0.03f
            : HeightUnit + 0.05f;

        /// <summary>Tool-coloured target tile with a white icon, floating just above a cell.</summary>
        GameObject TargetTile(string name, Vector2Int p, Sprite icon, float yaw, Material tileMat, Material edgeMat, float iconSize = 0.5f)
        {
            var root = new GameObject(name);
            root.transform.SetParent(transform, false);
            root.transform.localPosition = CellPos(p) + Vector3.up * SurfaceY(p);
            var lift = new GameObject("Float").transform;
            lift.SetParent(root.transform, false);
            lift.localPosition = Vector3.up * MarkerFloat;
            if (tileMat) FlatQuad("Tile", lift, tileMat, 0.78f);
            if (edgeMat)
            {
                var edge = FlatQuad("Frame", lift, edgeMat, 0.86f);
                edge.transform.localPosition = Vector3.up * 0.005f;
            }
            if (icon)
            {
                var iconGo = new GameObject("Icon");
                iconGo.transform.SetParent(lift, false);
                iconGo.transform.localPosition = Vector3.up * 0.01f;
                if (float.IsNaN(yaw)) { billboards.Add(iconGo.transform); yaw = CameraYaw; }
                iconGo.transform.localRotation = Quaternion.Euler(90f, yaw, 0f);
                var sr = iconGo.AddComponent<SpriteRenderer>();
                sr.sharedMaterial = iconMat;
                sr.sprite = icon;
                sr.color = Color.white;
                float units = icon.rect.width / icon.pixelsPerUnit;
                iconGo.transform.localScale = Vector3.one * (iconSize / Mathf.Max(0.01f, units));
            }
            // soft contact shadow on the tile under the floating marker
            var dot = FlatQuad("Contact", root.transform, shadowMat, 0.7f);
            dot.transform.localPosition = Vector3.up * 0.005f;
            return root;
        }

        public void ShowMarkers(IEnumerable<MarkerSpec> specs)
        {
            ClearMarkers();
            EnsureFxMats();
            // many targets (swap/copy can reach most of the map): lighter, smaller markers so the map stays readable
            var list = new List<MarkerSpec>(specs);
            bool compact = list.Count > 6;
            foreach (var s in list)
            {
                var root = TargetTile($"Marker_{s.pos.x}_{s.pos.y}", s.pos, s.icon, s.yaw,
                    compact ? fillMat : markerMat, compact ? null : frameMat, compact ? 0.32f : 0.5f);
                var col = root.AddComponent<BoxCollider>();
                col.center = Vector3.up * MarkerFloat;
                col.size = new Vector3(0.95f, 0.4f, 0.95f);
                root.AddComponent<MarkerRef>().pos = s.pos;
                markers.Add(root);
            }
        }

        public bool HasMarker(Vector2Int p)
        {
            foreach (var m in markers) if (m && m.GetComponent<MarkerRef>().pos == p) return true;
            return false;
        }

        public void ClearMarkers()
        {
            foreach (var m in markers) if (m) Destroy(m);
            markers.Clear();
        }

        /// <summary>Touch-down preview (the original shows this on mouse hover): tool tile on a valid cell, red frame otherwise.</summary>
        public void ShowHover(Vector2Int? p, Sprite icon, bool valid, float yaw = float.NaN)
        {
            if (hover) Destroy(hover);
            hover = null;
            if (!p.HasValue || !board.InBounds(p.Value)) return;
            EnsureFxMats();
            hover = valid
                ? TargetTile("Hover", p.Value, icon, yaw, markerMat, frameMat)
                : TargetTile("Hover", p.Value, null, float.NaN, null, badMat);
        }

        // ------------------------------------------------------------ tool animations (lift → act → drop)
        public IEnumerator AnimateRotateLift(Vector2Int p)
        {
            yield return Lift(p, 0.9f);
            var v = views[p.x, p.y];
            if (lifted.TryGetValue(p, out var fx)) fx.settled = false;
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.3f;
                v.transform.localRotation = Quaternion.Euler(0f, 90f * EaseOutBack(Mathf.Clamp01(k)), 0f);
                yield return null;
            }
            yield return new WaitForSeconds(0.05f);
            yield return Drop(p);
            RebuildCell(p, false);
        }

        /// <summary>
        /// Destroy, after the original: a bomb target drops onto the tile, then the tile's surface blows apart —
        /// its own road / trees / rocks are flung out and tumble away with chunks of turf — and the emptied
        /// ground sinks into the water gap it leaves behind.
        /// </summary>
        public IEnumerator AnimateDestroyLift(Vector2Int p)
        {
            EnsureFxMats();
            var v = views[p.x, p.y];
            var oldCell = shown[p];
            float top = TopY(oldCell);
            var center = CellPos(p) + Vector3.up * top;

            // 1. the bomb target falls from above onto the tile (its own red, whatever tool is active now)
            var red = ToolInfo.Color(ToolType.Destroy);
            var bombMat = new Material(markerMat) { color = new Color(red.r, red.g, red.b, 0.85f) };
            var bomb = TargetTile("Bomb", p, icons ? icons.iconDestroy : null, float.NaN, bombMat, frameMat);
            bomb.transform.localPosition = center + Vector3.up * 0.03f;
            var bombFloat = bomb.transform.GetChild(0);
            SfxPlayer.Play(Sfx.TileSelect);
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.24f);
                bombFloat.localPosition = Vector3.up * Mathf.Lerp(1.6f, 0.02f, k * k);
                yield return null;
            }
            Destroy(bomb);
            Destroy(bombMat);

            // 2. impact: flash, fireball, shockwave, the island jolts
            SfxPlayer.Play(Sfx.Destroy);
            SpawnPoof(center + Vector3.up * 0.25f, new Color(1f, 1f, 0.85f), 1.9f);
            SpawnPoof(center + Vector3.up * 0.25f, new Color(1f, 0.6f, 0.2f), 1.3f);
            SpawnPoof(center + Vector3.up * 0.15f, new Color(1f, 0.9f, 0.35f), 0.8f);
            SpawnRing(center + Vector3.up * 0.04f, new Color(1f, 0.8f, 0.45f, 0.9f), 3.2f, 0.4f);
            StartCoroutine(ShakeIsland(0.25f, 0.08f));

            // 3. the surface bursts: decor flies off, turf chunks scatter
            if (v)
            {
                BurstDecor(v.transform, center);
                v.SetActive(false);
            }
            SpawnTurfChunks(center, oldCell);
            SpawnPoof(center + Vector3.up * 0.1f, new Color(0.75f, 0.72f, 0.68f), 1.7f);   // dust

            // 4. the bare ground column sinks away; the water closes over it with a ripple
            if (oldCell.height > 0) yield return AnimateColumn(p, top, 0, 0.32f, false);
            SpawnRing(CellPos(p) + Vector3.up * (TerrainBuilder.WaterLevel + 0.02f), new Color(0.85f, 0.95f, 1f, 0.8f), 1.7f, 0.5f);
            RebuildCell(p, false);
        }

        /// <summary>Flings a view's decor (road piece, trees, rocks, grass) outwards and up; each piece tumbles and shrinks away.</summary>
        void BurstDecor(Transform view, Vector3 center)
        {
            var parts = new List<Transform>();
            foreach (Transform c in view) parts.Add(c);
            foreach (var t in parts)
            {
                foreach (var col in t.GetComponentsInChildren<Collider>()) Destroy(col);
                t.SetParent(transform, true);
                var away = t.localPosition - center; away.y = 0f;
                if (away.sqrMagnitude < 0.01f) away = new Vector3(Random.Range(-1f, 1f), 0f, Random.Range(-1f, 1f));
                var rb = t.gameObject.AddComponent<Rigidbody>();
                rb.linearVelocity = away.normalized * Random.Range(1.6f, 3.2f) + Vector3.up * Random.Range(3.5f, 5.5f);
                rb.angularVelocity = Random.insideUnitSphere * 9f;
                StartCoroutine(ShrinkAway(t, Random.Range(0.45f, 0.8f)));
            }
        }

        /// <summary>A handful of small turf chunks (top colour over earth) from the surface layer only.</summary>
        void SpawnTurfChunks(Vector3 center, Cell c)
        {
            var pal = palette;
            var turf = c.IsWater ? (theme ? theme.waterColor : Color.cyan) : pal.groundA;
            for (int i = 0; i < 8; i++)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(go.GetComponent<Collider>());
                go.name = "Turf";
                go.transform.SetParent(transform, false);
                go.transform.localPosition = center + new Vector3(Random.Range(-0.35f, 0.35f), -0.05f, Random.Range(-0.35f, 0.35f));
                go.transform.localRotation = Random.rotation;
                float s = Random.Range(0.14f, 0.24f);
                go.transform.localScale = new Vector3(s, s * 0.6f, s);
                go.GetComponent<Renderer>().sharedMaterial = ShardMat(i % 3 == 0 ? pal.sideTop : turf);
                var rb = go.AddComponent<Rigidbody>();
                var out2 = go.transform.localPosition - center; out2.y = 0f;
                rb.linearVelocity = out2.normalized * Random.Range(1.5f, 3.5f) + Vector3.up * Random.Range(3f, 5f);
                rb.angularVelocity = Random.insideUnitSphere * 14f;
                StartCoroutine(ShrinkAway(go.transform, Random.Range(0.5f, 0.9f)));
            }
        }

        IEnumerator ShakeIsland(float duration, float amount)
        {
            var home = transform.localPosition;
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / duration);
                var j = Random.insideUnitSphere * amount * (1f - k);
                transform.localPosition = home + new Vector3(j.x, j.y * 0.4f, j.z);
                yield return null;
            }
            transform.localPosition = home;
        }

        /// <summary>
        /// Raise / Lower: the ground column grows or sinks one level in place, the tile's surface riding on top —
        /// no lift / swap / drop, so nothing pops.
        /// </summary>
        public IEnumerator AnimateHeightLift(Vector2Int p)
        {
            float oldTop = TopY(shown[p]);
            if (views[p.x, p.y]) Destroy(views[p.x, p.y]);
            shown[p] = board[p];
            views[p.x, p.y] = CreateCell(p);
            float newTop = TopY(board[p]);
            bool up = newTop > oldTop;
            SpawnRing(CellPos(p) + Vector3.up * (Mathf.Min(oldTop, newTop) + 0.03f), new Color(1f, 1f, 1f, 0.6f), 1.8f, 0.35f);
            yield return AnimateColumn(p, oldTop, board[p].height, up ? 0.42f : 0.34f, up, views[p.x, p.y]);
            SpawnPoof(CellPos(p) + Vector3.up * (newTop + 0.05f), new Color(0.9f, 0.85f, 0.75f), 0.7f);
            LandDust(p);
        }

        /// <summary>Animates the ground columns of the given cells to their new heights (after swap / copy).</summary>
        IEnumerator ReshapeColumns(float duration, params Vector2Int[] cells)
        {
            var running = new List<Coroutine>();
            foreach (var p in cells)
                if (shown[p].height != board[p].height)
                    running.Add(StartCoroutine(AnimateColumn(p, TopY(shown[p]), board[p].height, duration, board[p].height > shown[p].height)));
            foreach (var r in running) yield return r;
        }

        IEnumerator Fly(Transform t, Vector3 from, Vector3 to, float arc, float dur)
        {
            float k = 0f;
            while (k < 1f && t)
            {
                k += Time.deltaTime / dur;
                float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k));
                var p = Vector3.Lerp(from, to, e);
                p.y += Mathf.Sin(e * Mathf.PI) * arc;
                t.localPosition = p;
                yield return null;
            }
        }

        public IEnumerator AnimateSwapLift(Vector2Int a, Vector2Int b)
        {
            ClearMarkers();
            if (!IsLifted(a)) yield return Lift(a);
            yield return Lift(b);
            var va = views[a.x, a.y]; var vb = views[b.x, b.y];
            ReleaseLift(a); ReleaseLift(b);
            var pa = va.transform.localPosition; var pb = vb.transform.localPosition;
            // the two ground columns trade heights while the surfaces are in the air
            var reshape = StartCoroutine(ReshapeColumns(0.36f, a, b));
            StartCoroutine(Fly(va.transform, pa, CellPos(b) + Vector3.up * LiftHeight, 0.5f, 0.4f));
            yield return Fly(vb.transform, pb, CellPos(a) + Vector3.up * LiftHeight, 0.9f, 0.4f);
            yield return reshape;
            // drop both into place
            float k = 0f;
            while (k < 1f)
            {
                k += Time.deltaTime / 0.2f;
                float y = Mathf.Lerp(LiftHeight, 0f, Mathf.Clamp01(k) * Mathf.Clamp01(k));
                if (va) va.transform.localPosition = CellPos(b) + Vector3.up * y;
                if (vb) vb.transform.localPosition = CellPos(a) + Vector3.up * y;
                yield return null;
            }
            SpawnPoof(CellPos(a) + Vector3.up * 0.6f, Color.white, 0.9f);
            SpawnPoof(CellPos(b) + Vector3.up * 0.6f, Color.white, 0.9f);
            LandDust(a); LandDust(b);
            RebuildAll();
        }

        public IEnumerator AnimateCopyLift(Vector2Int src, Vector2Int dst)
        {
            ClearMarkers();
            if (!IsLifted(src)) yield return Lift(src);
            var vs = views[src.x, src.y];
            var ghost = Instantiate(vs, transform);
            ghost.name = "CopyGhost";
            foreach (var c in ghost.GetComponentsInChildren<Collider>()) Destroy(c);
            var line = DashedLine(CellPos(dst), TopY(board[dst]) + 0.01f, LiftHeight + TerrainBuilder.Bottom - 0.02f);
            SpawnPoof(vs.transform.localPosition + Vector3.up * 0.3f, new Color(0.3f, 1f, 0.9f), 0.9f);
            // the target's surface goes, its column takes the copied height while the copy flies over
            var dstView = views[dst.x, dst.y];
            if (dstView) dstView.SetActive(false);
            var reshape = StartCoroutine(ReshapeColumns(0.36f, dst));
            yield return Fly(ghost.transform, vs.transform.localPosition, CellPos(dst) + Vector3.up * LiftHeight, 0.6f, 0.4f);
            yield return reshape;
            StartCoroutine(Drop(src));
            float k = 0f;
            while (k < 1f && ghost)
            {
                k += Time.deltaTime / 0.2f;
                ghost.transform.localPosition = CellPos(dst) + Vector3.up * Mathf.Lerp(LiftHeight, 0f, Mathf.Clamp01(k) * Mathf.Clamp01(k));
                yield return null;
            }
            Destroy(line);
            SpawnPoof(CellPos(dst) + Vector3.up * 0.6f, new Color(0.3f, 1f, 0.9f), 1.0f);
            LandDust(dst);
            yield return new WaitForSeconds(0.05f);
            Destroy(ghost);
            RebuildAll();
        }

        public IEnumerator AnimatePushLift(Vector2Int p, List<Board.Move> moves)
        {
            ClearMarkers();
            // settle the picked surface first, then the tiles slide as one row
            if (IsLifted(p)) yield return Drop(p);
            yield return AnimateMoves(moves, 0.15f);
        }
    }
}
