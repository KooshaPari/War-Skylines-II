using System;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// WBS 3.1 land-combat constants. All distances are integer centimetres, all health/
    /// morale/cover values are basis points, and every cadence is measured in core ticks.
    /// </summary>
    public static class CombatConstants
    {
        public const long TileSizeCm = 64000L;                  // 640 m per CS2 tile
        public const long RayLengthCm = 8000L;                  // 80 m direct-drive ray fan
        public const long DirectFireRangeCm = 40000L;            // 400 m direct-fire envelope
        public const int DetourMinDegrees = 15;
        public const int DetourMaxDegrees = 110;
        public const int TerrainFitSamples = 4;

        public const long ArtilleryMinRangeCm = 150000L;        // 1.5 km
        public const long ArtilleryMaxRangeCm = 360000L;        // 3.6 km counter-battery
        public const long ArtilleryCounterBatteryRangeCm = 360000L;
        public const int CounterBatterySignatureBp = 10000;

        public const int MaxUrbanCoverBp = 5000;
        public const int FortificationCoverBp = 3000;
        public const int MoraleBreakThresholdBp = CivisConstants.MoraleBreakThresholdBp;
        public const int MoraleRegenPerTick = 20;
        public const int SuppressionLowSupplyFactorBp = 1500;   // extra morale loss when supply < 1000
        public const int LowSupplyThresholdBp = 1000;
        public const int CapturePerTickBp = 250;
        public const int CaptureRadiusCm = 8000;

        public const int CaptureContestBp = 500;
        public const int FireConsumptionAmmoBp = 100;
        public const int ArtilleryConsumptionAmmoBp = 250;
        public const int DirectFireCooldownTicks = 4;
        public const int ArtilleryCooldownTicks = 12;
        public const int SignatureDecayBpPerTick = 250;
        public const int SignatureWindowTicks = 20;
        public const int DirectFireDamageBp = 350;
        public const int KePenetrationMm = 620;
        public const int CePenetrationMm = 700;
        public const int ArtilleryDamageBp = 900;
        public const int ArtillerySuppressionBp = 1200;
        public const int DirectFireSuppressionBp = 500;
        public const int SuppressionDecayBpPerTick = 100;
        public const int SupplyConsumptionPerTick = 2;
        public const int UpkeepCadenceTicks = 32;
        public const int ResupplyBpPerTick = 2000;
        public const int MoraleResupplyBpPerTick = 3000;
        public const int MoveInfantryCmPerTick = 120;
        public const int MoveArmorCmPerTick = 500;
        public const int MoveArtilleryCmPerTick = 250;
        public const int UpkeepMinorPerSubEntityPerTick = 1;

        public const int MacroLodRangeCm = 200000;             // 2 km -> macro marker
        public const int MacroLodTickInterval = 4;              // 1-4 Hz equivalent
        public const int TacticalLodTickInterval = 1;           // 20-60 Hz at game cadence

        public const int ZoneCount = 13;
        public const int InfantryMinSubEntities = 6;
        public const int InfantryMaxSubEntities = 12;
    }

    /// <summary>
    /// Integer-only terrain-height interface. The Mod supplies a thin adapter over
    /// TerrainSystem height samples; tests use a deterministic generated height field.
    /// Heights are centimetres above a fixed datum so no float enters the combat core.
    /// </summary>
    public interface ITerrainHeightField
    {
        long HeightCm(CombatPoint point);
    }

    /// <summary>Urban/f fortification cover sampler; Mod bridges to Building/Fort entities.</summary>
    public interface IUrbanCoverSampler
    {
        int CoverBp(CombatPoint point);
    }

    /// <summary>Flat zero-height field for tests, empty maps, and headless defaults.</summary>
    public sealed class FlatTerrainHeightField : ITerrainHeightField
    {
        public long HeightCm(CombatPoint point)
        {
            return 0L;
        }
    }

    /// <summary>No urban cover; used by tests and maps without building density input.</summary>
    public sealed class NoUrbanCoverSampler : IUrbanCoverSampler
    {
        public int CoverBp(CombatPoint point)
        {
            return 0;
        }
    }

    /// <summary>
    /// Deterministic synthetic height field covering the vanilla tile grid. Its integer
    /// sine-like table avoids Math.Sin so headless tests stay bit-identical on all hosts.
    /// </summary>
    public sealed class TestHeightField : ITerrainHeightField
    {
        private static readonly int[] Wave = new int[16]
        {
            0, 383, 707, 924, 1000, 924, 707, 383, 0, -383, -707, -924, -1000, -924, -707, -383
        };

        private readonly long _amplitudeCm;

        public TestHeightField(long amplitudeCm = 400L)
        {
            _amplitudeCm = amplitudeCm;
        }

        public long HeightCm(CombatPoint point)
        {
            long xTile = point.XCm / CombatConstants.TileSizeCm;
            long yTile = point.YCm / CombatConstants.TileSizeCm;
            int wx = Wave[(int)(((xTile % 16L) + 16L) % 16L)];
            int wy = Wave[(int)(((yTile % 16L) + 16L) % 16L)];
            return _amplitudeCm * (wx + wy) / 1000L;
        }
    }
}
