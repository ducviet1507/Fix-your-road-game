using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Grid directions. N = +Z, E = +X, S = -Z, W = -X. Mask bits: N=1, E=2, S=4, W=8.</summary>
    public enum Dir { N = 0, E = 1, S = 2, W = 3 }

    public enum ToolType { Push, Rotate, Swap, Copy, Destroy, Raise, Lower }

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
        public int height;     // 0 = water (empty). 1..Board.MaxHeight = ground level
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

        public bool IsWater => height <= 0;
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
        public static string Name(ToolType t) => t == ToolType.Push ? "MOVE" : t.ToString().ToUpper();

        public static string Description(ToolType t)
        {
            switch (t)
            {
                case ToolType.Push: return "Pick up a tile and put it down on any water gap. Where it stood becomes water.";
                case ToolType.Rotate: return "Turn a tile 90° clockwise.";
                case ToolType.Swap: return "Pick two tiles and swap them.";
                case ToolType.Copy: return "Pick a tile, then paste a copy of it onto another tile.";
                case ToolType.Destroy: return "Blow a tile up. It leaves a water gap behind.";
                case ToolType.Raise: return "Pull a tile up one level: press it and drag up, let go past the mark.";
                case ToolType.Lower: return "Lower a tile one level.";
            }
            return "";
        }

        public static string Hint(ToolType t)
        {
            switch (t)
            {
                case ToolType.Push: return "Drag a tile onto a water gap";
                case ToolType.Swap: return "Tap the first tile to swap";
                case ToolType.Copy: return "Tap the tile to copy";
                case ToolType.Raise: return "Press a tile and pull it up";
                default: return "Tap a tile to aim, tap it again to " + (t == ToolType.Destroy ? "blow it up" : t == ToolType.Rotate ? "turn it" : t.ToString().ToLower() + " it");
            }
        }

        public static Color Color(ToolType t)
        {
            switch (t)
            {
                case ToolType.Push: return new Color32(255, 159, 67, 255);
                case ToolType.Rotate: return new Color32(84, 160, 255, 255);
                case ToolType.Swap: return new Color32(165, 94, 234, 255);
                case ToolType.Copy: return new Color32(38, 196, 186, 255);
                case ToolType.Destroy: return new Color32(238, 82, 83, 255);
                case ToolType.Raise: return new Color32(76, 196, 104, 255);
                case ToolType.Lower: return new Color32(176, 124, 84, 255);
            }
            return UnityEngine.Color.white;
        }
    }
}
