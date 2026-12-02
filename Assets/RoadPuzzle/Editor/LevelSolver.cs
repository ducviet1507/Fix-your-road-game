using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace RoadPuzzle.EditorTools
{
    /// <summary>Brute-force solver used to check that levels are solvable (and not trivially short).</summary>
    public static class LevelSolver
    {
        public static string Solve(int levelIndex, int maxDepth, int timeoutMs)
        {
            var def = LevelLibrary.Levels[levelIndex];
            var board = Board.Parse(def.rows);
            var tools = new int[7];
            foreach (var tc in def.tools) tools[(int)tc.tool] += tc.count;
            var sw = Stopwatch.StartNew();
            for (int depth = 1; depth <= maxDepth; depth++)
            {
                var seen = new HashSet<long>();
                var log = new List<string>();
                var r = Dfs(board, tools, depth, log, seen, sw, timeoutMs);
                if (r == 1) return $"L{levelIndex + 1} '{def.title}': solved in {depth} moves ({sw.ElapsedMilliseconds}ms): {string.Join(" | ", log)}";
                if (r == -1) return $"L{levelIndex + 1}: timeout at depth {depth}";
            }
            return $"L{levelIndex + 1} '{def.title}': NO solution within {maxDepth} moves ({sw.ElapsedMilliseconds}ms)";
        }

        /// <summary>Fewest moves that solve the board with these tool cards: 0 = none within maxDepth, -1 = timed out.</summary>
        public static int MinMoves(Board board, int[] tools, int maxDepth, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            for (int depth = 1; depth <= maxDepth; depth++)
            {
                var r = Dfs(board, (int[])tools.Clone(), depth, new List<string>(), new HashSet<long>(), sw, timeoutMs);
                if (r == 1) return depth;
                if (r == -1) return -1;
            }
            return 0;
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

        // 1 solved, 0 not found, -1 timeout
        static int Dfs(Board b, int[] tools, int depthLeft, List<string> log, HashSet<long> seen, Stopwatch sw, int timeoutMs)
        {
            if (b.FindPath() != null) return 1;
            if (depthLeft == 0) return 0;
            if (sw.ElapsedMilliseconds > timeoutMs) return -1;
            if (!seen.Add(Hash(b, tools) * 31 + depthLeft)) return 0;

            for (int ti = 0; ti < 7; ti++)
            {
                if (tools[ti] <= 0) continue;
                var tool = (ToolType)ti;
                tools[ti]--;
                for (int x = 0; x < b.W; x++)
                    for (int y = 0; y < b.H; y++)
                    {
                        var p = new Vector2Int(x, y);
                        if (tool == ToolType.Swap || tool == ToolType.Copy)
                        {
                            if (!b.CanPick(tool, p, false)) continue;
                            for (int x2 = 0; x2 < b.W; x2++)
                                for (int y2 = 0; y2 < b.H; y2++)
                                {
                                    var q = new Vector2Int(x2, y2);
                                    if (tool == ToolType.Swap && (q.x * 100 + q.y) <= (p.x * 100 + p.y)) continue;
                                    var c = b.Clone();
                                    bool ok = tool == ToolType.Swap ? c.Swap(p, q) : c.Copy(p, q);
                                    if (!ok) continue;
                                    log.Add($"{tool} {p}->{q}");
                                    int r = Dfs(c, tools, depthLeft - 1, log, seen, sw, timeoutMs);
                                    if (r != 0) { tools[ti]++; return r; }
                                    log.RemoveAt(log.Count - 1);
                                }
                        }
                        else if (tool == ToolType.Push)
                        {
                            for (int d = 0; d < b.W * b.H; d++)
                            {
                                var q = new Vector2Int(d % b.W, d / b.W);
                                var c = b.Clone();
                                if (!c.MoveTile(p, q)) continue;
                                log.Add($"Move {p}->{q}");
                                int r = Dfs(c, tools, depthLeft - 1, log, seen, sw, timeoutMs);
                                if (r != 0) { tools[ti]++; return r; }
                                log.RemoveAt(log.Count - 1);
                            }
                        }
                        else
                        {
                            var c = b.Clone();
                            bool ok = tool == ToolType.Rotate ? c.Rotate(p) : tool == ToolType.Destroy ? c.Destroy(p)
                                : tool == ToolType.Raise ? c.Raise(p) : c.Lower(p);
                            if (!ok) continue;
                            log.Add($"{tool} {p}");
                            int r = Dfs(c, tools, depthLeft - 1, log, seen, sw, timeoutMs);
                            if (r != 0) { tools[ti]++; return r; }
                            log.RemoveAt(log.Count - 1);
                        }
                    }
                tools[ti]++;
            }
            return 0;
        }
    }
}
