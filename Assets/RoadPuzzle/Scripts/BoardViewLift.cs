using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Clickable in-world target marker (dark tile with a tool icon).</summary>
    public class MarkerRef : MonoBehaviour { public Vector2Int pos; }

    /// <summary>A lit fuse: the spark flickers and jitters.</summary>
    public class FuseSpark : MonoBehaviour
    {
        public float size = 0.09f;
        void Update()
        {
            float f = size * (0.75f + Mathf.PerlinNoise(Time.time * 18f, 0.3f) * 0.6f);
            transform.localScale = Vector3.one * f;
            transform.localRotation = Quaternion.Euler(0f, Time.time * 720f, Time.time * 410f);
        }
    }

    /// <summary>The armed bomb hovering over its target: bobs and sways a little.</summary>
    public class BombBob : MonoBehaviour
    {
        public float baseY;
        float t0;
        void OnEnable() { t0 = Time.time; }
        void Update()
        {
            float t = Time.time - t0;
            float appear = Mathf.Clamp01(t / 0.2f);
            float e = 1f - (1f - appear) * (1f - appear);
            transform.localPosition = Vector3.up * (baseY + Mathf.Sin(t * 4.5f) * 0.06f + (1f - e) * 0.5f);
            transform.localRotation = Quaternion.Euler(Mathf.Sin(t * 3.1f) * 8f, t * 40f, Mathf.Cos(t * 2.7f) * 8f);
            transform.localScale = Vector3.one * Mathf.Lerp(0.3f, 1f, e);
        }
    }

    /// <summary>The armed target of a one-tap tool: hovers over its tile and pulses until confirmed.</summary>
    /// <summary>Guide line of short dashes at the four corners of a cell; clipped to a (moving) top.</summary>
    public class DashLine : MonoBehaviour
    {
        const float Dash = 0.08f, Gap = 0.07f, Corner = 0.44f;
        float fromY, toY, offset;
        Transform follow; bool hasFollow;
        readonly List<Transform> dashes = new List<Transform>();
        readonly List<Renderer> rends = new List<Renderer>();
        readonly Transform[] diamonds = new Transform[4];
        int perCorner;

        public void Build(Material mat, float from, float to, Transform follow, float followOffset, BoardView view, Material alt = null)
        {
            fromY = from; toY = to; this.follow = follow; hasFollow = follow; offset = followOffset;
            perCorner = Mathf.Max(1, Mathf.CeilToInt((Mathf.Max(to, from) + 0.6f - from) / (Dash + Gap)));
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < perCorner; j++)
                {
                    var c = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    Destroy(c.GetComponent<Collider>());
                    c.transform.SetParent(transform, false);
                    var r = c.GetComponent<Renderer>();
                    r.sharedMaterial = alt && (j & 1) == 1 ? alt : mat;   // hazard stripes, like the original
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    r.receiveShadows = false;
                    dashes.Add(c.transform); rends.Add(r);
                }
                var d = view.MakeDiamond(transform, mat);
                diamonds[i] = d;
            }
            Refresh();
        }

        void LateUpdate() { Refresh(); }

        void Refresh()
        {
            float top = toY, spread = 1f;
            if (hasFollow)
            {
                if (follow)
                {
                    top = transform.InverseTransformPoint(follow.position).y + offset;
                    spread = Mathf.Clamp01(follow.lossyScale.x / Mathf.Max(0.0001f, transform.lossyScale.x));
                }
                else top = fromY;
            }
            for (int i = 0; i < 4; i++)
            {
                var off = new Vector3((i & 1) == 0 ? -Corner : Corner, 0f, (i & 2) == 0 ? -Corner : Corner) * spread;
                for (int j = 0; j < perCorner; j++)
                {
                    int k = i * perCorner + j;
                    float y = fromY + j * (Dash + Gap);
                    float len = Mathf.Min(Dash, top - y);
                    bool on = len > 0.006f;
                    if (rends[k].enabled != on) rends[k].enabled = on;
                    if (!on) continue;
                    dashes[k].localPosition = off + new Vector3(0f, y + len * 0.5f, 0f);
                    dashes[k].localScale = new Vector3(0.03f, len, 0.03f);
                }
                if (diamonds[i])
                {
                    diamonds[i].localPosition = off + new Vector3(0f, fromY + 0.01f, 0f);
                    diamonds[i].gameObject.SetActive(top > fromY + 0.02f);
                }
            }
        }
    }

    public class ArmedBob : MonoBehaviour
    {
        public float baseY;
        float t0;
        void OnEnable() { t0 = Time.time; }
        void Update()
        {
            float t = Time.time - t0;
            float appear = Mathf.Clamp01(t / 0.3f);
            // springs up out of the tile (overshoots a touch), then settles into a slow bob
            float c1 = 1.5f, c3 = c1 + 1f, a1 = appear - 1f;
            float e = 1f + c3 * a1 * a1 * a1 + c1 * a1 * a1;
            float bobIn = Mathf.Clamp01((t - 0.2f) / 0.3f);
            transform.localPosition = Vector3.up * (Mathf.LerpUnclamped(0.2f, baseY, e) + Mathf.Sin((t - 0.2f) * 4f) * 0.05f * bobIn);
            float s = Mathf.Lerp(0.55f, 1f, Mathf.Clamp01(e)) * (1f + Mathf.Sin(t * 6f) * 0.03f * bobIn);
            transform.localScale = new Vector3(s, 1f, s);
        }
    }

    /// <summary>
    /// "Lift and place" presentation, like the original game: a picked tile rises into the air with a
    /// shadow and a dashed guide line, valid targets show dark marker tiles with the tool icon,
    /// and every tool animates in clear steps (lift → act → drop).
    /// </summary>
    public partial class BoardView
    {
        public UiSkin icons;
        // high enough to read as "picked up", low enough that in the tilted view it still sits over its own cell
        // instead of covering the row behind it (2.1 did on a phone)
        public const float LiftHeight = 3.1f;     // a picked tile floats high above the board, like the original (was 2.5)
        public const float ArmedHeight = 1.5f;   // where a one-tap tool's target (bomb, rotate, raise, lower) hovers
        GameObject armedGo, slamGo;

        /// <summary>The armed marker is about to be used: keep it (ShowArmed(null) won't remove it) so the tool's animation can slam it down.</summary>
        public void KeepArmedForSlam() { if (slamGo) Destroy(slamGo); slamGo = armedGo; armedGo = null; }

        class LiftFx { public GameObject shadow, line; public float height; public bool settled; }
        readonly Dictionary<Vector2Int, LiftFx> lifted = new Dictionary<Vector2Int, LiftFx>();
        readonly List<GameObject> markers = new List<GameObject>();
        GameObject hover;
        readonly List<Transform> billboards = new List<Transform>();   // marker icons kept upright as the view turns

        static float CameraYaw => Camera.main ? Camera.main.transform.eulerAngles.y : 45f;
        Material shadowMat, dashMat, markerMat, frameMat, fillMat, iconMat, badMat;
        Texture2D roundTex, frameTex;
        Color accent = Color.white;

        Material dashDarkMat, bombPlateMat;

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
            dashDarkMat = new Material(overlay) { color = new Color(0.12f, 0.12f, 0.18f, 0.9f) };
            dashDarkMat.SetFloat("_HiddenAlpha", 0f);
            bombPlateMat = new Material(overlay) { mainTexture = roundTex, color = new Color(0.26f, 0.1f, 0.36f, 0.86f) };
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
            TintSoftMarks();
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
        /// <summary>
        /// Dashed guide line from the ground up to a floating tile / marker. With a 'follow' transform the top of the
        /// line tracks it every frame (rising, bobbing, slamming down), so the dashes never poke out above it.
        /// </summary>
        GameObject DashedLine(Vector3 basePos, float fromY, float toY, Transform follow = null, float followOffset = 0f, bool hazard = false)
        {
            var root = new GameObject("DashLine");
            root.transform.SetParent(transform, false);
            root.transform.localPosition = basePos;
            var dl = root.AddComponent<DashLine>();
            dl.Build(dashMat, fromY, toY, follow, followOffset, this, null);   // plain dashes in the tool colour (no dark stripes) for every tool
            return root;
        }

        internal Transform MakeDiamond(Transform parent, Material mat)
        {
            var d = FlatQuad("Diamond", parent, mat, 0.09f);
            d.transform.localRotation = Quaternion.Euler(90f, 45f, 0f);
            return d.transform;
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
            float y0 = TopY(c) - SlabThickness, y1 = TopY(c) - RoadDip(c);   // a sunken road's slab tops out at the road floor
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
        public IEnumerator Lift(Vector2Int p, float height = LiftHeight, Sprite plateIcon = null)
        {
            if (lifted.ContainsKey(p) || !board.InBounds(p)) yield break;
            EnsureFxMats();
            var v = views[p.x, p.y];
            if (!v) yield break;
            var c = shown[p];            // what is drawn (the board may already hold the tool's result)
            // the whole block comes out of the island (its full column), leaving a hole you can see the background through
            LiftBlock(p, v, c);
            float ground = TopY(c);
            var fx = new LiftFx { height = height };
            fx.line = DashedLine(CellPos(p), ground + 0.01f, height + TerrainBuilder.Bottom - 0.02f, v.transform, TerrainBuilder.Bottom - 0.03f);
            lifted[p] = fx;

            var start = v.transform.localPosition;
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.26f;
                float kk = Mathf.Clamp01(k);
                float e = 1f - Mathf.Pow(1f - kk, 3f) + Mathf.Sin(kk * Mathf.PI) * 0.04f * kk;   // ease out, a hint of spring
                v.transform.localPosition = CellPos(p) + CarryOffset(p) + Vector3.up * Mathf.LerpUnclamped(start.y, height, e);
                yield return null;
            }
            fx.settled = true;
        }

        /// <summary>Stops tracking a lifted tile (removes shadow/line) without moving it; the caller animates it.</summary>
        public void ReleaseLift(Vector2Int p)
        {
            if (!lifted.TryGetValue(p, out var fx)) return;
            var pv = board.InBounds(p) ? views[p.x, p.y] : null;
            var plateT = pv ? pv.transform.Find("ToolPlate") : null;
            if (plateT) Destroy(plateT.gameObject);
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
            var flat = v ? new Vector3(v.transform.localPosition.x, 0f, v.transform.localPosition.z) : CellPos(p);   // may still be carried off its cell
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.22f;
                float e = Mathf.Clamp01(k);
                v.transform.localPosition = Vector3.Lerp(flat, CellPos(p), 1f - (1f - e) * (1f - e)) + Vector3.up * Mathf.Lerp(from, 0f, e * e * e);
                yield return null;
            }
            ReleaseLift(p);
            PutBlockBack(p, v);
            if (v) StartCoroutine(LandSquash(v.transform));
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
        /// <summary>
        /// The confirm hit shared by the one-tap tools: the hovering marker winds up a little and slams straight
        /// down onto the tile — tool-coloured shockwave, dust, a squash of the tile and a small jolt of the island.
        /// </summary>
        IEnumerator SlamMarker(Vector2Int p, Sprite icon, Color col)
        {
            EnsureFxMats();
            var go = slamGo; slamGo = null;
            if (!go)
            {
                // used by a swipe (no armed marker yet): the marker appears above the tile and comes straight down
                go = TargetTile("Slam", p, icon, float.NaN, markerMat, frameMat, 0.56f);
                go.transform.GetChild(0).localPosition = Vector3.up * ArmedHeight;
            }
            foreach (var bob in go.GetComponentsInChildren<ArmedBob>()) bob.enabled = false;
            var fl = go.transform.GetChild(0);
            float y0 = fl.localPosition.y;
            var s0 = fl.localScale;
            // wind-up: eases up a little and stretches thin, like drawing back a hammer
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.11f);
                float e = 1f - (1f - k) * (1f - k);
                fl.localPosition = Vector3.up * (y0 + 0.16f * e);
                fl.localScale = s0 * (1f - 0.08f * e);
                yield return null;
            }
            // slam: accelerates straight down
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.08f);
                fl.localPosition = Vector3.up * Mathf.Lerp(y0 + 0.16f, 0.01f, k * k * k);
                fl.localScale = s0 * Mathf.Lerp(0.92f, 1.05f, k);
                yield return null;
            }
            float surf = SurfaceY(p);
            SpawnRing(CellPos(p) + Vector3.up * (surf + 0.02f), new Color(col.r, col.g, col.b, 0.9f), 2.4f, 0.32f);
            DustBurst(CellPos(p) + Vector3.up * (surf + 0.04f), new Color(1f, 1f, 1f), 16, 0.45f);
            EmitFx(CellPos(p) + Vector3.up * (surf + 0.08f), Vector3.zero, Color.Lerp(col, Color.white, 0.55f), 6, 0.14f, 0.9f, 0.35f, 1.1f, 0.25f);
            StartCoroutine(ShakeIsland(0.18f, 0.045f));
            var v = views[p.x, p.y];
            if (v) StartCoroutine(LandSquash(v.transform));
            // the marker splats flat and is gone
            for (float k = 0f; k < 1f && go;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.14f);
                float e = 1f - (1f - k) * (1f - k);
                fl.localScale = new Vector3(s0.x * (1.05f + 0.4f * e), s0.y, s0.z * (1.05f + 0.4f * e)) * (1f - e);
                yield return null;
            }
            if (go) Destroy(go);
        }

        /// <summary>A quick squash-and-stretch as a dropped tile hits the ground.</summary>
        IEnumerator LandSquash(Transform t)
        {
            for (float k = 0f; k < 1f && t;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.22f);
                float a = Mathf.Sin(k * Mathf.PI * 2f) * (1f - k) * 0.12f;
                t.localScale = new Vector3(1f + a, 1f - a * 1.4f, 1f + a);
                yield return null;
            }
            if (t) t.localScale = Vector3.one;
        }

        static float lastLandBuzz = -1f;

        void LandDust(Vector2Int p)
        {
            if (!board.InBounds(p)) return;
            // a tile settling into its (new) place: a firm tap you can feel; two tiles landing together buzz once
            if (Time.unscaledTime - lastLandBuzz > 0.08f) { lastLandBuzz = Time.unscaledTime; Haptics.Vibrate(32, 180); }
            SpawnRing(CellPos(p) + Vector3.up * (TopY(board[p]) + 0.04f), new Color(1f, 1f, 1f, 0.75f), 2.2f, 0.45f);
            DustBurst(CellPos(p) + Vector3.up * (TopY(board[p]) + 0.05f), new Color(1f, 0.98f, 0.94f), 14, 0.5f);
        }

        /// <summary>Soft dust puffs pushed out radially from the edges of a cell.</summary>
        public void DustBurst(Vector3 center, Color color, int count, float radius)
        {
            for (int i = 0; i < count; i++)
            {
                float a = (i + Random.value * 0.6f) / count * Mathf.PI * 2f;
                var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                EmitFx(center + dir * radius, dir, color, 1, 0.26f, 0.9f, 0.5f, 0.25f, 0.04f);
            }
        }

        public IEnumerator DropAll()
        {
            var keys = new List<Vector2Int>(lifted.Keys);
            foreach (var p in keys) StartCoroutine(Drop(p));
            yield return new WaitForSeconds(0.22f);
        }

        void LateUpdate()
        {
            UpdateRoutes();
            TickCardPreview();
            float t = Time.time;
            UpdateCarry();
            foreach (var kv in lifted)
            {
                if (!kv.Value.settled) continue;
                var v = views[kv.Key.x, kv.Key.y];
                if (v) v.transform.localPosition = CellPos(kv.Key) + CarryOffset(kv.Key) + Vector3.up * (kv.Value.height + Mathf.Sin(t * 3f) * 0.05f);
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
            if (previewGo) Destroy(previewGo);
            previewGo = null;
            // whole-block lifts: no holes or carried tiles survive a rebuild (undo / restart while a tile is up)
            holes.Clear();
            carrying = carryEnding = false; carryOffset = carryTarget = carryVel = Vector3.zero;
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
        const int ShardVariants = 8;
        static readonly Dictionary<int, Mesh> shardMeshes = new Dictionary<int, Mesh>();

        /// <summary>A flat-shaded fragment about one unit across: tetrahedra, wedges and small pyramids, jittered.</summary>
        static Mesh ShardMesh(int variant)
        {
            if (shardMeshes.TryGetValue(variant, out var have) && have) return have;
            var rnd = new System.Random(4211 + variant * 97);
            System.Func<float, float> j = r => ((float)rnd.NextDouble() - 0.5f) * r;
            var v = new List<Vector3>(); var f = new List<int>();
            switch (variant % 3)
            {
                case 0:   // tetrahedron
                    v.Add(new Vector3(-0.5f + j(0.2f), -0.4f, -0.45f + j(0.2f)));
                    v.Add(new Vector3(0.5f + j(0.2f), -0.4f, -0.3f + j(0.2f)));
                    v.Add(new Vector3(j(0.3f), -0.4f, 0.55f + j(0.2f)));
                    v.Add(new Vector3(j(0.5f), 0.5f + j(0.2f), j(0.5f)));
                    f.AddRange(new[] { 0, 2, 1, 0, 1, 3, 1, 2, 3, 2, 0, 3 });
                    break;
                case 1:   // wedge (triangular prism)
                    for (int k = 0; k < 2; k++)
                    {
                        float y = k == 0 ? -0.4f : 0.4f + j(0.2f);
                        v.Add(new Vector3(-0.5f + j(0.2f), y, -0.4f + j(0.2f)));
                        v.Add(new Vector3(0.5f + j(0.2f), y, -0.35f + j(0.2f)));
                        v.Add(new Vector3(j(0.4f), y, 0.5f + j(0.2f)));
                    }
                    f.AddRange(new[] { 0, 2, 1, 3, 4, 5, 0, 1, 4, 0, 4, 3, 1, 2, 5, 1, 5, 4, 2, 0, 3, 2, 3, 5 });
                    break;
                default:   // square pyramid, leaning
                    v.Add(new Vector3(-0.5f + j(0.2f), -0.4f, -0.5f + j(0.2f)));
                    v.Add(new Vector3(0.5f + j(0.2f), -0.4f, -0.5f + j(0.2f)));
                    v.Add(new Vector3(0.5f + j(0.2f), -0.4f, 0.5f + j(0.2f)));
                    v.Add(new Vector3(-0.5f + j(0.2f), -0.4f, 0.5f + j(0.2f)));
                    v.Add(new Vector3(j(0.6f), 0.5f + j(0.25f), j(0.6f)));
                    f.AddRange(new[] { 0, 2, 1, 0, 3, 2, 0, 1, 4, 1, 2, 4, 2, 3, 4, 3, 0, 4 });
                    break;
            }
            // flat shading: every triangle gets its own vertices
            var verts = new List<Vector3>(); var tris = new List<int>();
            for (int i = 0; i < f.Count; i++) { verts.Add(v[f[i]]); tris.Add(i); }
            var m = new Mesh { name = "Shard" + variant };
            m.SetVertices(verts); m.SetTriangles(tris, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            shardMeshes[variant] = m;
            return m;
        }

        void SpawnShards(Vector3 center, Cell c)
        {
            var pal = palette;
            float top = Mathf.Max(1, c.height) * HeightUnit;
            float bottom = TerrainBuilder.Bottom;
            float topThick = 0.16f;
            float bodyH = top - bottom - topThick;
            var layers = new List<(float y0, float y1, Color col)>
            {
                (top - topThick, top, c.HasRoad ? new Color(0.3f, 0.32f, 0.38f) : pal.groundA),
                (bottom + bodyH * 0.5f, top - topThick, pal.sideTop),
                (bottom, bottom + bodyH * 0.5f, pal.sideBottom),
            };
            var rnd = new System.Random(c.decorSeed + 99);
            var cols = new List<Collider>();
            bool topLayer = true;
            foreach (var layer in layers)
            {
                int n = 3;   // (more, smaller fragments)
                float cell = 1f / n;
                topLayer = false;
                for (int ix = 0; ix < n; ix++)
                    for (int iz = 0; iz < n; iz++)
                    {
                        float h = layer.y1 - layer.y0;
                        var local = new Vector3(-0.5f + cell * (ix + 0.5f), (layer.y0 + layer.y1) * 0.5f, -0.5f + cell * (iz + 0.5f));
                        // a faceted fragment (tetrahedron / wedge / pyramid), not a cube: the block cracks apart
                        var go = new GameObject("Shard", typeof(MeshFilter), typeof(MeshRenderer));
                        var shardMesh = ShardMesh(rnd.Next(ShardVariants));
                        go.GetComponent<MeshFilter>().sharedMesh = shardMesh;
                        go.transform.SetParent(transform, false);
                        go.transform.localPosition = center + local;
                        go.transform.localRotation = Quaternion.Euler((float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 360f);
                        float jitter = 0.9f + (float)rnd.NextDouble() * 0.35f;
                        go.transform.localScale = new Vector3(cell * jitter * 1.15f, Mathf.Max(h, cell * 0.6f) * (0.8f + (float)rnd.NextDouble() * 0.3f), cell * jitter * 1.15f);
                        go.GetComponent<Renderer>().sharedMaterial = ShardMat(layer.col);
                        var mc = go.AddComponent<MeshCollider>();
                        mc.sharedMesh = shardMesh; mc.convex = true;
                        var rb = go.AddComponent<Rigidbody>();
                        rb.mass = 0.2f;
                        var outward = new Vector3(local.x, 0f, local.z).normalized;
                        if (outward == Vector3.zero) outward = Random.insideUnitSphere.normalized;
                        // blown up and out of the hole (the deeper the block, the harder it is thrown up), so the pieces
                        // land around the crater instead of piling up in it
                        float depth01 = Mathf.Clamp01((top - local.y) / Mathf.Max(0.01f, top - bottom));
                        rb.linearVelocity = outward * (2.6f + (float)rnd.NextDouble() * 2.2f) + Vector3.up * (4.2f + depth01 * 2.5f + (float)rnd.NextDouble() * 1.8f);
                        rb.angularVelocity = Random.insideUnitSphere * 16f;
                        cols.Add(go.GetComponent<Collider>());
                        StartCoroutine(ShrinkAway(go.transform, 0.45f + (float)rnd.NextDouble() * 0.4f));
                    }
            }
            // the pieces bounce off the island but not off each other (no jam in the crater)
            for (int i = 0; i < cols.Count; i++)
                for (int j = i + 1; j < cols.Count; j++)
                    Physics.IgnoreCollision(cols[i], cols[j]);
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
                // the island sits right on the floor (its shadow starts at its foot, nothing floats)
                floor.transform.localPosition = new Vector3(BoardCenter.x, TerrainBuilder.Bottom - 0.01f, BoardCenter.z);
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
            const float depth = 0.02f;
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
            // never below the ground surface: a target over water (or a lower cell) is lifted up to ground level so it
            // isn't sunk behind the banks and trees around it
            root.transform.localPosition = CellPos(p) + Vector3.up * Mathf.Max(SurfaceY(p), HeightUnit + 0.03f);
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

        public void ShowMarkers(IEnumerable<MarkerSpec> specs) => ShowTargetHints(specs);

        public bool HasMarker(Vector2Int p)
        {
            foreach (var m in markers) if (m && m.GetComponent<MarkerRef>().pos == p) return true;
            foreach (var h in hints) if (h && h.GetComponent<MarkerRef>().pos == p) return true;
            return false;
        }

        public void ClearMarkers()
        {
            foreach (var m in markers) if (m) Destroy(m);
            markers.Clear();
            foreach (var h in hints) if (h) Destroy(h);
            hints.Clear();
        }

        /// <summary>
        /// Mobile stand-in for the original's mouse-hover preview: the first tap "arms" a one-tap tool on a tile
        /// (its icon hovers over the tile on a dashed line), the second tap on the same tile confirms.
        /// </summary>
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
            yield return SlamMarker(p, icons ? icons.iconRotate : null, ToolInfo.Color(ToolType.Rotate));
            yield return Lift(p, 1.2f, icons ? icons.iconRotate : null);
            var v = views[p.x, p.y];
            if (lifted.TryGetValue(p, out var fx)) fx.settled = false;
            float k = 0f;
            while (k < 1f && v)
            {
                k += Time.deltaTime / 0.34f;
                float kk = Mathf.Clamp01(k);
                v.transform.localRotation = Quaternion.Euler(0f, 90f * EaseOutBack(kk * kk * (3f - 2f * kk)), 0f);
                yield return null;
            }
            yield return new WaitForSeconds(0.05f);
            yield return Drop(p);
            RebuildCell(p, false);
        }

        /// <summary>A small cartoon bomb: round dark body with a shine, a cap, a fuse and a flickering spark.</summary>
        GameObject CreateBomb(Transform parent)
        {
            var root = new GameObject("Bomb");
            root.transform.SetParent(parent, false);
            System.Func<PrimitiveType, string, Color, Vector3, Vector3, Vector3, GameObject> Part = (type, name, col, pos, scale, euler) =>
            {
                var go = GameObject.CreatePrimitive(type);
                Destroy(go.GetComponent<Collider>());
                go.name = name;
                go.transform.SetParent(root.transform, false);
                go.transform.localPosition = pos;
                go.transform.localScale = scale;
                go.transform.localEulerAngles = euler;
                var mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = ShardMat(col);
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                return go;
            };
            Part(PrimitiveType.Sphere, "Body", new Color(0.17f, 0.18f, 0.24f), Vector3.zero, Vector3.one * 0.46f, Vector3.zero);
            Part(PrimitiveType.Sphere, "Shine", new Color(0.55f, 0.58f, 0.7f), new Vector3(-0.09f, 0.11f, -0.12f), new Vector3(0.09f, 0.06f, 0.09f), new Vector3(30f, 0f, 20f));
            Part(PrimitiveType.Cylinder, "Cap", new Color(0.42f, 0.44f, 0.52f), new Vector3(0.09f, 0.2f, 0f), new Vector3(0.13f, 0.045f, 0.13f), new Vector3(0f, 0f, -28f));
            Part(PrimitiveType.Cylinder, "Fuse", new Color(0.86f, 0.74f, 0.52f), new Vector3(0.15f, 0.29f, 0f), new Vector3(0.035f, 0.07f, 0.035f), new Vector3(0f, 0f, -38f));
            var spark = Part(PrimitiveType.Cube, "Spark", new Color(1f, 0.85f, 0.25f), new Vector3(0.2f, 0.36f, 0f), Vector3.one * 0.09f, Vector3.zero);
            spark.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            spark.AddComponent<FuseSpark>();
            return root;
        }

        /// <summary>
        /// Destroy, after the original's bomb: the bomb drops onto the tile, swells as the fuse burns down and
        /// blows the block apart — the whole ground column breaks into small blocks that fly out, bounce on the
        /// island and shrink away, the tile's own trees / road pieces are flung off, and water fills the hole.
        /// </summary>
        public IEnumerator AnimateDestroyLift(Vector2Int p)
        {
            EnsureFxMats();
            var v = views[p.x, p.y];
            var oldCell = shown[p];
            float top = TopY(oldCell);
            var center = CellPos(p) + Vector3.up * top;

            // 1. the bomb plate slams straight down onto the tile (made fresh when the tool was used by a swipe)
            if (!slamGo)
            {
                slamGo = TargetTile("Slam", p, icons ? icons.iconDestroy : null, float.NaN, markerMat, frameMat, 0.56f);
                slamGo.transform.GetChild(0).localPosition = Vector3.up * ArmedHeight;
            }
            yield return SlamMarker(p, icons ? icons.iconDestroy : null, ToolInfo.Color(ToolType.Destroy));

            // 3. boom: flash, fireball, shockwave, the island jolts
            // 3. the block cracks apart like bricks (as in the original): a soft puff of dust, no fireball
            SfxPlayer.Play(Sfx.Destroy);
            SpawnPoof(center + Vector3.up * 0.25f, new Color(1f, 0.98f, 0.92f), 1.2f);
            SpawnRing(center + Vector3.up * 0.04f, new Color(1f, 0.95f, 0.85f, 0.7f), 2.4f, 0.35f);
            StartCoroutine(ShakeIsland(0.2f, 0.05f));

            // 4. the block breaks: its decor is flung off and the ground column bursts into small blocks
            if (v)
            {
                BurstDecor(v.transform, center);
                v.SetActive(false);
            }
            if (oldCell.height > 0)
            {
                shown[p] = board[p];          // the hole shows water right away
                detached.Remove(p);
                RebuildTerrain();
                SpawnShards(CellPos(p), oldCell);
            }
            SpawnPoof(center + Vector3.up * 0.1f, new Color(0.75f, 0.72f, 0.68f), 1.8f);   // dust
            EmitFx(center + Vector3.up * 0.25f, Vector3.zero, new Color(0.82f, 0.8f, 0.78f), 18, 0.42f, 1.6f, 0.8f, 1.2f, 0.35f);
            DustBurst(center + Vector3.up * 0.05f, new Color(0.9f, 0.88f, 0.84f), 18, 0.55f);
            yield return new WaitForSeconds(0.22f);

            // 5. the water settles over the gap
            SpawnRing(CellPos(p) + Vector3.up * (TerrainBuilder.WaterLevel + 0.02f), new Color(0.85f, 0.95f, 1f, 0.8f), 1.7f, 0.5f);
            yield return new WaitForSeconds(0.15f);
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
                float damp = (1f - k) * (1f - k) * amount;
                float w = k * duration * 60f;
                transform.localPosition = home + new Vector3(Mathf.Sin(w * 2.1f) * damp, -Mathf.Abs(Mathf.Sin(w * 1.7f)) * damp * 0.6f, Mathf.Cos(w * 2.5f) * damp * 0.8f);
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
            bool up = TopY(board[p]) > oldTop;
            var tool = up ? ToolType.Raise : ToolType.Lower;
            yield return SlamMarker(p, icons ? (up ? icons.iconRaise : icons.iconLower) : null, ToolInfo.Color(tool));
            if (views[p.x, p.y]) Destroy(views[p.x, p.y]);
            shown[p] = board[p];
            views[p.x, p.y] = CreateCell(p);
            float newTop = TopY(board[p]);
            SpawnRing(CellPos(p) + Vector3.up * (Mathf.Min(oldTop, newTop) + 0.03f), new Color(1f, 1f, 1f, 0.6f), 1.8f, 0.35f);
            // lower: hammered straight down (quick, overshoots and bounces back); raise: springs up
            yield return AnimateColumn(p, oldTop, board[p].height, up ? 0.32f : 0.2f, true, views[p.x, p.y]);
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
            object reshape = null;   // whole blocks fly with their own height: no column reshaping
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
            LandDust(a); LandDust(b);
            RebuildAll();
            SquashCell(a); SquashCell(b);
        }

        public IEnumerator AnimateCopyLift(Vector2Int src, Vector2Int dst)
        {
            ClearMarkers();
            if (!IsLifted(src)) yield return Lift(src);
            var vs = views[src.x, src.y];
            var ghost = TakeCarryGhost();   // dragged copy: it flies on from where the finger left it
            if (!ghost)
            {
                ghost = Instantiate(vs, transform);
                ghost.name = "CopyGhost";
                foreach (var c in ghost.GetComponentsInChildren<Collider>()) Destroy(c);
            }
            var line = DashedLine(CellPos(dst), TopY(board[dst]) + 0.01f, LiftHeight + TerrainBuilder.Bottom - 0.02f, ghost.transform, TerrainBuilder.Bottom - 0.03f);
            EmitFx(vs.transform.localPosition + Vector3.up * 0.3f, Vector3.zero, new Color(0.55f, 1f, 0.92f), 10, 0.2f, 1.1f, 0.45f, 0.6f, 0.3f);
            // the target's surface goes, its column takes the copied height while the copy flies over
            var dstView = views[dst.x, dst.y];
            if (dstView) dstView.SetActive(false);
            // the target's block makes way: a hole the copy drops into
            holes.Add(dst); RebuildTerrain(); RefreshDirtAround(dst);
            object reshape = null;
            yield return Fly(ghost.transform, ghost.transform.localPosition, CellPos(dst) + Vector3.up * LiftHeight, 0.6f, 0.4f);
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
            EmitFx(CellPos(dst) + Vector3.up * (TopY(board[dst]) + 0.15f), Vector3.zero, new Color(0.55f, 1f, 0.92f), 10, 0.2f, 1.1f, 0.45f, 0.8f, 0.3f);
            LandDust(dst);
            yield return new WaitForSeconds(0.05f);   // the source's drop has ended by now
            Destroy(ghost);
            RebuildAll();
            SquashCell(dst);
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
