using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>The level-change styles seen in the original.</summary>
    public enum TransitionStyle
    {
        Rows,    // the island splits into rows that slide away along their length
        Vortex,  // every tile spins outwards in a whirl and shrinks; the next island whirls in
        Wave,    // a diagonal wave sinks the tiles; the next island rises tile by tile like piano keys
        Rain,    // tiles tumble down one by one; the next island's tiles drop from the sky and bounce
        Ripple,  // one rolling wave sweeps across: each tile rises, flips over like a card and lands as the new map's tile
        Scroll,  // the island rolls up like a carpet / scroll; the next one unrolls right behind it
        Tilt,    // the island tips over its far edge and drops away; the next swings down from above and rocks to rest
        Fold,    // the rows fold up like an accordion and sink; the next island rises folded and opens out
        Shuffle, // every tile bobs to its own random height like equalizer bars, then sinks; the next pops up the same way
        Checker, // tiles part into a checkerboard, alternate ones hop up / down and shrink away; the next closes back up
        Spin,    // the island spins away and shrinks to nothing; the next spins in and pops to full size
        Corner,  // like the original: the island falls away except one corner, which lifts and turns; the next island grows
                 // out from that corner as the turned piece settles into it
    }

    /// <summary>
    /// Level change: the island (playable cells + forest border) is cut into pieces — one slab per row, or one
    /// block per cell — which fly away; the next island arrives the same way.
    /// Pieces that are at rest are drawn by the island mesh itself (rebuilt as they land / take off), so landed
    /// tiles are joined seamlessly one by one and nothing snaps together at the end.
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
            public Vector3 spin;      // random tumble axis/amount
            public float s;           // ripple: position along the wave direction (world x + z)
            public bool isSub;        // a small ground block of a subdivided cell
            public Vector3 subOff;    // ... and its offset inside the cell
            public bool landed, atRest;
        }

        readonly List<Piece> pieces = new List<Piece>();
        readonly List<Transform> rowSlabs = new List<Transform>();
        readonly HashSet<Vector2Int> restCells = new HashSet<Vector2Int>();
        readonly Dictionary<Vector2Int, int> moving = new Dictionary<Vector2Int, int>();   // pieces of a cell not at rest

        // Open ground (grass, forest, water, border) is split into Sub x Sub small blocks for the per-cell styles, so the
        // wave is made of many small blocks like the original. Tiles carrying a road / ramp / flag / boulder stay whole
        // so the road never breaks apart mid-flip.
        const int Sub = 2;
        readonly List<GameObject> subRoots = new List<GameObject>();
        readonly List<Mesh> subMeshes = new List<Mesh>();
        struct MovedDecor { public Transform t, parent; public Vector3 pos, scale; public Quaternion rot; }
        readonly List<MovedDecor> movedDecor = new List<MovedDecor>();
        const float RippleAccel = 0.35f;   // the wave front speeds up over this long instead of starting at full speed

        bool subdivideNow;

        bool CanSubdivide(Vector2Int p)
        {
            // an ARRIVING island moves whole cells only: each cell's block is built exactly like its part of the island
            // mesh, so neighbours fit edge to edge while they settle and nothing changes when the mesh takes over
            if (!subdivideNow) return false;
            if (!shown.InBounds(p)) return true;   // forest border
            var c = shown[p];
            return !(c.HasRoad || c.isRamp || c.isStart || c.isGoal || c.locked);
        }
        int restTotal;
        bool restDirty;
        GameObject islandShadow;
        TransitionStyle splitStyle;

        const float RowStagger = 0.07f;
        const float RowTravel = 16f;    // extra distance past the island's own length (well clear of the screen)
        const float RowDip = 1.6f;
        const float RainHeight = 4.5f;
        const float WaveDepth = 3.5f;
        const float MaxStep = 1f / 30f;   // a hitch frame never makes pieces jump

        // ripple: a crest of RippleWidth cells rolls along +x+z
        const float RippleWidth = 2.2f;
        const float RippleHeight = 0.9f;
        const float RippleFlip = 1.2f;    // arriving tiles finish flipping this many widths behind the crest
        const float RippleSettle = 2.4f;  // ... and stop bobbing here
        float rippleStart = float.NaN, rippleSpeed = 6f;
        static readonly Vector3 RippleAxis = new Vector3(1f, 0f, -1f).normalized;

        float RowDistance => board.W + 2 * BorderRing + RowTravel;

        public Vector3 WorldCenter => transform.TransformPoint(BoardCenter);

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
            subdivideNow = startAtRest;   // only a leaving island breaks into small blocks
            var rnd = new System.Random(levelSeed * 31 + (int)style);
            var cars = new List<Transform>();
            foreach (Transform ch in transform) if (ch.name == "Car") cars.Add(ch);

            if (IsRowStyle(style))
            {
                int y0 = -BorderRing, y1 = shown.H - 1 + BorderRing;
                // Tilt moves the island as one rigid block: a single slab, so no seams show between rows
                bool whole = style == TransitionStyle.Tilt || style == TransitionStyle.Spin;
                for (int y = y0; y <= (whole ? y0 : y1); y++)
                {
                    int row = y;
                    var pc = new Piece { home = Vector3.zero, delay = (y - y0) * RowStagger, s = y };   // nearest row moves first when leaving
                    foreach (var p in DrawnCells()) if (whole || p.y == row) pc.cells.Add(p);
                    var slab = new GameObject(whole ? "Island" : "Row_" + y, typeof(MeshFilter), typeof(MeshRenderer));
                    slab.transform.SetParent(transform, false);
                    slab.GetComponent<MeshFilter>().sharedMesh = BuildTerrain(q => whole || q.y == row ? ShownHeight(q) : -1, pc.cells, Vector3.zero, trueHeightAt: ShownHeight);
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
                int diagMax = shown.W + shown.H + 2 * BorderRing;
                // sweeps are timed by WORLD position (shared with the other island) and the jitter is hashed from it too,
                // so the old tile and the new tile on the same spot run one continuous morph instead of two unrelated ones
                float sweep0 = float.IsNaN(sweepBase) ? SweepMin() : sweepBase;
                foreach (var p in DrawnCells())
                {
                    var v = ViewAt(p);
                    if (!v) continue;
                    var wp = transform.TransformPoint(CellPos(p));
                    float diag = wp.x + wp.z - sweep0;
                    int wpar = (Mathf.RoundToInt(wp.x) + Mathf.RoundToInt(wp.z)) & 1;
                    int h = ShownHeight(p);
                    var cellMesh = BuildTerrain(q => q == p ? h : -1, new[] { p }, -CellPos(p), trueHeightAt: ShownHeight);   // rim only where the island really steps down
                    float d01 = Vector3.Distance(CellPos(p), center) / maxDist;
                    float delay;
                    bool cornerChunk = false;
                    switch (style)
                    {
                        case TransitionStyle.Vortex: delay = (1f - d01) * 0.4f + (float)rnd.NextDouble() * 0.04f; break;
                        case TransitionStyle.Wave: delay = diag * WaveRate + Hash01(wp, 1) * 0.03f; break;
                        case TransitionStyle.Shuffle: delay = Hash01(wp, 2) * 0.45f; break;
                        case TransitionStyle.Checker: delay = (wpar == 0 ? 0f : 0.16f) + diag * 0.009f; break;
                        case TransitionStyle.Corner: delay = CornerDelay(p, startAtRest, out cornerChunk); break;
                        default: delay = diag * RainRate + Hash01(wp, 3) * 0.05f; break;   // rain falls in a loose diagonal sweep
                    }
                    var spin = new Vector3(Hash01(wp, 4) * 2f - 1f, Hash01(wp, 5) * 2f - 1f, Hash01(wp, 6) * 2f - 1f);
                    if (!CanSubdivide(p))
                    {
                        var block = new GameObject("Piece", typeof(MeshFilter), typeof(MeshRenderer));
                        block.transform.SetParent(v.transform, false);
                        block.GetComponent<MeshFilter>().sharedMesh = cellMesh;
                        var mr = block.GetComponent<MeshRenderer>();
                        mr.sharedMaterials = new[] { terrainMat, waterMat };
                        var pc = new Piece { t = v.transform, block = mr, home = CellPos(p), delay = delay, spin = spin, s = cornerChunk ? 1f : 0f };
                        pc.cells.Add(p);
                        pieces.Add(pc);
                        continue;
                    }

                    // small blocks: each has its own (slightly earlier/later) timing along the sweep
                    subMeshes.Add(cellMesh);
                    float stepPerCell = style == TransitionStyle.Wave ? WaveRate : RainRate;
                    var outward = CellPos(p) - center; outward.y = 0f;
                    outward = outward.sqrMagnitude > 0.0001f ? outward.normalized : Vector3.right;
                    var quads = new Transform[Sub * Sub];
                    for (int i = 0; i < Sub; i++)
                        for (int j = 0; j < Sub; j++)
                        {
                            var off = new Vector3((i + 0.5f) / Sub - 0.5f, 0f, (j + 0.5f) / Sub - 0.5f);
                            var root = new GameObject("Sub").transform;
                            root.SetParent(transform, false);
                            root.localPosition = CellPos(p) + off;
                            var g = new GameObject("Ground", typeof(MeshFilter), typeof(MeshRenderer));
                            g.transform.SetParent(root, false);
                            g.transform.localScale = new Vector3(1f / Sub, 1f, 1f / Sub);
                            g.GetComponent<MeshFilter>().sharedMesh = cellMesh;
                            var gmr = g.GetComponent<MeshRenderer>();
                            gmr.sharedMaterials = new[] { terrainMat, waterMat };
                            subRoots.Add(root.gameObject);
                            quads[i * Sub + j] = root;
                            float lag;
                            switch (style)
                            {
                                case TransitionStyle.Vortex: lag = -Vector3.Dot(off, outward) * 0.4f / Mathf.Max(1f, maxDist) + (float)rnd.NextDouble() * 0.03f; break;
                                case TransitionStyle.Wave: lag = (off.x + off.z) * stepPerCell + Hash01(wp + off, 7) * 0.015f; break;
                                case TransitionStyle.Shuffle: lag = Hash01(wp + off, 8) * 0.05f; break;
                                case TransitionStyle.Checker: lag = 0f; break;
                                case TransitionStyle.Corner: lag = 0f; break;   // the small blocks of a cell move together
                                default: lag = (off.x + off.z) * stepPerCell + Hash01(wp + off, 9) * 0.02f; break;
                            }
                            var sspin = new Vector3(Hash01(wp + off, 10) * 2f - 1f, Hash01(wp + off, 11) * 2f - 1f, Hash01(wp + off, 12) * 2f - 1f);
                            var sp = new Piece { t = root, block = gmr, home = root.localPosition, delay = Mathf.Max(0f, delay + lag), spin = sspin, isSub = true, subOff = off, s = cornerChunk ? 1f : 0f };
                            sp.cells.Add(p);
                            pieces.Add(sp);
                        }
                    // trees / rocks / flowers ride on the small block they stand on; the grass blades stay with the cell
                    var kids = new List<Transform>();
                    foreach (Transform ch in v.transform) kids.Add(ch);
                    foreach (var ch in kids)
                    {
                        if (ch.name == "Blades" || ch.name == "Car") continue;
                        var lp = ch.localPosition;
                        int qi = Mathf.Clamp(Mathf.FloorToInt((lp.x + 0.5f) * Sub), 0, Sub - 1);
                        int qj = Mathf.Clamp(Mathf.FloorToInt((lp.z + 0.5f) * Sub), 0, Sub - 1);
                        movedDecor.Add(new MovedDecor { t = ch, parent = v.transform, pos = lp, rot = ch.localRotation, scale = ch.localScale });
                        ch.SetParent(quads[qi * Sub + qj], true);
                    }
                    var cpc = new Piece { t = v.transform, block = null, home = CellPos(p), delay = delay, spin = spin, s = cornerChunk ? 1f : 0f };
                    cpc.cells.Add(p);
                    pieces.Add(cpc);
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

        // ------------------------------------------------------------ corner style
        // Both islands use the same world corner (the one nearest the camera), so the turned-off piece of the old
        // island is where the new island grows from.
        static Vector3 cornerWorld = new Vector3(float.NaN, 0f, 0f);
        Vector3 cornerMid;
        const float CornerRate = 0.055f;

        float CornerDelay(Vector2Int p, bool leaving, out bool chunk)
        {
            if (leaving || float.IsNaN(cornerWorld.x)) cornerWorld = transform.TransformPoint(CellPos(Vector2Int.zero));
            var lc = transform.InverseTransformPoint(cornerWorld);
            var cc = new Vector2Int(Mathf.Clamp(Mathf.RoundToInt(lc.x), 0, shown.W - 1), Mathf.Clamp(Mathf.RoundToInt(lc.z), 0, shown.H - 1));
            cornerMid = CellPos(cc) + new Vector3(0.5f, 0f, 0.5f);   // middle of the 2x2 corner piece
            chunk = p.x >= cc.x && p.x <= cc.x + 1 && p.y >= cc.y && p.y <= cc.y + 1;
            float d = Vector2.Distance(p, cc);
            float far = Vector2.Distance(Vector2.zero, new Vector2(shown.W, shown.H));
            // leaving: the corner breaks off and lifts first while the rest sinks from the far side towards it;
            // arriving: the turned piece lands back as the new corner, then the new island grows out of it
            if (leaving) return chunk ? 0f : 0.15f + (far - d) * CornerRate * 0.6f;
            return chunk ? 0.55f : 0.8f + d * CornerRate;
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

        /// <summary>Island mesh = every resting cell, with proper walls where a neighbour is still in the air.</summary>
        // the island mesh is rebuilt at most this often while tiles take off / land (it was every frame: a whole-island
        // mesh rebuild per frame made the per-tile transitions hitch, worst on phones). Between rebuilds a tile keeps
        // showing its own block, so nothing has a gap.
        const float RestRebuildEvery = 0.09f;
        float lastRestBuild = -1f;

        void RebuildRest()
        {
            restDirty = false;
            BuildTerrain(q => restCells.Contains(q) ? ShownHeight(q) : -1, restCells, Vector3.zero, terrainMesh, trueHeightAt: ShownHeight);
            terrainFilter.GetComponent<MeshRenderer>().enabled = true;
            // a piece shows its own block while its cell is not part of the island mesh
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
                if (islandShadowMat) { var sc = islandShadowMat.color; sc.a = IslandShadowAlpha * restCells.Count / Mathf.Max(1, restTotal); islandShadowMat.color = sc; }
            }
        }

        /// <summary>Puts every view back in place and shows the whole island mesh again.</summary>
        void Join()
        {
            if (pieces.Count == 0 && rowSlabs.Count == 0) return;
            foreach (var car in FindCars()) car.SetParent(transform, true);
            foreach (var md in movedDecor)
                if (md.t && md.parent) { md.t.SetParent(md.parent, false); md.t.localPosition = md.pos; md.t.localRotation = md.rot; md.t.localScale = md.scale; }
            movedDecor.Clear();
            foreach (var go in subRoots) if (go) Destroy(go);
            subRoots.Clear();
            foreach (var m in subMeshes) if (m) Destroy(m);
            subMeshes.Clear();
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

        // ------------------------------------------------------------ poses (k = 0 at home, 1 fully away)
        void Pose(Piece pc, float k, bool leaving)
        {
            var t = pc.t;
            switch (splitStyle)
            {
                case TransitionStyle.Rows:
                {
                    float dir = leaving ? 1f : -1f;
                    // like the original: the rows first part with gaps between them, then slide off along their length
                    // (arriving: they slide in apart and close up at the end)
                    float kk = Mathf.Max(0f, k);
                    float gap = 0.32f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(kk * 4f));
                    float spread = (pc.s - (shown.H - 1) * 0.5f) * gap;
                    var pos = new Vector3(dir * RowDistance * Mathf.Max(0f, (kk - 0.12f) / 0.88f), -RowDip * k, spread);
                    // far out, the row also shrinks to nothing about its own middle, so it never just stops and vanishes
                    float sc = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((kk - 0.6f) / 0.4f));
                    var mid = new Vector3((shown.W - 1) * 0.5f, HeightUnit * 0.5f, pc.s);
                    t.localPosition = pos + mid * (1f - sc);
                    t.localScale = Vector3.one * Mathf.Max(0.001f, sc);
                    break;
                }
                case TransitionStyle.Vortex:
                {
                    var c = BoardCenter;
                    var rel = pc.home - c;
                    float kk = Mathf.Max(0f, k);
                    float ang = kk * (leaving ? 160f : -160f);
                    var pos = c + Quaternion.Euler(0f, ang, 0f) * (rel * (1f + 1.6f * kk)) + Vector3.up * (2.2f * kk);
                    t.localPosition = pos;
                    t.localRotation = Quaternion.Euler(0f, ang * 0.5f, 0f);
                    t.localScale = Vector3.one * Mathf.Max(0f, leaving ? 1f - kk : ArriveScale(kk));
                    break;
                }
                case TransitionStyle.Wave:
                {
                    // k < 0 is the small overshoot above home while settling
                    t.localPosition = pc.home + Vector3.up * (-WaveDepth * k);
                    t.localScale = Vector3.one * (leaving ? Mathf.Clamp01(1f - Mathf.Max(0f, k)) : ArriveScale(Mathf.Max(0f, k)));
                    t.localRotation = Quaternion.identity;
                    break;
                }
                case TransitionStyle.Shuffle:
                {
                    // equalizer: every tile has its own bar height (from its random spin) and bobs there
                    float amp = 0.45f + 0.75f * Mathf.Abs(pc.spin.x);
                    float y, sc;
                    if (leaving)
                    {
                        float kk = Mathf.Clamp01(k);
                        if (kk < 0.35f) { float u = kk / 0.35f; y = amp * (1f - (1f - u) * (1f - u)); }
                        else { float u = (kk - 0.35f) / 0.65f; y = amp - (amp + 3f) * u * u; }
                        sc = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((kk - 0.45f) / 0.55f));
                    }
                    else
                    {
                        float u = 1f - k;                                   // 0 → 1 (slightly past 1 is fine)
                        y = Mathf.LerpUnclamped(-3f, 0f, EaseOutBack(Mathf.Clamp01(u))) + amp * 0.6f * Mathf.Sin(Mathf.Clamp01(u) * Mathf.PI);
                        sc = Mathf.Clamp01(u * 2.5f);
                    }
                    t.localPosition = pc.home + Vector3.up * y;
                    t.localRotation = Quaternion.identity;
                    t.localScale = Vector3.one * sc;
                    break;
                }
                case TransitionStyle.Checker:
                {
                    var cell = pc.cells.Count > 0 ? pc.cells[0] : Vector2Int.zero;
                    float sgn = ((cell.x + cell.y) & 1) == 0 ? 1f : -1f;
                    float y, sc;
                    if (leaving)
                    {
                        float kk = Mathf.Clamp01(k);
                        float part = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(kk * 3f));          // gaps open first
                        y = sgn * 1.4f * kk * kk;
                        sc = (1f - 0.2f * part) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((kk - 0.4f) / 0.6f)));
                    }
                    else
                    {
                        float u = Mathf.Clamp01(1f - k);
                        y = sgn * 1.4f * (1f - u) * (1f - u);
                        sc = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(u / 0.55f));   // full size well before it lands: no gaps closing at the end
                    }
                    t.localPosition = pc.home + Vector3.up * y;
                    t.localRotation = Quaternion.identity;
                    t.localScale = new Vector3(sc, Mathf.Max(0.01f, sc), sc);
                    break;
                }
                case TransitionStyle.Corner:
                {
                    float kk = Mathf.Max(0f, k);
                    if (pc.s > 0.5f)
                    {
                        // the corner piece: lifts, turns a half turn about its own middle (leaving) / comes down turning
                        // back into place (arriving)
                        float lift = 1.6f * Mathf.Sin(Mathf.Clamp01(kk) * Mathf.PI * 0.5f);
                        float yaw = (leaving ? 1f : -1f) * 180f * kk;
                        var rot = Quaternion.Euler(0f, yaw, 0f);
                        t.localPosition = cornerMid + rot * (pc.home - cornerMid) + Vector3.up * lift;
                        t.localRotation = rot;
                        float sc = leaving ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((kk - 0.65f) / 0.35f)) : 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((kk - 0.75f) / 0.25f));
                        t.localScale = Vector3.one * Mathf.Max(0.001f, sc);
                    }
                    else
                    {
                        // the rest sinks away from the far side (leaving) / rises out from the corner (arriving)
                        t.localPosition = pc.home + Vector3.up * (-2.6f * kk * (leaving ? kk : 1f));
                        t.localRotation = leaving ? Quaternion.Euler(pc.spin.x * 20f * kk, 0f, pc.spin.z * 20f * kk) : Quaternion.identity;
                        t.localScale = Vector3.one * Mathf.Max(0.001f, 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((kk - 0.35f) / 0.65f)));
                    }
                    break;
                }
                case TransitionStyle.Rain:
                {
                    float kk = Mathf.Max(0f, k);
                    float y = leaving ? -5f * k : (k >= 0f ? RainHeight * k : -k);
                    t.localPosition = pc.home + Vector3.up * y;
                    // leaving tiles tip over a little and shrink away; arriving tiles fall straight and grow in
                    t.localRotation = leaving ? Quaternion.Euler(pc.spin.x * 35f * kk, 0f, pc.spin.z * 35f * kk) : Quaternion.identity;
                    t.localScale = Vector3.one * (leaving ? 1f - kk : ArriveScale(kk));   // grows in early, full size before it lands
                    if (!leaving && k < 0f) { float q = -k; t.localScale = new Vector3(1f + 0.9f * q, 1f - 1.6f * q, 1f + 0.9f * q); }   // landing squash
                    break;
                }
            }
        }

        /// <summary>Arriving pieces are full size for the last part of their move (k below 0.35), so neighbours are
        /// already touching when they settle instead of gaps closing up at the end.</summary>
        static float ArriveScale(float k) => 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((k - 0.35f) / 0.65f));

        static float EaseOutCubic(float t) { t = 1f - t; return 1f - t * t * t; }

        float PieceTime(bool leaving)
        {
            switch (splitStyle)
            {
                case TransitionStyle.Rows: return leaving ? 0.55f : 0.75f;
                case TransitionStyle.Vortex: return leaving ? 0.55f : 0.72f;
                case TransitionStyle.Wave: return leaving ? 0.45f : 0.62f;
                case TransitionStyle.Shuffle: return leaving ? 0.55f : 0.65f;
                case TransitionStyle.Checker: return leaving ? 0.5f : 0.75f;
                case TransitionStyle.Corner: return leaving ? 0.7f : 0.8f;
                default: return leaving ? 0.45f : 0.72f;
            }
        }

        /// <summary>k for a piece at local time t01 (0..1).</summary>
        float K(float t01, bool leaving)
        {
            if (leaving) return t01 * t01 * (3f - t01) * 0.5f;   // eased in, ends moving (no snap)
            switch (splitStyle)
            {
                case TransitionStyle.Rain:
                    // fall with gravity, then one small hop
                    if (t01 < 0.8f) { float u = t01 / 0.8f; return 1f - u * u; }
                    return -0.1f * Mathf.Sin((t01 - 0.8f) / 0.2f * Mathf.PI);
                case TransitionStyle.Wave: return 1f - EaseOutCubic(t01);   // no overshoot: tiles settle flush with their neighbours
                default: { float u = 1f - t01; return u * u * u * u; }   // ease-out quart: a long, soft settle
            }
        }

        IEnumerator Run(bool leaving)
        {
            if (splitStyle == TransitionStyle.Ripple) { yield return RunRipple(leaving); yield break; }
            if (IsGlobalRowStyle(splitStyle)) { yield return RunRowsGlobal(leaving); yield break; }
            RetimeSweep();   // the island may have been moved onto the other island's grid since it was cut
            float dur = PieceTime(leaving), maxDelay = 0f;
            // arriving reverses the leaving order (far row / outer ring first, ...)
            if (!leaving && (splitStyle == TransitionStyle.Rows || splitStyle == TransitionStyle.Vortex))
            {
                float md = 0f; foreach (var pc in pieces) md = Mathf.Max(md, pc.delay);
                foreach (var pc in pieces) pc.delay = md - pc.delay;
            }
            foreach (var pc in pieces) maxDelay = Mathf.Max(maxDelay, pc.delay);
            for (float time = 0f; time < maxDelay + dur;)
            {
                time += Mathf.Min(Time.deltaTime, MaxStep);
                foreach (var pc in pieces)
                {
                    if (!pc.t) continue;
                    float t01 = Mathf.Clamp01((time - pc.delay) / dur);
                    // resting = not yet taken off (leaving) / fully landed (arriving): drawn by the island mesh
                    bool rest = leaving ? time <= pc.delay : t01 >= 1f;
                    SetAtRest(pc, rest);
                    bool hidden = leaving ? t01 >= 1f : (splitStyle != TransitionStyle.Rows && time < pc.delay);
                    if (pc.t.gameObject.activeSelf == hidden) pc.t.gameObject.SetActive(!hidden);
                    if (hidden) continue;
                    Pose(pc, rest ? 0f : K(t01, leaving), leaving);
                    if (!leaving && splitStyle == TransitionStyle.Rain && !pc.landed && t01 >= 0.8f && pc.t.name != "Sub")
                    {
                        pc.landed = true;
                        var cell = pc.cells[0];
                        SpawnRing(pc.home + Vector3.up * (ShownHeight(cell) * HeightUnit + 0.04f), new Color(1f, 1f, 1f, 0.55f), 1.8f, 0.35f);
                    }
                }
                if (restDirty && Time.unscaledTime - lastRestBuild > RestRebuildEvery) { RebuildRest(); lastRestBuild = Time.unscaledTime; }
                yield return null;
            }
            if (restDirty) RebuildRest();
        }

        // ------------------------------------------------------------ ripple (card-flip wave)
        /// <summary>Both islands get the same start + speed so the old tile flips away exactly as the new one flips in.</summary>
        public void SetRipple(float start, float speed) { rippleStart = start; rippleSpeed = speed; }

        /// <summary>Min/max of world (x + z) over this island's cells — where the ripple has to travel.</summary>
        public Vector2 RippleRange()
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var p in DrawnCells())
            {
                var w = transform.TransformPoint(CellPos(p));
                lo = Mathf.Min(lo, w.x + w.z); hi = Mathf.Max(hi, w.x + w.z);
            }
            return new Vector2(lo, hi);
        }

        /// <summary>Wave front position: accelerates smoothly for RippleAccel seconds, then moves at full speed.</summary>
        float RippleFront(float time)
        {
            float d = time < RippleAccel ? time * time / (2f * RippleAccel) : time - RippleAccel * 0.5f;
            return rippleStart + rippleSpeed * d;
        }

        void PoseRipple(Piece pc, float u, bool leaving)
        {
            var t = pc.t;
            if (leaving)
            {
                // rides up the front of the crest and tips over until it is edge-on at the top
                float a = Mathf.Clamp01(u + 1f);
                t.localPosition = pc.home + Vector3.up * (RippleHeight * Mathf.Sin(a * Mathf.PI * 0.5f));
                t.localRotation = Quaternion.AngleAxis(90f * a * a, RippleAxis);
                return;
            }
            if (u < RippleFlip)
            {
                // starts edge-on at the top of the crest and flips down into place on the back of the wave
                float b = Mathf.Clamp01(u / RippleFlip);
                t.localPosition = pc.home + Vector3.up * (RippleHeight * Mathf.Cos(b * Mathf.PI * 0.5f));
                t.localRotation = Quaternion.AngleAxis(-90f * (1f - b) * (1f - b), RippleAxis);
                return;
            }
            // a last little undulation as the wave rolls on
            float c = Mathf.Clamp01((u - RippleFlip) / (RippleSettle - RippleFlip));
            t.localPosition = pc.home + Vector3.up * (-0.07f * Mathf.Sin(c * Mathf.PI));
            t.localRotation = Quaternion.identity;
        }

        IEnumerator RunRipple(bool leaving)
        {
            var range = RippleRange();
            if (float.IsNaN(rippleStart)) rippleStart = range.x - 0.5f;
            foreach (var pc in pieces) { var w = transform.TransformPoint(pc.home); pc.s = w.x + w.z; }
            float end = leaving ? range.y + RippleWidth : range.y + RippleSettle * RippleWidth;
            for (float time = 0f; RippleFront(time) < end;)
            {
                time += Mathf.Min(Time.deltaTime, MaxStep);
                float front = RippleFront(time);
                foreach (var pc in pieces)
                {
                    if (!pc.t) continue;
                    float u = (front - pc.s) / RippleWidth;   // <0: wave not here yet, 0: crest
                    bool rest = leaving ? u <= -1f : u >= RippleSettle;
                    bool hidden = leaving ? u >= 0f : u < 0f;
                    SetAtRest(pc, rest);
                    if (pc.t.gameObject.activeSelf == hidden) pc.t.gameObject.SetActive(!hidden);
                    if (hidden) continue;
                    if (rest) { pc.t.localPosition = pc.home; pc.t.localRotation = Quaternion.identity; }
                    else PoseRipple(pc, u, leaving);
                }
                if (restDirty && Time.unscaledTime - lastRestBuild > RestRebuildEvery) { RebuildRest(); lastRestBuild = Time.unscaledTime; }
                yield return null;
            }
            if (restDirty) RebuildRest();
            rippleStart = float.NaN;
        }

        // ------------------------------------------------------------ shared sweep timing (old + new island morph together)
        const float WaveRate = 0.028f, RainRate = 0.025f;   // seconds per world diagonal unit
        float sweepBase = float.NaN;

        /// <summary>Both islands start their diagonal sweeps from the same world x+z.</summary>
        public void SetSweep(float worldMin) { sweepBase = worldMin; }

        /// <summary>Smallest world (x + z) over this island's cells.</summary>
        public float SweepMin()
        {
            float lo = float.MaxValue;
            foreach (var p in DrawnCells()) { var w = transform.TransformPoint(CellPos(p)); lo = Mathf.Min(lo, w.x + w.z); }
            return lo == float.MaxValue ? 0f : lo;
        }

        /// <summary>Deterministic 0..1 from a world position: the same spot gets the same jitter on both islands.</summary>
        static float Hash01(Vector3 w, int salt)
        {
            float h = Mathf.Sin(Mathf.Round(w.x * 2f) * 12.9898f + Mathf.Round(w.z * 2f) * 78.233f + salt * 37.719f) * 43758.5453f;
            return h - Mathf.Floor(h);
        }

        static bool IsSweepStyle(TransitionStyle s) => s == TransitionStyle.Wave || s == TransitionStyle.Rain || s == TransitionStyle.Shuffle || s == TransitionStyle.Checker;

        /// <summary>Per-piece start times from WORLD positions and the shared sweep start.</summary>
        void RetimeSweep()
        {
            if (!IsSweepStyle(splitStyle)) return;
            float sweep0 = float.IsNaN(sweepBase) ? SweepMin() : sweepBase;
            foreach (var pc in pieces)
            {
                if (pc.cells.Count == 0) continue;
                var wp = transform.TransformPoint(CellPos(pc.cells[0]));
                float diag = wp.x + wp.z - sweep0;
                int wpar = (Mathf.RoundToInt(wp.x) + Mathf.RoundToInt(wp.z)) & 1;
                float delay;
                switch (splitStyle)
                {
                    case TransitionStyle.Wave: delay = diag * WaveRate + Hash01(wp, 1) * 0.03f; break;
                    case TransitionStyle.Shuffle: delay = Hash01(wp, 2) * 0.45f; break;
                    case TransitionStyle.Checker: delay = (wpar == 0 ? 0f : 0.16f) + diag * 0.009f; break;
                    default: delay = diag * RainRate + Hash01(wp, 3) * 0.12f; break;
                }
                var key = wp;
                if (pc.isSub)
                {
                    var off = pc.subOff; key = wp + off;
                    switch (splitStyle)
                    {
                        case TransitionStyle.Wave: delay += (off.x + off.z) * WaveRate + Hash01(key, 7) * 0.015f; break;
                        case TransitionStyle.Shuffle: delay += Hash01(key, 8) * 0.12f; break;
                        case TransitionStyle.Checker: break;
                        default: delay += (off.x + off.z) * RainRate + Hash01(key, 9) * 0.06f; break;
                    }
                }
                pc.delay = Mathf.Max(0f, delay);
                pc.spin = new Vector3(Hash01(key, 10) * 2f - 1f, Hash01(key, 11) * 2f - 1f, Hash01(key, 12) * 2f - 1f);
            }
        }

        /// <summary>Scales a rigid pose about the island centre, so a leaving island shrinks away instead of popping out
        /// (and an arriving one grows in) at the far ends of its motion.</summary>
        void ScaleAbout(Piece pc, float sc)
        {
            if (sc >= 0.999f) return;
            var c = BoardCenter;
            pc.t.localPosition = c + (pc.t.localPosition - c) * sc;
            pc.t.localScale = Vector3.one * Mathf.Max(0.001f, sc);
        }

        // ------------------------------------------------------------ scroll / tilt / fold (whole rows, one shared motion)
        static bool IsRowStyle(TransitionStyle s) => s == TransitionStyle.Rows || IsGlobalRowStyle(s);
        static bool IsGlobalRowStyle(TransitionStyle s) => s == TransitionStyle.Scroll || s == TransitionStyle.Tilt || s == TransitionStyle.Fold || s == TransitionStyle.Spin;

        const float ScrollRadius = 0.95f;
        const float ScrollLag = 4.2f;   // the unrolling island trails the rolling one by this much (just clear of its roll)
        static float ScrollPad => Mathf.Max(ScrollLag + 0.5f, 2f * Mathf.PI * ScrollRadius + 0.3f);

        /// <summary>World z where this island's scroll starts / is fully rolled (both islands share one roll front).</summary>
        public Vector2 ScrollSpan()
        {
            float z = transform.position.z;
            return new Vector2(z - BorderRing - 0.5f, z + shown.H - 1 + BorderRing + ScrollPad);
        }

        float GlobalTime(bool leaving)
        {
            switch (splitStyle)
            {
                case TransitionStyle.Tilt: return leaving ? 0.6f : 0.85f;
                case TransitionStyle.Fold: return leaving ? 0.85f : 0.95f;
                case TransitionStyle.Spin: return leaving ? 0.6f : 0.8f;
                default: return 1f;
            }
        }

        /// <summary>Places a row slab so the row's surface point (0, top, row) lands on 'target' with rotation r.</summary>
        static void PlaceRow(Piece pc, Quaternion r, Vector3 target)
        {
            const float top = HeightUnit;
            pc.t.localRotation = r;
            pc.t.localPosition = target - r * new Vector3(0f, top, pc.s);
            if (pc.t.localScale != Vector3.one) pc.t.localScale = Vector3.one;
        }

        static void PlaceHome(Piece pc)
        {
            pc.t.localPosition = Vector3.zero; pc.t.localRotation = Quaternion.identity; pc.t.localScale = Vector3.one;
        }

        /// <summary>a = roll front (local z) for Scroll, else time 0..1.</summary>
        void PoseGlobal(Piece pc, float a, bool leaving, float zMin, float zMax, out bool rest, out bool hidden)
        {
            const float top = HeightUnit;
            rest = hidden = false;
            float y = pc.s;
            switch (splitStyle)
            {
                case TransitionStyle.Scroll:
                {
                    // rolled with the grass inside: a row that the front has passed wraps onto a cylinder of ScrollRadius
                    float th = leaving ? (a - y) / ScrollRadius : (y - a) / ScrollRadius;
                    if (th <= 0f) { rest = true; PlaceHome(pc); return; }
                    if (th >= 2f * Mathf.PI - 0.05f) { hidden = true; return; }
                    float r = ScrollRadius, lift = r * (1f - Mathf.Cos(th)), along = r * Mathf.Sin(th);
                    PlaceRow(pc, Quaternion.AngleAxis((leaving ? th : -th) * Mathf.Rad2Deg, Vector3.right),
                             new Vector3(0f, top + lift, leaving ? a - along : a + along));
                    // leaving: once the whole island is rolled, the roll shrinks to nothing as it rolls on (arriving: grows
                    // in before it starts unrolling)
                    float past = leaving ? (a - (zMax + 0.5f)) / 2.5f : ((zMin - 0.5f) - a) / 2.5f;
                    float rs = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(past));
                    if (rs < 0.999f)
                    {
                        var axis = new Vector3((shown.W - 1) * 0.5f, top + r, a);
                        pc.t.localPosition = axis + (pc.t.localPosition - axis) * rs;
                        pc.t.localScale = Vector3.one * Mathf.Max(0.001f, rs);
                    }
                    return;
                }
                case TransitionStyle.Tilt:
                {
                    float ang, rise, slide; Vector3 pivot;
                    if (leaving)
                    {
                        if (a <= 0f) { rest = true; PlaceHome(pc); return; }
                        if (a >= 1f) { hidden = true; return; }
                        float e = Mathf.Pow(a, 1.6f);                      // tips, then drops away fast
                        ang = 42f * e; rise = -6.5f * e * e; slide = 2.2f * e;
                        pivot = new Vector3(0f, TerrainBuilder.Bottom, zMax + 0.5f);
                    }
                    else
                    {
                        if (a >= 1f) { rest = true; PlaceHome(pc); return; }
                        float kk = 1f - EaseOutBack(a);                    // swings down and rocks once past rest
                        ang = -38f * kk; rise = 5.5f * kk; slide = -1.5f * kk;
                        pivot = new Vector3(0f, TerrainBuilder.Bottom, zMin - 0.5f);
                    }
                    var q = Quaternion.AngleAxis(ang, Vector3.right);
                    pc.t.localRotation = q;
                    pc.t.localPosition = pivot - q * pivot + new Vector3(0f, rise, slide);
                    pc.t.localScale = Vector3.one;
                    ScaleAbout(pc, leaving ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((a - 0.55f) / 0.45f)) : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(a / 0.3f)));
                    return;
                }
                case TransitionStyle.Spin:
                {
                    // rigid island: spins about its own centre while it shrinks away / pops in with an overshoot
                    var c = BoardCenter;
                    float yaw, sc, lift;
                    if (leaving)
                    {
                        if (a <= 0f) { rest = true; PlaceHome(pc); return; }
                        if (a >= 1f) { hidden = true; return; }
                        float e = a * a;
                        yaw = 220f * e; sc = 1f - Mathf.SmoothStep(0f, 1f, a); lift = 1.2f * Mathf.Sin(a * Mathf.PI * 0.5f);
                    }
                    else
                    {
                        if (a >= 1f) { rest = true; PlaceHome(pc); return; }
                        float e = 1f - (1f - a) * (1f - a) * (1f - a);
                        yaw = -220f * (1f - e); sc = Mathf.Max(0f, EaseOutBack(a)); lift = 1.2f * (1f - e);
                    }
                    var q = Quaternion.Euler(0f, yaw, 0f);
                    pc.t.localRotation = q;
                    pc.t.localScale = Vector3.one * Mathf.Max(0.001f, sc);
                    pc.t.localPosition = c + Vector3.up * lift - q * (c * sc);
                    return;
                }
                default: // Fold
                {
                    float phi, sink; int i; float centre;
                    if (leaving)
                    {
                        if (a <= 0f) { rest = true; PlaceHome(pc); return; }
                        if (a >= 1f) { hidden = true; return; }
                        phi = 86f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(a / 0.62f));
                        float u = Mathf.Clamp01((a - 0.5f) / 0.5f);
                        sink = 5.5f * u * u;
                        i = Mathf.RoundToInt(zMax - y);
                        float c = Mathf.Cos(phi * Mathf.Deg2Rad);
                        centre = zMax + 0.5f - (i + 0.5f) * c;
                    }
                    else
                    {
                        if (a >= 1f) { rest = true; PlaceHome(pc); return; }
                        float ur = 1f - Mathf.Clamp01(a / 0.35f);
                        sink = 5.5f * ur * ur;                             // the folded stack rises from below
                        float uo = Mathf.Clamp01((a - 0.25f) / 0.75f);
                        phi = 86f * (1f - EaseOutBack(uo));                // then opens out, overshooting a touch
                        i = Mathf.RoundToInt(y - zMin);
                        float c = Mathf.Cos(phi * Mathf.Deg2Rad);
                        centre = zMin - 0.5f + (i + 0.5f) * c;
                    }
                    float sn = Mathf.Sin(phi * Mathf.Deg2Rad);
                    bool even = (i & 1) == 0;
                    float alpha = leaving ? (even ? phi : -phi) : (even ? -phi : phi);
                    PlaceRow(pc, Quaternion.AngleAxis(alpha, Vector3.right), new Vector3(0f, top + sn * 0.5f - sink, centre));
                    ScaleAbout(pc, leaving ? 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((a - 0.6f) / 0.4f)) : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(a / 0.3f)));
                    return;
                }
            }
        }

        IEnumerator RunRowsGlobal(bool leaving)
        {
            float zMin = -BorderRing, zMax = shown.H - 1 + BorderRing;
            bool scroll = splitStyle == TransitionStyle.Scroll;
            if (scroll && float.IsNaN(rippleStart))
            {
                var span = ScrollSpan();
                rippleStart = span.x;
                rippleSpeed = (span.y - span.x) / 1.7f;
            }
            float scrollEnd = ScrollSpan().y;
            float dur = GlobalTime(leaving);
            for (float time = 0f; ;)
            {
                time += Mathf.Min(Time.deltaTime, MaxStep);
                float a; bool done;
                if (scroll)
                {
                    float front = RippleFront(time);
                    done = front >= scrollEnd;
                    a = front - transform.position.z - (leaving ? 0f : ScrollLag);
                }
                else
                {
                    a = Mathf.Clamp01(time / dur);
                    done = a >= 1f;
                }
                foreach (var pc in pieces)
                {
                    if (!pc.t) continue;
                    bool rest, hidden;
                    PoseGlobal(pc, a, leaving, zMin, zMax, out rest, out hidden);
                    SetAtRest(pc, rest);
                    if (pc.t.gameObject.activeSelf == hidden) pc.t.gameObject.SetActive(!hidden);
                }
                if (restDirty && Time.unscaledTime - lastRestBuild > RestRebuildEvery) { RebuildRest(); lastRestBuild = Time.unscaledTime; }
                // the whole island moves at once: fade its shadow with the motion instead of popping it
                if (!scroll && islandShadowMat)
                {
                    var sc = islandShadowMat.color;
                    sc.a = IslandShadowAlpha * (leaving ? 1f - a : a * a);
                    islandShadowMat.color = sc;
                }
                if (done) break;
                yield return null;
            }
            if (restDirty) RebuildRest();
            rippleStart = float.NaN;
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
            foreach (var m in subMeshes) if (m) Destroy(m);
        }

        /// <summary>Puts a freshly built island's pieces in their "away" pose so the first rendered frame is already empty.</summary>
        public void PrepareIntro(TransitionStyle style)
        {
            Split(style, false);
            foreach (var pc in pieces)
            {
                if (style == TransitionStyle.Rows) Pose(pc, 1f, false);
                else pc.t.gameObject.SetActive(false);
            }
        }

        public IEnumerator AnimateIn()
        {
            if (pieces.Count == 0) PrepareIntro(TransitionStyle.Rows);
            yield return Run(false);
            Join();
        }
    }
}
