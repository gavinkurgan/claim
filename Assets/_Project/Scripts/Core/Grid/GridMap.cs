using System;

namespace Vaultbreakers.Core.Grid
{
    [Serializable]
    public struct GridPos : IEquatable<GridPos>
    {
        public int X;
        public int Y;

        public GridPos(int x, int y) { X = x; Y = y; }

        public static readonly GridPos[] Directions4 =
        {
            new GridPos(1, 0), new GridPos(-1, 0), new GridPos(0, 1), new GridPos(0, -1)
        };

        public int Manhattan(GridPos other) => Math.Abs(X - other.X) + Math.Abs(Y - other.Y);
        public static GridPos operator +(GridPos a, GridPos b) => new GridPos(a.X + b.X, a.Y + b.Y);
        public static bool operator ==(GridPos a, GridPos b) => a.X == b.X && a.Y == b.Y;
        public static bool operator !=(GridPos a, GridPos b) => !(a == b);
        public bool Equals(GridPos other) => this == other;
        public override bool Equals(object obj) => obj is GridPos p && this == p;
        public override int GetHashCode() => (X * 73856093) ^ (Y * 19349663);
        public override string ToString() => $"({X},{Y})";
    }

    public enum TileType : byte
    {
        Wall = 0,
        Floor = 1,
        Door = 2,
        Rubble = 3,   // passable, costs 2
        Water = 4,    // passable, costs 2, conducts Shock
        Pit = 5,      // impassable, push targets in for KO / fall to lower floor
        Lava = 6,     // passable but applies Burn
        Exit = 7,
        HighGround = 8
    }

    /// <summary>
    /// Flat-array tile grid. Flat arrays (not TileType[,] and never GameObjects) keep the sim
    /// cache-friendly and trivially serializable. Units/occupancy live in MatchState, not here.
    /// </summary>
    public sealed class GridMap
    {
        public readonly int Width;
        public readonly int Height;
        private readonly TileType[] _tiles;

        public GridMap(int width, int height)
        {
            Width = width;
            Height = height;
            _tiles = new TileType[width * height]; // defaults to Wall
        }

        public int CellCount => _tiles.Length;
        public bool InBounds(GridPos p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;
        public int ToIndex(GridPos p) => p.Y * Width + p.X;
        public GridPos FromIndex(int i) => new GridPos(i % Width, i / Width);

        public TileType Get(GridPos p) => InBounds(p) ? _tiles[ToIndex(p)] : TileType.Wall;
        public TileType Get(int index) => _tiles[index];
        public void Set(GridPos p, TileType t) { if (InBounds(p)) _tiles[ToIndex(p)] = t; }

        /// <summary>Movement cost to ENTER a tile. 0 means impassable.</summary>
        public static int MoveCost(TileType t)
        {
            switch (t)
            {
                case TileType.Floor:
                case TileType.Door:
                case TileType.Exit:
                case TileType.HighGround:
                case TileType.Lava:
                    return 1;
                case TileType.Rubble:
                case TileType.Water:
                    return 2;
                default:
                    return 0;
            }
        }

        public bool IsWalkable(GridPos p) => MoveCost(Get(p)) > 0;

        public TileType[] RawTiles => _tiles;
    }
}
