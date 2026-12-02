using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace RoadPuzzle.EditorTools
{
    /// <summary>
    /// Builds the whole level list in the style of the original game:
    ///  - square-ish islands (5x5 up to 7x8), one long winding road from one edge of the island to another,
    ///    S-bends kept a cell apart so the road always reads as one road,
    ///  - a river the road fords, small lakes, bays bitten out of the corners, plateaus reached by a ramp,
    ///  - a few breaks in that road, made by applying the inverse of a tool ("reverse breaking"), so the level is
    ///    solvable with exactly the tool cards it gives — every level is re-parsed and the forward fix replayed.
    /// Worlds of five levels cycle through the themes; the first levels introduce one tool each.
    /// Output: Scripts/GeneratedLevels.cs (LevelLibrary.Generated).
    /// </summary>
    public static class LevelGenerator
    {
        enum Brk { Rotate, Swap, Copy, Push, DestroyPush, Lower, Raise }

        struct Op
        {
            public ToolType tool;
            public Vector2Int a, b;
            public Dir dir;
        }

        /// <summary>Everything that shapes one level.</summary>
        class Plan
        {
            public int w, h, breaks;
            public Brk[] kinds;
            public bool river, plateau, lakes, bays;
            public Difficulty difficulty;
            public ToolType[] newTools;
            public string theme, title;
        }

        public const int LevelCount = 55;
        const int Seed = 20261129;

        static readonly string[] Themes = { "Meadow", "Winter", "Desert", "Autumn" };
        static readonly string[][] Names =
        {
            new[] { "Turn It", "Two Turns", "Push It", "Swap Meet", "Copy Cat", "Clover Lane", "Sunny Fields", "Daisy Bend", "Hilltop Drive", "Butterfly Pass",
                    "Green Valley", "Picnic Road", "Windmill Way", "Pond Crossing", "Meadow Maze" },
            new[] { "First Snow", "Icicle Road", "Polar Pass", "Snowball Bend", "Frosty Lane", "Glacier Gate", "Northern Lights", "Sled Hill", "Aurora Drive", "Frozen Fjord",
                    "White Out", "Snowdrift", "Frozen Lake", "Snow Ramp", "Blizzard" },
            new[] { "Dune Road", "Cactus Corner", "Sandstorm Alley", "Camel Crossing", "Dune Drift", "Sunbaked Strip", "Oasis Loop", "Scorpion Pass", "Mesa Ridge", "Heatwave Highway",
                    "Canyon Run", "Mirage", "Oasis Run", "Dry Creek", "Red Rock" },
            new[] { "Falling Leaves", "Maple Mile", "Pumpkin Patch", "Harvest Road", "Acorn Alley", "Golden Grove", "Crisp Lane", "Cider Hill", "Leaf Pile Pass", "Twilight Trail",
                    "Last Leaf", "Grand Tour", "Hazel Hollow", "Amber Bend", "Long Way Home" },
        };

        [MenuItem("RoadPuzzle/Generate Levels")]
        static void Menu() => Debug.Log(GenerateAll(LevelCount, Seed));

        // ------------------------------------------------------------ the level plan
        static Plan PlanFor(int i)
        {
            int world = i / 5;
            var themeIdx = world % Themes.Length;
            var p = new Plan
            {
                theme = Themes[themeIdx],
                title = Names[themeIdx][Mathf.Min(world / Themes.Length * 5 + i % 5, Names[themeIdx].Length - 1)],
            };

            // the first levels each introduce one tool on a small, clean island
            switch (i)
            {
                case 0: Set(p, 5, 5, 1, Difficulty.Easy, new[] { Brk.Rotate }, ToolType.Rotate); return p;
                case 1: Set(p, 5, 5, 2, Difficulty.Easy, new[] { Brk.Rotate }); return p;
                case 2: Set(p, 5, 6, 1, Difficulty.Easy, new[] { Brk.Push }, ToolType.Push); return p;
                case 3: Set(p, 6, 5, 2, Difficulty.Easy, new[] { Brk.Swap }, ToolType.Swap); return p;
                case 4: Set(p, 6, 6, 1, Difficulty.Easy, new[] { Brk.Copy }, ToolType.Copy); p.lakes = true; return p;
                case 5: Set(p, 6, 6, 1, Difficulty.Easy, new[] { Brk.DestroyPush }, ToolType.Destroy); return p;
                case 6: Set(p, 6, 6, 2, Difficulty.Normal, new[] { Brk.Lower, Brk.Raise }, ToolType.Raise, ToolType.Lower); p.plateau = true; return p;
            }

            // then everything mixes; islands and break counts grow through the list
            float t = (i - 7) / (float)(LevelCount - 8);
            // square-ish like the original (6x6 … 7x8), alternating which way the longer side runs
            int area = Mathf.RoundToInt(Mathf.Lerp(36f, 56f, t));
            int w = Mathf.Clamp(Mathf.RoundToInt(Mathf.Sqrt(area)), 6, 8);
            int h = Mathf.Clamp(Mathf.RoundToInt(area / (float)w), 6, 8);
            if (w + h > 15) h = 15 - w;
            if (i % 2 == 1) { int s = w; w = h; h = s; }
            int breaks = Mathf.Clamp(2 + Mathf.FloorToInt(t * 4.6f), 2, 6);
            var diff = i < 20 ? Difficulty.Normal : i < 35 ? Difficulty.Hard : i < 47 ? Difficulty.Expert : Difficulty.Master;
            Set(p, w, h, breaks, diff, new[] { Brk.Rotate, Brk.Swap, Brk.Copy, Brk.Push, Brk.DestroyPush, Brk.Lower, Brk.Raise });
            p.river = i % 3 == 1 || i % 7 == 0;
            p.plateau = i % 3 == 2 || i % 5 == 4;
            p.lakes = i % 2 == 0;
            p.bays = i % 4 != 3;
            return p;
        }

        static void Set(Plan p, int w, int h, int breaks, Difficulty d, Brk[] kinds, params ToolType[] newTools)
        {
            p.w = w; p.h = h; p.breaks = breaks; p.difficulty = d; p.kinds = kinds;
            p.newTools = newTools.Length > 0 ? newTools : null;
        }

        // ------------------------------------------------------------ output
        public static string GenerateAll(int count, int seed)
        {
            var code = new StringBuilder();
            var report = new StringBuilder();
            code.AppendLine("namespace RoadPuzzle");
            code.AppendLine("{");
            code.AppendLine("    // Generated by RoadPuzzle > Generate Levels (Editor/LevelGenerator.cs). Every level was verified solvable.");
            code.AppendLine("    public static partial class LevelLibrary");
            code.AppendLine("    {");
            code.AppendLine("        static readonly LevelDef[] Generated =");
            code.AppendLine("        {");

            for (int i = 0; i < count; i++)
            {
                var plan = PlanFor(i);
                string[] rows = null; List<(ToolType tool, int n)> tools = null; int tries;
                bool wantPlateau = plan.plateau;
                for (tries = 0; tries < 9000; tries++)
                {
                    var rnd = new System.Random(seed + i * 7919 + tries * 104729);
                    // relax the extras, then the plateau (unless the level teaches raise/lower), if a plan keeps failing
                    bool extras = tries < 3000;
                    plan.plateau = wantPlateau && (tries < 6000 || plan.newTools != null);
                    if (TryMake(rnd, plan, extras, out rows, out tools)) break;
                }
                if (rows == null) { report.AppendLine($"#{i + 1}: FAILED"); continue; }

                int uses = 0; foreach (var tc in tools) uses += tc.n;
                int time = Mathf.RoundToInt((40f + uses * 22f + plan.w * plan.h * 0.9f) / 5f) * 5;

                code.AppendLine("            new LevelDef");
                code.AppendLine("            {");
                code.AppendLine($"                title = \"{plan.title}\", theme = \"{plan.theme}\", difficulty = Difficulty.{plan.difficulty}, timeLimit = {time},");
                if (plan.newTools != null)
                {
                    var nt = new List<string>();
                    foreach (var t in plan.newTools) nt.Add("ToolType." + t);
                    code.AppendLine($"                newTools = new[] {{ {string.Join(", ", nt)} }},");
                }
                var tl = new List<string>();
                foreach (var tc in tools) tl.Add($"T(ToolType.{tc.tool}, {tc.n})");
                code.AppendLine($"                tools = new[] {{ {string.Join(", ", tl)} }},");
                code.AppendLine("                rows = new[]");
                code.AppendLine("                {");
                foreach (var row in rows) code.AppendLine($"                    \"{row}\",");
                code.AppendLine("                },");
                code.AppendLine("            },");
                report.AppendLine($"#{i + 1} {plan.title} ({plan.theme}) {plan.w}x{plan.h} {plan.difficulty} {time}s tools: {string.Join(", ", tl)} [tries {tries + 1}]");
            }

            code.AppendLine("        };");
            code.AppendLine("    }");
            code.AppendLine("}");
            System.IO.File.WriteAllText(Application.dataPath + "/RoadPuzzle/Scripts/GeneratedLevels.cs", code.ToString());
            AssetDatabase.Refresh();
            return report.ToString();
        }

        // ------------------------------------------------------------ one level
        static bool TryMake(System.Random rnd, Plan plan, bool extras, out string[] rows, out List<(ToolType tool, int n)> tools)
        {
            rows = null; tools = null;
            int W = plan.w, H = plan.h;

            // 1) the road
            int minLen = Mathf.RoundToInt(W * H * 0.3f) + 1, maxLen = Mathf.RoundToInt(W * H * 0.55f) + 2;
            var path = Walk(rnd, W, H, minLen, maxLen);
            if (path == null) return false;
            var onPath = new HashSet<Vector2Int>(path);

            // 2) solved island: grass, then water features, plateau, boulders
            var b = new Board(W, H);
            for (int x = 0; x < W; x++) for (int y = 0; y < H; y++) b[x, y] = new Cell { height = 1, decorSeed = rnd.Next(1 << 20) };

            if (plan.river && extras) Carve(River(rnd, W, H, onPath), b, onPath);
            if (plan.bays && extras) Carve(Bays(rnd, W, H, onPath), b, onPath);
            if (plan.lakes && extras) Carve(Lakes(rnd, W, H, onPath, b), b, onPath);

            int rampIdx = -1;
            if (plan.plateau)
            {
                rampIdx = MakePlateau(rnd, b, path);
                if (rampIdx < 0) return false;
            }

            for (int j = 0; j < path.Count; j++)
            {
                var c = b[path[j]];
                if (j == rampIdx) { c.isRamp = true; c.rampUp = DirOf(path[j + 1] - path[j]); }
                else
                {
                    int m = 0;
                    if (j > 0) m |= DirUtil.Bit(DirOf(path[j - 1] - path[j]));
                    if (j < path.Count - 1) m |= DirUtil.Bit(DirOf(path[j + 1] - path[j]));
                    c.roadMask = m;
                }
                if (j == 0) { c.isStart = true; c.locked = true; }
                if (j == path.Count - 1) { c.isGoal = true; c.locked = true; }
                b[path[j]] = c;
            }
            for (int x = 0; x < W; x++)
                for (int y = 0; y < H; y++)
                {
                    var p = new Vector2Int(x, y);
                    if (onPath.Contains(p) || b[p].height <= 0) continue;
                    if (rnd.NextDouble() < 0.035) { var c = b[p]; c.locked = true; b[p] = c; }
                }
            if (b.FindPath() == null) return false;

            // 3) break the road in a few places, spread along it
            var reserved = new HashSet<Vector2Int> { path[0], path[path.Count - 1] };
            var groups = new List<List<Op>>();
            var kinds = new List<(Brk k, float w)>();
            foreach (var k in plan.kinds)
            {
                if (k == Brk.Raise && rampIdx < 0) continue;
                float wgt = k == Brk.Rotate ? 3f : k == Brk.DestroyPush || k == Brk.Lower ? 1.3f : k == Brk.Raise ? 1.6f : 2f;
                kinds.Add((k, wgt));
            }
            if (kinds.Count == 0) return false;
            int made = 0, attempts = 0;
            while (made < plan.breaks && attempts++ < 300)
            {
                var kind = Pick(rnd, kinds);
                // aim each break at its own stretch of road
                int seg = (made * (path.Count - 2)) / plan.breaks;
                int span = Mathf.Max(1, (path.Count - 2) / plan.breaks);
                int j = 1 + Mathf.Clamp(seg + rnd.Next(span), 0, path.Count - 3);
                if (attempts > 120) j = 1 + rnd.Next(path.Count - 2);
                var p = path[j];
                if (reserved.Contains(p)) continue;
                var g = Break(rnd, b, kind, p, onPath, reserved);
                if (g == null) continue;
                groups.Add(g); made++;
            }
            if (made < plan.breaks) return false;
            // tutorials must use exactly their tool mix
            if (plan.newTools != null)
                foreach (var nt in plan.newTools)
                {
                    bool used = false;
                    foreach (var g in groups) foreach (var op in g) if (op.tool == nt) used = true;
                    if (!used) return false;
                }
            if (b.FindPath() != null) return false;

            // 4) serialise, re-parse and replay the forward fix on the parsed board
            rows = Serialize(b);
            var check = Board.Parse(rows);
            if (check.FindPath() != null) { rows = null; return false; }
            var counts = new Dictionary<ToolType, int>();
            var order = new List<ToolType>();
            for (int gi = groups.Count - 1; gi >= 0; gi--)
                foreach (var op in groups[gi])
                {
                    if (!Apply(check, op)) { rows = null; return false; }
                    if (!counts.ContainsKey(op.tool)) { counts[op.tool] = 0; order.Add(op.tool); }
                    counts[op.tool]++;
                }
            if (check.FindPath() == null) { rows = null; return false; }

            // small levels: every card must matter — reject if the solver finds a shorter fix
            int uses = 0; foreach (var v in counts.Values) uses += v;
            if (uses >= 2 && uses <= 3)
            {
                var arr = new int[7];
                foreach (var kv in counts) arr[(int)kv.Key] = kv.Value;
                if (LevelSolver.MinMoves(Board.Parse(rows), arr, uses - 1, 500) > 0) { rows = null; return false; }
            }

            tools = new List<(ToolType, int)>();
            order.Sort();
            foreach (var t in order) tools.Add((t, counts[t]));
            return true;
        }

        // ------------------------------------------------------------ road
        /// <summary>
        /// A random winding road from an edge cell into the island and back out to an edge. It never runs right
        /// beside an earlier stretch of itself (only its own predecessor may touch a new cell), so bends stay one
        /// cell apart like the S-curves of the original.
        /// </summary>
        static List<Vector2Int> Walk(System.Random rnd, int W, int H, int minLen, int maxLen)
        {
            int side = rnd.Next(4);
            Vector2Int s; Dir dir;
            switch (side)
            {
                case 0: s = new Vector2Int(1 + rnd.Next(W - 2), H - 1); dir = Dir.S; break;
                case 1: s = new Vector2Int(W - 1, 1 + rnd.Next(H - 2)); dir = Dir.W; break;
                case 2: s = new Vector2Int(1 + rnd.Next(W - 2), 0); dir = Dir.N; break;
                default: s = new Vector2Int(0, 1 + rnd.Next(H - 2)); dir = Dir.E; break;
            }
            var path = new List<Vector2Int> { s };
            var vis = new HashSet<Vector2Int> { s };
            var cur = s; int straight = 0;
            while (path.Count < maxLen)
            {
                var opts = new List<(Dir d, float w)>();
                foreach (var d in new[] { dir, DirUtil.CW(dir), DirUtil.Opp(DirUtil.CW(dir)) })
                {
                    var n = cur + DirUtil.Delta[(int)d];
                    if (!Free(n, cur, vis, W, H)) continue;
                    // mostly bends, short straights, never a long one
                    float w = d == dir ? (straight >= 2 ? 0.25f : 1.1f) : 1f;
                    // the first two steps head inward so the road starts at the coast
                    if (path.Count < 3 && d != dir) w *= 0.15f;
                    opts.Add((d, w));
                }
                if (opts.Count == 0) return null;
                float sum = 0f; foreach (var o in opts) sum += o.w;
                float r = (float)rnd.NextDouble() * sum;
                var pick = opts[opts.Count - 1].d;
                foreach (var o in opts) { r -= o.w; if (r <= 0f) { pick = o.d; break; } }
                straight = pick == dir ? straight + 1 : 0;
                dir = pick;
                cur += DirUtil.Delta[(int)dir];
                path.Add(cur); vis.Add(cur);

                bool edge = cur.x == 0 || cur.y == 0 || cur.x == W - 1 || cur.y == H - 1;
                int fromStart = Mathf.Abs(cur.x - s.x) + Mathf.Abs(cur.y - s.y);
                if (edge && path.Count >= minLen && fromStart >= Mathf.Min(W, H) - 1) return path;
                if (edge && path.Count >= 4) return null;   // ran into the coast too early: the road would leave the island
            }
            return null;
        }

        static bool Free(Vector2Int n, Vector2Int from, HashSet<Vector2Int> vis, int W, int H)
        {
            if (n.x < 0 || n.y < 0 || n.x >= W || n.y >= H || vis.Contains(n)) return false;
            for (int i = 0; i < 4; i++)
            {
                var m = n + DirUtil.Delta[i];
                if (m != from && vis.Contains(m)) return false;
            }
            return true;
        }

        // ------------------------------------------------------------ terrain features
        static void Carve(IEnumerable<Vector2Int> cells, Board b, HashSet<Vector2Int> onPath)
        {
            foreach (var p in cells)
                if (b.InBounds(p) && !onPath.Contains(p)) b[p] = new Cell { height = 0, decorSeed = b[p].decorSeed };
        }

        /// <summary>A straight river across the island (1–2 cells wide); the road fords it where it crosses.</summary>
        static IEnumerable<Vector2Int> River(System.Random rnd, int W, int H, HashSet<Vector2Int> onPath)
        {
            bool vertical = rnd.NextDouble() < 0.5;
            int len = vertical ? W : H, across = vertical ? H : W;
            int at = 2 + rnd.Next(Mathf.Max(1, len - 4));
            int width = rnd.NextDouble() < 0.35 ? 2 : 1;
            // keep the crossings few so the river reads as a river
            int crossings = 0;
            for (int k = 0; k < across; k++)
                for (int wd = 0; wd < width; wd++)
                {
                    var p = vertical ? new Vector2Int(at + wd, k) : new Vector2Int(k, at + wd);
                    if (onPath.Contains(p)) crossings++;
                }
            if (crossings > 3 * width) yield break;
            for (int k = 0; k < across; k++)
                for (int wd = 0; wd < width; wd++)
                    yield return vertical ? new Vector2Int(at + wd, k) : new Vector2Int(k, at + wd);
        }

        /// <summary>Water bitten out of one or two corners, so the coast isn't a plain rectangle.</summary>
        static IEnumerable<Vector2Int> Bays(System.Random rnd, int W, int H, HashSet<Vector2Int> onPath)
        {
            int n = 1 + rnd.Next(2);
            for (int k = 0; k < n; k++)
            {
                int cx = rnd.Next(2) == 0 ? 0 : W - 1, cy = rnd.Next(2) == 0 ? 0 : H - 1;
                int sx = cx == 0 ? 1 : -1, sy = cy == 0 ? 1 : -1;
                int bw = 1 + rnd.Next(2), bh = 1 + rnd.Next(2);
                for (int i = 0; i < bw; i++)
                    for (int j = 0; j < bh; j++)
                        if (i + j < 3) yield return new Vector2Int(cx + sx * i, cy + sy * j);
            }
        }

        /// <summary>One or two small ponds away from the road.</summary>
        static IEnumerable<Vector2Int> Lakes(System.Random rnd, int W, int H, HashSet<Vector2Int> onPath, Board b)
        {
            int n = 1 + rnd.Next(2);
            for (int k = 0; k < n; k++)
            {
                var c = new Vector2Int(1 + rnd.Next(W - 2), 1 + rnd.Next(H - 2));
                if (onPath.Contains(c)) continue;
                yield return c;
                int extra = rnd.Next(3);
                for (int e = 0; e < extra; e++)
                {
                    var d = c + DirUtil.Delta[rnd.Next(4)];
                    if (!onPath.Contains(d)) yield return d;
                }
            }
        }

        /// <summary>
        /// Raises the part of the island nearest the second half of the road to level 2 and puts a ramp on a
        /// straight stretch where the road climbs. Returns the ramp's index on the path, or -1.
        /// </summary>
        static int MakePlateau(System.Random rnd, Board b, List<Vector2Int> path)
        {
            var cands = new List<int>();
            for (int k = 3; k < path.Count - 4; k++)
                if (path[k] - path[k - 1] == path[k + 1] - path[k]) cands.Add(k);
            if (cands.Count == 0) return -1;
            int ramp = cands[rnd.Next(cands.Count)];

            // multi-source BFS: every cell takes the index of the nearest road cell
            var owner = new Dictionary<Vector2Int, int>();
            var q = new Queue<Vector2Int>();
            for (int j = 0; j < path.Count; j++) { owner[path[j]] = j; q.Enqueue(path[j]); }
            while (q.Count > 0)
            {
                var c = q.Dequeue();
                for (int i = 0; i < 4; i++)
                {
                    var n = c + DirUtil.Delta[i];
                    if (!b.InBounds(n) || owner.ContainsKey(n)) continue;
                    owner[n] = owner[c];
                    q.Enqueue(n);
                }
            }
            foreach (var kv in owner)
            {
                if (kv.Value <= ramp) continue;
                var c = b[kv.Key];
                if (c.height <= 0) continue;
                c.height = 2;
                b[kv.Key] = c;
            }
            return ramp;
        }

        // ------------------------------------------------------------ breaking
        static Brk Pick(System.Random rnd, List<(Brk k, float w)> kinds)
        {
            float sum = 0; foreach (var k in kinds) sum += k.w;
            float r = (float)rnd.NextDouble() * sum;
            foreach (var k in kinds) { r -= k.w; if (r <= 0) return k.k; }
            return kinds[0].k;
        }

        /// <summary>Applies the inverse of a tool to path cell p. Returns the forward moves that undo it, or null.</summary>
        static List<Op> Break(System.Random rnd, Board b, Brk kind, Vector2Int p, HashSet<Vector2Int> onPath, HashSet<Vector2Int> reserved)
        {
            var c = b[p];
            switch (kind)
            {
                case Brk.Rotate:
                {
                    if (!c.isRamp && c.roadMask == 0xF) return null;
                    if (c.isRamp) c.rampUp = DirUtil.CW(DirUtil.CW(DirUtil.CW(c.rampUp)));
                    else c.roadMask = DirUtil.RotateMaskCW(DirUtil.RotateMaskCW(DirUtil.RotateMaskCW(c.roadMask)));
                    b[p] = c; reserved.Add(p);
                    return new List<Op> { new Op { tool = ToolType.Rotate, a = p } };
                }
                case Brk.Swap:
                {
                    for (int tries = 0; tries < 20; tries++)
                    {
                        var q = new Vector2Int(p.x + rnd.Next(-3, 4), p.y + rnd.Next(-3, 4));
                        if (!b.InBounds(q) || q == p || onPath.Contains(q) || reserved.Contains(q) || b[q].locked) continue;
                        var t = b[q]; b[q] = c; b[p] = t;
                        reserved.Add(p); reserved.Add(q);
                        return new List<Op> { new Op { tool = ToolType.Swap, a = q, b = p } };
                    }
                    return null;
                }
                case Brk.Copy:
                {
                    foreach (var src in onPath)
                    {
                        if (src == p || reserved.Contains(src)) continue;
                        var s = b[src];
                        if (s.isStart || s.isGoal) continue;
                        if (s.height != c.height || s.isRamp != c.isRamp || s.roadMask != c.roadMask || (c.isRamp && s.rampUp != c.rampUp)) continue;
                        b[p] = new Cell { height = c.height, decorSeed = c.decorSeed };
                        reserved.Add(p); reserved.Add(src);
                        return new List<Op> { new Op { tool = ToolType.Copy, a = src, b = p } };
                    }
                    return null;
                }
                case Brk.Push:
                case Brk.DestroyPush:
                {
                    int start = rnd.Next(4);
                    for (int k = 0; k < 4; k++)
                    {
                        var d = (Dir)((start + k) % 4);
                        var q = p - DirUtil.Delta[(int)d];          // pushing q in direction d moves it onto p
                        if (!b.InBounds(q) || onPath.Contains(q) || reserved.Contains(q) || b[q].locked) continue;
                        b[q] = c;
                        b[p] = kind == Brk.Push ? new Cell { height = 0 } : new Cell { height = Mathf.Max(1, c.height) };
                        reserved.Add(p); reserved.Add(q);
                        var ops = new List<Op>();
                        if (kind == Brk.DestroyPush) ops.Add(new Op { tool = ToolType.Destroy, a = p });
                        ops.Add(new Op { tool = ToolType.Push, a = q, b = p, dir = d });   // Move q onto the gap at p
                        return ops;
                    }
                    return null;
                }
                case Brk.Lower:
                {
                    if (c.isRamp || c.height >= Board.MaxHeight) return null;
                    c.height++; b[p] = c; reserved.Add(p);
                    return new List<Op> { new Op { tool = ToolType.Lower, a = p } };
                }
                case Brk.Raise:
                {
                    if (c.isRamp || c.height < 2) return null;
                    c.height--; b[p] = c; reserved.Add(p);
                    return new List<Op> { new Op { tool = ToolType.Raise, a = p } };
                }
            }
            return null;
        }

        static bool Apply(Board b, Op op)
        {
            switch (op.tool)
            {
                case ToolType.Rotate: return b.Rotate(op.a);
                case ToolType.Swap: return b.Swap(op.a, op.b);
                case ToolType.Copy: return b.Copy(op.a, op.b);
                case ToolType.Push: return b.MoveTile(op.a, op.b);
                case ToolType.Destroy: return b.Destroy(op.a);
                case ToolType.Raise: return b.Raise(op.a);
                case ToolType.Lower: return b.Lower(op.a);
            }
            return false;
        }

        static Dir DirOf(Vector2Int delta)
        {
            for (int i = 0; i < 4; i++) if (DirUtil.Delta[i] == delta) return (Dir)i;
            return Dir.N;
        }

        static string[] Serialize(Board b)
        {
            var rows = new string[b.H];
            for (int r = 0; r < b.H; r++)
            {
                int y = b.H - 1 - r;
                var toks = new string[b.W];
                for (int x = 0; x < b.W; x++)
                {
                    var c = b[x, y];
                    var sb = new StringBuilder();
                    sb.Append(Mathf.Clamp(c.height, 0, 3));
                    if (c.height <= 0) sb.Append('-');
                    else if (c.isRamp) sb.Append("NESW"[(int)c.rampUp]);
                    else if (c.roadMask == 0) sb.Append('-');
                    else sb.Append(c.roadMask.ToString("x"));
                    if (c.isStart) sb.Append('A');
                    else if (c.isGoal) sb.Append('B');
                    else if (c.locked && c.height > 0) sb.Append('L');
                    toks[x] = sb.ToString();
                }
                rows[r] = string.Join(" ", toks);
            }
            return rows;
        }
    }
}
