using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Pure puzzle state + rules. No visuals.</summary>
    public class Board
    {
        public const int MaxHeight = 3;
        public readonly int W, H;
        readonly Cell[,] cells;

        public struct Move { public Vector2Int from, to; public bool fellOff; }

        public Board(int w, int h) { W = w; H = h; cells = new Cell[w, h]; }

        public Cell this[Vector2Int p] { get => cells[p.x, p.y]; set => cells[p.x, p.y] = value; }
        public Cell this[int x, int y] { get => cells[x, y]; set => cells[x, y] = value; }

        public bool InBounds(Vector2Int p) => p.x >= 0 && p.y >= 0 && p.x < W && p.y < H;
        public bool Editable(Vector2Int p) => InBounds(p) && !cells[p.x, p.y].locked;

        public Board Clone()
        {
            var b = new Board(W, H);
            System.Array.Copy(cells, b.cells, cells.Length);
            return b;
        }

        public int MaxGroundHeight()
        {
            int m = 1;
            foreach (var c in cells) m = Mathf.Max(m, c.height + (c.isRamp ? 1 : 0));
            return m;
        }

        // ------------------------------------------------------------ parsing
        // Rows are listed north (top of the map) to south. Cells are separated by spaces.
        // Token = <height 0-3><road>[flags]
        //   road: '-' none | lowercase hex mask 1-f (N=1 E=2 S=4 W=8) | ramp 'N','E','S','W' = uphill direction
        //   flags: 'A' start (locked), 'B' goal (locked), 'L' locked
        // Examples: "1-" grass, "0-" water, "1a" straight E-W, "2E" ramp rising to the east, "12A" start facing east.
        public static Board Parse(string[] rows)
        {
            int h = rows.Length;
            int w = Split(rows[0]).Length;
            var b = new Board(w, h);
            for (int r = 0; r < h; r++)
            {
                var toks = Split(rows[r]);
                if (toks.Length != w) throw new System.Exception($"Level row {r} has {toks.Length} cells, expected {w}");
                int y = h - 1 - r;
                for (int x = 0; x < w; x++) b.cells[x, y] = ParseCell(toks[x], x * 7919 + y * 104729 + 17);
            }
            return b;
        }

        static string[] Split(string row) => row.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);

        static Cell ParseCell(string t, int seed)
        {
            var c = new Cell { height = t[0] - '0', decorSeed = seed };
            char r = t.Length > 1 ? t[1] : '-';
            int ramp = "NESW".IndexOf(r);
            if (ramp >= 0) { c.isRamp = true; c.rampUp = (Dir)ramp; }
            else if (r != '-') c.roadMask = System.Convert.ToInt32(r.ToString(), 16);
            for (int i = 2; i < t.Length; i++)
            {
                if (t[i] == 'A') { c.isStart = true; c.locked = true; }
                else if (t[i] == 'B') { c.isGoal = true; c.locked = true; }
                else if (t[i] == 'L') c.locked = true;
            }
            return c;
        }

        // ------------------------------------------------------------ tools
        public bool CanPick(ToolType tool, Vector2Int p, bool isSecondPick)
        {
            if (!InBounds(p)) return false;
            var c = this[p];
            switch (tool)
            {
                case ToolType.Copy: return isSecondPick ? Editable(p) : !(c.isStart || c.isGoal);
                case ToolType.Swap: return Editable(p);
                case ToolType.Push: return Editable(p) && !c.IsWater;
                case ToolType.Rotate: return Editable(p) && c.HasRoad;
                case ToolType.Destroy: return Editable(p) && !c.IsWater;
                case ToolType.Raise: return Editable(p) && c.height < MaxHeight;
                case ToolType.Lower: return Editable(p) && c.height > 1;
            }
            return false;
        }

        public bool Rotate(Vector2Int p)
        {
            if (!CanPick(ToolType.Rotate, p, false)) return false;
            var c = this[p];
            if (c.isRamp) c.rampUp = DirUtil.CW(c.rampUp);
            else c.roadMask = DirUtil.RotateMaskCW(c.roadMask);
            this[p] = c;
            return true;
        }

        public bool Swap(Vector2Int a, Vector2Int b)
        {
            if (a == b || !Editable(a) || !Editable(b)) return false;
            var t = this[a]; this[a] = this[b]; this[b] = t;
            return true;
        }

        public bool Copy(Vector2Int src, Vector2Int dst)
        {
            if (src == dst || !CanPick(ToolType.Copy, src, false) || !Editable(dst)) return false;
            var s = this[src];
            s.locked = false;
            this[dst] = s;
            return true;
        }

        public bool Destroy(Vector2Int p)
        {
            if (!CanPick(ToolType.Destroy, p, false)) return false;
            this[p] = new Cell { height = 0, decorSeed = this[p].decorSeed };
            return true;
        }

        public bool Raise(Vector2Int p)
        {
            if (!CanPick(ToolType.Raise, p, false)) return false;
            var c = this[p]; c.height++; this[p] = c;
            return true;
        }

        public bool Lower(Vector2Int p)
        {
            if (!CanPick(ToolType.Lower, p, false)) return false;
            var c = this[p]; c.height--; this[p] = c;
            return true;
        }

        /// <summary>Pushes the tile at p (and the line of tiles in front of it) one step in direction d.
        /// The line stops at the first water cell, which gets filled. If it reaches the map edge the last tile falls off.
        /// A locked tile in the line blocks the push. The pushed-from cell becomes water.</summary>
        public bool Push(Vector2Int p, Dir d, List<Move> moves)
        {
            if (!CanPick(ToolType.Push, p, false)) return false;
            var step = DirUtil.Delta[(int)d];
            var chain = new List<Vector2Int>();
            var cur = p;
            while (true)
            {
                chain.Add(cur);
                var next = cur + step;
                if (!InBounds(next)) break;
                var nc = this[next];
                if (nc.IsWater) break;
                if (nc.locked) return false;
                cur = next;
            }
            int seed = this[p].decorSeed;
            for (int i = chain.Count - 1; i >= 0; i--)
            {
                var from = chain[i];
                var to = from + step;
                bool off = !InBounds(to);
                moves?.Add(new Move { from = from, to = to, fellOff = off });
                if (!off) this[to] = this[from];
            }
            this[p] = new Cell { height = 0, decorSeed = seed * 31 + 7 };
            return true;
        }

        // ------------------------------------------------------------ win check
        public bool Connects(Vector2Int a, Dir d)
        {
            var b = a + DirUtil.Delta[(int)d];
            if (!InBounds(a) || !InBounds(b)) return false;
            var ca = this[a]; var cb = this[b];
            if (!ca.HasRoad || !cb.HasRoad) return false;
            if ((ca.Mask & DirUtil.Bit(d)) == 0 || (cb.Mask & DirUtil.Bit(DirUtil.Opp(d))) == 0) return false;
            return ca.EdgeHeight(d) == cb.EdgeHeight(DirUtil.Opp(d));
        }

        public bool FindStartGoal(out Vector2Int start, out Vector2Int goal)
        {
            start = goal = new Vector2Int(-1, -1);
            for (int x = 0; x < W; x++)
                for (int y = 0; y < H; y++)
                {
                    if (cells[x, y].isStart) start = new Vector2Int(x, y);
                    if (cells[x, y].isGoal) goal = new Vector2Int(x, y);
                }
            return start.x >= 0 && goal.x >= 0;
        }

        /// <summary>Road path from start to goal, or null when the road is still broken.</summary>
        public List<Vector2Int> FindPath()
        {
            if (!FindStartGoal(out var s, out var g)) return null;
            var prev = new Dictionary<Vector2Int, Vector2Int> { [s] = s };
            var q = new Queue<Vector2Int>();
            q.Enqueue(s);
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                if (c == g)
                {
                    var path = new List<Vector2Int>();
                    for (var p = g; p != s; p = prev[p]) path.Add(p);
                    path.Add(s);
                    path.Reverse();
                    return path;
                }
                for (int i = 0; i < 4; i++)
                {
                    if (!Connects(c, (Dir)i)) continue;
                    var n = c + DirUtil.Delta[i];
                    if (prev.ContainsKey(n)) continue;
                    prev[n] = c;
                    q.Enqueue(n);
                }
            }
            return null;
        }
    }
}
