using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Dynamic map tile grid decoupled from vanilla 14,336m limits so MapExt2 (28km/57km)
    /// and vanilla 23x23 (529 tiles) work uniformly from TerrainSystem.worldSize.
    /// </summary>
    public sealed class TileGrid
    {
        public readonly float WorldSizeMeters;
        public readonly int GridDimension;

        public TileGrid(float worldSizeMeters = 14336f, int gridDimension = 23)
        {
            if (worldSizeMeters <= 0f)
            {
                throw new ArgumentOutOfRangeException(nameof(worldSizeMeters), "WorldSizeMeters must be positive.");
            }

            if (gridDimension <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(gridDimension), "GridDimension must be positive.");
            }

            WorldSizeMeters = worldSizeMeters;
            GridDimension = gridDimension;
        }

        public float TileSizeMeters => WorldSizeMeters / GridDimension;

        public TileCoord WorldToTile(Vec3 pos)
        {
            float half = WorldSizeMeters * 0.5f;
            float tileSize = TileSizeMeters;
            int gx = (int)Math.Floor((pos.X + half) / tileSize);
            int gy = (int)Math.Floor((pos.Z + half) / tileSize);
            return new TileCoord(
                ContractMath.Clamp(gx, 0, GridDimension - 1),
                ContractMath.Clamp(gy, 0, GridDimension - 1));
        }

        public Vec3 TileToWorldCenter(TileCoord tile, float y = 0f)
        {
            int cx = ContractMath.Clamp(tile.X, 0, GridDimension - 1);
            int cy = ContractMath.Clamp(tile.Y, 0, GridDimension - 1);
            float half = WorldSizeMeters * 0.5f;
            float tileSize = TileSizeMeters;
            float wx = -half + (cx + 0.5f) * tileSize;
            float wz = -half + (cy + 0.5f) * tileSize;
            return new Vec3(wx, y, wz);
        }

        public static bool AreAdjacent(TileCoord a, TileCoord b)
        {
            int dx = Math.Abs(a.X - b.X);
            int dy = Math.Abs(a.Y - b.Y);
            return dx + dy == 1;
        }

        public static int ChebyshevDistance(TileCoord a, TileCoord b)
        {
            int dx = Math.Abs(a.X - b.X);
            int dy = Math.Abs(a.Y - b.Y);
            return dx > dy ? dx : dy;
        }

        public static int CountBorderAdjacencies(IEnumerable<TileCoord> tilesA, IEnumerable<TileCoord> tilesB)
        {
            if (tilesA == null || tilesB == null)
            {
                return 0;
            }

            var setB = new HashSet<TileCoord>(tilesB);
            int count = 0;
            foreach (var a in tilesA)
            {
                if (setB.Contains(new TileCoord(a.X + 1, a.Y))) count++;
                if (setB.Contains(new TileCoord(a.X - 1, a.Y))) count++;
                if (setB.Contains(new TileCoord(a.X, a.Y + 1))) count++;
                if (setB.Contains(new TileCoord(a.X, a.Y - 1))) count++;
            }

            return count;
        }

        public static int CountProximitySites(
            IEnumerable<BaseSiteState> sitesOfA,
            IEnumerable<TileCoord> tilesOfB,
            int chebyshevRadius = 1)
        {
            if (sitesOfA == null || tilesOfB == null || chebyshevRadius < 0)
            {
                return 0;
            }

            var targetTiles = tilesOfB as ICollection<TileCoord> ?? new List<TileCoord>(tilesOfB);
            if (targetTiles.Count == 0)
            {
                return 0;
            }

            int hits = 0;
            foreach (var site in sitesOfA)
            {
                if (site.Type != SiteType.Fort
                    && site.Type != SiteType.FOB
                    && site.Type != SiteType.Airfield
                    && site.Type != SiteType.NavalBase)
                {
                    continue;
                }

                foreach (var tb in targetTiles)
                {
                    if (ChebyshevDistance(site.Tile, tb) <= chebyshevRadius)
                    {
                        hits++;
                        break;
                    }
                }
            }

            return hits;
        }
    }
}
