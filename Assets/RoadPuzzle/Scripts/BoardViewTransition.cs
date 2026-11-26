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
    }

    /// <summary>
    /// Level change: the island (playable cells + forest border) is cut into pieces — one slab per row, or one
    /// block per cell — which fly away; the next island arrives the same way and is joined back into one mesh.
    /// </summary>
    public partial class BoardView
    {
        class Piece
        {
            public Transform t;
            public Vector3 home;      // rest local position
            public Vector2Int cell;   // for per-cell styles
            public float delay;
            public Vector3 spin;      // random tumble axis/amount
            public bool landed;
        }

        readonly List<Piece> pieces = new List<Piece>();
        readonly List<Transform> rowSlabs = new List<Transform>();
        GameObject islandShadow;
        TransitionStyle splitStyle;

        const float RowStagger = 0.07f;
        const float RowTravel = 7f;     // extra distance past the island's own length
        const float RowDip = 1.6f;
        const float RainHeight = 9f;
        const float WaveDepth = 6f;

        float RowDistance => board.W + 2 * BorderRing + RowTravel;

        IEnumerable<Vector2Int> DrawnCells()
        {
            for (int x = 0; x < shown.W; x++)
                for (int y = 0; y < shown.H; y++)
                    yield return new Vector2Int(x, y);
            foreach (var p in borderH.Keys) yield return p;
        }

        // ------------------------------------------------------------ split / join
        void Split(TransitionStyle style)
        {
            Join();
            ClearLiftFx();
            foreach (var p in new List<Vector2Int>(detached)) MergeBack(p);   // drop any standalone ground blocks
            terrainFilter.GetComponent<MeshRenderer>().enabled = false;
            if (islandShadow) islandShadow.SetActive(false);
            splitStyle = style;
            var rnd = new System.Random(levelSeed * 31 + (int)style);
            var car = transform.Find("Car");

            if (style == TransitionStyle.Rows)
            {
                int y0 = -BorderRing, y1 = shown.H - 1 + BorderRing;
                for (int y = y0; y <= y1; y++)
                {
                    int row = y;
                    var cells = new List<Vector2Int>();
                    foreach (var p in DrawnCells()) if (p.y == row) cells.Add(p);
                    var slab = new GameObject("Row_" + y, typeof(MeshFilter), typeof(MeshRenderer));
                    slab.transform.SetParent(transform, false);
                    slab.GetComponent<MeshFilter>().sharedMesh = TerrainBuilder.Build(q => q.y == row ? ShownHeight(q) : -1, cells, Vector3.zero);
                    slab.GetComponent<MeshRenderer>().sharedMaterials = new[] { terrainMat, waterMat };
                    foreach (var p in cells) { var v = ViewAt(p); if (v) v.transform.SetParent(slab.transform, true); }
                    rowSlabs.Add(slab.transform);
                    // nearest row moves first when leaving
                    pieces.Add(new Piece { t = slab.transform, home = Vector3.zero, delay = (y - y0) * RowStagger });
                }
                if (car) car.SetParent(rowSlabs[Mathf.Clamp(Mathf.RoundToInt(car.localPosition.z) + BorderRing, 0, rowSlabs.Count - 1)], true);
                return;
            }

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
                var block = new GameObject("Piece", typeof(MeshFilter), typeof(MeshRenderer));
                block.transform.SetParent(v.transform, false);
                block.GetComponent<MeshFilter>().sharedMesh = TerrainBuilder.Build(q => q == p ? h : -1, new[] { p }, -CellPos(p));
                block.GetComponent<MeshRenderer>().sharedMaterials = new[] { terrainMat, waterMat };
                float d01 = Vector3.Distance(CellPos(p), center) / maxDist;
                float delay;
                switch (style)
                {
                    case TransitionStyle.Vortex: delay = (1f - d01) * 0.45f + (float)rnd.NextDouble() * 0.08f; break;
                    case TransitionStyle.Wave: delay = (p.x + p.y + 2 * BorderRing) / (float)diagMax * 0.6f + (float)rnd.NextDouble() * 0.06f; break;
                    default: delay = (float)rnd.NextDouble() * 0.7f; break;
                }
                var spin = new Vector3((float)rnd.NextDouble() * 2f - 1f, (float)rnd.NextDouble() * 2f - 1f, (float)rnd.NextDouble() * 2f - 1f);
                pieces.Add(new Piece { t = v.transform, home = CellPos(p), cell = p, delay = delay, spin = spin });
            }
            if (car)
            {
                var cp = new Vector2Int(Mathf.RoundToInt(car.localPosition.x), Mathf.RoundToInt(car.localPosition.z));
                var cv = ViewAt(cp);
                if (cv) car.SetParent(cv.transform, true);
            }
        }

        /// <summary>Puts every view back in place and shows the single island mesh again.</summary>
        void Join()
        {
            if (pieces.Count == 0 && rowSlabs.Count == 0) return;
            var car = FindCar();
            if (car) car.SetParent(transform, true);
            foreach (var p in DrawnCells())
            {
                var v = ViewAt(p);
                if (!v) continue;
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
            terrainFilter.GetComponent<MeshRenderer>().enabled = true;
            if (islandShadow) islandShadow.SetActive(true);
        }

        Transform FindCar()
        {
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Car") return t;
            return null;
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
                    float ang = k * (leaving ? 220f : -220f);
                    var pos = c + Quaternion.Euler(0f, ang, 0f) * (rel * (1f + 2.4f * k)) + Vector3.up * (3.2f * k);
                    t.localPosition = pos;
                    t.localRotation = Quaternion.Euler(pc.spin * (300f * k));
                    t.localScale = Vector3.one * Mathf.Max(0.05f, 1f - 0.85f * k);
                    break;
                }
                case TransitionStyle.Wave:
                {
                    // k < 0 is the small overshoot above home while settling
                    t.localPosition = pc.home + Vector3.up * (-WaveDepth * k);
                    t.localScale = Vector3.one * Mathf.Clamp01(1f - Mathf.Max(0f, k) * 0.9f);
                    t.localRotation = Quaternion.Euler(pc.spin.x * 25f * Mathf.Max(0f, k), 0f, pc.spin.z * 25f * Mathf.Max(0f, k));
                    break;
                }
                case TransitionStyle.Rain:
                {
                    float y = leaving ? -8f * k : (k >= 0f ? RainHeight * k : -k);
                    t.localPosition = pc.home + Vector3.up * y;
                    t.localRotation = Quaternion.Euler(pc.spin * ((leaving ? 160f : 70f) * Mathf.Max(0f, k)));
                    break;
                }
            }
        }

        static float EaseOutCubic(float t) { t = 1f - t; return 1f - t * t * t; }

        float PieceTime(bool leaving)
        {
            switch (splitStyle)
            {
                case TransitionStyle.Rows: return leaving ? 0.45f : 0.55f;
                case TransitionStyle.Vortex: return 0.65f;
                case TransitionStyle.Wave: return 0.5f;
                default: return leaving ? 0.45f : 0.55f;
            }
        }

        /// <summary>k for a piece at local time t01 (0..1).</summary>
        float K(float t01, bool leaving)
        {
            // leaving: gentle quadratic ease-in (the old cubic sat still too long, then snapped away)
            if (leaving) return t01 * t01;
            switch (splitStyle)
            {
                case TransitionStyle.Rain:
                    // fall with gravity, then one small hop
                    if (t01 < 0.8f) { float u = t01 / 0.8f; return 1f - u * u; }
                    return -0.18f * Mathf.Sin((t01 - 0.8f) / 0.2f * Mathf.PI);
                case TransitionStyle.Wave: return 1f - EaseOutBack(t01);
                case TransitionStyle.Rows: return 1f - EaseOutCubic(t01);
                default: return 1f - EaseOutCubic(t01);
            }
        }

        IEnumerator Run(bool leaving)
        {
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
                time += Time.deltaTime;
                foreach (var pc in pieces)
                {
                    if (!pc.t) continue;
                    float t01 = Mathf.Clamp01((time - pc.delay) / dur);
                    Pose(pc, K(t01, leaving), leaving);
                    if (!leaving && splitStyle == TransitionStyle.Rain && !pc.landed && t01 >= 0.8f)
                    {
                        pc.landed = true;
                        if (board.InBounds(pc.cell) || IsBorder(pc.cell))
                            SpawnRing(pc.home + Vector3.up * (ShownHeight(pc.cell) * HeightUnit + 0.04f), new Color(1f, 1f, 1f, 0.55f), 1.8f, 0.35f);
                    }
                }
                yield return null;
            }
        }

        // ------------------------------------------------------------ public API
        public IEnumerator AnimateOut(TransitionStyle style)
        {
            Split(style);
            yield return Run(true);
        }

        /// <summary>Cuts the island into pieces now (while its own theme colours are still active); RunOut animates them.</summary>
        public void BeginOut(TransitionStyle style) => Split(style);

        public IEnumerator RunOut() => Run(true);

        void OnDestroy()
        {
            // a board view is thrown away after every animated level change
            if (terrainMesh) Destroy(terrainMesh);
            if (terrainMat) Destroy(terrainMat);
            if (waterMat) Destroy(waterMat);
            foreach (var m in recolor.Values) if (m) Destroy(m);
        }

        /// <summary>Puts a freshly built island's pieces in their "away" pose so the first rendered frame is already empty.</summary>
        public void PrepareIntro(TransitionStyle style)
        {
            Split(style);
            foreach (var pc in pieces) Pose(pc, 1f, false);
        }

        public IEnumerator AnimateIn()
        {
            if (pieces.Count == 0) PrepareIntro(TransitionStyle.Rows);
            yield return Run(false);
            Join();
        }
    }
}
