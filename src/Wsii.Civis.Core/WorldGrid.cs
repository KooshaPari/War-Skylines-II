using System;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Unity-free view of the terrain dimensions the Civis tile grid is derived from.
    /// The Mod layer adapts Game.TerrainSystem.worldSize to this interface.
    /// </summary>
    public interface ITerrainWorldSize
    {
        int Width { get; }
        int Height { get; }
    }

    /// <summary>
    /// Deterministic tile grid sized from terrain world size. The adapter converts the
    /// terrain extent into tile counts; vanilla 23x23 and MapExt2 larger maps use the
    /// same code.
    /// </summary>
    public sealed class WorldGrid
    {
        public const int DefaultWidth = 23;
        public const int DefaultHeight = 23;

        public int Width { get; }
        public int Height { get; }
        public int TileCount { get; }

        public WorldGrid(int width, int height)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentException("WorldGrid dimensions must be positive.");
            }

            if ((long)width * height > int.MaxValue)
            {
                throw new ArgumentException("WorldGrid tile count overflows Int32.");
            }

            Width = width;
            Height = height;
            TileCount = width * height;
        }

        public static WorldGrid Default()
        {
            return new WorldGrid(DefaultWidth, DefaultHeight);
        }

        public static WorldGrid FromTerrain(ITerrainWorldSize terrain)
        {
            if (terrain == null)
            {
                throw new ArgumentNullException(nameof(terrain));
            }

            return new WorldGrid(terrain.Width, terrain.Height);
        }

        public bool Contains(TileCoord coord)
        {
            return coord.X >= 0 && coord.X < Width && coord.Y >= 0 && coord.Y < Height;
        }

        public int IndexOf(TileCoord coord)
        {
            if (!Contains(coord))
            {
                throw new ArgumentOutOfRangeException(nameof(coord), "Tile coordinate is outside the world grid.");
            }

            return coord.Y * Width + coord.X;
        }

        public TileCoord CoordOf(int index)
        {
            if (index < 0 || index >= TileCount)
            {
                throw new ArgumentOutOfRangeException(nameof(index), "Tile index is outside the world grid.");
            }

            return new TileCoord(index % Width, index / Width);
        }

        public TileCoord Clamp(TileCoord coord)
        {
            return new TileCoord(
                ContractMath.Clamp(coord.X, 0, Width - 1),
                ContractMath.Clamp(coord.Y, 0, Height - 1));
        }
    }
}
