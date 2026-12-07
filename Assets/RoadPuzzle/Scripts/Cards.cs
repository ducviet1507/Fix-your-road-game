using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// A tool card, like the original's: a tool, how many uses are left, and the footprint pattern it works on
    /// (the dots on the card). Insert cards also carry their road piece (one cell per footprint cell).
    /// </summary>
    public class Card
    {
        public ToolType tool;
        public int uses;
        public Vector2Int[] shape;   // footprint offsets from the pivot (y = north)
        public Cell[] piece;         // Insert only: the piece's cells, aligned with shape
        public string shapeCode;

        public Card Clone() => new Card { tool = tool, uses = uses, shape = shape, piece = piece, shapeCode = shapeCode };

        public static Card From(ToolCount tc)
        {
            var c = new Card { tool = tc.tool, uses = tc.count };
            if (tc.tool == ToolType.Insert && !string.IsNullOrEmpty(tc.piece))
            {
                Shapes.ParsePiece(tc.piece, out c.shape, out c.piece);
                c.shapeCode = tc.piece;
            }
            else
            {
                c.shapeCode = string.IsNullOrEmpty(tc.shape) ? "1" : tc.shape;
                c.shape = Shapes.Parse(c.shapeCode);
            }
            return c;
        }

        /// <summary>Does turning / flipping change anything for this card? (a single tile or a square doesn't)</summary>
        public bool CanTurn => tool == ToolType.Slide || tool == ToolType.Insert || tool == ToolType.Copy || tool == ToolType.Push || !Shapes.Symmetric(shape);
        public bool CanFlip => !Shapes.FlipSymmetric(shape) || (tool == ToolType.Insert && piece != null && piece.Length > 0);
    }

    /// <summary>Footprint patterns. Code: rows north→south separated by '|', '#' = a cell, '.' = gap, or a short name.</summary>
    public static class Shapes
    {
        static readonly Dictionary<string, string> Named = new Dictionary<string, string>
        {
            { "1", "#" }, { "2", "##" }, { "3", "###" }, { "4", "####" }, { "5", "#####" },
            { "d", "#.|.#" }, { "d3", "#..|.#.|..#" }, { "sq", "##|##" }, { "x", ".#.|###|.#." }, { "3x3", "###|###|###" },
            { "L", "#.|##" }, { "T", "###|.#." }, { "2x3", "##|##|##" }, { "2x4", "##|##|##|##" }, { "o", "#.#|...|#.#" },
            { "dd", "#.|.#|#." }, { "xd", "#.#|.#.|#.#" },
        };

        static readonly Dictionary<string, Vector2Int[]> cache = new Dictionary<string, Vector2Int[]>();

        public static Vector2Int[] Parse(string code)
        {
            if (cache.TryGetValue(code, out var s)) return s;
            string rows = Named.TryGetValue(code, out var n) ? n : code;
            var cells = new List<Vector2Int>();
            var lines = rows.Split('|');
            for (int r = 0; r < lines.Length; r++)
                for (int x = 0; x < lines[r].Length; x++)
                    if (lines[r][x] == '#') cells.Add(new Vector2Int(x, lines.Length - 1 - r));
            s = Center(cells).ToArray();
            cache[code] = s;
            return s;
        }

        /// <summary>Insert piece: tokens per row (north first) separated by '|', cells by spaces, "." = not part of it.</summary>
        public static void ParsePiece(string code, out Vector2Int[] shape, out Cell[] cells)
        {
            var pos = new List<Vector2Int>();
            var cl = new List<Cell>();
            var lines = code.Split('|');
            for (int r = 0; r < lines.Length; r++)
            {
                var toks = lines[r].Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                for (int x = 0; x < toks.Length; x++)
                {
                    if (toks[x] == ".") continue;
                    pos.Add(new Vector2Int(x, lines.Length - 1 - r));
                    cl.Add(Board.ParseCell(toks[x], 0));
                }
            }
            var centred = Center(pos);
            shape = centred.ToArray();
            cells = cl.ToArray();
        }

        /// <summary>Offsets relative to the cell nearest the middle of the pattern (that cell sits under the finger).</summary>
        static List<Vector2Int> Center(List<Vector2Int> cells)
        {
            if (cells.Count == 0) { cells.Add(Vector2Int.zero); return cells; }
            Vector2 c = Vector2.zero;
            foreach (var p in cells) c += p;
            c /= cells.Count;
            var pivot = cells[0]; float best = float.MaxValue;
            foreach (var p in cells)
            {
                float d = ((Vector2)p - c).sqrMagnitude;
                if (d < best - 1e-4f) { best = d; pivot = p; }
            }
            var o = new List<Vector2Int>();
            foreach (var p in cells) o.Add(p - pivot);
            return o;
        }

        /// <summary>Turn an offset clockwise (seen from above) k quarter turns, after an optional east-west flip.</summary>
        public static Vector2Int Turn(Vector2Int o, int rot, bool flip)
        {
            if (flip) o.x = -o.x;
            for (int i = 0; i < ((rot % 4) + 4) % 4; i++) o = new Vector2Int(o.y, -o.x);
            return o;
        }

        public static Vector2Int[] Turn(Vector2Int[] shape, int rot, bool flip)
        {
            var r = new Vector2Int[shape.Length];
            for (int i = 0; i < shape.Length; i++) r[i] = Turn(shape[i], rot, flip);
            return r;
        }

        /// <summary>A tile turned / flipped the same way (its road openings and ramp follow).</summary>
        public static Cell Turn(Cell c, int rot, bool flip)
        {
            if (flip)
            {
                int m = c.roadMask;
                c.roadMask = (m & 5) | ((m & 2) << 2) | ((m & 8) >> 2);   // swap E and W
                if (c.isRamp && (c.rampUp == Dir.E || c.rampUp == Dir.W)) c.rampUp = DirUtil.Opp(c.rampUp);
                if (c.oneWay == 2 || c.oneWay == 4) c.oneWay = 6 - c.oneWay;
            }
            for (int i = 0; i < ((rot % 4) + 4) % 4; i++)
            {
                c.roadMask = DirUtil.RotateMaskCW(c.roadMask);
                if (c.isRamp) c.rampUp = DirUtil.CW(c.rampUp);
                if (c.overpass != 0) c.overpass = c.overpass == 1 ? 2 : 1;
                if (c.oneWay != 0) c.oneWay = 1 + (int)DirUtil.CW((Dir)(c.oneWay - 1));
            }
            return c;
        }

        static string Key(IEnumerable<Vector2Int> cells)
        {
            var l = new List<Vector2Int>(cells);
            int mx = int.MaxValue, my = int.MaxValue;
            foreach (var p in l) { mx = Mathf.Min(mx, p.x); my = Mathf.Min(my, p.y); }
            var s = new List<string>();
            foreach (var p in l) s.Add((p.x - mx) + "," + (p.y - my));
            s.Sort();
            return string.Join(";", s);
        }

        public static bool Symmetric(Vector2Int[] shape) => Key(shape) == Key(Turn(shape, 1, false));
        public static bool FlipSymmetric(Vector2Int[] shape)
        {
            var k = Key(Turn(shape, 0, true));
            for (int r = 0; r < 4; r++) if (Key(Turn(shape, r, false)) == k) return true;
            return false;
        }
    }
}
