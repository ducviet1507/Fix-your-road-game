using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Grid directions. N = +Z, E = +X, S = -Z, W = -X. Mask bits: N=1, E=2, S=4, W=8.</summary>
    public enum Dir { N = 0, E = 1, S = 2, W = 3 }

    /// <summary>The original game's tools. Push = the hand (pick tiles up, put them down elsewhere), Slide = the push card
    /// (slides a line of tiles one step), Insert = a road piece card, Destroy = the bomb.</summary>
    public enum ToolType { Push, Rotate, Swap, Copy, Destroy, Raise, Lower, Insert, Slide }

    public static class DirUtil
    {
        public static readonly Vector2Int[] Delta =
        {
            new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(0, -1), new Vector2Int(-1, 0)
        };

        public static int Bit(Dir d) => 1 << (int)d;
        public static Dir Opp(Dir d) => (Dir)(((int)d + 2) % 4);
        public static Dir CW(Dir d) => (Dir)(((int)d + 1) % 4);
        public static Vector3 World(Dir d) { var v = Delta[(int)d]; return new Vector3(v.x, 0f, v.y); }

        /// <summary>Rotates a road mask 90 degrees clockwise (seen from above): N->E->S->W.</summary>
        public static int RotateMaskCW(int m)
        {
            int r = 0;
            for (int i = 0; i < 4; i++)
                if ((m & (1 << i)) != 0) r |= 1 << ((i + 1) % 4);
            return r;
        }
    }

    [System.Serializable]
    public struct Cell
    {
        public int height;     // -1 = empty (no tile: a hole you see through), 0 = lake water, 1..Board.MaxHeight = ground level
        public int roadMask;   // road openings, N=1 E=2 S=4 W=8
        public bool isRamp;    // ramp road: low side = height, high side (rampUp) = height + 1
        public Dir rampUp;
        public bool isStart, isGoal, locked;
        public int decorSeed;  // visual variety only, travels with the tile
        public int vehicle;     // which vehicle a start / goal belongs to (0 = the first car)
        public bool crossing;   // 4-way crossing: traffic goes straight over it, no turning (two roads cross)
        public int gate;        // 0 none, v + 1 = a coloured gate: only vehicle v may drive over this tile
        public int oneWay;      // 0 none, 1 + Dir = one-way: traffic must leave this tile towards Dir (Rotate turns the arrow)
        public int link;        // 0 none, group id: linked tiles rotate / raise / lower together
        public int seesaw;      // 0 none, group id: raising one tile of the group lowers the others (and back)
        public int overpass;    // 0 none, 1 = bridge runs N-S one level up (E-W road under it), 2 = bridge runs E-W
        public int tunnel;      // 0 none, pair id: driving into this tunnel mouth comes out of its partner
        public bool ice;        // ice tile: pushed, it keeps sliding over water until it hits land
        public bool blocker;    // an animal stands here: no vehicle can pass (it moves with its tile)
        public bool star;       // optional star on the road: a vehicle driving over it collects it
        public int house;       // 0 none, 1 = a house, 2 = a town block (tall), 3 = a barn: scenery on a fixed tile
        public bool rock;       // a rock on the tile: nothing can be built on it, the bomb clears it

        /// <summary>Marks a tile made by a card (Insert / Copy): it comes bare, no trees or undergrowth on it.</summary>
        public const int BareBit = 1 << 30;
        public bool Bare => (decorSeed & BareBit) != 0;

        public bool IsWater => height <= 0;      // no ground: lake or empty
        public bool IsEmpty => height < 0;       // a hole: bombed / picked up / never there (Insert, Hand and Copy fill it)
        public bool IsLake => height == 0;
        public bool HasRoad => !IsWater && (isRamp || roadMask != 0);
        public int Mask => isRamp ? (DirUtil.Bit(rampUp) | DirUtil.Bit(DirUtil.Opp(rampUp))) : roadMask;
        public int EdgeHeight(Dir side)
        {
            if (isRamp && side == rampUp) return height + 1;
            if (overpass != 0) { bool ns = side == Dir.N || side == Dir.S; if ((overpass == 1) == ns) return height + 1; }
            return height;
        }
        /// <summary>Traffic must go straight over this tile (a crossing or an overpass).</summary>
        public bool StraightOnly => crossing || overpass != 0;
    }

    public static class ToolInfo
    {
        public static string Name(ToolType t)
        {
            switch (t)
            {
                case ToolType.Push: return "HAND";
                case ToolType.Destroy: return "BOMB";
                case ToolType.Slide: return "PUSH";
                case ToolType.Insert: return "ROAD";
                default: return t.ToString().ToUpper();
            }
        }

        public static string Description(ToolType t)
        {
            switch (t)
            {
                case ToolType.Insert: return "Put the piece on the card onto empty ground. Turn it first if you need to.";
                case ToolType.Destroy: return "Blow up the tiles under the bomb's pattern. They leave empty holes.";
                case ToolType.Copy: return "Pick tiles, then put a copy of them onto empty ground.";
                case ToolType.Push: return "Pick tiles up and put them down somewhere else. They leave holes behind.";
                case ToolType.Rotate: return "Turn the tiles under the pattern a quarter turn.";
                case ToolType.Swap: return "Pick two areas: they trade places.";
                case ToolType.Slide: return "Push a row of tiles one step. The row slides until the first hole; at the edge the last tile falls off.";
                case ToolType.Raise: return "Lift the tiles under the pattern one level.";
                case ToolType.Lower: return "Sink the tiles under the pattern one level.";
            }
            return "";
        }

        public static string Hint(ToolType t)
        {
            switch (t)
            {
                case ToolType.Copy: return "Tap the tiles to copy";
                case ToolType.Push: return "Tap the tiles to pick up";
                case ToolType.Swap: return "Tap the first area";
                case ToolType.Slide: return "Tap a tile, turn the arrow, tap again";
                default: return "Tap to aim, tap again to use";
            }
        }

        /// <summary>Card / marker colour, after the original (rotate yellow, copy cyan, push magenta, bomb purple...).</summary>
        public static Color Color(ToolType t)
        {
            switch (t)
            {
                case ToolType.Insert: return new Color32(86, 190, 120, 255);
                case ToolType.Destroy: return new Color32(122, 62, 170, 255);
                case ToolType.Copy: return new Color32(38, 190, 220, 255);
                case ToolType.Push: return new Color32(70, 130, 245, 255);
                case ToolType.Rotate: return new Color32(244, 182, 38, 255);
                case ToolType.Swap: return new Color32(255, 128, 64, 255);
                case ToolType.Slide: return new Color32(226, 64, 182, 255);
                case ToolType.Raise: return new Color32(76, 196, 104, 255);
                case ToolType.Lower: return new Color32(176, 124, 84, 255);
            }
            return UnityEngine.Color.white;
        }

        /// <summary>Tools that are used in two steps: pick an area, then put it down / pick the second area.</summary>
        public static bool TwoStep(ToolType t) => t == ToolType.Copy || t == ToolType.Push || t == ToolType.Swap;
    }
}
