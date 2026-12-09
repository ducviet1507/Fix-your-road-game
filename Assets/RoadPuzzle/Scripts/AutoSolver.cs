using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>One card use: card index, anchors (b = second area / drop point), footprint turn + flip, extra turn
    /// (Copy / Hand: the carried tiles; Push: the direction).</summary>
    public struct SolveMove
    {
        public int card;
        public ToolType tool;
        public Vector2Int a, b;
        public int rot, turn;
        public bool flip;
        public override string ToString() => tool + " " + a + (ToolInfo.TwoStep(tool) ? " -> " + b : "") + (rot != 0 ? " r" + rot : "") + (flip ? " f" : "") + (turn != 0 ? " t" + turn : "");
    }

    /// <summary>
    /// Finds a sequence of card uses that fixes the board (every vehicle reaches its goal). Beam search: each step
    /// expands every kept board by every sensible card use, scores the results by how many road breaks still stand
    /// between each vehicle and its goal, and keeps the best few. Pure C#, safe to run off the main thread.
    /// </summary>
    public static class AutoSolver
    {
        [System.ThreadStatic] static bool wideSearch;

        /// <summary>
        /// Exact search for levels the beam misses (few card uses, but the right first move looks bad to the scorer, e.g.
        /// bombing a tile that a copy then fills): iterative deepening over every card use on every cell.
        /// </summary>
        public static List<SolveMove> SolveExact(Board start, List<Card> cards, System.Func<bool> cancelled, int maxNodes = 300000)
        {
            var uses = new int[cards.Count];
            int total = 0;
            for (int i = 0; i < cards.Count; i++) { uses[i] = cards[i].uses; total += uses[i]; }
            if (start.FindPath() != null) return new List<SolveMove>();
            wideSearch = true;
            try
            {
                int nodes = 0;
                var root = new Node { board = start, tools = uses, moves = new List<SolveMove>() };
                for (int depth = 1; depth <= total; depth++)
                {
                    var seen = new HashSet<long>();
                    var found = Dfs(root, cards, depth, seen, ref nodes, maxNodes, cancelled);
                    if (found != null) return found;
                    if (nodes >= maxNodes || (cancelled != null && cancelled())) return null;
                }
                return null;
            }
            finally { wideSearch = false; }
        }

        static List<SolveMove> Dfs(Node n, List<Card> cards, int depth, HashSet<long> seen, ref int nodes, int maxNodes, System.Func<bool> cancelled)
        {
            if (depth == 0) return null;
            foreach (var ch in Expand(n, cards))
            {
                if (++nodes >= maxNodes || ((nodes & 255) == 0 && cancelled != null && cancelled())) return null;
                if (ch.board.FindPath() != null) return ch.moves;
                if (!seen.Add(Hash(ch.board, ch.tools) ^ ((long)depth << 58))) continue;
                var r = Dfs(ch, cards, depth - 1, seen, ref nodes, maxNodes, cancelled);
                if (r != null) return r;
                if (nodes >= maxNodes) return null;
            }
            return null;
        }

        /// <param name="wide">Try every cell, not only those near a broken route (slower; for levels the narrow search misses).</param>
        public static List<SolveMove> Solve(Board start, List<Card> cards, int beamWidth, System.Func<bool> cancelled, bool wide)
        {
            wideSearch = wide;
            try { return Solve(start, cards, beamWidth, cancelled); }
            finally { wideSearch = false; }
        }

        public static List<SolveMove> Solve(Board start, List<Card> cards, int beamWidth, System.Func<bool> cancelled)
        {
            var uses = new int[cards.Count];
            int total = 0;
            for (int i = 0; i < cards.Count; i++) { uses[i] = cards[i].uses; total += uses[i]; }
            if (start.FindPath() != null) return new List<SolveMove>();
            var beam = new List<Node> { new Node { board = start, tools = uses, moves = new List<SolveMove>(), score = Score(start, out _) } };
            var seen = new HashSet<long> { Hash(start, uses) };
            for (int depth = 0; depth < total; depth++)
            {
                var next = new List<Node>();
                foreach (var n in beam)
                {
                    if (cancelled != null && cancelled()) return null;
                    foreach (var ch in Expand(n, cards))
                    {
                        long h = Hash(ch.board, ch.tools);
                        if (!seen.Add(h)) continue;
                        ch.score = Score(ch.board, out int breaks);
                        if (breaks == 0 && ch.board.FindPath() != null) return ch.moves;
                        next.Add(ch);
                    }
                }
                if (next.Count == 0) break;
                next.Sort((x, y) => x.score != y.score ? x.score.CompareTo(y.score) : y.ToolsLeft.CompareTo(x.ToolsLeft));
                if (next.Count > beamWidth) next.RemoveRange(beamWidth, next.Count - beamWidth);
                beam = next;
            }
            return null;
        }

        class Node
        {
            public Board board; public int[] tools; public List<SolveMove> moves; public int score;
            public int ToolsLeft { get { int s = 0; foreach (var t in tools) s += t; return s; } }
        }

        /// <summary>
        /// Cells worth touching: those lying on (or next to) a cheapest or near-cheapest broken route of some vehicle,
        /// found with 0-1 BFS from its start and from its goal. Moves elsewhere can't help.
        /// </summary>
        static bool[,] Targets(Board b)
        {
            var t = new bool[b.W, b.H];
            int nv = Mathf.Max(1, b.VehicleCount);
            for (int v = 0; v < nv; v++)
            {
                if (!b.FindStartGoal(v, out var s, out var g)) continue;
                var ds = Dist(b, s, v); var dg = Dist(b, g, v, true);
                int best = ds[g.x, g.y];
                if (best == int.MaxValue) continue;
                for (int x = 0; x < b.W; x++)
                    for (int y = 0; y < b.H; y++)
                        if (ds[x, y] != int.MaxValue && dg[x, y] != int.MaxValue && ds[x, y] + dg[x, y] <= best + 1) t[x, y] = true;
            }
            // and their neighbours (a piece next to the corridor may be the one to rotate / swap in)
            var t2 = (bool[,])t.Clone();
            for (int x = 0; x < b.W; x++)
                for (int y = 0; y < b.H; y++)
                    if (t[x, y])
                        for (int d = 0; d < 4; d++)
                        {
                            var n = new Vector2Int(x, y) + DirUtil.Delta[d];
                            if (b.InBounds(n)) t2[n.x, n.y] = true;
                        }
            if (wideSearch)
            {
                // exact search: two cells around the broken routes (a bomb / copy one step further out can matter)
                var t3 = (bool[,])t2.Clone();
                for (int x = 0; x < b.W; x++)
                    for (int y = 0; y < b.H; y++)
                        if (t2[x, y])
                            for (int d = 0; d < 4; d++)
                            {
                                var n = new Vector2Int(x, y) + DirUtil.Delta[d];
                                if (b.InBounds(n)) t3[n.x, n.y] = true;
                            }
                return t3;
            }
            return t2;
        }

        /// <summary>0-1 BFS: fewest road breaks from s for vehicle v (reverse = towards s, for the distance to a goal).</summary>
        static int[,] Dist(Board b, Vector2Int s, int v = 0, bool reverse = false)
        {
            var dist = new int[b.W, b.H];
            for (int x = 0; x < b.W; x++) for (int y = 0; y < b.H; y++) dist[x, y] = int.MaxValue;
            var dq = new LinkedList<Vector2Int>();
            dist[s.x, s.y] = 0; dq.AddFirst(s);
            while (dq.Count > 0)
            {
                var c = dq.First.Value; dq.RemoveFirst();
                int dc = dist[c.x, c.y];
                if (b[c].tunnel != 0)
                {
                    var tp = b.TunnelPartner(c);
                    if (b.InBounds(tp) && dc < dist[tp.x, tp.y]) { dist[tp.x, tp.y] = dc; dq.AddFirst(tp); }
                }
                for (int d = 0; d < 4; d++)
                {
                    var nb = c + DirUtil.Delta[d];
                    if (!b.InBounds(nb)) continue;
                    // the real driving rules (one-way arrows, gates, animals) count: a forbidden step is a break to fix
                    bool ok = reverse ? b.CanDrive(v, nb, -1, (int)DirUtil.Opp((Dir)d)) : b.CanDrive(v, c, -1, d);
                    int w = ok ? 0 : 1;
                    if (dc + w >= dist[nb.x, nb.y]) continue;
                    dist[nb.x, nb.y] = dc + w;
                    if (w == 0) dq.AddFirst(nb); else dq.AddLast(nb);
                }
            }
            return dist;
        }

        /// <summary>Distinct footprint orientations of a card (a square needs one, a line two...).</summary>
        static List<(int rot, bool flip)> Orientations(Card c, bool withFlip)
        {
            var l = new List<(int, bool)>();
            var keys = new HashSet<string>();
            for (int f = 0; f < (withFlip ? 2 : 1); f++)
                for (int r = 0; r < 4; r++)
                {
                    var sh = Shapes.Turn(c.shape, r, f == 1);
                    string k = "";
                    var pts = new List<string>();
                    for (int i = 0; i < sh.Length; i++)
                    {
                        string cell = c.piece != null ? Shapes.Turn(c.piece[i], r, f == 1).roadMask + "/" + (c.piece[i].isRamp ? (int)Shapes.Turn(c.piece[i], r, f == 1).rampUp : -1) : "";
                        pts.Add(sh[i].x + "," + sh[i].y + ":" + cell);
                    }
                    pts.Sort(); k = string.Join(";", pts);
                    if (keys.Add(k)) l.Add((r, f == 1));
                }
            return l;
        }

        static bool Touches(Board b, bool[,] tg, List<Vector2Int> cells)
        {
            foreach (var p in cells) if (b.InBounds(p) && tg[p.x, p.y]) return true;
            return false;
        }

        static IEnumerable<Node> Expand(Node n, List<Card> cards)
        {
            var b = n.board;
            var tg = Targets(b);
            for (int ci = 0; ci < cards.Count; ci++)
            {
                if (n.tools[ci] <= 0) continue;
                var card = cards[ci];
                var tool = card.tool;
                bool carry = tool == ToolType.Copy || tool == ToolType.Push;
                // cards are used as printed (no turning / flipping); only the push direction is chosen (below)
                var orients = new List<(int rot, bool flip)> { (0, false) };
                foreach (var (rot, flip) in orients)
                    for (int x = 0; x < b.W; x++)
                        for (int y = 0; y < b.H; y++)
                        {
                            var a = new Vector2Int(x, y);
                            var cl = b.Place(a, card.shape, rot, flip);
                            if (tool == ToolType.Slide)
                            {
                                for (int d = 0; d < 4; d++)
                                {
                                    var m = new SolveMove { card = ci, tool = tool, a = a, rot = d, turn = d };
                                    var ch = Child(n, ci, m, bb => bb.UseCard(card, m.a, m.b, m.rot, m.flip, m.turn));
                                    if (ch != null) yield return ch;
                                }
                                continue;
                            }
                            if (!ToolInfo.TwoStep(tool))
                            {
                                if (!Touches(b, tg, cl)) continue;
                                var m = new SolveMove { card = ci, tool = tool, a = a, rot = rot, flip = flip };
                                var ch = Child(n, ci, m, bb => bb.UseCard(card, m.a, m.b, m.rot, m.flip, m.turn));
                                if (ch != null) yield return ch;
                                continue;
                            }
                            // two-step: the picked area must hold something worth carrying (a road), the target must touch the corridor
                            bool road = false;
                            foreach (var p in cl) if (b.InBounds(p) && b[p].HasRoad) road = true;
                            if (!road && tool != ToolType.Swap) continue;
                            if (tool == ToolType.Swap && !road && !Touches(b, tg, cl)) continue;
                            for (int x2 = 0; x2 < b.W; x2++)
                                for (int y2 = 0; y2 < b.H; y2++)
                                {
                                    var q = new Vector2Int(x2, y2);
                                    if (q == a) continue;
                                    for (int t = 0; t < 1; t++)
                                    {
                                        var cq = new List<Vector2Int>();
                                        foreach (var o in card.shape) cq.Add(q + Shapes.Turn(Shapes.Turn(o, rot, flip), t, false));
                                        if (!Touches(b, tg, cq) && !(tool == ToolType.Swap && Touches(b, tg, cl))) continue;
                                        var m = new SolveMove { card = ci, tool = tool, a = a, b = q, rot = rot, flip = flip, turn = t };
                                        var ch = Child(n, ci, m, bb => bb.UseCard(card, m.a, m.b, m.rot, m.flip, m.turn));
                                        if (ch != null) yield return ch;
                                    }
                                }
                        }
            }
        }

        static Node Child(Node n, int ci, SolveMove m, System.Func<Board, bool> op)
        {
            var bb = n.board.Clone();
            if (!op(bb)) return null;
            var t = (int[])n.tools.Clone(); t[ci]--;
            var mv = new List<SolveMove>(n.moves) { m };
            return new Node { board = bb, tools = t, moves = mv };
        }

        /// <summary>
        /// Lower is better: per vehicle, the fewest road breaks between start and goal (0-1 BFS) dominates; inside a
        /// plateau, more road already joined up from the start and from the goal wins.
        /// </summary>
        static int Score(Board b, out int breaks)
        {
            int total = 0; breaks = 0;
            int nv = Mathf.Max(1, b.VehicleCount);
            for (int v = 0; v < nv; v++)
            {
                if (!b.FindStartGoal(v, out var s, out var g)) continue;
                var ds = Dist(b, s, v);
                int gd = ds[g.x, g.y];
                if (gd == int.MaxValue) { total += 5000; breaks += 50; continue; }
                breaks += gd;
                total += gd * 100;
                var dg = Dist(b, g, v, true);
                int fromStart = 0, fromGoal = 0;
                for (int x = 0; x < b.W; x++)
                    for (int y = 0; y < b.H; y++)
                    {
                        if (ds[x, y] == 0) fromStart++;
                        if (dg[x, y] == 0) fromGoal++;
                    }
                total -= Mathf.Min(fromStart, 30) + Mathf.Min(fromGoal, 30);
            }
            return total;
        }

        static long Hash(Board b, int[] tools)
        {
            unchecked
            {
                long h = 1469598103934665603;
                for (int x = 0; x < b.W; x++)
                    for (int y = 0; y < b.H; y++)
                    {
                        var c = b[x, y];
                        h = (h ^ (c.height * 1000 + c.roadMask * 10 + (c.isRamp ? 1 + (int)c.rampUp : 0) + (c.isStart ? 5000 : 0) + (c.isGoal ? 7000 : 0) + (c.crossing ? 90000 : 0) + c.vehicle * 300000 + c.gate * 7000000 + c.oneWay * 50000000 + c.overpass * 400000000 + (c.ice ? 1 : 0) * 1300000000L + (c.blocker ? 1 : 0) * 2700000000L + (c.star ? 1 : 0) * 5100000000L + (c.rock ? 1 : 0) * 9300000000L)) * 1099511628211;
                    }
                foreach (var t in tools) h = (h ^ t) * 1099511628211;
                return h;
            }
        }
    }
}
