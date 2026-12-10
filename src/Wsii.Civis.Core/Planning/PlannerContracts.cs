using System;
using System.Collections.Generic;
using System.Globalization;
using Wsii.Civis.Core.Air;
using Wsii.Civis.Core.Naval;

namespace Wsii.Civis.Core.Planning
{
    /// <summary>
    /// WBS 4.1 tuning constants. All quantities are integers: basis points, minor currency
    /// units, core ticks, tiles and cell coordinates. The planner reads no wall clock and
    /// invokes no language model, so the same world and seed always produce the same tick.
    /// </summary>
    public static class PlannerConstants
    {
        public const int SaveVersion = 1;
        public const int CadenceTicks = 120;                 // 0.5 Hz nominal; Mod may run every 2nd tick.
        public const int TaxPerTileOwnerBp = 120;            // 1.2% of collected tile revenue per cadence.
        public const int TaxPerTileVassalBp = 60;
        public const int TaxBaseMinorPerTile = 500;
        public const int GarrisonCostMinor = 250000;
        public const int TradePactCostMinor = 120000;
        public const int TradePactRevenueMinor = 90000;
        public const int ConvoyCostMinor = 40000;
        public const int RecruitCostMinorPerUnit = 180000;
        public const int StagingDistanceTiles = 2;
        public const int StagingAdvanceTiles = 1;
        public const int SupplyCollapseBp = 1500;
        public const int MinTaxReserveMinor = 500000;
        public const int MaxActionsPerTick = 16;
        public const int LandEngagementRangeTiles = 2;
        public const int NegotiationCooldownTicks = 240;
    }

    /// <summary>Stable integer planner decision record, emitted for BDD/TestBridge inspection.</summary>
    public sealed class PlannerDecision
    {
        public long Tick;
        public uint PolityId;
        public string Kind = string.Empty;
        public string Reason = string.Empty;
        public uint CounterpartyId;
        public uint TargetId;
        public int ValueBp;

        public string Canonical()
        {
            return string.Concat(
                Tick.ToString(CultureInfo.InvariantCulture), "|",
                PolityId.ToString(CultureInfo.InvariantCulture), "|", Kind, "|", Reason, "|",
                CounterpartyId.ToString(CultureInfo.InvariantCulture), "|",
                TargetId.ToString(CultureInfo.InvariantCulture), "|",
                ValueBp.ToString(CultureInfo.InvariantCulture));
        }
    }

    /// <summary>One tick's deterministic planner tally. Every counter is an integer.</summary>
    public sealed class PlannerTickResult
    {
        public long Tick;
        public int PolitiesPlanned;
        public int ActionsSubmitted;
        public int ActionsAccepted;
        public int ActionsReplayed;
        public int ActionsRejected;
        public int TaxesCollected;
        public int ConvoysPlanned;
        public int GarrisonsPlanned;
        public int TradePactsPlanned;
        public int StagingOrders;
        public int WarOrders;
        public int PeaceOffers;
        public int SupplyEscorts;
    }

    /// <summary>Which branch of the deterministic utility planner ran for one polity.</summary>
    public enum PlannerMode : byte
    {
        Peacetime = 0,
        BorderStaging = 1,
        War = 2,
        Peace = 3
    }

    /// <summary>Public, serialisable planner memory. All ids are canonical world ids.</summary>
    public sealed class PlannerMemory
    {
        public uint PolityId;
        public long NextActionTick;
        public long LastNegotiationTick = long.MinValue / 4;
        public PlannerMode Mode = PlannerMode.Peacetime;
        public long PeacetimeTicks;
        public long StagingTicks;
        public long WarTicks;
        public long PeaceTicks;

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteUInt32("polity_id", PolityId);
            block.WriteInt64("next_action_tick", NextActionTick);
            block.WriteInt64("last_negotiation_tick", LastNegotiationTick);
            block.WriteByte("mode", (byte)Mode);
            block.WriteInt64("peacetime_ticks", PeacetimeTicks);
            block.WriteInt64("staging_ticks", StagingTicks);
            block.WriteInt64("war_ticks", WarTicks);
            block.WriteInt64("peace_ticks", PeaceTicks);
        }

        public static PlannerMemory LoadFrom(KeyedBlockReader block)
        {
            return new PlannerMemory
            {
                PolityId = block.GetUInt32("polity_id"),
                NextActionTick = block.GetInt64("next_action_tick"),
                LastNegotiationTick = block.GetInt64("last_negotiation_tick", long.MinValue / 4),
                Mode = (PlannerMode)block.GetByte("mode"),
                PeacetimeTicks = block.GetInt64("peacetime_ticks"),
                StagingTicks = block.GetInt64("staging_ticks"),
                WarTicks = block.GetInt64("war_ticks"),
                PeaceTicks = block.GetInt64("peace_ticks")
            };
        }
    }

    /// <summary>
    /// Unity-free combined-arms domain commands produced by the planner. They are routed to
    /// the existing land/navy/air cores by the Mod adapter; the core itself holds no Unity,
    /// wall-clock, random, or LLM dependency.
    /// </summary>
    public sealed class PlannerDomainCommand
    {
        public string Kind = string.Empty;
        public uint UnitId;
        public uint CounterpartyId;
        public uint SiteId;
        public uint EscortUnitId;
        public TileCoord Destination;
        public bool HasDestination;
        public UnitOrder Order = UnitOrder.Hold;
        public long Tick;

        public string Canonical()
        {
            return string.Concat(
                Kind, "|", Tick.ToString(CultureInfo.InvariantCulture), "|",
                UnitId.ToString(CultureInfo.InvariantCulture), "|",
                CounterpartyId.ToString(CultureInfo.InvariantCulture), "|",
                SiteId.ToString(CultureInfo.InvariantCulture), "|",
                EscortUnitId.ToString(CultureInfo.InvariantCulture), "|",
                HasDestination ? Destination.X.ToString(CultureInfo.InvariantCulture) : "_", ",",
                HasDestination ? Destination.Y.ToString(CultureInfo.InvariantCulture) : "_", "|",
                ((byte)Order).ToString(CultureInfo.InvariantCulture));
        }
    }
}
