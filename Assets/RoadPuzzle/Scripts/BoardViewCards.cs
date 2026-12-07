using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Card visuals: the footprint plate that follows the finger (tool colour where the card can be used, red where it
    /// can't, the road piece drawn on it for Insert / Copy / Hand), the picked area of two-step cards, and one animation
    /// per tool, after the original (pieces drop in, the bomb blows tiles out, hand / swap / push carry whole blocks).
    /// </summary>
    public partial class BoardView
    {
        readonly List<GameObject> previewGos = new List<GameObject>();
        Material previewOkMat, previewBadMat, previewRoadMat, previewEdgeMat;

        void EnsurePreviewMats()
        {
            EnsureFxMats();
            if (previewOkMat) return;
            var overlay = Shader.Find("RoadPuzzle/Overlay");
            if (!overlay) overlay = Shader.Find("Sprites/Default");
            previewOkMat = new Material(overlay) { mainTexture = roundTex };
            previewBadMat = new Material(overlay) { mainTexture = roundTex, color = new Color(0.95f, 0.25f, 0.28f, 0.7f) };
            previewRoadMat = new Material(overlay) { color = new Color(1f, 1f, 1f, 0.95f) };
            previewEdgeMat = new Material(overlay) { mainTexture = frameTex, color = Color.white };
        }

        public void ClearCardPreview()
        {
            foreach (var g in previewGos) if (g) Destroy(g);
            previewGos.Clear();
        }

        /// <summary>Plates over the cells a card would touch. ghost = tiles that would be put down there (drawn as road lines).</summary>
        public void ShowCardPreview(List<Vector2Int> cells, bool ok, Color col, List<KeyValuePair<Vector2Int, Cell>> ghost, Sprite icon, int arrowDir)
        {
            ClearCardPreview();
            EnsurePreviewMats();
            previewOkMat.color = new Color(col.r, col.g, col.b, 0.72f);
            previewEdgeMat.color = ok ? Color.Lerp(col, Color.white, 0.45f) : new Color(1f, 0.55f, 0.55f, 1f);
            var ghostAt = new Dictionary<Vector2Int, Cell>();
            if (ghost != null) foreach (var kv in ghost) ghostAt[kv.Key] = kv.Value;
            for (int i = 0; i < cells.Count; i++)
            {
                var p = cells[i];
                bool pivot = i == 0 || (cells.Count > 0 && p == cells[0]);
                float yaw = arrowDir >= 0 ? arrowDir * 90f : float.NaN;
                var go = TargetTile("CardPlate", p, (arrowDir >= 0 || (pivot && !ghostAt.ContainsKey(p))) ? icon : null, yaw, ok ? previewOkMat : previewBadMat, previewEdgeMat, 0.5f);
                if (ghostAt.TryGetValue(p, out var gc)) DrawGhostRoad(go.transform.Find("Float"), gc);
                previewGos.Add(go);
            }
        }

        /// <summary>White road lines of a piece on its plate (the original shows the piece itself floating there).</summary>
        void DrawGhostRoad(Transform parent, Cell c)
        {
            if (!parent) return;
            int m = c.Mask;
            float w = 0.2f;
            var core = FlatQuad("Road", parent, previewRoadMat, w);
            core.transform.localPosition = Vector3.up * 0.012f;
            for (int d = 0; d < 4; d++)
            {
                if ((m & (1 << d)) == 0) continue;
                var arm = FlatQuad("Arm", parent, previewRoadMat, 1f);
                var dv = DirUtil.World((Dir)d);
                arm.transform.localPosition = dv * 0.22f + Vector3.up * 0.012f;
                arm.transform.localScale = new Vector3(d % 2 == 1 ? 0.44f : w, d % 2 == 1 ? w : 0.44f, 1f);
            }
            if (c.isRamp)
            {
                // an arrow up the ramp
                var tip = FlatQuad("RampUp", parent, previewRoadMat, 0.16f);
                tip.transform.localPosition = DirUtil.World(c.rampUp) * 0.36f + Vector3.up * 0.014f;
                tip.transform.localRotation = Quaternion.Euler(90f, 45f, 0f);
            }
            if (c.height > 1)
            {
                // raised piece: a second, smaller square marks the extra level
                var hi = FlatQuad("High", parent, previewEdgeMat, 0.5f);
                hi.transform.localPosition = Vector3.up * 0.016f;
            }
        }

        // ------------------------------------------------------------ the picked area of a two-step card
        readonly List<Vector2Int> liftedArea = new List<Vector2Int>();
        readonly List<GameObject> pickPlates = new List<GameObject>();
        Coroutine liftAnim;
        const float AreaLift = 0.7f;

        /// <summary>Hand / Swap: the blocks come up out of the island. Copy: they stay and get a plate.</summary>
        public void LiftArea(List<Vector2Int> cells, bool copy)
        {
            DropArea();
            EnsurePreviewMats();
            foreach (var p in cells)
            {
                if (!board.InBounds(p)) continue;
                var plate = TargetTile("PickPlate", p, null, float.NaN, null, previewEdgeMat, 0.5f);
                pickPlates.Add(plate);
                if (copy || board[p].IsEmpty) continue;
                Detach(p);
                holes.Add(p);
                liftedArea.Add(p);
            }
            if (liftedArea.Count > 0)
            {
                RebuildTerrain();
                liftAnim = StartCoroutine(RaiseArea());
            }
        }

        IEnumerator RaiseArea()
        {
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.22f);
                float e = 1f - (1f - k) * (1f - k);
                foreach (var p in liftedArea) { var v = views[p.x, p.y]; if (v) v.transform.localPosition = CellPos(p) + Vector3.up * AreaLift * e; }
                yield return null;
            }
            liftAnim = null;
        }

        /// <summary>Put the picked area back (cancel), or with keepPose leave it up for the card's animation.</summary>
        public void DropArea(bool keepPose = false)
        {
            if (liftAnim != null) { StopCoroutine(liftAnim); liftAnim = null; }
            foreach (var g in pickPlates) if (g) Destroy(g);
            pickPlates.Clear();
            if (liftedArea.Count == 0) return;
            if (!keepPose && views != null)
            {
                foreach (var p in liftedArea) { var v = views[p.x, p.y]; if (v) v.transform.localPosition = CellPos(p); }
                RebuildAll();
            }
            liftedArea.Clear();
        }

        // ------------------------------------------------------------ card animations
        public IEnumerator AnimateCard(ToolType tool, Board.CardResult res, Dir dir)
        {
            EnsureFxMats();
            switch (tool)
            {
                case ToolType.Insert: yield return DropIn(res.cells, 0f); break;
                case ToolType.Copy:
                    foreach (var p in res.cells) EmitFx(CellPos(p) + Vector3.up * (TopY(shown[p]) + 0.2f), Vector3.zero, new Color(0.55f, 1f, 0.92f), 6, 0.16f, 0.8f, 0.4f, 0.6f, 0.25f);
                    yield return DropIn(res.targets, 0f);
                    break;
                case ToolType.Destroy: yield return Blast(res.cells); break;
                case ToolType.Push:
                case ToolType.Swap: yield return Carry(res.cells, res.targets, tool == ToolType.Swap); break;
                case ToolType.Rotate: yield return TurnArea(res.cells); break;
                case ToolType.Slide: yield return SlideRows(res.moves, dir); break;
                case ToolType.Raise:
                case ToolType.Lower: yield return ShiftHeights(res.cells); break;
                default: RebuildAll(); break;
            }
        }

        /// <summary>New tiles fall in from above, one after the other, and land with a thump.</summary>
        IEnumerator DropIn(List<Vector2Int> cells, float delay)
        {
            RebuildAll();
            var list = new List<Vector2Int>();
            foreach (var p in cells) if (board.InBounds(p) && views[p.x, p.y]) list.Add(p);
            // the island opens where they land (each block brings its own column) and they wait out of sight
            foreach (var p in list) { Detach(p); holes.Add(p); views[p.x, p.y].transform.localPosition = CellPos(p) + Vector3.up * 30f; }
            RebuildTerrain();
            for (int i = 0; i < list.Count; i++) StartCoroutine(FallInto(list[i], delay + i * 0.07f));
            yield return new WaitForSeconds(delay + list.Count * 0.07f + 0.3f);
        }

        IEnumerator FallInto(Vector2Int p, float delay)
        {
            if (delay > 0f) yield return new WaitForSeconds(delay);
            var v = views[p.x, p.y];
            if (!v) yield break;
            const float from = 2.2f;
            for (float k = 0f; k < 1f && v;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.24f);
                v.transform.localPosition = CellPos(p) + Vector3.up * Mathf.Lerp(from, 0f, k * k);
                yield return null;
            }
            if (!v) yield break;
            v.transform.localPosition = CellPos(p);
            MergeBackCell(p);
            LandDust(p);
            StartCoroutine(LandSquash(v.transform));
        }

        void MergeBackCell(Vector2Int p)
        {
            var v = views[p.x, p.y];
            if (v) { var block = v.transform.Find("Block"); if (block) Destroy(block.gameObject); }
            detached.Remove(p);
            holes.Remove(p);
            RebuildTerrain();
        }

        /// <summary>Bomb: the tiles' decor is flung off, the blocks burst into chunks, the island jolts, holes stay.</summary>
        IEnumerator Blast(List<Vector2Int> cells)
        {
            var center = Vector3.zero;
            foreach (var p in cells) center += CellPos(p);
            center /= Mathf.Max(1, cells.Count);
            SpawnPoof(center + Vector3.up * 0.6f, new Color(1f, 0.98f, 0.92f), 1.1f + 0.25f * cells.Count);
            StartCoroutine(ShakeIsland(0.22f, 0.06f));
            foreach (var p in cells)
            {
                var old = shown[p];
                var top = CellPos(p) + Vector3.up * TopY(old);
                var v = views[p.x, p.y];
                if (v) { BurstDecor(v.transform, top); v.SetActive(false); }
                if (old.height > 0) SpawnShards(CellPos(p), old);
                shown[p] = board[p];
                detached.Remove(p);
                EmitFx(top + Vector3.up * 0.2f, Vector3.zero, new Color(0.85f, 0.82f, 0.78f), 10, 0.36f, 1.4f, 0.7f, 1.1f, 0.3f);
            }
            RebuildTerrain();
            yield return new WaitForSeconds(0.4f);
            RebuildAll();
        }

        /// <summary>Hand / Swap: whole blocks fly in an arc to their new cells (swap: both ways at once).</summary>
        IEnumerator Carry(List<Vector2Int> from, List<Vector2Int> to, bool both)
        {
            var movers = new List<(Transform t, Vector3 a, Vector3 b)>();
            for (int i = 0; i < from.Count; i++)
            {
                var p = from[i];
                if (!board.InBounds(p)) continue;
                var v = views[p.x, p.y];
                if (!v || shown[p].IsEmpty) continue;
                Detach(p); holes.Add(p);
                movers.Add((v.transform, v.transform.localPosition, CellPos(to[i])));
            }
            if (both)
                for (int i = 0; i < to.Count; i++)
                {
                    var q = to[i];
                    if (!board.InBounds(q)) continue;
                    var v = views[q.x, q.y];
                    if (!v || shown[q].IsEmpty) continue;
                    Detach(q); holes.Add(q);
                    movers.Add((v.transform, v.transform.localPosition, CellPos(from[i])));
                }
            else
                foreach (var q in to) if (board.InBounds(q)) { var v = views[q.x, q.y]; if (v) v.SetActive(false); holes.Add(q); }
            RebuildTerrain();
            const float arc = 1.6f;
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.5f);
                float e = k * k * (3f - 2f * k);
                foreach (var m in movers)
                    if (m.t) m.t.localPosition = Vector3.Lerp(m.a, m.b, e) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * arc * (1f - 0.4f * k));
                yield return null;
            }
            foreach (var m in movers) if (m.t) m.t.localPosition = m.b;
            RebuildAll();
            foreach (var q in to) if (board.InBounds(q)) { LandDust(q); SquashCell(q); }
            if (both) foreach (var p in from) if (board.InBounds(p) && !board[p].IsEmpty) SquashCell(p);
            yield return new WaitForSeconds(0.2f);
        }

        /// <summary>Rotate: the area lifts a little, turns a quarter turn around its middle as one piece, and settles.</summary>
        IEnumerator TurnArea(List<Vector2Int> cells)
        {
            var pivot = new GameObject("TurnPivot").transform;
            pivot.SetParent(transform, false);
            var c = Vector3.zero;
            foreach (var p in cells) c += CellPos(p);
            c /= Mathf.Max(1, cells.Count);
            pivot.localPosition = c;
            var moved = new List<Transform>();
            foreach (var p in cells)
            {
                var v = views[p.x, p.y];
                if (!v || shown[p].IsEmpty) { holes.Add(p); continue; }
                Detach(p); holes.Add(p);
                v.transform.SetParent(pivot, true);
                moved.Add(v.transform);
            }
            RebuildTerrain();
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.18f);
                pivot.localPosition = c + Vector3.up * 0.8f * (1f - (1f - k) * (1f - k));
                yield return null;
            }
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.34f);
                float kk = k * k * (3f - 2f * k);
                pivot.localRotation = Quaternion.Euler(0f, 90f * EaseOutBack(kk), 0f);
                yield return null;
            }
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.16f);
                pivot.localPosition = c + Vector3.up * 0.8f * (1f - k * k);
                yield return null;
            }
            foreach (var t in moved) if (t) t.SetParent(transform, true);
            Destroy(pivot.gameObject);
            RebuildAll();
            foreach (var p in cells) if (!board[p].IsEmpty) { LandDust(p); SquashCell(p); }
            yield return new WaitForSeconds(0.15f);
        }

        /// <summary>Push: the rows slide one cell; a tile pushed past the edge tips over and falls.</summary>
        IEnumerator SlideRows(List<Board.Move> moves, Dir dir)
        {
            var movers = new List<(Transform t, Vector3 a, Vector3 b, bool off)>();
            foreach (var m in moves)
            {
                if (!board.InBounds(m.from)) continue;
                var v = views[m.from.x, m.from.y];
                if (!v || shown[m.from].IsEmpty) continue;
                Detach(m.from); holes.Add(m.from);
                movers.Add((v.transform, v.transform.localPosition, CellPos(m.to), m.fellOff));
            }
            RebuildTerrain();
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.32f);
                float e = 1f - Mathf.Pow(1f - k, 3f);
                foreach (var m in movers) if (m.t) m.t.localPosition = Vector3.LerpUnclamped(m.a, m.b, e) + Vector3.up * Mathf.Sin(k * Mathf.PI) * 0.12f;
                yield return null;
            }
            // pushed off the edge: falls away
            var fallers = new List<Transform>();
            foreach (var m in movers) if (m.off && m.t) { m.t.SetParent(transform, true); fallers.Add(m.t); }
            foreach (var f in fallers) StartCoroutine(FallAway(f, DirUtil.World(dir)));
            // detach the fallers from the views table so RebuildAll doesn't destroy them mid-fall
            for (int x = 0; x < board.W; x++)
                for (int y = 0; y < board.H; y++)
                    if (views[x, y] && fallers.Contains(views[x, y].transform)) views[x, y] = null;
            RebuildAll();
            foreach (var m in moves) if (!m.fellOff && board.InBounds(m.to)) SquashCell(m.to);
            yield return new WaitForSeconds(0.15f);
        }

        IEnumerator FallAway(Transform t, Vector3 dir)
        {
            var p0 = t.localPosition;
            for (float k = 0f; k < 1f && t;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.7f);
                t.localPosition = p0 + dir * 0.6f * k + Vector3.down * 9f * k * k;
                t.localRotation = Quaternion.AngleAxis(110f * k, Vector3.Cross(Vector3.up, dir));
                yield return null;
            }
            if (t) Destroy(t.gameObject);
        }

        /// <summary>Raise / Lower: each column grows or sinks with a little bounce.</summary>
        IEnumerator ShiftHeights(List<Vector2Int> cells)
        {
            int running = 0;
            foreach (var p in cells)
            {
                float oldTop = TopY(shown[p]);
                if (views[p.x, p.y]) Destroy(views[p.x, p.y]);
                shown[p] = board[p];
                views[p.x, p.y] = CreateCell(p);
                SpawnRing(CellPos(p) + Vector3.up * (Mathf.Min(oldTop, TopY(board[p])) + 0.03f), new Color(1f, 1f, 1f, 0.6f), 1.8f, 0.35f);
                running++;
                StartCoroutine(RunThen(AnimateColumn(p, oldTop, board[p].height, 0.32f, true, views[p.x, p.y]), () => running--));
            }
            while (running > 0) yield return null;
            RebuildAll();
            foreach (var p in cells) LandDust(p);
        }

        IEnumerator RunThen(IEnumerator e, System.Action done)
        {
            yield return e;
            done();
        }
    }
}
