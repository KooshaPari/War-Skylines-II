using System;

namespace Wsii.Civis.Core.Air
{
    /// <summary>
    /// WBS 3.3 tuning constants. Every distance is integer centimetres, every resource level
    /// is integer basis points, and every cadence is counted in core ticks. No Unity or CS2
    /// type appears in this namespace.
    /// </summary>
    public static class AirConstants
    {
        public const long CruiseAltitudeCm = 300000L;              // 3 km above datum
        public const long MinAgLCm = 15000L;                       // 150 m terrain clearance
        public const long SortieSpeedCmPerTick = 25000L;           // 250 m per core tick
        public const long MissionRangeCm = 600000L;                // 6 km mission envelope
        public const long CapInterceptRangeCm = 400000L;           // 4 km air-to-air envelope
        public const long CasAttackRangeCm = 300000L;              // 3 km ground attack envelope
        public const long SamEngagementRangeCm = 450000L;          // 4.5 km SAM bubble
        public const int SamCooldownTicks = 8;
        public const int SamAmmoPerShotBp = 250;

        public const int FuelBurnPerTickBp = 30;
        public const int FuelPerLaunchBp = 3000;
        public const int MunitionsPerLaunchBp = 2000;
        public const long FuelUnitsPerLaunch = 4L;                 // physical p1r 'fuel' units
        public const long MunitionsPerLaunch = 2L;                 // physical 'air_munitions' units
        public const int BingoFuelBp = 1200;
        public const int WinchesterAmmoBp = 200;
        public const int HeavyDamageBp = 2500;
        public const int RearmTicks = 6;

        public const int AirToAirDamageBp = 600;
        public const int AirToGroundDamageBp = 800;
        public const int StrikeDamageBp = 1400;
        public const int SeadDamageBp = 1600;
        public const int SeadRadarDownTicks = 40;
        public const int CountermeasureCharges = 4;
        public const int CountermeasureChanceBp = 3500;            // deterministic integer roll
        public const long CountermeasureWarnRangeCm = 1200000L;
        public const int MoraleHitBp = 900;
        public const int SamDamageBp = 700;

        public const int SaveVersion = 1;
    }

    public enum AirSortiePhase : byte
    {
        ReadyOnPad = 0,
        Takeoff = 1,
        Ingress = 2,
        OnStation = 3,
        Rtb = 4,
        Landed = 5,
        Rearming = 6
    }

    public enum AirRoeAction : byte
    {
        Track = 0,
        Warn = 1,
        HoldFire = 2,
        Engage = 3
    }

    public enum AirTargetKind : byte
    {
        None = 0,
        Aircraft = 1,
        GroundUnit = 2,
        BaseSite = 3,
        SamBattery = 4
    }

    /// <summary>
    /// Carrier basing contract. The Air core depends only on this interface, never on a navy
    /// implementation, so WBS 3.2 can supply a real carrier deck in its own worktree.
    /// </summary>
    public interface ICarrierDeck
    {
        uint UnitId { get; }
        uint OwnerPolityId { get; }
        CombatPoint DeckPositionCm { get; }
        bool CanLaunchAircraft { get; }
        bool CanRecoverAircraft { get; }
    }

    /// <summary>Integer terrain clearance sampler used for flight path AGL validation.</summary>
    public interface ITerrainFlightAvoidance
    {
        long MinimumAltitudeCm(CombatPoint point);
    }

    public sealed class FlatFlightAvoidance : ITerrainFlightAvoidance
    {
        public long MinimumAltitudeCm(CombatPoint point)
        {
            return 0L;
        }
    }

    /// <summary>
    /// Narrow registration surface mirroring WarSkylinesExtensionApi v1 methods. The Mod layer
    /// supplies a reflection adapter to the installed vendor DLL; the core stores no vendor
    /// reference and therefore stays Unity-free and testable on net9.0.
    /// </summary>
    public interface IAirDefenseRegistrationSink
    {
        void RegisterThreat(string threatId, uint ownerPolityId);
        void RegisterWeapon(string weaponId, uint ownerPolityId);
        void RegisterDefense(string defenseId, uint siteId, uint ownerPolityId);
        void RegisterAttackPackage(string packageId, uint ownerPolityId);
    }

    public sealed class NoOpAirDefenseRegistrationSink : IAirDefenseRegistrationSink
    {
        public void RegisterThreat(string threatId, uint ownerPolityId) { }
        public void RegisterWeapon(string weaponId, uint ownerPolityId) { }
        public void RegisterDefense(string defenseId, uint siteId, uint ownerPolityId) { }
        public void RegisterAttackPackage(string packageId, uint ownerPolityId) { }
    }
}
