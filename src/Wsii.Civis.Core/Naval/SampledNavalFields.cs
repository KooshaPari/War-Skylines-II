using System.Collections.Generic;

namespace Wsii.Civis.Core.Naval
{
    /// <summary>Depth field reconstructed from a strict keyed naval save block.</summary>
    public sealed class SampledWaterField : INavalWaterDepth
    {
        private readonly Dictionary<NavalCellCoord, int> _depth = new Dictionary<NavalCellCoord, int>();
        private readonly int _cellSizeCm;

        public SampledWaterField(int cellSizeCm = NavalConstants.CellSizeCm)
        {
            _cellSizeCm = cellSizeCm > 0 ? cellSizeCm : NavalConstants.CellSizeCm;
        }

        public SampledWaterField Set(NavalCellCoord cell, int depthCm)
        {
            _depth[cell] = depthCm;
            return this;
        }

        public int DepthCm(CombatPoint point)
        {
            NavalCellCoord cell = WaterNavGrid.CellOfPoint(point, _cellSizeCm);
            return _depth.TryGetValue(cell, out int depth) ? depth : 0;
        }
    }

    /// <summary>
    /// Beachhead flag field reconstructed from a strict keyed naval save block. The grid
    /// rebuilds its beachhead set from slope/blocked, so only flagged cells report a gentle
    /// walkable shoreline; every other dry cell reports an impassable slope. This makes the
    /// strict save/load round trip byte-identical even where the original terrain was steep.
    /// </summary>
    public sealed class SampledShoreline : IShorelineSampler
    {
        private readonly HashSet<NavalCellCoord> _beachheads = new HashSet<NavalCellCoord>();
        private readonly int _cellSizeCm;

        public SampledShoreline(int cellSizeCm = NavalConstants.CellSizeCm)
        {
            _cellSizeCm = cellSizeCm > 0 ? cellSizeCm : NavalConstants.CellSizeCm;
        }

        public SampledShoreline SetBeachhead(NavalCellCoord cell, bool beachhead)
        {
            if (beachhead)
            {
                _beachheads.Add(cell);
            }
            else
            {
                _beachheads.Remove(cell);
            }

            return this;
        }

        public int SlopeBp(CombatPoint point)
        {
            NavalCellCoord cell = WaterNavGrid.CellOfPoint(point, _cellSizeCm);
            return _beachheads.Contains(cell) ? 0 : int.MaxValue;
        }

        public bool IsBlocked(CombatPoint point) { return false; }
    }
}
