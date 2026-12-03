using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>How a level's route is drawn and who travels it.</summary>
    public enum RouteStyle { Road, Canal, Rail }

    /// <summary>Small helper: flat-shaded low-poly geometry with one submesh per colour.</summary>
    public class LowPoly
    {
        readonly List<Vector3> v = new List<Vector3>();
        readonly List<Vector3> n = new List<Vector3>();
        readonly List<Color> cols = new List<Color>();
        readonly List<List<int>> subs = new List<List<int>>();

        List<int> Sub(Color c)
        {
            for (int i = 0; i < cols.Count; i++) if (cols[i] == c) return subs[i];
            cols.Add(c); var l = new List<int>(); subs.Add(l); return l;
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col)
        {
            var nr = Vector3.Cross(b - a, c - a).normalized;
            int o = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d);
            for (int i = 0; i < 4; i++) n.Add(nr);
            var t = Sub(col);
            t.Add(o); t.Add(o + 1); t.Add(o + 2); t.Add(o); t.Add(o + 2); t.Add(o + 3);
        }

        public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col)
        {
            var nr = Vector3.Cross(b - a, c - a).normalized;
            int o = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            for (int i = 0; i < 3; i++) n.Add(nr);
            var t = Sub(col); t.Add(o); t.Add(o + 1); t.Add(o + 2);
        }

        public void QuadFacing(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, Color col)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) Quad(d, c, b, a, col); else Quad(a, b, c, d, col);
        }

        public void TriFacing(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color col)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), outward) < 0f) Tri(c, b, a, col); else Tri(a, b, c, col);
        }

        /// <summary>Box from its centre, its axes (right / up / forward, unit) and full sizes. No bottom face.</summary>
        public void Box(Vector3 c, Vector3 r, Vector3 u, Vector3 f, float sx, float sy, float sz, Color col, Color? topCol = null)
        {
            r *= sx * 0.5f; u *= sy * 0.5f; f *= sz * 0.5f;
            Vector3 p000 = c - r - u - f, p100 = c + r - u - f, p010 = c - r + u - f, p110 = c + r + u - f;
            Vector3 p001 = c - r - u + f, p101 = c + r - u + f, p011 = c - r + u + f, p111 = c + r + u + f;
            Quad(p010, p011, p111, p110, topCol ?? col);   // top
            Quad(p000, p010, p110, p100, col);             // back (-f)
            Quad(p101, p111, p011, p001, col);             // front (+f)
            Quad(p001, p011, p010, p000, col);             // left
            Quad(p100, p110, p111, p101, col);             // right
        }

        public void Box(Vector3 c, float sx, float sy, float sz, Color col, Color? topCol = null)
            => Box(c, Vector3.right, Vector3.up, Vector3.forward, sx, sy, sz, col, topCol);

        /// <summary>Upright prism (n sides) standing on its base centre.</summary>
        public void Cylinder(Vector3 baseC, Vector3 axis, float radius, float length, int sides, Color col, Color? capCol = null)
        {
            axis.Normalize();
            var a = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            var b = Vector3.Cross(axis, a);
            var top = baseC + axis * length;
            for (int i = 0; i < sides; i++)
            {
                float t0 = i / (float)sides * Mathf.PI * 2f, t1 = (i + 1) / (float)sides * Mathf.PI * 2f;
                var d0 = (a * Mathf.Cos(t0) + b * Mathf.Sin(t0)) * radius;
                var d1 = (a * Mathf.Cos(t1) + b * Mathf.Sin(t1)) * radius;
                QuadFacing(baseC + d0, baseC + d1, top + d1, top + d0, d0 + d1, col);
                TriFacing(top, top + d0, top + d1, axis, capCol ?? col);
                TriFacing(baseC, baseC + d1, baseC + d0, -axis, capCol ?? col);
            }
        }

        static readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();

        public static Material Mat(Color c)
        {
            if (!mats.TryGetValue(c, out var m) || !m)
            {
                m = new Material(Shader.Find("Standard")) { color = c, name = "LowPoly_" + ColorUtility.ToHtmlStringRGB(c) };
                m.SetFloat("_Glossiness", c.a < 0.99f ? 0.6f : 0.12f);
                m.color = new Color(c.r, c.g, c.b, 1f);
                m.enableInstancing = true;
                mats[c] = m;
            }
            return m;
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name };
            if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(v); mesh.SetNormals(n);
            mesh.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
            mesh.RecalculateBounds();
            return mesh;
        }

        public Material[] Materials()
        {
            var m = new Material[cols.Count];
            for (int i = 0; i < cols.Count; i++) m[i] = Mat(cols[i]);
            return m;
        }

        public GameObject Build(string name, Transform parent, bool shadows = true)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = ToMesh(name);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterials = Materials();
            mr.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }
    }

    public partial class BoardView
    {
        RouteStyle routeStyle;
        public RouteStyle Style => routeStyle;
        public void SetRouteStyle(RouteStyle s) => routeStyle = s;

        /// <summary>Centre lines of a road mask in tile space (same shapes as the trail): straight, quarter arc or spokes.</summary>
        static List<List<Vector3>> MaskLines(int mask, out Vector3? arcIn, out Vector3? arcOut, out bool hub)
        {
            var dirs = new List<Vector3>();
            for (int d = 0; d < 4; d++) if ((mask & (1 << d)) != 0) dirs.Add(DirUtil.World((Dir)d));
            var lines = new List<List<Vector3>>();
            arcIn = null; arcOut = null; hub = false;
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
            else { foreach (var d in dirs) lines.Add(new List<Vector3> { Vector3.zero, d * 0.5f }); hub = true; }
            return lines;
        }

        static Vector3 Tangent(List<Vector3> l, int i)
        {
            var t = i + 1 < l.Count ? l[i + 1] - l[i] : l[i] - l[i - 1];
            t.y = 0f; return t.normalized;
        }

        // ------------------------------------------------------------ canal (boat levels)
        static readonly Dictionary<int, Mesh> canalMeshes = new Dictionary<int, Mesh>();
        Material canalMat;

        static Mesh CanalWaterMesh(int mask)
        {
            if (canalMeshes.TryGetValue(mask, out var cached) && cached) return cached;
            var lines = MaskLines(mask, out var ai, out var ao, out var hub);
            var v = new List<Vector3>(); var tri = new List<int>();
            foreach (var l in lines) Ribbon(l, 0.62f, 0f, v, tri, ai, ao);
            if (hub) Disc(0.31f, 0f, v, tri);
            var mesh = new Mesh { name = "Canal_" + mask };
            mesh.SetVertices(v);
            mesh.subMeshCount = 1; mesh.SetTriangles(tri, 0);
            var nrm = new Vector3[v.Count]; for (int i = 0; i < nrm.Length; i++) nrm[i] = Vector3.up;
            mesh.normals = nrm; mesh.RecalculateBounds();
            canalMeshes[mask] = mesh;
            return mesh;
        }

        void CanalPiece(Transform parent, int mask, float top)
        {
            var go = new GameObject("canal-water", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, top - DirtDepth * 0.45f, 0f);
            go.GetComponent<MeshFilter>().sharedMesh = CanalWaterMesh(mask);
            Color water = theme ? theme.waterColor : (Color)new Color32(140, 205, 240, 255);
            var deep = Color.Lerp(water, new Color(0.1f, 0.35f, 0.55f), 0.25f); deep.a = 0.98f;   // a < 1: glossy
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { LowPoly.Mat(deep) };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        // ------------------------------------------------------------ railway (train levels)
        static readonly Dictionary<int, Mesh> railMeshes = new Dictionary<int, Mesh>();
        static readonly Color Ballast = new Color32(150, 140, 128, 255), Sleeper = new Color32(112, 78, 52, 255), Steel = new Color(0.72f, 0.74f, 0.78f, 0.97f);

        static Mesh RailMesh(int mask)
        {
            if (railMeshes.TryGetValue(mask, out var cached) && cached) return cached;
            var lines = MaskLines(mask, out var ai, out var ao, out var hub);
            var g = new LowPoly();
            // ballast bed: a low ribbon
            var bv = new List<Vector3>(); var bt = new List<int>();
            foreach (var l in lines) Ribbon(l, 0.5f, 0.012f, bv, bt, ai, ao);
            if (hub) Disc(0.25f, 0.012f, bv, bt);
            for (int i = 0; i + 2 < bt.Count; i += 3) g.TriFacing(bv[bt[i]], bv[bt[i + 1]], bv[bt[i + 2]], Vector3.up, Ballast);
            foreach (var l in lines)
            {
                // sleepers every 1/8 tile
                var len = new List<float> { 0f };
                for (int i = 1; i < l.Count; i++) len.Add(len[i - 1] + Vector3.Distance(l[i - 1], l[i]));
                float total = len[len.Count - 1];
                for (float s = 0.0625f; s < total; s += 0.125f)
                {
                    int i = 1; while (i < l.Count - 1 && len[i] < s) i++;
                    float t = (s - len[i - 1]) / Mathf.Max(1e-5f, len[i] - len[i - 1]);
                    var p = Vector3.Lerp(l[i - 1], l[i], t);
                    var f = (l[i] - l[i - 1]); f.y = 0f; f.Normalize();
                    var r = new Vector3(f.z, 0f, -f.x);
                    g.Box(p + Vector3.up * 0.028f, r, Vector3.up, f, 0.42f, 0.03f, 0.065f, Sleeper);
                }
                // two rails
                for (int side = -1; side <= 1; side += 2)
                    for (int i = 0; i + 1 < l.Count; i++)
                    {
                        var ta = i == 0 && ai.HasValue ? ai.Value : Tangent(l, i);
                        var tb = i + 2 == l.Count && ao.HasValue ? ao.Value : Tangent(l, i + 1);
                        var na = new Vector3(ta.z, 0f, -ta.x) * 0.13f * side;
                        var nb = new Vector3(tb.z, 0f, -tb.x) * 0.13f * side;
                        Vector3 a = l[i] + na, b = l[i + 1] + nb;
                        var ra = new Vector3(ta.z, 0f, -ta.x) * 0.016f; var rb = new Vector3(tb.z, 0f, -tb.x) * 0.016f;
                        float y0 = 0.04f, y1 = 0.07f;
                        Vector3 up0 = Vector3.up * y0, up1 = Vector3.up * y1;
                        g.QuadFacing(a - ra + up1, b - rb + up1, b + rb + up1, a + ra + up1, Vector3.up, Steel);
                        g.QuadFacing(a - ra + up0, b - rb + up0, b - rb + up1, a - ra + up1, -ra, Steel);
                        g.QuadFacing(a + ra + up1, b + rb + up1, b + rb + up0, a + ra + up0, ra, Steel);
                    }
            }
            var mesh = g.ToMesh("Rail_" + mask);
            railMeshes[mask] = mesh;
            railMats[mask] = g.Materials();
            return mesh;
        }
        static readonly Dictionary<int, Material[]> railMats = new Dictionary<int, Material[]>();

        void RailPiece(Transform parent, int mask, float top)
        {
            var go = new GameObject("road-rail", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, top, 0f);
            go.GetComponent<MeshFilter>().sharedMesh = RailMesh(mask);
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterials = railMats[mask];
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        // ------------------------------------------------------------ houses
        static readonly Color[] HouseWalls =
        {
            new Color32(246, 236, 214, 255), new Color32(250, 250, 244, 255), new Color32(246, 222, 160, 255),
            new Color32(196, 222, 236, 255), new Color32(236, 196, 176, 255),
        };
        static readonly Color[] HouseRoofs =
        {
            new Color32(206, 84, 64, 255), new Color32(120, 82, 66, 255), new Color32(86, 112, 150, 255),
            new Color32(214, 124, 70, 255), new Color32(96, 128, 92, 255),
        };
        static readonly Color Glass = new Color(0.36f, 0.5f, 0.62f, 0.95f), DoorCol = new Color32(110, 72, 48, 255);

        void HouseDecor(Transform parent, Cell c, float top)
        {
            var rnd = new System.Random(c.decorSeed * 5 + 11);
            var g = new LowPoly();
            Color wall = HouseWalls[rnd.Next(HouseWalls.Length)], roof = HouseRoofs[rnd.Next(HouseRoofs.Length)];
            if (c.house == 2) TownBlock(g, rnd);
            else if (c.house == 3) Barn(g, rnd);
            else
            {
                // a cottage, sometimes with a smaller annex
                Cottage(g, new Vector3(0f, 0f, -0.04f), 0.5f, 0.38f, 0.28f, wall, roof, true, rnd);
                if (rnd.NextDouble() < 0.5) Cottage(g, new Vector3(0.2f, 0f, 0.27f), 0.26f, 0.2f, 0.18f, HouseWalls[rnd.Next(HouseWalls.Length)], roof, false, rnd);
            }
            var go = g.Build("House", parent);
            go.transform.localPosition = new Vector3(0f, top, 0f);
            go.transform.localRotation = Quaternion.Euler(0f, rnd.Next(4) * 90f, 0f);
            // a bush or two in the garden
            var small = theme && theme.smallDecor != null && theme.smallDecor.Length > 0 ? theme.smallDecor : set.smallDecor;
            var trees = theme && theme.trees != null && theme.trees.Length > 0 ? theme.trees : set.trees;
            small = Undergrowth(small, trees);
            if (c.house != 2 && small != null && small.Length > 0)
                for (int i = 0; i < 2; i++)
                {
                    var corner = new Vector3(i == 0 ? -0.36f : 0.36f, top, i == 0 ? 0.34f : -0.36f);
                    var s = Spawn(small[rnd.Next(small.Length)], parent, corner, rnd.Next(360));
                    if (s) { s.transform.localScale = Vector3.one * 0.6f; Recolor(s); }
                }
        }

        static void Cottage(LowPoly g, Vector3 at, float w, float d, float h, Color wall, Color roof, bool chimney, System.Random rnd)
        {
            g.Box(at + Vector3.up * h * 0.5f, w, h, d, wall);
            // gable roof along x, with a little overhang
            float ow = w * 0.5f + 0.035f, od = d * 0.5f + 0.04f, rh = h * 0.7f;
            Vector3 l0 = at + new Vector3(-ow, h, -od), l1 = at + new Vector3(-ow, h, od), r0 = at + new Vector3(ow, h, -od), r1 = at + new Vector3(ow, h, od);
            Vector3 ridgeL = at + new Vector3(-ow, h + rh, 0f), ridgeR = at + new Vector3(ow, h + rh, 0f);
            g.QuadFacing(l0, ridgeL, ridgeR, r0, new Vector3(0f, 1f, -1f), roof);
            g.QuadFacing(r1, ridgeR, ridgeL, l1, new Vector3(0f, 1f, 1f), roof);
            g.QuadFacing(l0 + Vector3.down * 0.02f, l0, r0, r0 + Vector3.down * 0.02f, Vector3.back, roof);   // eave edges
            g.QuadFacing(r1 + Vector3.down * 0.02f, r1, l1, l1 + Vector3.down * 0.02f, Vector3.forward, roof);
            // gable ends (wall colour)
            Vector3 gl0 = at + new Vector3(-w * 0.5f, h, -d * 0.5f), gl1 = at + new Vector3(-w * 0.5f, h, d * 0.5f), gt = at + new Vector3(-w * 0.5f, h + rh * (d * 0.5f) / od, 0f);
            g.TriFacing(gl1, gt, gl0, Vector3.left, wall);
            Vector3 gr0 = at + new Vector3(w * 0.5f, h, -d * 0.5f), gr1 = at + new Vector3(w * 0.5f, h, d * 0.5f), gtr = at + new Vector3(w * 0.5f, h + rh * (d * 0.5f) / od, 0f);
            g.TriFacing(gr0, gtr, gr1, Vector3.right, wall);
            // door + windows on the front (-z)
            float fz = at.z - d * 0.5f - 0.004f;
            g.Box(new Vector3(at.x - w * 0.18f, h * 0.3f, fz), 0.07f, h * 0.6f, 0.012f, DoorCol);
            g.Box(new Vector3(at.x + w * 0.18f, h * 0.55f, fz), 0.08f, 0.07f, 0.012f, Glass);
            float bz = at.z + d * 0.5f + 0.004f;
            g.Box(new Vector3(at.x - w * 0.2f, h * 0.55f, bz), 0.08f, 0.07f, 0.012f, Glass);
            g.Box(new Vector3(at.x + w * 0.2f, h * 0.55f, bz), 0.08f, 0.07f, 0.012f, Glass);
            if (chimney) g.Box(at + new Vector3(w * 0.28f, h + rh * 0.75f, d * 0.14f), 0.06f, rh * 0.8f, 0.06f, new Color32(150, 104, 88, 255));
        }

        static void TownBlock(LowPoly g, System.Random rnd)
        {
            Color[] walls = { new Color32(222, 214, 200, 255), new Color32(190, 206, 220, 255), new Color32(236, 220, 186, 255), new Color32(206, 186, 176, 255) };
            int towers = 1 + rnd.Next(2);
            for (int t = 0; t < towers; t++)
            {
                var wall = walls[rnd.Next(walls.Length)];
                float w = towers == 1 ? 0.56f : 0.36f, d = towers == 1 ? 0.5f : 0.42f;
                float h = 0.55f + (float)rnd.NextDouble() * 0.55f;
                var at = towers == 1 ? Vector3.zero : new Vector3(t == 0 ? -0.18f : 0.2f, 0f, t == 0 ? 0.12f : -0.14f);
                g.Box(at + Vector3.up * h * 0.5f, w, h, d, wall, Color.Lerp(wall, Color.gray, 0.35f));
                // window bands on all four sides
                for (float y = 0.12f; y < h - 0.06f; y += 0.13f)
                {
                    g.Box(at + new Vector3(0f, y, -d * 0.5f - 0.004f), w * 0.8f, 0.045f, 0.01f, Glass);
                    g.Box(at + new Vector3(0f, y, d * 0.5f + 0.004f), w * 0.8f, 0.045f, 0.01f, Glass);
                    g.Box(at + new Vector3(-w * 0.5f - 0.004f, y, 0f), 0.01f, 0.045f, d * 0.8f, Glass);
                    g.Box(at + new Vector3(w * 0.5f + 0.004f, y, 0f), 0.01f, 0.045f, d * 0.8f, Glass);
                }
                g.Box(at + new Vector3(w * 0.15f, h + 0.04f, 0.05f), 0.14f, 0.08f, 0.12f, new Color32(160, 160, 166, 255));
            }
        }

        static void Barn(LowPoly g, System.Random rnd)
        {
            Color red = new Color32(184, 64, 52, 255), roof = new Color32(90, 70, 64, 255), trim = new Color32(246, 240, 230, 255);
            Cottage(g, Vector3.zero, 0.46f, 0.56f, 0.3f, red, roof, false, rnd);
            g.Box(new Vector3(-0.06f, 0.12f, -0.284f), 0.16f, 0.22f, 0.012f, trim);
            g.Box(new Vector3(-0.06f, 0.12f, -0.29f), 0.13f, 0.19f, 0.012f, new Color32(150, 52, 44, 255));
            // hay bale
            g.Cylinder(new Vector3(0.3f, 0.07f, -0.3f), Vector3.right, 0.07f, 0.1f, 8, new Color32(226, 196, 110, 255));
        }

        // ------------------------------------------------------------ boat + train
        /// <summary>A little tugboat, bow towards +Z, waterline at y = 0: two-tone hull with a raised bow, tyre fenders,
        /// a white deckhouse with a glazed wheelhouse on top, a striped funnel and a mast light.</summary>
        public static GameObject BuildBoat(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            Color[] uppers = { new Color32(40, 96, 168, 255), new Color32(36, 140, 116, 255), new Color32(236, 170, 48, 255), new Color32(214, 70, 58, 255) };
            var upper = uppers[rnd.Next(uppers.Length)];
            Color lower = new Color32(168, 44, 40, 255), white = new Color32(248, 248, 244, 255), deck = new Color32(200, 156, 108, 255);
            Color black = new Color32(40, 40, 46, 255), orange = new Color32(246, 128, 40, 255);
            if (upper.r > 0.8f && upper.g < 0.4f) lower = new Color32(46, 52, 70, 255);
            var g = new LowPoly();
            // outline (x, z) from the stern round to the bow; the bow sits a little higher (sheer)
            var outl = new[] { new Vector2(-0.13f, -0.3f), new Vector2(0.13f, -0.3f), new Vector2(0.145f, -0.05f), new Vector2(0.13f, 0.14f), new Vector2(0.07f, 0.28f), new Vector2(0f, 0.34f),
                               new Vector2(-0.07f, 0.28f), new Vector2(-0.13f, 0.14f), new Vector2(-0.145f, -0.05f) };
            int n = outl.Length;
            System.Func<int, float> sheer = i => Mathf.Max(0f, outl[i].y - 0.05f) * 0.25f;
            var keel = new Vector3[n]; var mid = new Vector3[n]; var rim = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                keel[i] = new Vector3(outl[i].x * 0.6f, -0.04f, outl[i].y * 0.88f);
                mid[i] = new Vector3(outl[i].x, 0.025f + sheer(i) * 0.5f, outl[i].y);
                rim[i] = new Vector3(outl[i].x * 1.02f, 0.1f + sheer(i), outl[i].y * 1.01f);
            }
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var outw = new Vector3((outl[i].x + outl[j].x) * 0.5f, 0f, (outl[i].y + outl[j].y) * 0.5f);
                g.QuadFacing(keel[i], mid[i], mid[j], keel[j], outw, lower);
                g.QuadFacing(mid[i], rim[i], rim[j], mid[j], outw, upper);
                // white sheer stripe just under the rim
                var o = outw.normalized * 0.003f;
                g.QuadFacing(rim[i] + Vector3.down * 0.03f + o, rim[i] + Vector3.down * 0.015f + o, rim[j] + Vector3.down * 0.015f + o, rim[j] + Vector3.down * 0.03f + o, outw, white);
            }
            // keel bottom and deck (fans from the middle), deck sits a little below the rim (bulwarks)
            var kc = Vector3.zero; foreach (var k in keel) kc += k; kc /= n;
            for (int i = 0; i < n; i++) g.TriFacing(kc, keel[i], keel[(i + 1) % n], Vector3.down, lower);
            var dc = new Vector3(0f, 0.08f, 0f);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                var di = new Vector3(rim[i].x * 0.9f, 0.08f + sheer(i) * 0.8f, rim[i].z * 0.94f);
                var dj = new Vector3(rim[j].x * 0.9f, 0.08f + sheer(j) * 0.8f, rim[j].z * 0.94f);
                g.TriFacing(dc, di, dj, Vector3.up, deck);
                // inner bulwark face + rim cap
                var inw = -new Vector3(di.x + dj.x, 0f, di.z + dj.z);
                g.QuadFacing(di, rim[i], rim[j], dj, inw, white);
            }
            // tyre fenders along both sides
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 3; i++)
                {
                    float z = -0.2f + i * 0.13f;
                    g.Cylinder(new Vector3(0.148f * s, 0.045f, z), Vector3.forward, 0.022f, 0.035f, 7, black);
                }
            g.Cylinder(new Vector3(0f, 0.12f, 0.33f), Vector3.forward, 0.02f, 0.03f, 7, black);   // bow fender
            // deckhouse + wheelhouse
            g.Box(new Vector3(0f, 0.135f, -0.08f), 0.19f, 0.11f, 0.24f, white);
            g.Box(new Vector3(0f, 0.15f, 0.042f), 0.15f, 0.04f, 0.004f, Glass);
            for (int s = -1; s <= 1; s += 2) g.Box(new Vector3(0.096f * s, 0.15f, -0.08f), 0.004f, 0.035f, 0.17f, Glass);
            g.Box(new Vector3(0f, 0.23f, -0.03f), 0.16f, 0.08f, 0.12f, white);
            g.Box(new Vector3(0f, 0.24f, 0.031f), 0.13f, 0.045f, 0.004f, Glass);
            for (int s = -1; s <= 1; s += 2) g.Box(new Vector3(0.081f * s, 0.24f, -0.03f), 0.004f, 0.045f, 0.09f, Glass);
            g.Box(new Vector3(0f, 0.278f, -0.03f), 0.19f, 0.018f, 0.15f, upper);
            // striped funnel behind the wheelhouse
            g.Cylinder(new Vector3(0f, 0.19f, -0.13f), Vector3.up, 0.035f, 0.07f, 8, upper);
            g.Cylinder(new Vector3(0f, 0.26f, -0.13f), Vector3.up, 0.036f, 0.025f, 8, white);
            g.Cylinder(new Vector3(0f, 0.285f, -0.13f), Vector3.up, 0.037f, 0.025f, 8, black);
            // mast + light, life ring on the deckhouse back
            g.Cylinder(new Vector3(0f, 0.287f, -0.01f), Vector3.up, 0.006f, 0.08f, 5, white);
            g.Box(new Vector3(0f, 0.372f, -0.01f), 0.018f, 0.018f, 0.018f, new Color32(255, 226, 120, 255));
            g.Cylinder(new Vector3(0f, 0.13f, -0.2f), Vector3.back, 0.03f, 0.006f, 8, orange, white);
            // a crate on the aft deck
            g.Box(new Vector3(0.05f, 0.105f, -0.255f), 0.05f, 0.045f, 0.05f, new Color32(176, 124, 72, 255));
            var root = new GameObject("Boat");
            root.transform.SetParent(parent, false);
            var mesh = g.Build("BoatMesh", root.transform);
            mesh.transform.localScale = Vector3.one * 1.12f;
            return root;
        }

        /// <summary>A toy steam locomotive, front towards +Z, standing on y = 0.</summary>
        public static GameObject BuildTrain(Transform parent, int seed)
        {
            var rnd = new System.Random(seed);
            Color[] bodies = { new Color32(206, 62, 56, 255), new Color32(46, 120, 84, 255), new Color32(52, 96, 170, 255) };
            var body = bodies[rnd.Next(bodies.Length)];
            Color dark = new Color32(46, 46, 52, 255), gold = new Color32(232, 186, 72, 255), roof = new Color32(36, 36, 40, 255);
            var g = new LowPoly();
            g.Box(new Vector3(0f, 0.055f, 0f), 0.24f, 0.04f, 0.56f, dark);                                    // chassis
            g.Cylinder(new Vector3(0f, 0.14f, -0.06f), Vector3.forward, 0.085f, 0.33f, 10, body, dark);       // boiler
            g.Box(new Vector3(0f, 0.16f, -0.18f), 0.25f, 0.2f, 0.16f, body);                                  // cab
            g.Box(new Vector3(0f, 0.27f, -0.18f), 0.29f, 0.025f, 0.21f, roof);
            g.Box(new Vector3(-0.126f, 0.19f, -0.18f), 0.004f, 0.07f, 0.08f, Glass);
            g.Box(new Vector3(0.126f, 0.19f, -0.18f), 0.004f, 0.07f, 0.08f, Glass);
            g.Cylinder(new Vector3(0f, 0.2f, 0.18f), Vector3.up, 0.03f, 0.09f, 8, dark);                      // chimney
            g.Cylinder(new Vector3(0f, 0.28f, 0.18f), Vector3.up, 0.045f, 0.025f, 8, dark);
            g.Cylinder(new Vector3(0f, 0.22f, 0.04f), Vector3.up, 0.028f, 0.04f, 8, gold);                    // dome
            g.Cylinder(new Vector3(0f, 0.14f, 0.27f), Vector3.forward, 0.03f, 0.012f, 8, gold);               // lamp
            // cow catcher
            g.QuadFacing(new Vector3(-0.12f, 0.075f, 0.28f), new Vector3(0.12f, 0.075f, 0.28f), new Vector3(0.06f, 0.015f, 0.33f), new Vector3(-0.06f, 0.015f, 0.33f), new Vector3(0f, 1f, 1f), dark);
            // wheels
            for (int s = -1; s <= 1; s += 2)
                for (int i = 0; i < 3; i++)
                {
                    float z = -0.16f + i * 0.15f;
                    g.Cylinder(new Vector3(0.125f * s, 0.05f, z), Vector3.right * s, 0.048f, 0.02f, 10, dark, i == 1 ? gold : (Color?)null);
                }
            var root = new GameObject("Train");
            root.transform.SetParent(parent, false);
            g.Build("TrainMesh", root.transform);
            return root;
        }
    }
}
