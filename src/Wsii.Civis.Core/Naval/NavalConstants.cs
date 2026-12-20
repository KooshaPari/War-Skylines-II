using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core.Naval
{
    /// <summary>
    /// WBS 3.2 littoral navy constants. Distances are integer centimetres, depths are
    /// integer centimetres below the water surface, and all limits are basis points or ticks.
    /// The Mod converts CS2 WaterSystem samples once at the bridge; no float enters this core.
    /// </summary>
    public static class NavalConstants
    {
        public const int CellSizeCm = 6400;                 // 64 m navigable cell (vanilla)
        public const int FineCellSizeCm = 3200;             // 32 m cell for MapExt2 detail grids
        public const int PatrolDraftCm = 200;               // 2.0 m
        public const int LandingDraftCm = 200;              // 2.0 m
        public const int FrigateDraftCm = 500;              // 5.0 m
        public const int CarrierDraftCm = 800;              // 8.0 m
        public const int ShoreSlopeMaxBp = 1666;            // ~15 degrees (15/90 * 10000)
        public const int BeachApproachCm = 9600;            // one and a half 64 m cells
        public const long NgfsRangeCm = 1200000L;           // 1.2 km shore bombardment arc
        public const long SamRangeCm = 800000L;             // 0.8 km coastal SAM bubble
        public const long PatrolGunRangeCm = 400000L;       // 0.4 km autocannon envelope
        public const long EscortRadiusCm = 400000L;
        public const int NgfsDamageBp = 900;
        public const int SamDamageBp = 1200;
        public const int GunDamageBp = 350;
        public const int NgfsSuppressionBp = 1200;
        public const int NgfsAmmoBp = 250;
        public const int SamAmmoBp = 200;
        public const int GunAmmoBp = 100;
        public const int NgfsCooldownTicks = 12;
        public const int SamCooldownTicks = 8;
        public const int GunCooldownTicks = 4;
        public const int MovePatrolCmPerTick = 600;
        public const int MoveLandingCmPerTick = 350;
        public const int MoveFrigateCmPerTick = 400;
        public const int MoveCarrierCmPerTick = 250;
        public const int SupplyConsumptionPerTick = 2;
        public const int LowSupplyThresholdBp = CivisConstants.MoraleBreakThresholdBp;
        public const int ResupplyBpPerTick = 2000;
        public const int UpkeepCadenceTicks = CombatConstants.UpkeepCadenceTicks;
        public const int CarrierWingCapacity = 12;
        public const int EscortProtectionBp = 3000;
        public const int SaveVersion = 1;
        public const int MaxSavedEvents = 512;

        public static int DraftCm(UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.PatrolCraft: return PatrolDraftCm;
                case UnitClass.LandingCraft: return LandingDraftCm;
                case UnitClass.Frigate: return FrigateDraftCm;
                case UnitClass.Carrier: return CarrierDraftCm;
                default: return 0;
            }
        }

        public static long MoveCmPerTick(UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.PatrolCraft: return MovePatrolCmPerTick;
                case UnitClass.LandingCraft: return MoveLandingCmPerTick;
                case UnitClass.Frigate: return MoveFrigateCmPerTick;
                case UnitClass.Carrier: return MoveCarrierCmPerTick;
                default: return 0L;
            }
        }

        public static bool IsNaval(UnitClass unitClass)
        {
            return unitClass == UnitClass.PatrolCraft || unitClass == UnitClass.Frigate
                || unitClass == UnitClass.Carrier || unitClass == UnitClass.LandingCraft;
        }
    }

    /// <summary>
    /// Water depth behind an interface. The Mod layer adapts WaterSystem.GetSurfaceData /
    /// WaterUtils.SampleDepth and rounds once to integer centimetres. Tests use the
    /// deterministic synthetic field below. Zero or negative depth means dry land.
    /// </summary>
    public interface INavalWaterDepth
    {
        int DepthCm(CombatPoint point);
    }

    /// <summary>Shoreline slope and blocking sampler, bridged from terrain/building data.</summary>
    public interface IShorelineSampler
    {
        int SlopeBp(CombatPoint point);
        bool IsBlocked(CombatPoint point);
    }

    /// <summary>No water anywhere; useful as a safe headless fallback.</summary>
    public sealed class DryWaterDepthField : INavalWaterDepth
    {
        public int DepthCm(CombatPoint point) { return 0; }
    }

    /// <summary>Uniform deep water; the default headless test field.</summary>
    public sealed class DeepWaterDepthField : INavalWaterDepth
    {
        private readonly int _depthCm;
        public DeepWaterDepthField(int depthCm = 1200) { _depthCm = Math.Max(0, depthCm); }
        public int DepthCm(CombatPoint point) { return _depthCm; }
    }

    /// <summary>Flat walkable shoreline with no blockers.</summary>
    public sealed class OpenShorelineSampler : IShorelineSampler
    {
        public int SlopeBp(CombatPoint point) { return 0; }
        public bool IsBlocked(CombatPoint point) { return false; }
    }

    /// <summary>
    /// Deterministic test water field: uniform default depth with explicit overrides by cell.
    /// Cell coordinates are grid cells (not tiles); the grid owns the cell size conversion.
    /// </summary>
    public sealed class TestWaterDepthField : INavalWaterDepth
    {
        private readonly int _defaultDepthCm;
        private readonly int _cellSizeCm;
        private readonly Dictionary<NavalCellCoord, int> _depth = new Dictionary<NavalCellCoord, int>();

        public TestWaterDepthField(int defaultDepthCm = 1200, int cellSizeCm = NavalConstants.CellSizeCm)
        {
            _defaultDepthCm = Math.Max(0, defaultDepthCm);
            _cellSizeCm = cellSizeCm > 0 ? cellSizeCm : NavalConstants.CellSizeCm;
        }


        public TestWaterDepthField SetDepth(int x, int y, int depthCm)
        {
            _depth[new NavalCellCoord(x, y)] = Math.Max(0, depthCm);
            return this;
        }

        public TestWaterDepthField SetLand(int x, int y) { return SetDepth(x, y, 0); }
        public TestWaterDepthField SetShallow(int x, int y) { return SetDepth(x, y, NavalConstants.PatrolDraftCm); }

        public int DepthCm(CombatPoint point)
        {
            NavalCellCoord cell = WaterNavGrid.CellOfPoint(point, _cellSizeCm);
            return _depth.TryGetValue(cell, out int depth) ? depth : _defaultDepthCm;
        }
    }

    /// <summary>Configurable shoreline for deterministic beaching tests.</summary>
    public sealed class TestShorelineSampler : IShorelineSampler
    {
        private readonly Dictionary<NavalCellCoord, int> _slope = new Dictionary<NavalCellCoord, int>();
        private readonly HashSet<NavalCellCoord> _blocked = new HashSet<NavalCellCoord>();

        public TestShorelineSampler SetSlope(int x, int y, int slopeBp)
        {
            _slope[new NavalCellCoord(x, y)] = slopeBp;
            return this;
        }

        public TestShorelineSampler SetBlocked(int x, int y)
        {
            _blocked.Add(new NavalCellCoord(x, y));
            return this;
        }

        public int SlopeBp(CombatPoint point)
        {
            NavalCellCoord cell = WaterNavGrid.CellOfPoint(point, NavalConstants.CellSizeCm);
            return _slope.TryGetValue(cell, out int slope) ? slope : 0;
        }

        public bool IsBlocked(CombatPoint point)
        {
            return _blocked.Contains(WaterNavGrid.CellOfPoint(point, NavalConstants.CellSizeCm));
        }
    }

    /// <summary>
    /// Reuses the existing convoy water-depth abstraction: node names are "x,y" tile coords.
    /// The navy grid converts its sampled point to a tile coordinate before asking the probe.
    /// </summary>
    public sealed class ConvoyDepthProbeAdapter : INavalWaterDepth
    {
        private readonly ICivisWaterDepthProbe _probe;

        public ConvoyDepthProbeAdapter(ICivisWaterDepthProbe probe)
        {
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        }

        public int DepthCm(CombatPoint point)
        {
            long tileX = checked((long)Math.Floor((double)point.XCm / (double)CombatConstants.TileSizeCm));
            long tileY = checked((long)Math.Floor((double)point.YCm / (double)CombatConstants.TileSizeCm));
            return _probe.DepthCentimetres(tileX.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + "," + tileY.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
