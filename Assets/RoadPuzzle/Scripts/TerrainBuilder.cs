using System;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Builds the island as one flat-shaded mesh from a height grid.
    /// Submesh 0 = ground (vertex colours: checker tops, bevels, lip, sides). Submesh 1 = water tiles.
    /// heightAt(cell): &gt;=1 ground level, 0 = water tile, &lt;0 = outside the island.
    /// </summary>
    public static class TerrainBuilder
    {
        public const float HeightUnit = 0.5f;
        public const float Bevel = 0.07f;
        public const float Lip = 0.06f;
        public const float WaterLevel = 0.12f;
        public const float Bottom = -0.32f;

        public struct Palette
        {
            public Color groundA, groundB, edge, lip, sideTop, sideBottom;
        }

        /// <summary>Optional extra sink of a cell's own top that its neighbours ignore (the cell's view fills the gap, e.g. a sunken road).</summary>
        public static Func<Vector2Int, float> SoftDip;

        public static Palette Colors = new Palette
        {
            groundA = new Color32(128, 198, 98, 255),
            groundB = new Color32(119, 189, 92, 255),
            edge = new Color32(148, 212, 112, 255),
            lip = new Color32(88, 152, 76, 255),
            sideTop = new Color32(214, 148, 96, 255),
            sideBottom = new Color32(150, 96, 66, 255),
        };

        public static void SetTheme(MapTheme t)
        {
            if (!t) return;
            Colors = new Palette { groundA = t.groundA, groundB = t.groundB, edge = t.groundEdge, lip = t.groundLip, sideTop = t.sideTop, sideBottom = t.sideBottom };
        }

        class Builder
        {
            public readonly List<Vector3> v = new List<Vector3>();
            public readonly List<Color> c = new List<Color>();
            public readonly List<int>[] t = { new List<int>(), new List<int>() };
            readonly bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;

            Color Col(Color x) => linear ? x.linear : x;

            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 normal, Color ca, Color cb, Color ccc, Color cd)
            {
                if (Vector3.Dot(Vector3.Cross(b - a, cc - a), normal) < 0f)
                {
                    (a, d) = (d, a); (b, cc) = (cc, b);
                    (ca, cd) = (cd, ca); (cb, ccc) = (ccc, cb);
                }
                int i = v.Count;
                v.Add(a); v.Add(b); v.Add(cc); v.Add(d);
                c.Add(Col(ca)); c.Add(Col(cb)); c.Add(Col(ccc)); c.Add(Col(cd));
                var tl = t[sub];
                tl.Add(i); tl.Add(i + 1); tl.Add(i + 2);
                tl.Add(i); tl.Add(i + 2); tl.Add(i + 3);
            }

            public void Quad(int sub, Vector3 a, Vector3 b, Vector3 cc, Vector3 d, Vector3 normal, Color col) => Quad(sub, a, b, cc, d, normal, col, col, col, col);
        }

        // rotate canonical (north-facing) local coordinates to side k (0=N,1=E,2=S,3=W), clockwise from above
        static Vector3 R(Vector3 p, int k)
        {
            for (int i = 0; i < k; i++) p = new Vector3(p.z, p.y, -p.x);
            return p;
        }

        /// <param name="dipAt">Optional: how far a land cell's top is sunk below its level (the socket left under a
        /// lifted surface). Neighbours get walls down into the dip.</param>
        public static Mesh Build(Func<Vector2Int, int> heightAt, IEnumerable<Vector2Int> cells, Vector3 offset, Mesh mesh = null,
            Func<Vector2Int, float> dipAt = null)
        {
            var b = new Builder();
            foreach (var p in cells)
            {
                int h = heightAt(p);
                var o = new Vector3(p.x, 0f, p.y) + offset;
                if (h > 0) BuildLand(b, p, h, heightAt, dipAt, o);
                else if (h == 0) BuildWater(b, p, heightAt, o);
            }
            if (mesh == null) mesh = new Mesh { name = "Terrain" };
            mesh.Clear();
            mesh.indexFormat = b.v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(b.v);
            mesh.SetColors(b.c);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(b.t[0], 0);
            mesh.SetTriangles(b.t[1], 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void BuildWater(Builder b, Vector2Int p, Func<Vector2Int, int> heightAt, Vector3 o)
        {
            b.Quad(1, o + new Vector3(-0.5f, WaterLevel, -0.5f), o + new Vector3(-0.5f, WaterLevel, 0.5f),
                   o + new Vector3(0.5f, WaterLevel, 0.5f), o + new Vector3(0.5f, WaterLevel, -0.5f), Vector3.up, Color.white);
            for (int s = 0; s < 4; s++)
            {
                if (heightAt(p + DirUtil.Delta[s]) >= 0) continue; // only the island rim needs a side
                var n = R(Vector3.forward, s);
                b.Quad(1, o + R(new Vector3(-0.5f, WaterLevel, 0.5f), s), o + R(new Vector3(0.5f, WaterLevel, 0.5f), s),
                       o + R(new Vector3(0.5f, Bottom, 0.5f), s), o + R(new Vector3(-0.5f, Bottom, 0.5f), s), n, Color.white);
            }
        }

        static float LandTop(Vector2Int p, int h, Func<Vector2Int, float> dipAt) => h * HeightUnit - (dipAt != null ? dipAt(p) : 0f);

        static void BuildLand(Builder b, Vector2Int p, int h, Func<Vector2Int, int> heightAt, Func<Vector2Int, float> dipAt, Vector3 o)
        {
            var pal = Colors;
            float top = LandTop(p, h, dipAt) - (SoftDip != null ? SoftDip(p) : 0f);
            var drop = new bool[4];
            var low = new float[4];
            for (int s = 0; s < 4; s++)
            {
                var n = p + DirUtil.Delta[s];
                int nh = heightAt(n);
                low[s] = nh < 0 ? Bottom : nh == 0 ? WaterLevel - 0.02f : LandTop(n, nh, dipAt);
                drop[s] = low[s] < top - 0.001f;
            }

            float iN = drop[0] ? Bevel : 0f, iE = drop[1] ? Bevel : 0f, iS = drop[2] ? Bevel : 0f, iW = drop[3] ? Bevel : 0f;
            var grass = ((p.x + p.y) & 1) == 0 ? pal.groundA : pal.groundB;
            b.Quad(0, o + new Vector3(-0.5f + iW, top, -0.5f + iS), o + new Vector3(-0.5f + iW, top, 0.5f - iN),
                   o + new Vector3(0.5f - iE, top, 0.5f - iN), o + new Vector3(0.5f - iE, top, -0.5f + iS), Vector3.up, grass);

            for (int s = 0; s < 4; s++)
            {
                if (!drop[s]) continue;
                int left = (s + 3) % 4, right = (s + 1) % 4;
                float l = -0.5f + (drop[left] ? Bevel : 0f);
                float r = 0.5f - (drop[right] ? Bevel : 0f);
                var n = R(Vector3.forward, s);

                b.Quad(0, o + R(new Vector3(l, top, 0.5f - Bevel), s), o + R(new Vector3(r, top, 0.5f - Bevel), s),
                       o + R(new Vector3(r, top - Bevel, 0.5f), s), o + R(new Vector3(l, top - Bevel, 0.5f), s),
                       (n + Vector3.up).normalized, pal.edge);

                if (drop[right])
                {
                    b.Quad(0, o + R(new Vector3(0.5f - Bevel, top, 0.5f - Bevel), s), o + R(new Vector3(0.5f - Bevel, top - Bevel, 0.5f), s),
                           o + R(new Vector3(0.5f, top - Bevel, 0.5f), s), o + R(new Vector3(0.5f, top - Bevel, 0.5f - Bevel), s),
                           (n + R(Vector3.forward, right) + Vector3.up).normalized, pal.edge);
                }

                float wallTop = top - Bevel;
                float lipBottom = Mathf.Max(low[s], wallTop - Lip);
                b.Quad(0, o + R(new Vector3(-0.5f, wallTop, 0.5f), s), o + R(new Vector3(0.5f, wallTop, 0.5f), s),
                       o + R(new Vector3(0.5f, lipBottom, 0.5f), s), o + R(new Vector3(-0.5f, lipBottom, 0.5f), s), n, pal.lip);
                if (lipBottom > low[s] + 0.001f)
                {
                    b.Quad(0, o + R(new Vector3(-0.5f, lipBottom, 0.5f), s), o + R(new Vector3(0.5f, lipBottom, 0.5f), s),
                           o + R(new Vector3(0.5f, low[s], 0.5f), s), o + R(new Vector3(-0.5f, low[s], 0.5f), s), n,
                           pal.sideTop, pal.sideTop, pal.sideBottom, pal.sideBottom);
                }
            }
        }
    }
}
