using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Pure puzzle state + rules. No visuals.</summary>
    public partial class Board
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
        //   "_" alone = an empty cell (no tile at all: a hole in the island); flag 'O' = a rock (bomb it away)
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

        public static Cell ParseCell(string t, int seed)
        {
            if (t == "_" || t == ".") return new Cell { height = -1, decorSeed = seed };   // empty: no tile
            var c = new Cell { height = t[0] - '0', decorSeed = seed };
            char r = t.Length > 1 ? t[1] : '-';
            int ramp = "NESW".IndexOf(r);
            if (ramp >= 0) { c.isRamp = true; c.rampUp = (Dir)ramp; }
            else if (r != '-') c.roadMask = System.Convert.ToInt32(r.ToString(), 16);
            // flags; a digit belongs to the flag before it (A1 = second vehicle's start, G1 = its gate, K2 = link group 2...)
            char last = ' ';
            for (int i = 2; i < t.Length; i++)
            {
                char f = t[i];
                if (f >= '0' && f <= '9')
                {
                    int n = f - '0';
                    switch (last)
                    {
                        case 'A': case 'B': c.vehicle = n; break;
                        case 'G': c.gate = n + 1; break;
                        case 'K': c.link = n; break;
                        case 'Q': c.seesaw = n; break;
                        case 'P': c.overpass = n; break;
                        case 'T': c.tunnel = n; break;
                        case 'H': c.house = n + 1; break;
                    }
                    continue;
                }
                if (last == '>' && "NESW".IndexOf(f) >= 0) { c.oneWay = 1 + "NESW".IndexOf(f); last = ' '; continue; }
                last = f;
                if (f == 'A') { c.isStart = true; c.locked = true; }
                else if (f == 'B') { c.isGoal = true; c.locked = true; }
                else if (f == 'L') c.locked = true;
                else if (f == 'X') c.crossing = true;
                else if (f == 'G') c.gate = 1;          // G alone = first vehicle's gate
                else if (f == 'K') c.link = 1;
                else if (f == 'Q') c.seesaw = 1;
                else if (f == 'P') { c.overpass = 1; c.roadMask = 15; }
                else if (f == 'T') c.tunnel = 1;
                else if (f == 'I') c.ice = true;
                else if (f == 'Z') c.blocker = true;
                else if (f == 'S') c.star = true;
                else if (f == 'H') { c.house = 1; c.locked = true; }   // H / H1 / H2: house, town block, barn
                else if (f == 'O') c.rock = true;                     // a rock: blocks building, the bomb clears it
            }
            if (c.overpass != 0) c.roadMask = 15;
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
                // Move: pick up any land tile, put it down on a water gap
                case ToolType.Push: return Editable(p) && (isSecondPick ? c.IsWater : !c.IsWater);
                case ToolType.Rotate: return Editable(p) && c.HasRoad;
                case ToolType.Destroy: return Editable(p) && !c.IsWater && !c.blocker;
                case ToolType.Raise: return Editable(p) && c.height < MaxHeight;
                case ToolType.Lower: return Editable(p) && c.height > 1;
            }
            return false;
        }

        public bool Rotate(Vector2Int p)
        {
            if (!CanPick(ToolType.Rotate, p, false)) return false;
            foreach (var q in Group(p, true, false)) RotateOne(q);
            return true;
        }

        void RotateOne(Vector2Int p)
        {
            var c = this[p];
            if (c.locked || !c.HasRoad) return;
            if (c.isRamp) c.rampUp = DirUtil.CW(c.rampUp);
            else c.roadMask = DirUtil.RotateMaskCW(c.roadMask);
            if (c.overpass != 0) c.overpass = c.overpass == 1 ? 2 : 1;
            if (c.oneWay != 0) c.oneWay = 1 + (int)DirUtil.CW((Dir)(c.oneWay - 1));
            this[p] = c;
        }

        /// <summary>The tile plus its linked partners (same link id) and/or seesaw partners.</summary>
        public List<Vector2Int> Group(Vector2Int p, bool links, bool seesaws)
        {
            var list = new List<Vector2Int> { p };
            var c = this[p];
            for (int x = 0; x < W; x++)
                for (int y = 0; y < H; y++)
                {
                    var q = new Vector2Int(x, y);
                    if (q == p) continue;
                    var o = cells[x, y];
                    if ((links && c.link != 0 && o.link == c.link) || (seesaws && c.seesaw != 0 && o.seesaw == c.seesaw)) list.Add(q);
                }
            return list;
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

        public bool Raise(Vector2Int p) => CanPick(ToolType.Raise, p, false) && Shift(p, +1);
        public bool Lower(Vector2Int p) => CanPick(ToolType.Lower, p, false) && Shift(p, -1);

        /// <summary>Moves a tile's height by dir; linked partners follow, seesaw partners go the other way. All or nothing.</summary>
        bool Shift(Vector2Int p, int dir)
        {
            var moves = new List<(Vector2Int q, int d)>();
            foreach (var q in Group(p, true, false)) moves.Add((q, dir));
            var c = this[p];
            if (c.seesaw != 0)
                foreach (var q in Group(p, false, true)) if (q != p && !moves.Exists(m => m.q == q)) moves.Add((q, -dir));
            foreach (var m in moves)
            {
                var o = this[m.q];
                int h = o.height + m.d;
                if (o.locked && m.q != p) return false;
                if (o.IsWater || h < 1 || h > MaxHeight) return false;
            }
            foreach (var m in moves) { var o = this[m.q]; o.height += m.d; this[m.q] = o; }
            return true;
        }

        /// <summary>Move (the Push card): the tile at a goes onto the water gap b; where it stood becomes water.</summary>
        public bool MoveTile(Vector2Int a, Vector2Int b)
        {
            if (a == b || !CanPick(ToolType.Push, a, false) || !CanPick(ToolType.Push, b, true)) return false;
            var c = this[a];
            this[b] = c;
            this[a] = new Cell { height = 0, decorSeed = c.decorSeed * 31 + 7 };
            return true;
        }

        /// <summary>(Old Push rule, kept for reference / tools.) Pushes the tile at p (and the line of tiles in front of it) one step in direction d.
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
            // ice: a lone ice tile slides on across open water until something stops it
            var at = p + step;
            if (chain.Count == 1 && InBounds(at) && this[at].ice)
            {
                for (int guard = 0; guard < 32; guard++)
                {
                    var next = at + step;
                    if (!InBounds(next) || !this[next].IsWater) break;
                    moves?.Add(new Move { from = at, to = next, fellOff = false });
                    this[next] = this[at];
                    this[at] = new Cell { height = 0, decorSeed = this[next].decorSeed * 17 + 3 };
                    at = next;
                }
            }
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

        // Path search state: a cell plus the direction we entered it in (needed on crossings / overpasses, where traffic
        // must go straight on, and on one-way tiles). Ordinary cells ignore the entry direction.
        int Key(Vector2Int p, int inDir) => ((p.y * W + p.x) * 6) + (this[p].StraightOnly || this[p].oneWay != 0 ? inDir + 1 : 0);

        /// <summary>May vehicle v drive from c (entered moving inDir) one step in direction d?</summary>
        public bool CanDrive(int v, Vector2Int c, int inDir, int d)
        {
            var cc = this[c];
            if (cc.StraightOnly && inDir >= 0 && d != inDir) return false;
            if (inDir >= 0 && d == (int)DirUtil.Opp((Dir)inDir)) return false;              // no U-turns
            if (cc.oneWay != 0 && d != cc.oneWay - 1) return false;                       // leave only along the arrow
            if (!Connects(c, (Dir)d)) return false;
            var n = this[c + DirUtil.Delta[d]];
            if (n.blocker) return false;                                                   // an animal is in the way
            if (n.gate != 0 && n.gate != v + 1) return false;                              // someone else's gate
            if (n.oneWay != 0 && (int)DirUtil.Opp((Dir)d) == n.oneWay - 1) return false;    // can't enter through the exit
            return true;
        }

        /// <summary>The other mouth of a tunnel pair.</summary>
        public Vector2Int TunnelPartner(Vector2Int p)
        {
            int id = this[p].tunnel;
            if (id == 0) return new Vector2Int(-1, -1);
            for (int x = 0; x < W; x++)
                for (int y = 0; y < H; y++)
                    if (cells[x, y].tunnel == id && (x != p.x || y != p.y) && cells[x, y].HasRoad) return new Vector2Int(x, y);
            return new Vector2Int(-1, -1);
        }

        List<Vector2Int> Search(int v, bool toGoal) => SearchFrom(v, FindStartOf(v), toGoal && FindStartGoal(v, out _, out var g) ? g : new Vector2Int(-1, -1), toGoal);

        Vector2Int FindStartOf(int v)
        {
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) if (cells[x, y].isStart && cells[x, y].vehicle == v) return new Vector2Int(x, y);
            return new Vector2Int(-1, -1);
        }

        /// <summary>Breadth-first route of vehicle v from s; to g when toGoal, else the farthest it can get.</summary>
        public List<Vector2Int> SearchFrom(int v, Vector2Int s, Vector2Int g, bool toGoal)
        {
            if (!InBounds(s) || (toGoal && !InBounds(g))) return null;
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
                for (int d = 0; d < 4; d++)
                {
                    if (!CanDrive(v, c, dirOf[k], d)) continue;
                    var n = c + DirUtil.Delta[d];
                    int nk = Key(n, d);
                    if (prev.ContainsKey(nk)) continue;
                    prev[nk] = k; cellOf[nk] = n; dirOf[nk] = d; depth[nk] = depth[k] + 1;
                    q.Enqueue(nk);
                }
                // tunnel: driving into a mouth (not the one we just came out of) comes out at its partner
                if (this[c].tunnel != 0 && dirOf[k] >= 0)
                {
                    var t = TunnelPartner(c);
                    if (InBounds(t))
                    {
                        int tk = Key(t, -1) + 5;   // distinct from arriving there by road
                        if (!prev.ContainsKey(tk))
                        {
                            prev[tk] = k; cellOf[tk] = t; dirOf[tk] = -1; depth[tk] = depth[k] + 1;
                            q.Enqueue(tk);
                        }
                    }
                }
            }
            int end = toGoal ? found : far;
            if (end < 0) return null;
            var path = new List<Vector2Int>();
            for (int k = end; k >= 0; k = prev[k]) path.Add(cellOf[k]);
            path.Reverse();
            return path;
        }

        /// <summary>Vehicle v's route through 'via' (for collecting a star), or null.</summary>
        public List<Vector2Int> FindPathVia(int v, Vector2Int via)
        {
            if (!FindStartGoal(v, out var s, out var g)) return null;
            var a = SearchFrom(v, s, via, true);
            if (a == null) return null;
            var bpath = SearchFrom(v, via, g, true);
            if (bpath == null) return null;
            a.AddRange(bpath.GetRange(1, bpath.Count - 1));
            return a;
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
