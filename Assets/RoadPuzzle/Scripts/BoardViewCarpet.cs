using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Roll Away: the island rolls up like a real carpet. The ground and everything flat on it (roads, grass) are
    /// sliced into thin strips across the roll and bent vertex by vertex onto an Archimedean spiral, so the rolled part
    /// is one continuous curved sheet (no gaps between rows). Trees, rocks, houses and vehicles ride on the sheet as
    /// rigid objects at their foot point and shrink away once they are inside the roll.
    /// </summary>
    public partial class BoardView
    {
        class CarpetPart
        {
            public Transform t;
            public bool rigid;
            // rigid: rest pose (island space) + its local pose to restore
            public Vector3 restPos; public Quaternion restRot; public Vector3 restScale;
            public Vector3 lp; public Quaternion lr; public Vector3 ls;
            public Matrix4x4 parentToIsland;
            // bent mesh
            public MeshFilter mf; public Mesh orig, mesh;
            public Vector3[] restV, restN, outV, outN;
            public Matrix4x4 islandToObj;
        }

        readonly List<CarpetPart> carpetParts = new List<CarpetPart>();
        GameObject carpetGo;
        CarpetPart carpetGround;
        bool carpetOn;

        // spiral state for the current frame
        float cEdge, cFar, cTop, cR0 = 0.42f, cT, cFront, cFrontEff, cPhiMax, cROuter, cExtra, cScale = 1f, cMidX;
        const float CarpetStep = 0.125f;   // strip width across the roll

        // ------------------------------------------------------------ slicing (cut triangles into strips of constant z)
        struct CV { public Vector3 p, n; public Vector2 uv; public Color c; }

        static CV LerpCV(CV a, CV b, float t) => new CV { p = Vector3.Lerp(a.p, b.p, t), n = Vector3.Lerp(a.n, b.n, t), uv = Vector2.Lerp(a.uv, b.uv, t), c = Color.Lerp(a.c, b.c, t) };

        static List<CV> ClipZ(List<CV> poly, float z, bool keepAbove)
        {
            var o = new List<CV>(poly.Count + 2);
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                bool ina = keepAbove ? a.p.z >= z : a.p.z <= z, inb = keepAbove ? b.p.z >= z : b.p.z <= z;
                if (ina) o.Add(a);
                if (ina != inb) o.Add(LerpCV(a, b, (z - a.p.z) / (b.p.z - a.p.z)));
            }
            return o;
        }

        /// <summary>The mesh in island space (via toIsland), with every triangle cut into strips CarpetStep wide in z.</summary>
        static Mesh SliceZ(Mesh src, Matrix4x4 toIsland, out Vector3[] restV, out Vector3[] restN)
        {
            var v = src.vertices; var n = src.normals; var uv = src.uv; var col = src.colors;
            bool hasN = n.Length == v.Length, hasUV = uv.Length == v.Length, hasC = col.Length == v.Length;
            var src2 = new CV[v.Length];
            for (int i = 0; i < v.Length; i++)
                src2[i] = new CV
                {
                    p = toIsland.MultiplyPoint3x4(v[i]),
                    n = hasN ? toIsland.MultiplyVector(n[i]).normalized : Vector3.up,
                    uv = hasUV ? uv[i] : Vector2.zero,
                    c = hasC ? col[i] : Color.white,
                };
            var oV = new List<Vector3>(); var oN = new List<Vector3>(); var oUV = new List<Vector2>(); var oC = new List<Color>();
            var subs = new List<List<int>>();
            for (int sm = 0; sm < src.subMeshCount; sm++)
            {
                var tri = src.GetTriangles(sm);
                var list = new List<int>(tri.Length * 2);
                for (int i = 0; i + 2 < tri.Length; i += 3)
                {
                    var a = src2[tri[i]]; var b = src2[tri[i + 1]]; var c = src2[tri[i + 2]];
                    float zmin = Mathf.Min(a.p.z, Mathf.Min(b.p.z, c.p.z)), zmax = Mathf.Max(a.p.z, Mathf.Max(b.p.z, c.p.z));
                    int k0 = Mathf.FloorToInt(zmin / CarpetStep), k1 = Mathf.CeilToInt(zmax / CarpetStep);
                    var poly = new List<CV> { a, b, c };
                    for (int k = k0; k < Mathf.Max(k1, k0 + 1); k++)
                    {
                        var piece = k1 - k0 <= 1 ? poly : ClipZ(ClipZ(poly, k * CarpetStep, true), (k + 1) * CarpetStep, false);
                        if (piece.Count < 3) continue;
                        int baseIdx = oV.Count;
                        foreach (var q in piece) { oV.Add(q.p); oN.Add(q.n); oUV.Add(q.uv); oC.Add(q.c); }
                        for (int j = 1; j + 1 < piece.Count; j++) { list.Add(baseIdx); list.Add(baseIdx + j); list.Add(baseIdx + j + 1); }
                    }
                }
                subs.Add(list);
            }
            var m = new Mesh { name = src.name + "_carpet" };
            m.indexFormat = oV.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            m.SetVertices(oV); m.SetNormals(oN);
            if (hasUV) m.SetUVs(0, oUV);
            if (hasC) m.SetColors(oC);
            m.subMeshCount = subs.Count;
            for (int i = 0; i < subs.Count; i++) m.SetTriangles(subs[i], i);
            m.MarkDynamic();
            restV = oV.ToArray(); restN = oN.ToArray();
            return m;
        }

        // ------------------------------------------------------------ build / restore
        void SplitCarpet()
        {
            carpetOn = true;
            var toIsland = transform.worldToLocalMatrix;
            cTop = HeightUnit;
            foreach (var p in DrawnCells()) cTop = Mathf.Max(cTop, ShownHeight(p) * HeightUnit);
            cT = cTop + 0.06f;                          // one turn of the spiral is a little more than the sheet's thickness
            cEdge = -BorderRing - 0.5f;
            cFar = shown.H - 1 + BorderRing + 0.5f;
            cMidX = (shown.W - 1) * 0.5f;

            // the ground: the whole island as one sliced sheet
            var ground = BuildTerrain(q => ShownHeight(q), new List<Vector2Int>(DrawnCells()), Vector3.zero, trueHeightAt: ShownHeight);
            carpetGo = new GameObject("Carpet", typeof(MeshFilter), typeof(MeshRenderer));
            carpetGo.transform.SetParent(transform, false);
            var gp = new CarpetPart { t = carpetGo.transform, mf = carpetGo.GetComponent<MeshFilter>(), islandToObj = Matrix4x4.identity };
            gp.mesh = SliceZ(ground, Matrix4x4.identity, out gp.restV, out gp.restN);
            Destroy(ground);
            gp.outV = new Vector3[gp.restV.Length]; gp.outN = new Vector3[gp.restN.Length];
            gp.mf.sharedMesh = gp.mesh;
            carpetGo.GetComponent<MeshRenderer>().sharedMaterials = new[] { terrainMat, waterMat };
            carpetGround = gp;
            terrainFilter.GetComponent<MeshRenderer>().enabled = false;

            // what stands on the island: each object directly under a cell view (and the vehicles)
            var units = new List<Transform>();
            foreach (var p in DrawnCells())
            {
                var v = ViewAt(p);
                if (!v) continue;
                foreach (Transform ch in v.transform) if (ch.name != "Piece") units.Add(ch);
            }
            foreach (Transform ch in transform) if (ch.name == "Car") units.Add(ch);

            foreach (var u in units)
            {
                var filters = u.GetComponentsInChildren<MeshFilter>(true);
                bool skinned = u.GetComponentInChildren<SkinnedMeshRenderer>(true) != null;
                bool flat = !skinned && filters.Length > 0;
                foreach (var f in filters)
                {
                    if (!f.sharedMesh) { flat = false; break; }
                    var b = f.sharedMesh.bounds; var sc = f.transform.lossyScale;
                    float hy = b.size.y * Mathf.Abs(sc.y), wide = Mathf.Max(b.size.x * Mathf.Abs(sc.x), b.size.z * Mathf.Abs(sc.z));
                    if (hy > 0.3f || wide < 0.45f) { flat = false; break; }
                }
                if (flat)
                {
                    // roads, trails, grass: bent with the sheet
                    foreach (var f in filters)
                    {
                        var cp = new CarpetPart { t = f.transform, mf = f, orig = f.sharedMesh };
                        var toIsl = toIsland * f.transform.localToWorldMatrix;
                        cp.islandToObj = toIsl.inverse;
                        cp.mesh = SliceZ(f.sharedMesh, toIsl, out cp.restV, out cp.restN);
                        cp.outV = new Vector3[cp.restV.Length]; cp.outN = new Vector3[cp.restN.Length];
                        f.sharedMesh = cp.mesh;
                        carpetParts.Add(cp);
                    }
                }
                else
                {
                    // trees, rocks, houses, vehicles: ride on the sheet at their foot point
                    var cp = new CarpetPart
                    {
                        t = u, rigid = true, lp = u.localPosition, lr = u.localRotation, ls = u.localScale,
                        restPos = transform.InverseTransformPoint(u.position),
                        restRot = Quaternion.Inverse(transform.rotation) * u.rotation,
                        restScale = u.localScale,
                        parentToIsland = toIsland * u.parent.localToWorldMatrix,
                    };
                    carpetParts.Add(cp);
                }
            }
        }

        void RestoreCarpet()
        {
            if (!carpetOn) return;
            carpetOn = false;
            foreach (var cp in carpetParts)
            {
                if (!cp.t) continue;
                if (cp.rigid) { cp.t.localPosition = cp.lp; cp.t.localRotation = cp.lr; cp.t.localScale = cp.ls; }
                else { if (cp.mf) cp.mf.sharedMesh = cp.orig; if (cp.mesh) Destroy(cp.mesh); }
            }
            carpetParts.Clear();
            if (carpetGround != null && carpetGround.mesh) Destroy(carpetGround.mesh);
            carpetGround = null;
            if (carpetGo) Destroy(carpetGo);
            terrainFilter.GetComponent<MeshRenderer>().enabled = true;
        }

        // ------------------------------------------------------------ the spiral
        float Phi(float s)
        {
            // arc length from the inner end s(φ) = R0 φ + T φ² / 4π  →  φ(s)
            if (s <= 0f) return 0f;
            float k = cT / (2f * Mathf.PI);
            return (-cR0 + Mathf.Sqrt(cR0 * cR0 + 2f * k * s)) / k;
        }

        /// <summary>Carpet state at a = 0..1 of the LEAVING roll.</summary>
        void SetCarpetTime(float a)
        {
            float span = cFar - cEdge;
            float roll = EaseInOut(Mathf.Clamp01(a / 0.8f));
            float more = Mathf.Max(0f, a - 0.8f) / 0.2f * 3.5f;      // the finished roll keeps rolling away
            cFront = cEdge + roll * span + more;
            cFrontEff = Mathf.Min(cFront, cFar);
            cPhiMax = Phi(cFrontEff - cEdge);
            cROuter = cR0 + cT * cPhiMax / (2f * Mathf.PI);
            cExtra = Mathf.Max(0f, cFront - cFar) / cROuter;
            cScale = 1f - Smooth(0.82f, 1f, a);
        }

        /// <summary>Where an island-space rest point goes, and how far round the roll it is (radians).</summary>
        void Bend(Vector3 p, out Vector3 o, out float th)
        {
            // once the whole sheet is rolled (front past the far edge) every point is on the roll, even the far
            // edge's own lip, otherwise those few points would stay behind and stretch the sheet across the screen
            bool allRolled = cFront >= cFar;
            if ((!allRolled && p.z >= cFrontEff) || cFrontEff <= cEdge) { th = 0f; o = p; return; }
            float phi = Phi(Mathf.Min(p.z, cFrontEff) - cEdge);
            float r = cR0 + cT * phi / (2f * Mathf.PI);
            th = cPhiMax - phi + cExtra;
            float rr = r + (cTop - p.y);                       // deeper in the sheet = further out on the roll
            float cy = cTop + cROuter;
            o = new Vector3(p.x, cy - rr * Mathf.Cos(th), cFront - rr * Mathf.Sin(th));
            if (cScale < 0.999f)
            {
                var axis = new Vector3(cMidX, cy, cFront);
                o = axis + (o - axis) * cScale;
            }
        }

        void PoseCarpet(float a)
        {
            SetCarpetTime(a);
            DeformPart(carpetGround);
            foreach (var cp in carpetParts)
            {
                if (!cp.t) continue;
                if (!cp.rigid) { DeformPart(cp); continue; }
                Bend(cp.restPos, out var o, out var th);
                var rot = Quaternion.AngleAxis(th * Mathf.Rad2Deg, Vector3.right) * cp.restRot;
                // anything standing on the sheet shrinks away once it is inside the roll
                float inside = 1f - Smooth(1.5f, 2.4f, th);
                float s = Mathf.Max(0.001f, inside * cScale);
                var inv = cp.parentToIsland.inverse;
                cp.t.localPosition = inv.MultiplyPoint3x4(o);
                cp.t.localRotation = Quaternion.Inverse(cp.parentToIsland.rotation) * rot;
                cp.t.localScale = cp.restScale * s;
            }
        }

        void DeformPart(CarpetPart cp)
        {
            if (cp == null || !cp.mesh) return;
            var M = cp.islandToObj;
            bool ident = M == Matrix4x4.identity;
            for (int i = 0; i < cp.restV.Length; i++)
            {
                Bend(cp.restV[i], out var o, out var th);
                var n = cp.restN[i];
                if (th != 0f)
                {
                    float c = Mathf.Cos(th), s = Mathf.Sin(th);
                    n = new Vector3(n.x, n.y * c - n.z * s, n.y * s + n.z * c);
                }
                cp.outV[i] = ident ? o : M.MultiplyPoint3x4(o);
                cp.outN[i] = ident ? n : M.MultiplyVector(n);
            }
            cp.mesh.vertices = cp.outV;
            cp.mesh.normals = cp.outN;
            cp.mesh.RecalculateBounds();
        }

        IEnumerator RunCarpet(bool leaving)
        {
            const float dur = 1.35f;
            for (float time = 0f; ;)
            {
                time += Mathf.Min(Time.deltaTime, MaxStep);
                float u = Mathf.Clamp01(time / dur);
                float a = leaving ? u : 1f - u;
                PoseCarpet(a);
                if (islandShadowMat) { var sc = islandShadowMat.color; sc.a = IslandShadowAlpha * (1f - a); islandShadowMat.color = sc; }
                if (u >= 1f) break;
                yield return null;
            }
        }
    }
}
