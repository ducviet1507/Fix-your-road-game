using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Level-change styles. Each one takes the old island away and brings the new one in.</summary>
    public enum TransitionStyle
    {
        CubeDisassembly, // the map breaks into its cubes, which scatter outward tumbling and vanish (the new one reassembles)
        RollAway,        // the map rolls up like a carpet (one continuous bent sheet) and rolls out of view (the new one unrolls)
        Folding,         // the map folds in like paper, row over row towards its middle, and collapses (the new one unfolds)
        Vortex,          // the tiles spiral into the middle, turning and shrinking (the new ones spiral out into place)
        SpinningTiles,   // every tile spins about its own axes, staggered, and shrinks away (the new ones spin in)
        Flipping,        // the tiles tumble forward / sideways off the board (the new ones tumble in)
        Floating,        // the tiles float up, sway and drift apart before they fade (the new ones drift in)
        Reassembly,      // the tiles fly off along curved paths (the new ones fly in along curves and spring into place)
    }

    /// <summary>
    /// Level change: the island is cut into pieces — one block per cell, or one slab per row for the carpet / paper
    /// styles — which animate away; the next island arrives the same way. Pieces at rest are drawn by the island mesh
    /// itself (rebuilt as they land / take off), so landed tiles join seamlessly and nothing snaps at the end.
    /// </summary>
    public partial class BoardView
    {
        class Piece
        {
            public Transform t;
            public Renderer block;    // the piece's own closed ground block (hidden while at rest)
            public readonly List<Vector2Int> cells = new List<Vector2Int>();
            public Vector3 home;      // rest local position
            public float delay;
            public float speed = 1f;  // its own duration multiplier
            public Vector3 spin;      // random -1..1 per axis
            public Vector3 dir;       // outward / drift direction (horizontal, unit)
            public float s;           // row pieces: their row (local z)
            public float seed;        // random 0..1
            public bool atRest;
        }

        readonly List<Piece> pieces = new List<Piece>();
        readonly List<Transform> rowSlabs = new List<Transform>();
        readonly HashSet<Vector2Int> restCells = new HashSet<Vector2Int>();
        readonly Dictionary<Vector2Int, int> moving = new Dictionary<Vector2Int, int>();   // pieces of a cell not at rest

        int restTotal;
        bool restDirty;
        GameObject islandShadow;
        TransitionStyle splitStyle;

        const float MaxStep = 1f / 30f;   // a hitch frame never makes pieces jump

        public Vector3 WorldCenter => transform.TransformPoint(BoardCenter);

        static bool IsRowStyle(TransitionStyle s) => s == TransitionStyle.Folding;

        IEnumerable<Vector2Int> DrawnCells()
        {
            for (int x = 0; x < shown.W; x++)
                for (int y = 0; y < shown.H; y++)
                    yield return new Vector2Int(x, y);
            foreach (var p in borderH.Keys) yield return p;
        }

        // ------------------------------------------------------------ split / join
        void Split(TransitionStyle style, bool startAtRest)
        {
            Join();
            ClearLiftFx();
            foreach (var p in new List<Vector2Int>(detached)) MergeBack(p);   // drop any standalone ground blocks
            kickLift.Clear(); keepDip.Clear();
            splitStyle = style;
            if (style == TransitionStyle.RollAway) { SplitCarpet(); return; }   // one continuous bent sheet (BoardViewCarpet.cs)
            var rnd = new System.Random(levelSeed * 31 + (int)style + (startAtRest ? 0 : 7));
            System.Func<float> R = () => (float)rnd.NextDouble();
            var cars = new List<Transform>();
            foreach (Transform ch in transform) if (ch.name == "Car") cars.Add(ch);

            if (IsRowStyle(style))
            {
                int y0 = -BorderRing, y1 = shown.H - 1 + BorderRing;
                for (int y = y0; y <= y1; y++)
                {
                    int row = y;
                    var pc = new Piece { home = Vector3.zero, s = y };
                    foreach (var p in DrawnCells()) if (p.y == row) pc.cells.Add(p);
                    var slab = new GameObject("Row_" + y, typeof(MeshFilter), typeof(MeshRenderer));
                    slab.transform.SetParent(transform, false);
                    slab.GetComponent<MeshFilter>().sharedMesh = BuildTerrain(q => q.y == row ? ShownHeight(q) : -1, pc.cells, Vector3.zero, trueHeightAt: ShownHeight);
                    var mr = slab.GetComponent<MeshRenderer>();
                    mr.sharedMaterials = new[] { terrainMat, waterMat };
                    foreach (var p in pc.cells) { var v = ViewAt(p); if (v) v.transform.SetParent(slab.transform, true); }
                    rowSlabs.Add(slab.transform);
                    pc.t = slab.transform; pc.block = mr;
                    pieces.Add(pc);
                }
                foreach (var car in cars) car.SetParent(rowSlabs[Mathf.Clamp(Mathf.RoundToInt(car.localPosition.z) + BorderRing, 0, rowSlabs.Count - 1)], true);
            }
            else
            {
                // per-cell styles: every cell carries its own block of ground (or water)
                var center = BoardCenter;
                float maxDist = 0.01f;
                foreach (var p in DrawnCells()) maxDist = Mathf.Max(maxDist, Vector3.Distance(CellPos(p), center));
                float diagMax = Mathf.Max(1f, shown.W + shown.H - 2);
                foreach (var p in DrawnCells())
                {
                    var v = ViewAt(p);
                    if (!v) continue;
                    int h = ShownHeight(p);
                    var cellMesh = BuildTerrain(q => q == p ? h : -1, new[] { p }, -CellPos(p), trueHeightAt: ShownHeight);
                    var block = new GameObject("Piece", typeof(MeshFilter), typeof(MeshRenderer));
                    block.transform.SetParent(v.transform, false);
                    block.GetComponent<MeshFilter>().sharedMesh = cellMesh;
                    var mr = block.GetComponent<MeshRenderer>();
                    mr.sharedMaterials = new[] { terrainMat, waterMat };

                    float d01 = Vector3.Distance(CellPos(p), center) / maxDist;
                    float diag01 = (p.x + p.y) / diagMax;
                    var outward = CellPos(p) - center; outward.y = 0f;
                    outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : Vector3.right;
                    float jitter = (R() - 0.5f) * 1.1f;   // radians off the straight outward line
                    var dir = Quaternion.Euler(0f, jitter * Mathf.Rad2Deg, 0f) * outward;
                    var pc = new Piece
                    {
                        t = v.transform, block = mr, home = CellPos(p),
                        spin = new Vector3(R() * 2f - 1f, R() * 2f - 1f, R() * 2f - 1f),
                        dir = dir, seed = R(), speed = 0.85f + 0.3f * R(),
                    };
                    switch (style)
                    {
                        case TransitionStyle.CubeDisassembly: pc.delay = (1f - d01) * 0.18f + R() * 0.22f; break;   // outer cubes break off first
                        case TransitionStyle.Vortex: pc.delay = (1f - d01) * 0.3f + R() * 0.05f; break;
                        case TransitionStyle.SpinningTiles: pc.delay = diag01 * 0.45f + R() * 0.08f; break;
                        case TransitionStyle.Flipping: pc.delay = diag01 * 0.4f + R() * 0.06f; pc.speed = 1f; break;
                        case TransitionStyle.Floating: pc.delay = R() * 0.45f; pc.speed = 0.8f + 0.45f * R(); break;
                        default: pc.delay = R() * 0.3f + d01 * 0.1f; break;                                          // reassembly
                    }
                    if (style == TransitionStyle.Flipping)
                    {
                        // forward (along the rows) or sideways, never both
                        pc.dir = R() < 0.5f ? new Vector3(R() < 0.5f ? -1f : 1f, 0f, 0f) : new Vector3(0f, 0f, R() < 0.5f ? -1f : 1f);
                    }
                    pc.cells.Add(p);
                    pieces.Add(pc);
                }
                // arriving: the vortex spins out from the middle (inner tiles first), cubes come back last-out-first-in
                if (!startAtRest && (style == TransitionStyle.Vortex || style == TransitionStyle.CubeDisassembly))
                {
                    float md = 0f; foreach (var pc in pieces) md = Mathf.Max(md, pc.delay);
                    foreach (var pc in pieces) pc.delay = md - pc.delay;
                }
                foreach (var car in cars)
                {
                    var cp = new Vector2Int(Mathf.RoundToInt(car.localPosition.x), Mathf.RoundToInt(car.localPosition.z));
                    var cv = ViewAt(cp);
                    if (cv) car.SetParent(cv.transform, true);
                }
            }

            // at rest = drawn by the island mesh; moving = drawn by its own block
            restCells.Clear();
            moving.Clear();
            var allCells = new HashSet<Vector2Int>();
            foreach (var pc in pieces)
            {
                pc.atRest = startAtRest;
                foreach (var c in pc.cells)
                {
                    allCells.Add(c);
                    if (!startAtRest) { int m; moving.TryGetValue(c, out m); moving[c] = m + 1; }
                }
            }
            restTotal = allCells.Count;
            if (startAtRest) foreach (var c in allCells) restCells.Add(c);
            RebuildRest();
        }

        void SetAtRest(Piece pc, bool rest)
        {
            if (pc.atRest == rest) return;
            pc.atRest = rest;
            // a cell is drawn by the island mesh only once ALL of its pieces are at rest
            foreach (var c in pc.cells)
            {
                int m; moving.TryGetValue(c, out m);
                if (rest) { m = Mathf.Max(0, m - 1); if (m == 0) restCells.Add(c); }
                else { if (m == 0) restCells.Remove(c); m++; }
                moving[c] = m;
            }
            restDirty = true;
        }

        // the island mesh is rebuilt at most this often while tiles take off / land (a whole-island rebuild every frame
        // made the per-tile transitions hitch on phones). Between rebuilds a tile keeps showing its own block.
        const float RestRebuildEvery = 0.09f;
        float lastRestBuild = -1f;

        /// <summary>Island mesh = every resting cell, with proper walls where a neighbour is still in the air.</summary>
        void RebuildRest()
        {
            restDirty = false;
            BuildTerrain(q => restCells.Contains(q) ? ShownHeight(q) : -1, restCells, Vector3.zero, terrainMesh, trueHeightAt: ShownHeight);
            terrainFilter.GetComponent<MeshRenderer>().enabled = true;
            foreach (var pc in pieces)
            {
                if (!pc.block) continue;
                bool inMesh = true;
                foreach (var c in pc.cells) if (!restCells.Contains(c)) { inMesh = false; break; }
                if (pc.block.enabled == inMesh) pc.block.enabled = !inMesh;
            }
            if (islandShadow)
            {
                islandShadow.SetActive(true);
                if (islandShadowMat && !IsRowStyle(splitStyle)) { var sc = islandShadowMat.color; sc.a = IslandShadowAlpha * restCells.Count / Mathf.Max(1, restTotal); islandShadowMat.color = sc; }
            }
        }

        /// <summary>Puts every view back in place and shows the whole island mesh again.</summary>
        void Join()
        {
            RestoreCarpet();
            if (pieces.Count == 0 && rowSlabs.Count == 0) return;
            foreach (var car in FindCars()) car.SetParent(transform, true);
            moving.Clear();
            foreach (var p in DrawnCells())
            {
                var v = ViewAt(p);
                if (!v) continue;
                v.gameObject.SetActive(true);
                v.transform.SetParent(transform, false);
                v.transform.localPosition = CellPos(p);
                v.transform.localRotation = Quaternion.identity;
                v.transform.localScale = Vector3.one;
                var blk = v.transform.Find("Piece");
                if (blk) { Destroy(blk.GetComponent<MeshFilter>().sharedMesh); Destroy(blk.gameObject); }
            }
            foreach (var s in rowSlabs)
                if (s) { Destroy(s.GetComponent<MeshFilter>().sharedMesh); Destroy(s.gameObject); }
            rowSlabs.Clear();
            pieces.Clear();
            restCells.Clear();
            RebuildTerrain();
            terrainFilter.GetComponent<MeshRenderer>().enabled = true;
            if (islandShadow) islandShadow.SetActive(true);
            if (islandShadowMat) { var sc = islandShadowMat.color; sc.a = IslandShadowAlpha; islandShadowMat.color = sc; }
        }

        Transform FindCar()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Car") return t;
            return null;
        }

        /// <summary>Every vehicle on the island (levels can have several).</summary>
        List<Transform> FindCars()
        {
            var list = new List<Transform>();
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Car") list.Add(t);
            return list;
        }

        // ------------------------------------------------------------ easing
        static float EaseInQuad(float t) => t * t;
        static float EaseOutCubic(float t) { t = 1f - t; return 1f - t * t * t; }
        static float EaseInOut(float t) => t * t * (3f - 2f * t);
        static float Smooth(float a, float b, float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((x - a) / (b - a)));

        static Vector3 Bezier(Vector3 a, Vector3 b, Vector3 c, float t)
        {
            float u = 1f - t;
            return u * u * a + 2f * u * t * b + t * t * c;
        }

        // ------------------------------------------------------------ per-cell poses
        /// <summary>
        /// Leaving: t01 0 = at home, 1 = gone (scale 0). Arriving: t01 0 = not there yet, 1 = exactly at home.
        /// </summary>
        void Pose(Piece pc, float t01, bool leaving, float time)
        {
            var t = pc.t;
            var h = pc.home;
            var style = splitStyle;
            if (!leaving && style == TransitionStyle.CubeDisassembly) style = TransitionStyle.Reassembly;   // the cubes come back together

            // most styles arrive as their own leaving motion played backwards, easing out into place
            float kk = leaving ? t01 * t01 * (3f - t01) * 0.5f : 1f - EaseOutCubic(t01);
            float sgn = leaving ? 1f : -1f;
            switch (style)
            {
                case TransitionStyle.CubeDisassembly:
                {
                    // breaks off, flies outward in a low arc while tumbling, shrinks away
                    float dist = 3.6f + 1.6f * pc.seed;
                    float up = (1.4f + 0.8f * pc.seed) * Mathf.Sin(Mathf.Min(1f, kk * 1.25f) * Mathf.PI * 0.9f) - 1.2f * kk * kk;
                    t.localPosition = h + pc.dir * (dist * kk) + Vector3.up * up;
                    t.localRotation = Quaternion.Euler(pc.spin * (520f * kk));
                    t.localScale = Vector3.one * Mathf.Max(0.001f, 1f - Smooth(0.45f, 1f, kk));
                    break;
                }
                case TransitionStyle.Vortex:
                {
                    // spirals into the middle: the radius shrinks while the angle grows, tiles turn and shrink
                    var c = BoardCenter;
                    var rel = h - c;
                    float ang = sgn * 300f * kk;
                    float r = 1f - EaseInOut(kk);
                    t.localPosition = c + Quaternion.Euler(0f, ang, 0f) * (rel * r) + Vector3.up * (0.9f * Mathf.Sin(kk * Mathf.PI) + 0.6f * kk);
                    t.localRotation = Quaternion.Euler(pc.spin.x * 25f * kk, ang * 1.6f, pc.spin.z * 25f * kk);
                    t.localScale = Vector3.one * Mathf.Max(0.001f, 1f - Smooth(0.25f, 1f, kk));
                    break;
                }
                case TransitionStyle.SpinningTiles:
                {
                    // spins about its own (slightly tilted) vertical axis, rising a little, and shrinks
                    var axis = new Vector3(pc.spin.x * 0.35f, 1f, pc.spin.z * 0.35f).normalized;
                    float turns = (pc.spin.y < 0f ? -1f : 1f) * (1.5f + pc.seed);
                    t.localPosition = h + Vector3.up * (1.1f * kk);
                    t.localRotation = Quaternion.AngleAxis(360f * turns * kk, axis);
                    t.localScale = Vector3.one * Mathf.Max(0.001f, 1f - Smooth(0.35f, 1f, kk));
                    break;
                }
                case TransitionStyle.Flipping:
                {
                    // tumbles over its edge (forward or sideways) and keeps rolling away, dropping off
                    var axis = Vector3.Cross(Vector3.up, pc.dir);   // roll towards dir
                    float ang = 270f * kk;
                    t.localPosition = h + pc.dir * (2.2f * kk) + Vector3.up * (1.0f * Mathf.Sin(Mathf.Min(1f, kk * 1.4f) * Mathf.PI) - 1.6f * kk * kk);
                    t.localRotation = Quaternion.AngleAxis(ang, axis);
                    t.localScale = Vector3.one * Mathf.Max(0.001f, 1f - Smooth(0.5f, 1f, kk));
                    break;
                }
                case TransitionStyle.Floating:
                {
                    // drifts up and away with an organic sway: each tile has its own sine phases and speed
                    float ph = pc.seed * 6.283f, w = 2.2f + 1.4f * pc.seed;
                    float sway = Mathf.Sin(time * w + ph), sway2 = Mathf.Cos(time * w * 0.8f + ph * 1.7f);
                    var side = new Vector3(-pc.dir.z, 0f, pc.dir.x);
                    t.localPosition = h + Vector3.up * (2.4f * kk + 0.18f * sway * Mathf.Sin(kk * Mathf.PI))
                                        + pc.dir * (1.6f * kk) + side * (0.35f * sway2 * kk);
                    t.localRotation = Quaternion.Euler(10f * sway * kk, pc.spin.y * 70f * kk, 10f * sway2 * kk);
                    t.localScale = Vector3.one * Mathf.Max(0.001f, 1f - Smooth(0.5f, 1f, kk));
                    break;
                }
                default: // Reassembly
                {
                    var far = h + pc.dir * (3.2f + 1.5f * pc.seed) + Vector3.up * (3.2f + 1.6f * pc.seed);
                    var ctrl = h + Vector3.up * 2.4f + pc.dir * (0.8f + 0.6f * pc.seed);
                    if (leaving)
                    {
                        // lifts, then flies off along a curve, turning and shrinking
                        float e = EaseInQuad(t01);
                        t.localPosition = Bezier(h, ctrl, far, e);
                        t.localRotation = Quaternion.Euler(pc.spin * (300f * e));
                        t.localScale = Vector3.one * Mathf.Max(0.001f, 1f - Smooth(0.5f, 1f, e));
                    }
                    else
                    {
                        // flies in along a curve, then settles with a small spring (bounce + squash)
                        const float fly = 0.78f;
                        float e = EaseOutCubic(Mathf.Clamp01(t01 / fly));
                        var pos = Bezier(far, ctrl, h, e);
                        float sq = 0f;
                        if (t01 > fly)
                        {
                            float v = (t01 - fly) / (1f - fly);
                            float spring = Mathf.Exp(-4f * v) * Mathf.Sin(v * Mathf.PI * 3f);
                            pos += Vector3.up * (0.16f * spring);
                            sq = -0.1f * spring;
                        }
                        t.localPosition = pos;
                        t.localRotation = Quaternion.Euler(pc.spin * (300f * (1f - e)));
                        float sc = Smooth(0f, 0.55f, t01);
                        t.localScale = new Vector3(sc * (1f - sq * 0.6f), sc * (1f + sq), sc * (1f - sq * 0.6f));
                    }
                    break;
                }
            }
        }

        float PieceTime(bool leaving)
        {
            switch (splitStyle)
            {
                case TransitionStyle.CubeDisassembly: return leaving ? 0.62f : 0.78f;
                case TransitionStyle.Vortex: return leaving ? 0.7f : 0.75f;
                case TransitionStyle.SpinningTiles: return leaving ? 0.6f : 0.65f;
                case TransitionStyle.Flipping: return leaving ? 0.55f : 0.6f;
                case TransitionStyle.Floating: return leaving ? 0.85f : 0.8f;
                default: return leaving ? 0.6f : 0.78f;
            }
        }

        IEnumerator Run(bool leaving)
        {
            if (splitStyle == TransitionStyle.RollAway) { yield return RunCarpet(leaving); yield break; }
            if (IsRowStyle(splitStyle)) { yield return RunRows(leaving); yield break; }
            float dur = PieceTime(leaving), end = 0f;
            foreach (var pc in pieces) end = Mathf.Max(end, pc.delay + dur * pc.speed);
            for (float time = 0f; time < end;)
            {
                time += Mathf.Min(Time.deltaTime, MaxStep);
                foreach (var pc in pieces)
                {
                    if (!pc.t) continue;
                    float t01 = Mathf.Clamp01((time - pc.delay) / (dur * pc.speed));
                    // resting = not yet taken off (leaving) / fully landed (arriving): drawn by the island mesh
                    bool rest = leaving ? time <= pc.delay : t01 >= 1f;
                    SetAtRest(pc, rest);
                    bool hidden = leaving ? t01 >= 1f : time < pc.delay;
                    if (pc.t.gameObject.activeSelf == hidden) pc.t.gameObject.SetActive(!hidden);
                    if (hidden) continue;
                    if (rest) { pc.t.localPosition = pc.home; pc.t.localRotation = Quaternion.identity; pc.t.localScale = Vector3.one; }
                    else Pose(pc, t01, leaving, time);
                }
                if (restDirty && Time.unscaledTime - lastRestBuild > RestRebuildEvery) { RebuildRest(); lastRestBuild = Time.unscaledTime; }
                yield return null;
            }
            if (restDirty) RebuildRest();
        }

        // ------------------------------------------------------------ row styles: carpet roll / paper fold
        const float RollRadius = 0.85f;

        static void PlaceRigid(Piece pc, Quaternion q, Vector3 pos, float scale)
        {
            pc.t.localRotation = q;
            pc.t.localPosition = pos;
            pc.t.localScale = Vector3.one * Mathf.Max(0.001f, scale);
        }

        /// <summary>
        /// Pose of a row slab for the LEAVING motion at a = 0..1 (arriving plays it backwards).
        /// rest: the row lies flat at home; hidden: it has gone.
        /// </summary>
        void PoseRow(Piece pc, float a, float zMin, float zMax, out bool rest, out bool hidden)
        {
            const float top = HeightUnit;
            rest = hidden = false;
            float y = pc.s;
            if (a <= 0f) { rest = true; PlaceRigid(pc, Quaternion.identity, Vector3.zero, 1f); return; }
            if (splitStyle == TransitionStyle.RollAway)
            {
                // the roll front travels from the near edge to the far one; behind it every row lies on a spiral that
                // tightens as more carpet wraps on. Past the far edge the finished roll keeps rolling away and shrinks.
                float span = zMax - zMin + 1f;
                float front = zMin - 0.5f + EaseInOut(Mathf.Clamp01(a / 0.8f)) * span + Mathf.Max(0f, a - 0.8f) / 0.2f * 3.5f;
                float s = front - (y - 0.5f);                                     // carpet already rolled, measured from the row's near edge
                if (s <= 0f) { rest = true; PlaceRigid(pc, Quaternion.identity, Vector3.zero, 1f); return; }
                float th = s / RollRadius;
                float r = RollRadius * Mathf.Max(0.3f, 1f - 0.13f * th / (2f * Mathf.PI));
                var axis = new Vector3(0f, top + RollRadius, front);
                // the row's near edge point (0, top, y - 0.5) goes to the spiral point at angle th
                var edgeTarget = axis + new Vector3(0f, -r * Mathf.Cos(th), -r * Mathf.Sin(th));
                var q = Quaternion.AngleAxis(th * Mathf.Rad2Deg, Vector3.right);   // the row's +z follows the spiral back towards the contact line
                var pos = edgeTarget - q * new Vector3(0f, top, y - 0.5f);
                float sc = 1f - Smooth(0.82f, 1f, a);
                var mid = new Vector3((shown.W - 1) * 0.5f, axis.y, axis.z);
                PlaceRigid(pc, q, mid + (pos - mid) * sc, sc);
                if (sc <= 0.001f) hidden = true;
                return;
            }

            // Folding: rows fold over towards the middle row like paper, outermost first; each fold carries the rows
            // already folded onto it. Then the folded stack collapses into the middle.
            float c = Mathf.Floor((zMin + zMax) * 0.5f);
            int nN = Mathf.RoundToInt(zMax - c), nS = Mathf.RoundToInt(c - zMin), nMax = Mathf.Max(1, Mathf.Max(nN, nS));
            float A = Mathf.Clamp01(a / 0.78f);
            const float win = 0.4f;
            float gap = nMax > 1 ? (1f - win) / (nMax - 1) : 0f;
            int i = Mathf.RoundToInt(y - c);                                      // >0 north of the middle, <0 south
            var Q = Quaternion.identity; var T = Vector3.zero;                    // composed hinge motion (x' = Q x + T)
            for (int k = Mathf.Abs(i); k >= 1; k--)
            {
                float start = (nMax - k) * gap;
                float th = 178f * EaseInOut(Mathf.Clamp01((A - start) / win));
                if (th <= 0f) continue;
                bool north = i > 0;
                var hinge = new Vector3(0f, top + 0.02f * (nMax - k), north ? c + k - 0.5f : c - k + 0.5f);
                var q = Quaternion.AngleAxis(north ? -th : th, Vector3.right);
                // apply this hinge after the outer ones: x → q (x - hinge) + hinge
                T = q * (T - hinge) + hinge;
                Q = q * Q;
            }
            float col = Smooth(0.78f, 1f, a);
            float sc2 = 1f - col;
            var centre = new Vector3((shown.W - 1) * 0.5f, top, c);
            var p2 = centre + (T - centre) * sc2 + Vector3.down * (2.2f * col * col);
            PlaceRigid(pc, Q, p2, sc2);
            if (sc2 <= 0.001f) hidden = true;
        }

        float RowTime() => splitStyle == TransitionStyle.RollAway ? 1.25f : 1.15f;

        IEnumerator RunRows(bool leaving)
        {
            float zMin = -BorderRing, zMax = shown.H - 1 + BorderRing;
            float dur = RowTime();
            for (float time = 0f; ;)
            {
                time += Mathf.Min(Time.deltaTime, MaxStep);
                float u = Mathf.Clamp01(time / dur);
                float a = leaving ? u : 1f - u;
                foreach (var pc in pieces)
                {
                    if (!pc.t) continue;
                    bool rest, hidden;
                    PoseRow(pc, a, zMin, zMax, out rest, out hidden);
                    SetAtRest(pc, rest);
                    if (pc.t.gameObject.activeSelf == hidden) pc.t.gameObject.SetActive(!hidden);
                }
                if (restDirty && Time.unscaledTime - lastRestBuild > RestRebuildEvery) { RebuildRest(); lastRestBuild = Time.unscaledTime; }
                // the whole island moves at once: fade its shadow with the motion instead of popping it
                if (islandShadowMat)
                {
                    var sc = islandShadowMat.color;
                    sc.a = IslandShadowAlpha * (1f - a);
                    islandShadowMat.color = sc;
                }
                if (u >= 1f) break;
                yield return null;
            }
            if (restDirty) RebuildRest();
        }

        // ------------------------------------------------------------ public API
        public IEnumerator AnimateOut(TransitionStyle style)
        {
            Split(style, true);
            yield return Run(true);
        }

        /// <summary>Cuts the island into pieces now (while its own theme colours are still active); RunOut animates them.</summary>
        public void BeginOut(TransitionStyle style) => Split(style, true);

        public IEnumerator RunOut() => Run(true);

        void OnDestroy()
        {
            // a board view is thrown away after every animated level change
            if (terrainMesh) Destroy(terrainMesh);
            if (terrainMat) Destroy(terrainMat);
            if (waterMat) Destroy(waterMat);
            if (islandShadowMat) Destroy(islandShadowMat);
            foreach (var m in recolor.Values) if (m) Destroy(m);
            foreach (var cp in carpetParts) if (cp.mesh) Destroy(cp.mesh);
            if (carpetGround != null && carpetGround.mesh) Destroy(carpetGround.mesh);
        }

        /// <summary>Puts a freshly built island's pieces in their "away" pose so the first rendered frame is already empty.</summary>
        public void PrepareIntro(TransitionStyle style)
        {
            Split(style, false);
            foreach (var pc in pieces) pc.t.gameObject.SetActive(false);
            if (style == TransitionStyle.RollAway) PoseCarpet(1f);   // rolled up and gone: it unrolls from there
            if ((IsRowStyle(style) || style == TransitionStyle.RollAway) && islandShadowMat) { var sc = islandShadowMat.color; sc.a = 0f; islandShadowMat.color = sc; }
        }

        public IEnumerator AnimateIn()
        {
            if (pieces.Count == 0 && !carpetOn) PrepareIntro(TransitionStyle.Reassembly);
            yield return Run(false);
            Join();
        }
    }
}
