using System;

namespace Wsii.Civis.Core.Air
{
    /// <summary>
    /// Physical airfield runtime. The canonical site health/supply remain in BaseSiteState;
    /// fuel and air_munitions are physical FIFO lots in CivisStore at location "site:&lt;id&gt;".
    /// No sortie can launch from a destroyed or starved airfield.
    /// </summary>
    public sealed class AirfieldState
    {
        public uint SiteId;
        public uint OwnerPolityId;
        public CombatPoint RunwayPositionCm;
        public long SortiesLaunched;
        public long SortiesRecovered;
        public long RadarWarnings;

        public static AirfieldState FromSite(BaseSiteState site)
        {
            if (site == null)
            {
                throw new ArgumentNullException(nameof(site));
            }

            if (site.Type != SiteType.Airfield)
            {
                throw new AirException("not_airfield", "site " + site.SiteId + " is not an Airfield");
            }

            return new AirfieldState
            {
                SiteId = site.SiteId,
                OwnerPolityId = site.OwnerPolityId,
                RunwayPositionCm = CombatPoint.FromTile(site.Tile)
            };
        }

        public bool CanLaunch(CivisWorldState world, CivisStore store)
        {
            if (world == null || store == null || !world.Sites.TryGetValue(SiteId, out var site))
            {
                return false;
            }

            return site.Type == SiteType.Airfield
                && site.OwnerPolityId == OwnerPolityId
                && site.HealthBp > 0
                && site.SupplyLevelBp > 0
                && store.Available(CivisAirResources.Fuel, OwnerKey(), LocationKey()) >=
                    AirConstants.FuelUnitsPerLaunch
                && store.Available(CivisAirResources.AirMunitions, OwnerKey(), LocationKey()) >=
                    AirConstants.MunitionsPerLaunch;
        }

        public string OwnerKey()
        {
            return "polity:" + OwnerPolityId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public string LocationKey()
        {
            return "site:" + SiteId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteUInt32("site_id", SiteId);
            block.WriteUInt32("owner", OwnerPolityId);
            block.WriteInt64("runway_x_cm", RunwayPositionCm.XCm);
            block.WriteInt64("runway_y_cm", RunwayPositionCm.YCm);
            block.WriteInt64("launched", SortiesLaunched);
            block.WriteInt64("recovered", SortiesRecovered);
            block.WriteInt64("warnings", RadarWarnings);
        }

        public static AirfieldState LoadFrom(KeyedBlockReader block)
        {
            return new AirfieldState
            {
                SiteId = block.GetUInt32("site_id"),
                OwnerPolityId = block.GetUInt32("owner"),
                RunwayPositionCm = new CombatPoint(block.GetInt64("runway_x_cm"),
                    block.GetInt64("runway_y_cm")),
                SortiesLaunched = block.GetInt64("launched"),
                SortiesRecovered = block.GetInt64("recovered"),
                RadarWarnings = block.GetInt64("warnings")
            };
        }
    }

    public static class CivisAirResources
    {
        public const string Fuel = "fuel";
        public const string AirMunitions = "air_munitions";
    }

    /// <summary>
    /// One standing aircraft. Conserved health/morale/fuel/munitions stay in the existing
    /// UnitGroupState; this record adds only the sortie FSM, route and fire-control counters.
    /// </summary>
    public sealed class AirSortieState
    {
        public uint UnitId;
        public uint PolityId;
        public UnitClass Class;
        public UnitOrder Mission;
        public AirSortiePhase Phase = AirSortiePhase.ReadyOnPad;
        public uint HomeSiteId;
        public uint CarrierUnitId;
        public CombatPoint PositionCm;
        public CombatPoint StationCm;
        public long AltitudeCm = AirConstants.CruiseAltitudeCm;
        public AirTargetKind TargetKind;
        public uint TargetId;
        public int CountermeasureCharges = AirConstants.CountermeasureCharges;
        public long LastFireTick = -1L;
        public long LastCountermeasureTick = -1L;
        public long LaunchTick = -1L;
        public long RearmReadyTick = -1L;
        public bool AirspaceWarningIssued;

        public bool IsCarrierBased { get { return CarrierUnitId != 0u; } }

        public bool IsAirborne
        {
            get
            {
                return Phase == AirSortiePhase.Takeoff || Phase == AirSortiePhase.Ingress
                    || Phase == AirSortiePhase.OnStation || Phase == AirSortiePhase.Rtb;
            }
        }

        public static AirSortieState FromGroup(UnitGroupState group, UnitOrder mission)
        {
            if (group == null)
            {
                throw new ArgumentNullException(nameof(group));
            }

            return new AirSortieState
            {
                UnitId = group.UnitId,
                PolityId = group.PolityId,
                Class = group.Class,
                Mission = mission,
                HomeSiteId = group.HomeSiteId,
                PositionCm = CombatPoint.FromTile(group.Tile),
                StationCm = CombatPoint.FromTile(group.Tile)
            };
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteUInt32("unit_id", UnitId);
            block.WriteUInt32("polity_id", PolityId);
            block.WriteByte("class", (byte)Class);
            block.WriteByte("mission", (byte)Mission);
            block.WriteByte("phase", (byte)Phase);
            block.WriteUInt32("home_site", HomeSiteId);
            block.WriteUInt32("carrier_unit", CarrierUnitId);
            block.WriteInt64("x_cm", PositionCm.XCm);
            block.WriteInt64("y_cm", PositionCm.YCm);
            block.WriteInt64("station_x_cm", StationCm.XCm);
            block.WriteInt64("station_y_cm", StationCm.YCm);
            block.WriteInt64("altitude_cm", AltitudeCm);
            block.WriteByte("target_kind", (byte)TargetKind);
            block.WriteUInt32("target_id", TargetId);
            block.WriteInt32("cm_charges", CountermeasureCharges);
            block.WriteInt64("last_fire", LastFireTick);
            block.WriteInt64("last_cm", LastCountermeasureTick);
            block.WriteInt64("launch_tick", LaunchTick);
            block.WriteInt64("rearm_ready", RearmReadyTick);
            block.WriteBool("airspace_warned", AirspaceWarningIssued);
        }

        public static AirSortieState LoadFrom(KeyedBlockReader block)
        {
            return new AirSortieState
            {
                UnitId = block.GetUInt32("unit_id"),
                PolityId = block.GetUInt32("polity_id"),
                Class = (UnitClass)block.GetByte("class"),
                Mission = (UnitOrder)block.GetByte("mission"),
                Phase = (AirSortiePhase)block.GetByte("phase"),
                HomeSiteId = block.GetUInt32("home_site"),
                CarrierUnitId = block.GetUInt32("carrier_unit"),
                PositionCm = new CombatPoint(block.GetInt64("x_cm"), block.GetInt64("y_cm")),
                StationCm = new CombatPoint(block.GetInt64("station_x_cm"), block.GetInt64("station_y_cm")),
                AltitudeCm = block.GetInt64("altitude_cm", AirConstants.CruiseAltitudeCm),
                TargetKind = (AirTargetKind)block.GetByte("target_kind"),
                TargetId = block.GetUInt32("target_id"),
                CountermeasureCharges = block.GetInt32("cm_charges"),
                LastFireTick = block.GetInt64("last_fire", -1L),
                LastCountermeasureTick = block.GetInt64("last_cm", -1L),
                LaunchTick = block.GetInt64("launch_tick", -1L),
                RearmReadyTick = block.GetInt64("rearm_ready", -1L),
                AirspaceWarningIssued = block.GetBool("airspace_warned")
            };
        }
    }

    /// <summary>
    /// Built-in faction-scoped SAM/AAA battery, typically at an AI Lord's FOB. Vendor IADS
    /// batteries are wrapped through the same ROE decision table by the Mod bridge.
    /// </summary>
    public sealed class SamBatteryState
    {
        public uint BatteryId;
        public uint SiteId;
        public uint OwnerPolityId;
        public CombatPoint PositionCm;
        public int AmmoBp = CivisConstants.BasisPointsMax;
        public long RadarDownUntilTick = -1L;
        public long LastFireTick = -1L;
        public int ShotsFired;

        public bool RadarActive(long tick)
        {
            return tick > RadarDownUntilTick;
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteUInt32("battery_id", BatteryId);
            block.WriteUInt32("site_id", SiteId);
            block.WriteUInt32("owner", OwnerPolityId);
            block.WriteInt64("x_cm", PositionCm.XCm);
            block.WriteInt64("y_cm", PositionCm.YCm);
            block.WriteInt32("ammo_bp", AmmoBp);
            block.WriteInt64("radar_down_until", RadarDownUntilTick);
            block.WriteInt64("last_fire", LastFireTick);
            block.WriteInt32("shots", ShotsFired);
        }

        public static SamBatteryState LoadFrom(KeyedBlockReader block)
        {
            return new SamBatteryState
            {
                BatteryId = block.GetUInt32("battery_id"),
                SiteId = block.GetUInt32("site_id"),
                OwnerPolityId = block.GetUInt32("owner"),
                PositionCm = new CombatPoint(block.GetInt64("x_cm"), block.GetInt64("y_cm")),
                AmmoBp = block.GetInt32("ammo_bp"),
                RadarDownUntilTick = block.GetInt64("radar_down_until", -1L),
                LastFireTick = block.GetInt64("last_fire", -1L),
                ShotsFired = block.GetInt32("shots")
            };
        }
    }

    /// <summary>Deterministic observable air event, values are integer bp/ticks only.</summary>
    public readonly struct AirEvent
    {
        public readonly string Type;
        public readonly uint UnitId;
        public readonly uint OtherId;
        public readonly int ValueBp;
        public readonly long Tick;

        public AirEvent(string type, uint unitId, uint otherId, int valueBp, long tick)
        {
            Type = type ?? string.Empty;
            UnitId = unitId;
            OtherId = otherId;
            ValueBp = valueBp;
            Tick = tick;
        }

        public override string ToString()
        {
            return Type + " unit=" + UnitId + " other=" + OtherId + " bp=" + ValueBp + " tick=" + Tick;
        }
    }

    public sealed class AirTickResult
    {
        public long Tick;
        public int Launches;
        public int CapIntercepts;
        public int CasStrikes;
        public int SeadStrikes;
        public int SiteStrikes;
        public int ReconSweeps;
        public int RtbOrders;
        public int Rearms;
        public int SamShots;
        public int Countermeasures;
        public int AirspaceWarnings;
    }

    /// <summary>Rule violation with a stable code for the TestBridge / command barrier.</summary>
    public sealed class AirException : InvalidOperationException
    {
        public readonly string Code;

        public AirException(string code, string message) : base(message)
        {
            Code = code ?? string.Empty;
        }
    }

    /// <summary>One input command; no floats, no Unity types, no wall-clock data.</summary>
    public sealed class AirCommand
    {
        public uint UnitId;
        public uint TargetUnitId;
        public uint TargetSiteId;
        public uint TargetBatteryId;
        public AirTargetKind TargetKind;
        public UnitOrder Mission;
        public CombatPoint StationCm;
        public bool HasStation;
        public bool Launch;
        public bool ForceRtb;
        public long Tick;
    }
}
