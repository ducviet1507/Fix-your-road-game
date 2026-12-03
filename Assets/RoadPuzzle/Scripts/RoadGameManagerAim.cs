using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Touch controls for the tools (mobile first):
    /// - drag a tile with Push / Swap / Copy: it lifts, a reticle follows the finger and snaps to the nearest valid
    ///   target, letting go uses the tool (tap-to-lift, tap-a-target still works);
    /// - one-tap tools (Rotate, Destroy, Raise, Lower): drag the tool card from the bar onto a tile and let go,
    ///   or tap a tile to aim, drag to move the aim, tap it again (or ✓) to use;
    /// - dragging off the island, two fingers or the ⟲ ⟳ buttons turn the map.
    /// The aim point sits a little above the finger so the finger never covers the target.
    /// </summary>
    public partial class RoadGameManager
    {
        bool aimDrag, cardDrag;
        ToolType cardTool;
        Vector2Int? aimCell;
        readonly List<Vector2Int> aimTargets = new List<Vector2Int>();

        /// <summary>How far above the finger the aim point / dragged card sits (screen pixels).</summary>
        public static float CardLift => Screen.height * 0.06f;
        static float DragLift => Screen.height * 0.035f;

        static bool OneTap(ToolType t) => t == ToolType.Rotate || t == ToolType.Destroy || t == ToolType.Raise || t == ToolType.Lower;

        /// <summary>Screen size of one cell around p (aim snapping radius).</summary>
        float CellPx(Vector2Int p)
        {
            var a = view.CellTop(p);
            return Mathf.Max((ScreenOf(a + Vector3.right) - ScreenOf(a)).magnitude, (ScreenOf(a + Vector3.forward) - ScreenOf(a)).magnitude);
        }

        /// <summary>Cells the current step may aim at: tiles to pick, or targets for the picked tile.</summary>
        void CollectTargets(ToolType tool, Vector2Int? from)
        {
            aimTargets.Clear();
            for (int x = 0; x < Board.W; x++)
                for (int y = 0; y < Board.H; y++)
                {
                    var q = new Vector2Int(x, y);
                    if (from.HasValue) { if (q != from.Value && Board.CanPick(tool, q, true)) aimTargets.Add(q); }
                    else if (Board.CanPick(tool, q, false)) aimTargets.Add(q);
                }
        }

        /// <summary>Valid target nearest to a screen point (with a little stickiness so it doesn't flicker between two cells).</summary>
        /// <summary>Where a screen point hits the island's ground plane, in board-local coordinates.</summary>
        Vector3? GroundPoint(Vector2 screen)
        {
            if (!cam || !view) return null;
            var t = view.transform;
            var plane = new Plane(t.up, t.TransformPoint(Vector3.up * BoardView.HeightUnit));
            var ray = cam.ScreenPointToRay(screen);
            if (!plane.Raycast(ray, out float d)) return null;
            return t.InverseTransformPoint(ray.GetPoint(d));
        }

        Vector3 carryGrab;          // ground point where the drag began (the tile moves 1:1 with the finger from there)
        bool carryGrabbed;

        /// <summary>
        /// Carried tile follows the finger exactly (no jumps from cell to cell); past the island's edge it only gives a
        /// little (rubber band). Returns the cell under the tile – null over its own cell or when pulled past the edge.
        /// </summary>
        Vector2Int? CarryFollow(Vector2 screen)
        {
            var g = GroundPoint(screen);
            if (!g.HasValue || !firstPick.HasValue) return aimCell;
            if (!carryGrabbed) { carryGrab = g.Value; carryGrabbed = true; }
            var from = firstPick.Value;
            float cx = from.x + g.Value.x - carryGrab.x, cz = from.y + g.Value.z - carryGrab.z;
            bool outside = false;
            System.Func<float, float, float, float> Band = (v, lo, hi) =>
            {
                if (v < lo) { outside |= v < lo - 0.55f; return lo - (lo - v) * 0.3f; }
                if (v > hi) { outside |= v > hi + 0.55f; return hi + (v - hi) * 0.3f; }
                return v;
            };
            cx = Band(cx, 0f, Board.W - 1); cz = Band(cz, 0f, Board.H - 1);
            view.CarryFollow(new Vector3(cx - from.x, 0f, cz - from.y));
            if (outside) return null;
            var cell = new Vector2Int(Mathf.RoundToInt(cx), Mathf.RoundToInt(cz));
            // a little stickiness on cell borders so the footprint doesn't flicker
            if (aimCell.HasValue && aimCell.Value != cell && Mathf.Abs(cx - aimCell.Value.x) < 0.56f && Mathf.Abs(cz - aimCell.Value.y) < 0.56f) cell = aimCell.Value;
            if (!Board.InBounds(cell) || cell == from) return null;
            return cell;
        }

        /// <summary>The board cell straight under a screen point (on the island's ground plane), or null off the island.</summary>
        Vector2Int? GroundCell(Vector2 screen)
        {
            if (!cam || !view) return null;
            var t = view.transform;
            var plane = new Plane(t.up, t.TransformPoint(Vector3.up * BoardView.HeightUnit));
            var ray = cam.ScreenPointToRay(screen);
            if (!plane.Raycast(ray, out float d)) return null;
            var local = t.InverseTransformPoint(ray.GetPoint(d));
            var c = new Vector2Int(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.z));
            return Board.InBounds(c) ? c : (Vector2Int?)null;
        }

        Vector2Int? SnapAim(Vector2 pt)
        {
            // carrying a tile: exactly the cell under the aim point; off the island = nothing (the tile flies home)
            if (Carrying)
            {
                var g = GroundCell(pt);
                return g.HasValue && g.Value != firstPick.Value ? g : null;
            }
            Vector2Int? best = null; float bd = float.MaxValue;
            bool carry = Carrying;
            foreach (var q in carry ? AllCellsBut(firstPick.Value) : aimTargets)
            {
                float d = (ScreenOf(view.CellTop(q)) - pt).magnitude;
                if (d < bd) { bd = d; best = q; }
            }
            if (!best.HasValue) return null;
            float lim = CellPx(best.Value) * 0.85f;
            if (bd > lim) return null;
            // still over the picked tile itself: no target yet (letting go there just keeps it up)
            if (firstPick.HasValue && !cardDrag && Board.InBounds(firstPick.Value) && (ScreenOf(view.CellTop(firstPick.Value)) - pt).magnitude < bd) return null;
            if (aimCell.HasValue && aimCell.Value != best.Value && (carry || aimTargets.Contains(aimCell.Value)) && Board.InBounds(aimCell.Value))
            {
                float cur = (ScreenOf(view.CellTop(aimCell.Value)) - pt).magnitude;
                if (cur < lim && cur < bd * 1.2f) return aimCell;
            }
            return best;
        }

        /// <summary>Swap / Copy dragged on the map: the tile itself (copy: a copy) is carried under the finger.</summary>
        bool Carrying => !cardDrag && firstPick.HasValue && activeTool.HasValue && CarryTool(activeTool.Value) && aimDrag;

        static bool CarryTool(ToolType t) => t == ToolType.Swap || t == ToolType.Copy || t == ToolType.Push;

        IEnumerable<Vector2Int> AllCellsBut(Vector2Int a)
        {
            for (int x = 0; x < Board.W; x++)
                for (int y = 0; y < Board.H; y++)
                    if (x != a.x || y != a.y) yield return new Vector2Int(x, y);
        }

        float PushYaw(Vector2Int q)
        {
            if (!firstPick.HasValue) return float.NaN;
            var d = q - firstPick.Value;
            for (int i = 0; i < 4; i++) if (DirUtil.Delta[i] == d) return i * 90f;
            return float.NaN;
        }

        /// <summary>Moves the aim (with a tick when it lands on a new cell).</summary>
        void SetAimCell(Vector2Int? q, ToolType tool)
        {
            bool changed = q != aimCell;
            if (OneTap(tool))
            {
                // one-tap: the armed plate itself is the aim; on the map it stays where it was if the finger wanders off
                if (q.HasValue) { armed = q; view.ShowArmed(q, ToolSprite(tool), tool == ToolType.Destroy); }
                else if (cardDrag) { armed = null; view.ShowArmed(null, null); }
            }
            else if (cardDrag)
                view.SetAim(q, ToolSprite(tool), float.NaN);
            else if (Carrying)
            {
                // the tile goes where the finger is; green where it can land, red where it can't
                bool ok = q.HasValue && aimTargets.Contains(q.Value);
                view.SetFootprint(q, ok);
                if (q != aimCell && ok) SfxPlayer.Play(Sfx.UIButton, 1.05f);
                aimCell = q;
                RefreshUI();
                return;
            }
            else
                view.SetAim(q, ToolSprite(tool), float.NaN);
            aimCell = q;
            if (changed && q.HasValue) SfxPlayer.Play(Sfx.UIButton, 1.05f);
            if (changed) RefreshUI();
        }

        // ------------------------------------------------------------ map input
        void HandlePointer()
        {
            if (Input.GetMouseButtonDown(0))
            {
                if (PointerOverUI()) return;
                tracking = true; aimDrag = false;
                downPos = Input.mousePosition;
                downCell = RaycastCell(downPos);
                PreviewCell(downCell);
            }
            if (!tracking) return;

            Vector2 pos = Input.mousePosition;
            Vector2 delta = pos - downPos;
            float dragMin = Mathf.Max(16f, Screen.height * 0.01f);
            float swipeMin = Mathf.Max(40f, Screen.height * 0.05f);

            if (Input.GetMouseButton(0))
            {
                if (pullDrag) { UpdatePullDrag(pos); return; }
                if (!aimDrag && delta.magnitude > dragMin)
                {
                    if (TryBeginPull(delta)) { pullDrag = true; UpdatePullDrag(pos); return; }
                    if (activeTool.HasValue && CanSteer())
                    {
                        aimDrag = true;
                        view.ShowHover(null, null, true);
                        BeginSteer();
                    }
                    else if (delta.magnitude > swipeMin)
                    {
                        // a drag off the tiles turns the map
                        tracking = false;
                        spinning = true;
                        lastSpinX = pos.x;
                        view.ShowHover(null, null, true);
                        return;
                    }
                }
                if (aimDrag && activeTool.HasValue)
                {
                    var q = Carrying ? CarryFollow(pos) : SnapAim(pos + Vector2.up * DragLift);
                    if (q.HasValue || !OneTap(activeTool.Value)) SetAimCell(q, activeTool.Value);
                }
                return;
            }
            if (Input.GetMouseButtonUp(0))
            {
                tracking = false;
                view.ShowHover(null, null, true);
                if (pullDrag) { EndPullDrag(); return; }
                if (aimDrag) { aimDrag = false; EndSteer(); return; }
                if (delta.magnitude < swipeMin) OnTapCell(downCell);
            }
        }

        /// <summary>Does a drag on the map steer the tool (rather than turn the map)?</summary>
        bool CanSteer()
        {
            var t = activeTool.Value;
            if (OneTap(t) ? armed.HasValue : firstPick.HasValue) return true;
            return downCell.HasValue && Board.InBounds(downCell.Value) && Board.CanPick(t, downCell.Value, false);
        }

        void BeginSteer()
        {
            var t = activeTool.Value;
            if (OneTap(t))
            {
                CollectTargets(t, null);
                if (!armed.HasValue && downCell.HasValue) { SfxPlayer.Play(Sfx.TileSelect); SetAimCell(downCell, t); }
                aimCell = armed;
                return;
            }
            // dragging a tile picks it up (it lifts high); swap / copy then carry it under the finger
            if (!firstPick.HasValue) PickFirst(t, downCell.Value);
            aimCell = null;
            if (CarryTool(t)) { view.BeginCarry(firstPick.Value, t == ToolType.Copy); carryGrabbed = false; }
        }

        void EndSteer()
        {
            var t = activeTool.Value;
            if (OneTap(t)) { aimCell = null; RefreshUI(); return; }   // stays armed: tap it again or press ✓
            if (!firstPick.HasValue) return;
            var a = firstPick.Value;
            var q = aimCell;
            view.SetAim(null, null, float.NaN);
            aimCell = null;
            if (CarryTool(t))
            {
                if (q.HasValue && aimTargets.Contains(q.Value))
                {
                    if (t == ToolType.Swap) Apply(t, () => Board.Swap(a, q.Value), () => view.AnimateSwapCarry(a, q.Value));
                    else if (t == ToolType.Push) Apply(t, () => Board.MoveTile(a, q.Value), () => view.AnimateMoveCarry(a, q.Value));
                    else Apply(t, () => Board.Copy(a, q.Value), () => view.AnimateCopyLift(a, q.Value));
                    return;
                }
                // dropped where it can't go: say why, and it floats back to its own cell (still picked)
                if (q.HasValue) Reject(t, q.Value);
                view.EndCarry();
                RefreshUI();
                return;
            }
            if (q.HasValue) ApplyTarget(t, a, q.Value);
            else RefreshUI();   // let go off-target: the tile stays up, ready for another try
        }

        void ApplyTarget(ToolType t, Vector2Int a, Vector2Int q)
        {
            if (t == ToolType.Push) { Apply(t, () => Board.MoveTile(a, q), () => view.AnimateMoveCarry(a, q)); return; }
            if (t == ToolType.Swap) Apply(t, () => Board.Swap(a, q), () => view.AnimateSwapLift(a, q));
            else Apply(t, () => Board.Copy(a, q), () => view.AnimateCopyLift(a, q));
        }

        /// <summary>✓ in the step hint: uses the armed one-tap tool.</summary>
        public void ConfirmArmed()
        {
            if (busy || !armed.HasValue || !activeTool.HasValue || !OneTap(activeTool.Value)) return;
            ApplyOneTap(activeTool.Value, armed.Value);
        }

        // ------------------------------------------------------------ dragging a tool card from the bar
        public bool BeginCardDrag(ToolType tool, Vector2 screen)
        {
            if (busy || loading || won || timeUp || Board == null || ui.AnyOverlayOpen) return false;
            if (!toolsLeft.TryGetValue(tool, out var left) || left <= 0) return false;
            if (activeTool != tool) { activeTool = tool; SfxPlayer.Play(Sfx.ToolSelect); }
            ClearPicks();
            cardDrag = true; cardTool = tool;
            CollectTargets(tool, null);
            RefreshUI();
            return true;
        }

        /// <summary>Returns true while the card is over a tile it can be used on.</summary>
        public bool CardDragMove(Vector2 screen)
        {
            if (!cardDrag) return false;
            var q = ui.IsOverToolbar(screen) ? null : SnapAim(screen + Vector2.up * CardLift);
            SetAimCell(q, cardTool);
            return q.HasValue;
        }

        /// <summary>Let go: one-tap tools are used right away, Push / Swap / Copy pick the tile up.</summary>
        public bool EndCardDrag(Vector2 screen)
        {
            if (!cardDrag) return false;
            CardDragMove(screen);
            cardDrag = false;
            var q = aimCell;
            aimCell = null;
            view.SetAim(null, null, float.NaN);
            if (!q.HasValue) { ClearPicks(); RefreshUI(); return false; }
            if (OneTap(cardTool)) { armed = q; ApplyOneTap(cardTool, q.Value); }
            else PickFirst(cardTool, q.Value);
            return true;
        }
    }
}
