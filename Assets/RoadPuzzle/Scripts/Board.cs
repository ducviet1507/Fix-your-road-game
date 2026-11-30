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
                else if (t[i] == 'X') c.crossing = true;
                else if (t[i] >= '0' && t[i] <= '9') c.vehicle = t[i] - '0';   // after A / B: which vehicle (A1 = second car's start)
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

        public bool FindStartGoal(out Vector2Int start, out Vector2Int goal) => FindStartGoal(0, out start, out goal);

        /// <summary>Start and goal of vehicle v.</summary>
        public bool FindStartGoal(int v, out Vector2Int start, out Vector2Int goal)
        {
            start = goal = new Vector2Int(-1, -1);
            for (int x = 0; x < W; x++)
                for (int y = 0; y < H; y++)
                {
                    var c = cells[x, y];
                    if (c.vehicle != v) continue;
                    if (c.isStart) start = new Vector2Int(x, y);
                    if (c.isGoal) goal = new Vector2Int(x, y);
                }
            return start.x >= 0 && goal.x >= 0;
        }

        /// <summary>How many vehicles the level has (each with its own start and goal).</summary>
        public int VehicleCount
        {
            get
            {
                int n = 0;
                foreach (var c in cells) if (c.isStart) n = Mathf.Max(n, c.vehicle + 1);
                return n;
            }
        }

        // Path search state: a cell plus the direction we entered it in (needed on crossings, where traffic must go
        // straight on). Ordinary cells ignore the entry direction.
        int Key(Vector2Int p, int inDir) => ((p.y * W + p.x) * 5) + (this[p].crossing ? inDir + 1 : 0);

        IEnumerable<int> Exits(Vector2Int p, int inDir)
        {
            if (this[p].crossing && inDir >= 0) { yield return inDir; yield break; }
            for (int i = 0; i < 4; i++) yield return i;
        }

        List<Vector2Int> Search(int v, bool toGoal)
        {
            if (!FindStartGoal(v, out var s, out var g))
            {
                if (toGoal) return null;
                // no goal (route preview only needs the start)
                s = new Vector2Int(-1, -1);
                for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) if (cells[x, y].isStart && cells[x, y].vehicle == v) s = new Vector2Int(x, y);
                if (s.x < 0) return null;
            }
            var prev = new Dictionary<int, int>();
            var cellOf = new Dictionary<int, Vector2Int>();
            var dirOf = new Dictionary<int, int>();
            var depth = new Dictionary<int, int>();
            int sk = Key(s, -1);
            prev[sk] = -1; cellOf[sk] = s; dirOf[sk] = -1; depth[sk] = 0;
            var q = new Queue<int>();
            q.Enqueue(sk);
            int far = sk, found = -1;
            while (q.Count > 0)
            {
                int k = q.Dequeue();
                var c = cellOf[k];
                if (depth[k] > depth[far]) far = k;
                if (toGoal && c == g) { found = k; break; }
                foreach (int d in Exits(c, dirOf[k]))
                {
                    if (!Connects(c, (Dir)d)) continue;
                    var n = c + DirUtil.Delta[d];
                    int nk = Key(n, d);
                    if (prev.ContainsKey(nk)) continue;
                    prev[nk] = k; cellOf[nk] = n; dirOf[nk] = d; depth[nk] = depth[k] + 1;
                    q.Enqueue(nk);
                }
            }
            int end = toGoal ? found : far;
            if (end < 0) return null;
            var path = new List<Vector2Int>();
            for (int k = end; k >= 0; k = prev[k]) path.Add(cellOf[k]);
            path.Reverse();
            return path;
        }

        /// <summary>The longest stretch of connected road from vehicle v's start (what it could drive right now).</summary>
        public List<Vector2Int> ReachableRoute(int v) => Search(v, false);
        public List<Vector2Int> ReachableRoute() => ReachableRoute(0);

        /// <summary>Road path of vehicle v from its start to its goal, or null while the road is still broken.</summary>
        public List<Vector2Int> FindPath(int v) => Search(v, true);

        /// <summary>Every vehicle's path, or null unless all of them can reach their goal.</summary>
        public List<List<Vector2Int>> FindAllPaths()
        {
            int n = Mathf.Max(1, VehicleCount);
            var all = new List<List<Vector2Int>>();
            for (int v = 0; v < n; v++)
            {
                var p = FindPath(v);
                if (p == null) return null;
                all.Add(p);
            }
            return all;
        }

        /// <summary>The level is solved when every vehicle can reach its goal; returns the first vehicle's path.</summary>
        public List<Vector2Int> FindPath()
        {
            var all = FindAllPaths();
            return all != null ? all[0] : null;
        }
    }
}
