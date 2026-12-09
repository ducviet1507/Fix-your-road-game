using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// The original game's card tools on the board. Every card works on a footprint (its pattern of cells) placed with
    /// its pivot on an anchor cell, turned (rot = quarter turns clockwise) and optionally flipped east-west.
    /// All operations are all-or-nothing: they return false and leave the board untouched when they can't be done.
    /// </summary>
    public partial class Board
    {
        /// <summary>What a card did, for the animation.</summary>
        public class CardResult
        {
            public List<Vector2Int> cells = new List<Vector2Int>();      // tiles the card worked on (sources)
            public List<Vector2Int> targets = new List<Vector2Int>();    // where they went (Copy / Hand / Swap / Rotate)
            public List<Move> moves = new List<Move>();                   // Push (slide): every tile's step
        }

        public List<Vector2Int> Place(Vector2Int anchor, Vector2Int[] shape, int rot, bool flip)
        {
            var l = new List<Vector2Int>(shape.Length);
            foreach (var o in shape) l.Add(anchor + Shapes.Turn(o, rot, flip));
            return l;
        }

        /// <summary>Can a piece (Insert / Copy / Hand) be put down here? Empty cells and plain ground (no road, not a lake,
        /// nothing locked: no house, start or goal). Plain ground loses its trees.</summary>
        public bool Buildable(Vector2Int p)
        {
            if (!InBounds(p)) return false;
            var c = this[p];
            return !c.locked && !c.IsLake && !c.HasRoad && c.house == 0 && !c.rock;
        }

        int seedCounter = 1;
        int NewSeed(Vector2Int p) => (((p.x * 7919 + p.y * 104729 + 17) * 31 + (seedCounter++) * 977) & ~Cell.BareBit) | Cell.BareBit;   // card tiles come bare

        // ------------------------------------------------------------ Insert
        public bool Insert(Card card, Vector2Int anchor, int rot, bool flip, CardResult res = null)
        {
            if (card.piece == null) return false;
            var cells = Place(anchor, card.shape, rot, flip);
            foreach (var p in cells) if (!Buildable(p)) return false;
            for (int i = 0; i < cells.Count; i++)
            {
                var c = Shapes.Turn(card.piece[i], rot, flip);
                c.decorSeed = NewSeed(cells[i]);
                c.locked = false;
                this[cells[i]] = c;
            }
            res?.cells.AddRange(cells);
            return true;
        }

        // ------------------------------------------------------------ Bomb
        /// <summary>Every tile under the pattern that can go (not locked, not already empty) becomes an empty hole.</summary>
        public bool Bomb(Vector2Int[] shape, Vector2Int anchor, int rot, bool flip, CardResult res = null)
        {
            var hit = new List<Vector2Int>();
            foreach (var p in Place(anchor, shape, rot, flip))
                if (InBounds(p) && !this[p].locked && !this[p].IsEmpty && !this[p].blocker) hit.Add(p);
            if (hit.Count == 0) return false;
            foreach (var p in hit) this[p] = new Cell { height = -1, decorSeed = this[p].decorSeed };
            res?.cells.AddRange(hit);
            return true;
        }

        // ------------------------------------------------------------ Copy / Hand
        /// <summary>Can these tiles be picked up (Hand) / copied (Copy)?</summary>
        public bool CanPickArea(ToolType tool, List<Vector2Int> cells)
        {
            bool any = false;
            foreach (var p in cells)
            {
                if (!InBounds(p)) return false;
                var c = this[p];
                if (c.isStart || c.isGoal) return false;
                if (tool == ToolType.Push && (c.locked || c.IsLake)) return false;
                if (!c.IsEmpty) any = true;
            }
            return any;
        }

        /// <summary>
        /// Copy (keep = true) or Hand (keep = false): the tiles at src go to dst, turned 'turn' extra quarter turns
        /// around the pivot. Empty cells in the picked area stay behind.
        /// </summary>
        public bool CarryArea(ToolType tool, Vector2Int[] shape, Vector2Int src, int rot, bool flip, Vector2Int dst, int turn, CardResult res = null)
        {
            var from = Place(src, shape, rot, flip);
            if (!CanPickArea(tool, from)) return false;
            var tiles = new List<Cell>();
            foreach (var p in from) tiles.Add(this[p]);
            var work = Clone();
            if (tool == ToolType.Push) foreach (var p in from) work[p] = new Cell { height = -1, decorSeed = this[p].decorSeed * 31 + 7 };
            var to = new List<Vector2Int>();
            for (int i = 0; i < from.Count; i++)
            {
                if (tiles[i].IsEmpty) { to.Add(new Vector2Int(-999, -999)); continue; }
                var q = dst + Shapes.Turn(from[i] - src, turn, false);
                if (!work.Buildable(q)) return false;
                to.Add(q);
            }
            for (int i = 0; i < from.Count; i++)
            {
                if (tiles[i].IsEmpty) continue;
                var c = Shapes.Turn(tiles[i], turn, false);
                c.locked = false; c.isStart = c.isGoal = false;
                if (tool == ToolType.Copy) c.decorSeed = NewSeed(to[i]);
                work[to[i]] = c;
            }
            System.Array.Copy(work.cells, cells, cells.Length);
            if (res != null)
                for (int i = 0; i < from.Count; i++)
                    if (!tiles[i].IsEmpty) { res.cells.Add(from[i]); res.targets.Add(to[i]); }
            return true;
        }

        // ------------------------------------------------------------ Rotate
        /// <summary>The tiles under the pattern turn a quarter turn clockwise around the pattern's middle (each tile turns too).</summary>
        public bool RotateArea(Vector2Int[] shape, Vector2Int anchor, int rot, bool flip, CardResult res = null)
        {
            var cl = Place(anchor, shape, rot, flip);
            foreach (var p in cl) if (!InBounds(p) || this[p].locked) return false;
            // centre in half cells (integer maths)
            Vector2Int sum = Vector2Int.zero;
            int minX = int.MaxValue, maxX = int.MinValue, minY = int.MaxValue, maxY = int.MinValue;
            foreach (var p in cl) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minY = Mathf.Min(minY, p.y); maxY = Mathf.Max(maxY, p.y); }
            var c2 = new Vector2Int(minX + maxX, minY + maxY);
            var set = new HashSet<Vector2Int>(cl);
            var map = new List<(Vector2Int from, Vector2Int to)>();
            foreach (var p in cl)
            {
                var d = p * 2 - c2;
                var r = new Vector2Int(d.y, -d.x);       // clockwise
                var q = new Vector2Int((r.x + c2.x) / 2, (r.y + c2.y) / 2);
                if ((r.x + c2.x) % 2 != 0 || (r.y + c2.y) % 2 != 0 || !set.Contains(q)) { map = null; break; }
                map.Add((p, q));
            }
            if (map == null)
            {
                // a pattern that doesn't map onto itself (a line): every tile turns on its own spot
                map = new List<(Vector2Int from, Vector2Int to)>();
                foreach (var p in cl) map.Add((p, p));
            }
            bool anyRoad = false;
            foreach (var p in cl) if (this[p].HasRoad || cl.Count > 1 && !this[p].IsEmpty) anyRoad = true;
            if (!anyRoad) return false;
            var old = new Dictionary<Vector2Int, Cell>();
            foreach (var p in cl) old[p] = this[p];
            foreach (var m in map) this[m.to] = Shapes.Turn(old[m.from], 1, false);
            if (res != null) foreach (var m in map) { res.cells.Add(m.from); res.targets.Add(m.to); }
            return true;
        }

        // ------------------------------------------------------------ Swap
        public bool SwapArea(Vector2Int[] shape, Vector2Int a, Vector2Int b, int rot, bool flip, CardResult res = null)
        {
            var A = Place(a, shape, rot, flip);
            var B = Place(b, shape, rot, flip);
            var sa = new HashSet<Vector2Int>(A);
            foreach (var p in B) if (sa.Contains(p)) return false;
            foreach (var p in A) if (!InBounds(p) || this[p].locked) return false;
            foreach (var p in B) if (!InBounds(p) || this[p].locked) return false;
            bool any = false;
            for (int i = 0; i < A.Count; i++) if (!this[A[i]].IsEmpty || !this[B[i]].IsEmpty) any = true;
            if (!any) return false;
            for (int i = 0; i < A.Count; i++) { var t = this[A[i]]; this[A[i]] = this[B[i]]; this[B[i]] = t; }
            if (res != null) { res.cells.AddRange(A); res.targets.AddRange(B); }
            return true;
        }

        // ------------------------------------------------------------ Push (slide)
        /// <summary>
        /// For every footprint cell: the line of tiles from it in direction 'dir' slides one step, up to the first empty
        /// cell (which gets filled). At the map edge the last tile falls off. The start cell becomes empty. A locked tile
        /// (house, start, goal) in a line blocks the push.
        /// </summary>
        public bool SlideArea(Vector2Int[] shape, Vector2Int anchor, int rot, bool flip, Dir dir, CardResult res = null)
        {
            var starts = Place(anchor, shape, rot, flip);
            var step = DirUtil.Delta[(int)dir];
            // the farthest line first, so lines of a wide footprint don't push into each other's start cells
            starts.Sort((p, q) => (q.x * step.x + q.y * step.y).CompareTo(p.x * step.x + p.y * step.y));
            var work = Clone();
            var moves = new List<Move>();
            bool any = false;
            foreach (var s in starts)
            {
                if (!work.InBounds(s)) return false;
                if (work[s].IsEmpty) continue;
                if (work[s].locked) return false;
                var chain = new List<Vector2Int>();
                var cur = s;
                while (true)
                {
                    chain.Add(cur);
                    var next = cur + step;
                    if (!work.InBounds(next) || work[next].IsEmpty) break;
                    if (work[next].locked) return false;
                    cur = next;
                }
                for (int i = chain.Count - 1; i >= 0; i--)
                {
                    var from = chain[i]; var to = from + step;
                    bool off = !work.InBounds(to);
                    moves.Add(new Move { from = from, to = to, fellOff = off });
                    if (!off) work[to] = work[from];
                }
                work[s] = new Cell { height = -1, decorSeed = work[s].decorSeed * 31 + 7 };
                any = true;
            }
            if (!any) return false;
            System.Array.Copy(work.cells, cells, cells.Length);
            if (res != null) { res.moves.AddRange(moves); foreach (var s in starts) res.cells.Add(s); }
            return true;
        }

        // ------------------------------------------------------------ Raise / Lower
        public bool ShiftArea(Vector2Int[] shape, Vector2Int anchor, int rot, bool flip, int delta, CardResult res = null)
        {
            var hit = new List<Vector2Int>();
            foreach (var p in Place(anchor, shape, rot, flip))
            {
                if (!InBounds(p) || this[p].IsWater) continue;
                var c = this[p];
                int h = c.height + delta;
                if (c.locked || h < 1 || h > MaxHeight) return false;
                hit.Add(p);
            }
            if (hit.Count == 0) return false;
            foreach (var p in hit) { var c = this[p]; c.height += delta; this[p] = c; }
            res?.cells.AddRange(hit);
            return true;
        }

        // ------------------------------------------------------------ one entry point
        /// <summary>A card use: anchor a (and b for the second step of two-step tools), footprint turn / flip, and for
        /// Copy / Hand the extra turn of the carried tiles; for Push (slide) the direction is 'turn' (0 N, 1 E, 2 S, 3 W).</summary>
        public bool UseCard(Card card, Vector2Int a, Vector2Int b, int rot, bool flip, int turn, CardResult res = null)
        {
            switch (card.tool)
            {
                case ToolType.Insert: return Insert(card, a, rot, flip, res);
                case ToolType.Destroy: return Bomb(card.shape, a, rot, flip, res);
                case ToolType.Copy:
                case ToolType.Push: return CarryArea(card.tool, card.shape, a, rot, flip, b, turn, res);
                case ToolType.Rotate: return RotateArea(card.shape, a, rot, flip, res);
                case ToolType.Swap: return SwapArea(card.shape, a, b, rot, flip, res);
                case ToolType.Slide: return SlideArea(card.shape, a, rot, flip, (Dir)(((turn % 4) + 4) % 4), res);
                case ToolType.Raise: return ShiftArea(card.shape, a, rot, flip, +1, res);
                case ToolType.Lower: return ShiftArea(card.shape, a, rot, flip, -1, res);
            }
            return false;
        }

        /// <summary>Quick check for the preview (works on a copy).</summary>
        public bool CanUseCard(Card card, Vector2Int a, Vector2Int b, int rot, bool flip, int turn) => Clone().UseCard(card, a, b, rot, flip, turn);
    }
}
