using System;

namespace Wsii.Civis.Core
{
    public enum CombatEventType : byte
    {
        DirectFire = 0,
        ArtilleryFire = 1,
        CounterBattery = 2,
        Suppression = 3,
        MoraleBreak = 4,
        Rtb = 5,
        Capture = 6,
        CaptureFlip = 7,
        Resupply = 8,
        Lod = 9
    }

    /// <summary>One accepted combat input. Every amount is integer; no floats enter the core.</summary>
    public sealed class CombatCommand
    {
        public uint UnitId;
        public uint TargetUnitId;
        public uint TargetSiteId;
        public long Tick;
        public CombatPoint MoveDestination;
        public bool HasMoveDestination;
        public bool Fire;
        public bool Bombard;
        public ArmorDamageKind DamageKind = ArmorDamageKind.KE;
    }

    /// <summary>Deterministic combat simulation tick result.</summary>
    public sealed class CombatTickResult
    {
        public long Tick;
        public int Moves;
        public int DirectShots;
        public int ArtilleryShots;
        public int CounterBatteryShots;
        public int CaptureSteps;
        public int MoraleBreaks;
        public int RtbOrders;
        public int Resupplies;
        public int LodSwitches;
        public long UpkeepMinor;
        public long UpkeepCashMinor;
        public long ResupplyCashMinor;
    }
}
