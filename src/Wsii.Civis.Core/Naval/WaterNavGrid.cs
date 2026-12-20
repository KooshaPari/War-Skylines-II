using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core.Naval
{
    /// <summary>Integer navigable-grid cell coordinate. Cells are 64 m (or 32 m on MapExt2).</summary>
    public readonly struct NavalCellCoord : IEquatable<NavalCellCoord>, IComparable<NavalCellCoord>
    {
        public readonly int X;
        public readonly int Y;

        public NavalCellCoord(int x, int y) { X = x; Y = y; }

        public bool Equals(NavalCellCoord other) { return X == other.X && Y == other.Y; }
        public override bool Equals(object obj) { return obj is NavalCellCoord c && Equals(c); }
        public override int GetHashCode() { unchecked { return (X * 397) ^ Y; } }

        public int CompareTo(NavalCellCoord other)
        {
            int cmp = X.CompareTo(other.X);
            return cmp != 0 ? cmp : Y.CompareTo(other.Y);
        }

        public override string ToString() { return "(" + X + "," + Y + ")"; }
    }

    /// <summary>Sampled navigable cell. Depth is integer centimetres; 0 means land.</summary>
    public sealed class NavalCell
    {
        public NavalCellCoord Coord;
        public int DepthCm;
        public bool ShorelineBeachhead;
    }

    /// <summary>
    /// WBS 3.2 WaterNavGrid. Derived from an INavalWaterDepth (WaterSystem behind an interface)
    /// and an IShorelineSampler. All draft checks, route search, and beachhead tests use
    /// integers only; the same grid serves vanilla and MapExt2 through CellSizeCm.
    /// </summary>
    public sealed class WaterNavGrid
    {
        private readonly Dictionary<NavalCellCoord, NavalCell> _cells =
            new Dictionary<NavalCellCoord, NavalCell>();
        private readonly SortedSet<NavalCellCoord> _beachheads = new SortedSet<NavalCellCoord>();

        public int Width { get; }
        public int Height { get; }
        public int CellSizeCm { get; }

        public WaterNavGrid(int width, int height, INavalWaterDepth depth, IShorelineSampler shore,
            int cellSizeCm = NavalConstants.CellSizeCm)
        {
            if (width <= 0 || height <= 0)
            {
                throw new ArgumentException("WaterNavGrid dimensions must be positive.");
            }

            if (cellSizeCm <= 0)
            {
                throw new ArgumentException("WaterNavGrid cell size must be positive.");
            }

            Width = width;
            Height = height;
            CellSizeCm = cellSizeCm;
            Build(depth ?? new DryWaterDepthField(), shore ?? new OpenShorelineSampler());
        }

        public static WaterNavGrid Default()
        {
            return new WaterNavGrid(WorldGrid.DefaultWidth, WorldGrid.DefaultHeight,
                new DeepWaterDepthField(), new OpenShorelineSampler());
        }

        public static NavalCellCoord CellOfPoint(CombatPoint point, int cellSizeCm)
        {
            return new NavalCellCoord(
                checked((int)Math.Floor((double)point.XCm / (double)cellSizeCm)),
                checked((int)Math.Floor((double)point.YCm / (double)cellSizeCm)));
        }

        public static CombatPoint PointOfCell(NavalCellCoord cell, int cellSizeCm)
        {
            return new CombatPoint((long)cell.X * cellSizeCm + cellSizeCm / 2L,
                (long)cell.Y * cellSizeCm + cellSizeCm / 2L);
        }

        public NavalCellCoord CellOf(CombatPoint point) { return CellOfPoint(point, CellSizeCm); }
        public CombatPoint PointOf(NavalCellCoord cell) { return PointOfCell(cell, CellSizeCm); }

        public bool Contains(NavalCellCoord cell)
        {
            return cell.X >= 0 && cell.X < Width && cell.Y >= 0 && cell.Y < Height;
        }

        public NavalCell Get(NavalCellCoord cell)
        {
            if (!_cells.TryGetValue(cell, out var result))
            {
                throw new ArgumentOutOfRangeException(nameof(cell), "Cell outside WaterNavGrid.");
            }

            return result;
        }

        public IReadOnlyCollection<NavalCell> Cells { get { return _cells.Values; } }
        public IReadOnlyCollection<NavalCellCoord> Beachheads { get { return _beachheads; } }

        /// <summary>Classic nav draft constraint: Patrol/Landing >= 2m, Frigate >= 5m, Carrier >= 8m.</summary>
        public bool CanNavigate(NavalCellCoord cell, UnitClass unitClass)
        {
            int draft = NavalConstants.DraftCm(unitClass);
            if (draft <= 0 || !Contains(cell))
            {
                return false;
            }

            return Get(cell).DepthCm >= draft;
        }

        public bool IsBeachhead(NavalCellCoord cell, UnitClass unitClass = UnitClass.LandingCraft)
        {
            return CanNavigate(cell, unitClass) && LandfallCell(cell).HasValue;
        }

        /// <summary>The adjacent dry, walkable cell on which infantry physically lands.</summary>
        public NavalCellCoord? LandfallCell(NavalCellCoord waterCell)
        {
            NavalCell cell;
            if (!_cells.TryGetValue(waterCell, out cell))
            {
                return null;
            }

            NavalCellCoord[] neighbours = Neighbours(waterCell);
            for (int i = 0; i < neighbours.Length; i++)
            {
                NavalCell adjacent;
                if (_cells.TryGetValue(neighbours[i], out adjacent) && adjacent.DepthCm <= 0
                    && adjacent.ShorelineBeachhead)
                {
                    return neighbours[i];
                }
            }

            return null;
        }

        /// <summary>
        /// Deterministic breadth-first route, ordered by cell coordinate then four-neighbour
        /// direction (east, north, west, south). Tie-break by signature makes replays exact.
        /// </summary>
        public List<NavalCellCoord> Route(NavalCellCoord start, NavalCellCoord destination,
            UnitClass unitClass)
        {
            if (!CanNavigate(start, unitClass) || !CanNavigate(destination, unitClass))
            {
                return new List<NavalCellCoord>();
            }

            var visited = new HashSet<NavalCellCoord> { start };
            var previous = new Dictionary<NavalCellCoord, NavalCellCoord>();
            var queue = new Queue<NavalCellCoord>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                NavalCellCoord current = queue.Dequeue();
                if (current.Equals(destination))
                {
                    return Reconstruct(previous, start, destination);
                }

                NavalCellCoord[] neighbours = Neighbours(current);
                for (int i = 0; i < neighbours.Length; i++)
                {
                    if (visited.Contains(neighbours[i]) || !CanNavigate(neighbours[i], unitClass))
                    {
                        continue;
                    }

                    visited.Add(neighbours[i]);
                    previous[neighbours[i]] = current;
                    queue.Enqueue(neighbours[i]);
                }
            }

            return new List<NavalCellCoord>();
        }

        /// <summary>First reachable beachhead from a start cell, ordered by cell coordinate.</summary>
        public NavalCellCoord? NearestBeachhead(NavalCellCoord start, UnitClass unitClass)
        {
            if (!CanNavigate(start, unitClass))
            {
                return null;
            }

            var visited = new HashSet<NavalCellCoord> { start };
            var queue = new Queue<NavalCellCoord>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                NavalCellCoord current = queue.Dequeue();
                if (IsBeachhead(current, unitClass))
                {
                    return current;
                }

                NavalCellCoord[] neighbours = Neighbours(current);
                for (int i = 0; i < neighbours.Length; i++)
                {
                    if (!visited.Contains(neighbours[i]) && CanNavigate(neighbours[i], unitClass))
                    {
                        visited.Add(neighbours[i]);
                        queue.Enqueue(neighbours[i]);
                    }
                }
            }

            return null;
        }

        private static NavalCellCoord[] Neighbours(NavalCellCoord cell)
        {
            return new[]
            {
                new NavalCellCoord(cell.X + 1, cell.Y),
                new NavalCellCoord(cell.X, cell.Y + 1),
                new NavalCellCoord(cell.X - 1, cell.Y),
                new NavalCellCoord(cell.X, cell.Y - 1)
            };
        }

        private static List<NavalCellCoord> Reconstruct(Dictionary<NavalCellCoord, NavalCellCoord> previous,
            NavalCellCoord start, NavalCellCoord destination)
        {
            var path = new List<NavalCellCoord> { destination };
            NavalCellCoord cursor = destination;
            while (!cursor.Equals(start))
            {
                cursor = previous[cursor];
                path.Add(cursor);
            }

            path.Reverse();
            return path;
        }

        private void Build(INavalWaterDepth depth, IShorelineSampler shore)
        {
            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    var cell = new NavalCellCoord(x, y);
                    _cells[cell] = new NavalCell
                    {
                        Coord = cell,
                        DepthCm = Math.Max(0, depth.DepthCm(PointOf(cell)))
                    };
                }
            }

            foreach (var cell in _cells.Values)
            {
                if (cell.DepthCm > 0)
                {
                    continue;
                }

                bool gentle = shore.SlopeBp(PointOf(cell.Coord)) <= NavalConstants.ShoreSlopeMaxBp
                    && !shore.IsBlocked(PointOf(cell.Coord));
                if (!gentle)
                {
                    continue;
                }

                NavalCellCoord[] neighbours = Neighbours(cell.Coord);
                for (int i = 0; i < neighbours.Length; i++)
                {
                    NavalCell adjacent;
                    if (_cells.TryGetValue(neighbours[i], out adjacent)
                        && adjacent.DepthCm >= NavalConstants.LandingDraftCm)
                    {
                        cell.ShorelineBeachhead = true;
                        _beachheads.Add(cell.Coord);
                        break;
                    }
                }
            }
        }
    }
}
