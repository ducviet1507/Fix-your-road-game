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
            if (from.HasValue && tool == ToolType.Push)
            {
                for (int i = 0; i < 4; i++)
                    if (Board.Clone().Push(from.Value, (Dir)i, null)) aimTargets.Add(from.Value + DirUtil.Delta[i]);
                return;
            }
            for (int x = 0; x < Board.W; x++)
                for (int y = 0; y < Board.H; y++)
                {
                    var q = new Vector2Int(x, y);
                    if (from.HasValue) { if (q != from.Value && Board.CanPick(tool, q, true)) aimTargets.Add(q); }
                    else if (Board.CanPick(tool, q, false)) aimTargets.Add(q);
                }
        }

        /// <summary>Valid target nearest to a screen point (with a little stickiness so it doesn't flicker between two cells).</summary>
        Vector2Int? SnapAim(Vector2 pt)
        {
            if (activeTool == ToolType.Push && firstPick.HasValue && !cardDrag)
            {
                // push: the direction the finger moved (from the tile, or from where the drag began on it) picks the side;
                // a small wiggle on the tile picks nothing
                var a = firstPick.Value;
                var v = pt - (aimDrag && downCell == a ? downPos : ScreenOf(view.CellTop(a)));
                if (v.magnitude < CellPx(a) * 0.45f) return null;
                var q = a + DirUtil.Delta[(int)ScreenToGridDir(a, v)];
                return aimTargets.Contains(q) ? q : (Vector2Int?)null;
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
        bool Carrying => !cardDrag && firstPick.HasValue && activeTool.HasValue && (activeTool.Value == ToolType.Swap || activeTool.Value == ToolType.Copy) && aimDrag;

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
                view.CarryTo(q);
                view.SetFootprint(q, ok);
                if (q != aimCell && ok) SfxPlayer.Play(Sfx.UIButton, 1.45f);
                aimCell = q;
                RefreshUI();
                return;
            }
            else
                view.SetAim(q, tool == ToolType.Push ? (uiSkin ? uiSkin.iconArrow : null) : ToolSprite(tool), tool == ToolType.Push && q.HasValue ? PushYaw(q.Value) : float.NaN);
            aimCell = q;
            if (changed && q.HasValue) SfxPlayer.Play(Sfx.UIButton, 1.45f);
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
                if (!aimDrag && delta.magnitude > dragMin)
                {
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
                    bool pushAim = activeTool == ToolType.Push && firstPick.HasValue;
                    var q = SnapAim(pushAim ? pos : pos + Vector2.up * DragLift);
                    if (q.HasValue || !OneTap(activeTool.Value)) SetAimCell(q, activeTool.Value);
                }
                return;
            }
            if (Input.GetMouseButtonUp(0))
            {
                tracking = false;
                view.ShowHover(null, null, true);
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
            if (t == ToolType.Swap || t == ToolType.Copy) view.BeginCarry(firstPick.Value, t == ToolType.Copy);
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
            if (t == ToolType.Swap || t == ToolType.Copy)
            {
                if (q.HasValue && aimTargets.Contains(q.Value))
                {
                    if (t == ToolType.Swap) Apply(t, () => Board.Swap(a, q.Value), () => view.AnimateSwapCarry(a, q.Value));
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
            if (t == ToolType.Push)
            {
                var d = q - a;
                for (int i = 0; i < 4; i++) if (DirUtil.Delta[i] == d) { DoPush(a, (Dir)i); return; }
                return;
            }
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
