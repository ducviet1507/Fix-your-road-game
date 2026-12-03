using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Raise as a pull: an eye bolt sits on the tile, a rope runs from it to a T-handle under the finger. Dragging up
    /// stretches the block's column (with growing resistance) while the rope sags less, thins and trembles; a green
    /// frame shows the level it will reach. Let go past the mark and the rope snaps tight and the block springs up a
    /// level; let go early and it drops back with a wobble. Tap / ✓ / card use the same rope, pulled automatically.
    /// </summary>
    public partial class BoardView
    {
        Vector2Int pullP;
        bool pullOn, pullBlocked;
        GameObject pullCol, pullRope, pullHook, pullHandle, pullFrame;
        Mesh pullColMesh, pullRopeMesh;
        GameObject pullRider;
        float pullBaseTop, pullMeshTop, pullRiderTop, pullTop, pullTopVel;
        Vector3 pullHand;
        float pullTension;
        float pullHookScale = 1f;

        static readonly Color RopeTan = new Color32(214, 176, 112, 255), RopeDark = new Color32(150, 112, 66, 255);
        static readonly Color RopeRed = new Color32(222, 92, 80, 255);
        static readonly Color Steel2 = new Color32(176, 182, 192, 255);

        public bool Pulling => pullOn;
        public float PullTopNow => pullTop;

        /// <summary>Where a screen ray meets the upright plane through the tile, facing the camera (board space).</summary>
        public Vector3? PullHandPoint(Ray worldRay, Camera cam)
        {
            var c = transform.TransformPoint(CellPos(pullP) + Vector3.up * pullBaseTop);
            var n = cam.transform.forward; n.y = 0f;
            if (n.sqrMagnitude < 1e-4f) n = Vector3.forward;
            var plane = new Plane(-n.normalized, c);
            if (!plane.Raycast(worldRay, out float d)) return null;
            return transform.InverseTransformPoint(worldRay.GetPoint(d));
        }

        public void BeginPull(Vector2Int p, bool blocked)
        {
            EndPullNow();
            pullP = p; pullOn = true; pullBlocked = blocked;
            pullBaseTop = TopY(shown[p]);
            pullTop = pullBaseTop; pullTopVel = 0f; pullTension = 0f;
            pullRider = views[p.x, p.y];
            pullRiderTop = pullBaseTop;
            if (!blocked)
            {
                // the column is cut out of the island and drawn on its own so it can stretch
                detached.Add(p);
                RebuildTerrain();
                int meshH = Mathf.Min(Board.MaxHeight, shown[p].height + 1);
                pullMeshTop = meshH * HeightUnit;
                pullCol = new GameObject("PullColumn", typeof(MeshFilter), typeof(MeshRenderer));
                pullCol.transform.SetParent(transform, false);
                pullColMesh = BuildTerrain(q => q == p ? meshH : -1, new[] { p }, -CellPos(p));
                pullCol.GetComponent<MeshFilter>().sharedMesh = pullColMesh;
                pullCol.GetComponent<MeshRenderer>().sharedMaterials = new[] { terrainMat, waterMat };
                // the level it will reach: a thin green frame
                var fg = new LowPoly();
                var col = ToolInfo.Color(ToolType.Raise);
                float h = 0.035f, s = 1.02f;
                fg.Box(new Vector3(0f, 0f, s * 0.5f), s + h, h, h, col);
                fg.Box(new Vector3(0f, 0f, -s * 0.5f), s + h, h, h, col);
                fg.Box(new Vector3(s * 0.5f, 0f, 0f), h, h, s, col);
                fg.Box(new Vector3(-s * 0.5f, 0f, 0f), h, h, s, col);
                pullFrame = fg.Build("PullTarget", transform, false);
                pullFrame.transform.localPosition = CellPos(p) + Vector3.up * (pullBaseTop + HeightUnit);
            }
            // eye bolt on the tile
            var hg = new LowPoly();
            hg.Cylinder(Vector3.zero, Vector3.up, 0.075f, 0.02f, 8, Steel2);
            hg.Cylinder(new Vector3(0f, 0.02f, 0f), Vector3.up, 0.018f, 0.05f, 6, Steel2);
            const int n = 10;
            for (int i = 0; i < n; i++)
            {
                float a0 = i / (float)n * Mathf.PI * 2f, a1 = (i + 1) / (float)n * Mathf.PI * 2f;
                var q0 = new Vector3(Mathf.Cos(a0) * 0.055f, 0.125f + Mathf.Sin(a0) * 0.055f, 0f);
                var q1 = new Vector3(Mathf.Cos(a1) * 0.055f, 0.125f + Mathf.Sin(a1) * 0.055f, 0f);
                var mid = (q0 + q1) * 0.5f; var dir = (q1 - q0).normalized;
                var outw = (mid - new Vector3(0f, 0.125f, 0f)).normalized;
                hg.Box(mid, Vector3.forward, outw, dir, 0.02f, 0.02f, (q1 - q0).magnitude + 0.006f, Steel2);
            }
            pullHook = hg.Build("PullHook", transform);
            pullHookScale = 1.45f;
            // the T-handle held by the finger
            var tg = new LowPoly();
            tg.Cylinder(new Vector3(-0.13f, 0f, 0f), Vector3.right, 0.035f, 0.26f, 8, ToolInfo.Color(ToolType.Raise), RopeDark);
            tg.Cylinder(new Vector3(0f, -0.03f, 0f), Vector3.up, 0.02f, 0.035f, 6, RopeDark);
            pullHandle = tg.Build("PullHandle", transform);
            pullHandle.transform.localScale = Vector3.one * 1.5f;
            pullRope = new GameObject("PullRope", typeof(MeshFilter), typeof(MeshRenderer));
            pullRope.transform.SetParent(transform, false);
            pullRopeMesh = new Mesh { name = "Rope" };
            pullRopeMesh.MarkDynamic();
            pullRope.GetComponent<MeshFilter>().sharedMesh = pullRopeMesh;
            pullRope.GetComponent<MeshRenderer>().sharedMaterial = LowPoly.Mat(RopeTan);
            pullHand = CellPos(p) + Vector3.up * (pullBaseTop + 0.5f);
            PlacePull(0f, false);
        }

        /// <param name="lift">How high the block is pulled, in levels (0..~0.8).</param>
        /// <param name="ready">Past the mark: letting go raises it.</param>
        public void UpdatePull(float lift, Vector3 hand, bool ready)
        {
            if (!pullOn) return;
            float want = pullBlocked ? pullBaseTop + Mathf.Sin(Time.time * 55f) * 0.006f * Mathf.Clamp01(lift * 6f) : pullBaseTop + lift * HeightUnit;
            // a stiff spring towards the wanted height: it follows the finger but keeps a little weight
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            pullTopVel += ((want - pullTop) * 420f - pullTopVel * 28f) * dt;
            pullTop += pullTopVel * dt;
            pullHand = hand;
            pullTension = pullBlocked ? Mathf.Clamp01(lift * 6f) : (ready ? 1f : Mathf.Clamp01(lift / 0.55f));
            PlacePull(pullTension, ready);
        }

        void PlacePull(float tension, bool ready)
        {
            var p = pullP;
            if (pullCol)
            {
                float bottom = TerrainBuilder.Bottom;
                float s = Mathf.Max(0.01f, (pullTop - bottom) / (pullMeshTop - bottom));
                pullCol.transform.localScale = new Vector3(1f, s, 1f);
                pullCol.transform.localPosition = CellPos(p) + Vector3.up * (bottom * (1f - s));
            }
            if (pullRider) pullRider.transform.localPosition = CellPos(p) + Vector3.up * (pullTop - pullRiderTop);
            var cam = Camera.main;
            float yaw = cam ? cam.transform.eulerAngles.y - transform.eulerAngles.y : 0f;
            var surf = CellPos(p) + Vector3.up * (pullTop - (shown.InBounds(p) ? RoadDip(shown[p]) : 0f));
            if (pullHook)
            {
                pullHook.transform.localPosition = surf;
                if (pullOn) pullHook.transform.localScale = Vector3.one * pullHookScale;
                pullHook.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
            var a = surf + Vector3.up * 0.125f * pullHookScale;   // the ring
            var b = pullHand + Vector3.down * 0.05f;
            if (pullHandle)
            {
                pullHandle.transform.localPosition = pullHand;
                pullHandle.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * Quaternion.Euler(0f, 0f, Mathf.Sin(Time.time * 3f) * 4f * (1f - tension));
            }
            if (pullFrame)
            {
                float pulse = ready ? 1.03f + Mathf.Sin(Time.time * 14f) * 0.02f : 1f;
                pullFrame.transform.localScale = new Vector3(pulse, 1f, pulse);
                pullFrame.SetActive(true);
            }
            BuildRope(a, b, tension, ready);
        }

        void BuildRope(Vector3 a, Vector3 b, float tension, bool ready)
        {
            if (!pullRopeMesh) return;
            const int seg = 18, sides = 6;
            float len = Vector3.Distance(a, b);
            // slack hangs in a soft curve; tight it runs straight and trembles
            float sag = Mathf.Pow(1f - tension, 1.5f) * (0.08f + len * 0.22f);
            var cam = Camera.main;
            var side = cam ? transform.InverseTransformDirection(cam.transform.right) : Vector3.right;
            var pts = new Vector3[seg + 1];
            for (int i = 0; i <= seg; i++)
            {
                float u = i / (float)seg;
                var q = Vector3.Lerp(a, b, u) + Vector3.down * (Mathf.Sin(u * Mathf.PI) * sag);
                q += side * Mathf.Sin(u * Mathf.PI) * Mathf.Sin(Time.time * 47f) * 0.012f * tension * tension;
                pts[i] = q;
            }
            float r = 0.042f * (1f - 0.3f * tension);
            var v = new List<Vector3>(); var nr = new List<Vector3>(); var tri = new List<int>();
            for (int i = 0; i <= seg; i++)
            {
                var t = (i < seg ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1]).normalized;
                var ax = Vector3.Cross(t, Mathf.Abs(t.y) < 0.95f ? Vector3.up : Vector3.right).normalized;
                var ay = Vector3.Cross(t, ax);
                for (int k = 0; k < sides; k++)
                {
                    // a twist along the rope so the facets read as a braid
                    float ang = (k + i * 0.5f) / sides * Mathf.PI * 2f;
                    var d = ax * Mathf.Cos(ang) + ay * Mathf.Sin(ang);
                    v.Add(pts[i] + d * r); nr.Add(d);
                }
            }
            for (int i = 0; i < seg; i++)
                for (int k = 0; k < sides; k++)
                {
                    int k1 = (k + 1) % sides;
                    int a0 = i * sides + k, a1 = i * sides + k1, b0 = (i + 1) * sides + k, b1 = (i + 1) * sides + k1;
                    tri.Add(a0); tri.Add(b0); tri.Add(b1); tri.Add(a0); tri.Add(b1); tri.Add(a1);
                }
            pullRopeMesh.Clear();
            pullRopeMesh.SetVertices(v); pullRopeMesh.SetNormals(nr); pullRopeMesh.SetTriangles(tri, 0);
            pullRopeMesh.RecalculateBounds();
            var col = pullBlocked ? Color.Lerp(RopeTan, RopeRed, tension) : (ready ? Color.Lerp(RopeTan, ToolInfo.Color(ToolType.Raise), 0.55f) : RopeTan);
            pullRope.GetComponent<MeshRenderer>().sharedMaterial = LowPoly.Mat(col);
        }

        /// <summary>Let go early (or the block can't go higher): it drops back with a wobble and the rope goes slack.</summary>
        public void CancelPull() { if (pullOn) StartCoroutine(CancelPullRoutine()); }

        IEnumerator CancelPullRoutine()
        {
            var p = pullP;
            float from = pullTop - pullBaseTop;
            var hand0 = pullHand;
            var restHand = CellPos(p) + Vector3.up * (pullBaseTop + 0.35f);
            pullOn = false;   // no more input
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.45f);
                float t = k * 0.45f;
                pullTop = pullBaseTop + from * Mathf.Exp(-9f * t) * Mathf.Cos(t * 26f);
                pullHand = Vector3.Lerp(hand0, restHand, 1f - (1f - k) * (1f - k));
                PlacePull(0f, false);
                float shrink = Mathf.Clamp01((k - 0.5f) / 0.5f);
                if (pullHandle) pullHandle.transform.localScale = Vector3.one * 1.5f * (1f - shrink);
                if (pullHook) pullHook.transform.localScale = Vector3.one * pullHookScale * (1f - shrink);
                if (pullFrame) pullFrame.transform.localScale = Vector3.one * (1f - shrink);
                if (pullRope) pullRope.transform.localScale = Vector3.one;
                yield return null;
            }
            pullTop = pullBaseTop;
            PlacePull(0f, false);
            if (pullCol) { detached.Remove(p); RebuildTerrain(); }
            if (pullRider) { pullRider.transform.localPosition = CellPos(p); StartCoroutine(LandSquash(pullRider.transform)); }
            EndPullNow();
        }

        /// <summary>Let go past the mark (board already raised): the rope snaps tight and the block springs up a level.</summary>
        public IEnumerator FinishPull()
        {
            var p = pullP;
            float cur = pullTop;
            pullOn = false;
            // the rope whips up and away
            StartCoroutine(RopeAway(p));
            if (pullCol) { Destroy(pullCol); pullCol = null; }
            if (pullColMesh) { Destroy(pullColMesh); pullColMesh = null; }
            if (pullFrame) { Destroy(pullFrame); pullFrame = null; }
            pullRider = null;
            if (views[p.x, p.y]) Destroy(views[p.x, p.y]);
            shown[p] = board[p];
            views[p.x, p.y] = CreateCell(p);
            var col = ToolInfo.Color(ToolType.Raise);
            EmitFx(CellPos(p) + Vector3.up * (TopY(board[p]) + 0.1f), Vector3.zero, Color.Lerp(col, Color.white, 0.5f), 10, 0.14f, 1.1f, 0.4f, 1.2f, 0.3f);
            Haptics.Medium();
            yield return AnimateColumn(p, cur, board[p].height, 0.34f, true, views[p.x, p.y]);
            SpawnRing(CellPos(p) + Vector3.up * (TopY(board[p]) + 0.03f), new Color(col.r, col.g, col.b, 0.8f), 1.9f, 0.35f);
            LandDust(p);
        }

        IEnumerator RopeAway(Vector2Int p)
        {
            var hand0 = pullHand;
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.24f);
                var v = views[p.x, p.y];
                float top = v ? v.transform.localPosition.y + TopY(board[p]) : TopY(board[p]);
                pullTop = top;
                var surf = CellPos(p) + Vector3.up * top;
                // the handle flicks up, then the rope reels into the bolt
                pullHand = k < 0.35f ? hand0 + Vector3.up * (k / 0.35f) * 0.35f : Vector3.Lerp(hand0 + Vector3.up * 0.35f, surf + Vector3.up * 0.13f, (k - 0.35f) / 0.65f);
                pullRider = null;
                PlacePull(1f, true);
                float sh = Mathf.Clamp01((k - 0.4f) / 0.6f);
                if (pullHook) pullHook.transform.localScale = Vector3.one * pullHookScale * (1f - sh);
                if (pullHandle) pullHandle.transform.localScale = Vector3.one * 1.5f * (1f - sh);
                yield return null;
            }
            EndPullNow();
        }

        /// <summary>Tap / ✓ / card: the same rope, pulled for the player (the board is already raised).</summary>
        public IEnumerator AnimateRaisePull(Vector2Int p)
        {
            ShowArmed(null, null);
            BeginPull(p, false);
            var cam = Camera.main;
            var toward = cam ? transform.InverseTransformDirection(-cam.transform.forward) : Vector3.back;
            toward.y = 0f; toward = toward.normalized * 0.25f;
            var top = CellPos(p) + Vector3.up * pullBaseTop;
            // the handle drops in from above, slack
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.18f);
                UpdatePull(0f, top + toward + Vector3.up * Mathf.Lerp(2.6f, 1.2f, 1f - (1f - k) * (1f - k)), false);
                yield return null;
            }
            // and is hauled up: the rope goes tight, the block stretches
            for (float k = 0f; k < 1f;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.32f);
                float e = k * k;
                UpdatePull(0.6f * e, top + toward + Vector3.up * Mathf.Lerp(1.2f, 2.1f, e), k > 0.85f);
                yield return null;
            }
            yield return FinishPull();
        }

        /// <summary>Removes every piece of the pull (level change, undo, after the animations).</summary>
        public void EndPullNow()
        {
            if (pullCol) { detached.Remove(pullP); Destroy(pullCol); }
            if (pullColMesh) Destroy(pullColMesh);
            if (pullRope) Destroy(pullRope);
            if (pullRopeMesh) Destroy(pullRopeMesh);
            if (pullHook) Destroy(pullHook);
            if (pullHandle) Destroy(pullHandle);
            if (pullFrame) Destroy(pullFrame);
            pullCol = pullRope = pullHook = pullHandle = pullFrame = null;
            pullColMesh = pullRopeMesh = null;
            pullRider = null;
            pullOn = false;
        }
    }
}
