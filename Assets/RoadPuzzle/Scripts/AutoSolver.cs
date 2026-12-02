using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    public struct SolveMove
    {
        public ToolType tool;
        public Vector2Int a, b;   // b: second cell for Swap / Copy
        public Dir dir;           // (unused since Push became Move)
        public override string ToString() => tool + " " + a + (tool == ToolType.Swap || tool == ToolType.Copy || tool == ToolType.Push ? " -> " + b : "");
    }

    /// <summary>
    /// Finds a sequence of tool moves that fixes the board (every vehicle reaches its goal) with the tool cards left.
    /// Beam search: each step expands every kept board by every sensible move, scores the results by how many road
    /// breaks still stand between each vehicle and its goal, and keeps the best few. Pure C#, safe to run off the main thread.
    /// </summary>
    public static class AutoSolver
    {
        public static List<SolveMove> Solve(Board start, Dictionary<ToolType, int> toolsLeft, int beamWidth, System.Func<bool> cancelled)
        {
            var tools = new int[7];
            foreach (var kv in toolsLeft) tools[(int)kv.Key] = kv.Value;
            int total = 0; foreach (var t in tools) total += t;
            if (start.FindPath() != null) return new List<SolveMove>();
            var beam = new List<Node> { new Node { board = start, tools = tools, moves = new List<SolveMove>(), score = Score(start, out _) } };
            var seen = new HashSet<long> { Hash(start, tools) };
            for (int depth = 0; depth < total; depth++)
            {
                var next = new List<Node>();
                foreach (var n in beam)
                {
                    if (cancelled != null && cancelled()) return null;
                    foreach (var ch in Expand(n))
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

        static IEnumerable<Node> Expand(Node n)
        {
            var b = n.board;
            var tg = Targets(b);
            for (int ti = 0; ti < 7; ti++)
            {
                if (n.tools[ti] <= 0) continue;
                var tool = (ToolType)ti;
                for (int x = 0; x < b.W; x++)
                    for (int y = 0; y < b.H; y++)
                    {
                        var p = new Vector2Int(x, y);
                        if (!b.Editable(p)) continue;
                        var c = b[p];
                        switch (tool)
                        {
                            case ToolType.Rotate:
                                if (!tg[x, y] || !c.HasRoad || (!c.isRamp && c.roadMask == 15 && c.overpass == 0 && c.oneWay == 0 && c.link == 0)) break;
                                yield return Child(n, ti, new SolveMove { tool = tool, a = p }, bb => bb.Rotate(p));
                                break;
                            case ToolType.Raise:
                            case ToolType.Lower:
                                if (!(tg[x, y] || c.link != 0 || c.seesaw != 0) || !(c.HasRoad || c.link != 0 || c.seesaw != 0)) break;
                                yield return Child(n, ti, new SolveMove { tool = tool, a = p }, bb => tool == ToolType.Raise ? bb.Raise(p) : bb.Lower(p));
                                break;
                            case ToolType.Destroy:
                                if (c.IsWater || !tg[x, y]) break;
                                yield return Child(n, ti, new SolveMove { tool = tool, a = p }, bb => bb.Destroy(p));
                                break;
                            case ToolType.Push:
                                // Move: a land tile onto a water gap; worth it when the gap is in the corridor or the tile is in the way
                                if (c.IsWater) break;
                                for (int x2 = 0; x2 < b.W; x2++)
                                    for (int y2 = 0; y2 < b.H; y2++)
                                    {
                                        var q = new Vector2Int(x2, y2);
                                        if (!b.CanPick(ToolType.Push, q, true) || !(tg[x2, y2] || tg[x, y])) continue;
                                        var qq = q;
                                        yield return Child(n, ti, new SolveMove { tool = tool, a = p, b = qq }, bb => bb.MoveTile(p, qq));
                                    }
                                break;
                            case ToolType.Swap:
                            case ToolType.Copy:
                                // only moves that carry a road piece somewhere are worth trying
                                if (!c.HasRoad) break;
                                if (tool == ToolType.Copy && !b.CanPick(ToolType.Copy, p, false)) break;
                                for (int x2 = 0; x2 < b.W; x2++)
                                    for (int y2 = 0; y2 < b.H; y2++)
                                    {
                                        var q = new Vector2Int(x2, y2);
                                        if (q == p || !b.Editable(q)) continue;
                                        var cq = b[q];
                                        if (cq.height == c.height && cq.roadMask == c.roadMask && cq.isRamp == c.isRamp && cq.rampUp == c.rampUp && cq.crossing == c.crossing) continue;
                                        if (tool == ToolType.Swap && cq.HasRoad && (q.x * 100 + q.y) < (p.x * 100 + p.y)) continue;   // each road-road pair once
                                        // a copy must land in the corridor; a swap must touch it at one end
                                        if (tool == ToolType.Copy ? !tg[x2, y2] : !(tg[x2, y2] || tg[x, y])) continue;
                                        var qq = q;
                                        yield return Child(n, ti, new SolveMove { tool = tool, a = p, b = qq }, bb => tool == ToolType.Swap ? bb.Swap(p, qq) : bb.Copy(p, qq));
                                    }
                                break;
                        }
                    }
            }
        }

        static Node Child(Node n, int ti, SolveMove m, System.Func<Board, bool> op)
        {
            var bb = n.board.Clone();
            if (!op(bb)) return new Node { board = n.board, tools = n.tools, moves = n.moves, score = int.MaxValue };   // filtered by the hash
            var t = (int[])n.tools.Clone(); t[ti]--;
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
                        h = (h ^ (c.height * 1000 + c.roadMask * 10 + (c.isRamp ? 1 + (int)c.rampUp : 0) + (c.isStart ? 5000 : 0) + (c.isGoal ? 7000 : 0) + (c.crossing ? 90000 : 0) + c.vehicle * 300000 + c.gate * 7000000 + c.oneWay * 50000000 + c.overpass * 400000000 + (c.ice ? 1 : 0) * 1300000000L + (c.blocker ? 1 : 0) * 2700000000L + (c.star ? 1 : 0) * 5100000000L)) * 1099511628211;
                    }
                foreach (var t in tools) h = (h ^ t) * 1099511628211;
                return h;
            }
        }
    }
}
