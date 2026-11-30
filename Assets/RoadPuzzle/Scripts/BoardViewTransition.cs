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

        bool CanSubdivide(Vector2Int p)
        {
            if (!shown.InBounds(p)) return true;   // forest border
            var c = shown[p];
            return !(c.HasRoad || c.isRamp || c.isStart || c.isGoal || c.locked);
        }
        int restTotal;
        bool restDirty;
        GameObject islandShadow;
        TransitionStyle splitStyle;

        const float RowStagger = 0.07f;
        const float RowTravel = 7f;     // extra distance past the island's own length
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
            splitStyle = style;
            var rnd = new System.Random(levelSeed * 31 + (int)style);
            var cars = new List<Transform>();
            foreach (Transform ch in transform) if (ch.name == "Car") cars.Add(ch);

            if (style == TransitionStyle.Rows)
            {
                int y0 = -BorderRing, y1 = shown.H - 1 + BorderRing;
                for (int y = y0; y <= y1; y++)
                {
                    int row = y;
                    var pc = new Piece { home = Vector3.zero, delay = (y - y0) * RowStagger };   // nearest row moves first when leaving
                    foreach (var p in DrawnCells()) if (p.y == row) pc.cells.Add(p);
                    var slab = new GameObject("Row_" + y, typeof(MeshFilter), typeof(MeshRenderer));
                    slab.transform.SetParent(transform, false);
                    slab.GetComponent<MeshFilter>().sharedMesh = BuildTerrain(q => q.y == row ? ShownHeight(q) : -1, pc.cells, Vector3.zero);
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
                foreach (var p in DrawnCells())
                {
                    var v = ViewAt(p);
                    if (!v) continue;
                    int h = ShownHeight(p);
                    var cellMesh = BuildTerrain(q => q == p ? h : -1, new[] { p }, -CellPos(p));
                    float d01 = Vector3.Distance(CellPos(p), center) / maxDist;
                    float delay;
                    switch (style)
                    {
                        case TransitionStyle.Vortex: delay = (1f - d01) * 0.4f + (float)rnd.NextDouble() * 0.04f; break;
                        case TransitionStyle.Wave: delay = (p.x + p.y + 2 * BorderRing) / (float)diagMax * 0.55f + (float)rnd.NextDouble() * 0.03f; break;
                        default: delay = (p.x + p.y + 2 * BorderRing) / (float)diagMax * 0.5f + (float)rnd.NextDouble() * 0.12f; break;   // rain falls in a loose diagonal sweep
                    }
                    var spin = new Vector3((float)rnd.NextDouble() * 2f - 1f, (float)rnd.NextDouble() * 2f - 1f, (float)rnd.NextDouble() * 2f - 1f);
                    if (!CanSubdivide(p))
                    {
                        var block = new GameObject("Piece", typeof(MeshFilter), typeof(MeshRenderer));
                        block.transform.SetParent(v.transform, false);
                        block.GetComponent<MeshFilter>().sharedMesh = cellMesh;
                        var mr = block.GetComponent<MeshRenderer>();
                        mr.sharedMaterials = new[] { terrainMat, waterMat };
                        var pc = new Piece { t = v.transform, block = mr, home = CellPos(p), delay = delay, spin = spin };
                        pc.cells.Add(p);
                        pieces.Add(pc);
                        continue;
                    }

                    // small blocks: each has its own (slightly earlier/later) timing along the sweep
                    subMeshes.Add(cellMesh);
                    float stepPerCell = (style == TransitionStyle.Wave ? 0.55f : 0.5f) / diagMax;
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
                                case TransitionStyle.Wave: lag = (off.x + off.z) * stepPerCell + (float)rnd.NextDouble() * 0.015f; break;
                                default: lag = (off.x + off.z) * stepPerCell + (float)rnd.NextDouble() * 0.06f; break;
                            }
                            var sspin = new Vector3((float)rnd.NextDouble() * 2f - 1f, (float)rnd.NextDouble() * 2f - 1f, (float)rnd.NextDouble() * 2f - 1f);
                            var sp = new Piece { t = root, block = gmr, home = root.localPosition, delay = Mathf.Max(0f, delay + lag), spin = sspin };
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
                    var cpc = new Piece { t = v.transform, block = null, home = CellPos(p), delay = delay, spin = spin };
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
        void RebuildRest()
        {
            restDirty = false;
            BuildTerrain(q => restCells.Contains(q) ? ShownHeight(q) : -1, restCells, Vector3.zero, terrainMesh);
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
                    t.localPosition = new Vector3(dir * RowDistance * Mathf.Max(0f, k), -RowDip * k, 0f);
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
                    t.localScale = Vector3.one * Mathf.Max(0f, 1f - kk);
                    break;
                }
                case TransitionStyle.Wave:
                {
                    // k < 0 is the small overshoot above home while settling
                    t.localPosition = pc.home + Vector3.up * (-WaveDepth * k);
                    t.localScale = Vector3.one * Mathf.Clamp01(1f - Mathf.Max(0f, k));
                    t.localRotation = Quaternion.identity;
                    break;
                }
                case TransitionStyle.Rain:
                {
                    float kk = Mathf.Max(0f, k);
                    float y = leaving ? -5f * k : (k >= 0f ? RainHeight * k : -k);
                    t.localPosition = pc.home + Vector3.up * y;
                    // leaving tiles tip over a little and shrink away; arriving tiles fall straight and grow in
                    t.localRotation = leaving ? Quaternion.Euler(pc.spin.x * 35f * kk, 0f, pc.spin.z * 35f * kk) : Quaternion.identity;
                    t.localScale = Vector3.one * (leaving ? 1f - kk : 1f - 0.6f * kk);
                    break;
                }
            }
        }

        static float EaseOutCubic(float t) { t = 1f - t; return 1f - t * t * t; }

        float PieceTime(bool leaving)
        {
            switch (splitStyle)
            {
                case TransitionStyle.Rows: return leaving ? 0.45f : 0.6f;
                case TransitionStyle.Vortex: return leaving ? 0.5f : 0.6f;
                case TransitionStyle.Wave: return leaving ? 0.4f : 0.5f;
                default: return leaving ? 0.4f : 0.5f;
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
                case TransitionStyle.Wave: return 1f - EaseOutBack(t01);
                default: return 1f - EaseOutCubic(t01);
            }
        }

        IEnumerator Run(bool leaving)
        {
            if (splitStyle == TransitionStyle.Ripple) { yield return RunRipple(leaving); yield break; }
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
                    bool hidden = splitStyle != TransitionStyle.Rows && (leaving ? t01 >= 1f : time < pc.delay);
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
                if (restDirty) RebuildRest();
                yield return null;
            }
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
                if (restDirty) RebuildRest();
                yield return null;
            }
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
