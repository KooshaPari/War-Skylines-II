using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    public enum CommandActorKind : byte
    {
        Player = 0,
        Delegate = 1,
        God = 2
    }

    public enum CommandAdmissionStatus : byte
    {
        Accepted = 0,
        Replayed = 1,
        Rejected = 2
    }

    public sealed class CivisCommandEnvelope
    {
        public string Schema = "civitas.p1.command";
        public int Version = 1;
        public string CityId = "civitas.p1:city/metropolis_under_strain";
        public string CommandId = string.Empty;
        public CommandActorKind ActorKind = CommandActorKind.Player;
        public string ActorId = "mayor_0";
        public long ExpectedRevision;
        public long RequestedTick;
        public string Type = string.Empty;
        public string PayloadCanonical = string.Empty;

        // Typed payload properties aligned with docs/civis-mvp/schemas/god_command.schema.json
        public uint SourcePolityId;
        public uint TargetPolityId;
        public uint SiteId;
        public SiteType SiteType = SiteType.AuxBase;
        public uint UnitId;
        public UnitClass UnitClass = UnitClass.Infantry;
        public UnitOrder Order = UnitOrder.Hold;
        public TreatyType TreatyType = TreatyType.Trade;
        public WarGoalType WarGoalType = WarGoalType.AnnexTile;
        public int TradeRatioLoBp = 5000;
        public int TradeRatioHiBp = 5000;
        public int TariffBp;
        public long TributeMinorPerCycle;
        public int CycleTicks;
        public bool MilitaryAccess;
        public bool CivilianTransit;
        public bool AirspaceAccess;
        public bool RadarSharing;
        public bool MutualDefense;
        public DiplomaticState RelationState = DiplomaticState.Cooperative;
        public int RelationStanding;
        public int WarscoreBp;
        public int TileX;
        public int TileY;
        public int AggressionBp = 3000;
        public string PrefabId = "cs2:CityHall01";
        public CasusBelli CasusBelli = CasusBelli.None;
        public string Name = string.Empty;
        public PolityType PolityType = PolityType.Lord;
        public PolityFlags PolityFlags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled;
        public long TreasuryMinor = 50000000;
        public string GoodId = "food";
        public int Quantity = 20;
        public uint DestSiteId;
        public uint ConvoyId;
        public bool IsTradeConvoy;
    }

    public readonly struct CommandAdmissionResult
    {
        public readonly CommandAdmissionStatus Status;
        public readonly string Reason;

        public CommandAdmissionResult(CommandAdmissionStatus status, string reason)
        {
            Status = status;
            Reason = reason;
        }
    }

    /// <summary>
    /// Idempotent command admission aligned with Wsii.P1H.CommandLedger and p1-protocol-v1.schema.json.
    /// </summary>
    public sealed class CivisCommandLedger
    {
        private static readonly HashSet<string> SupportedTypes = new HashSet<string>(StringComparer.Ordinal)
        {
            "god.spawn_polity",
            "god.place_base_site",
            "god.paint_tile",
            "god.spawn_unit",
            "god.whisper_of_war",
            "god.force_peace",
            "god.trigger_rebellion",
            "god.set_relation",
            "god.set_polity_flags",
            "diplomacy.propose_treaty",
            "diplomacy.declare_war",
            "diplomacy.set_warscore",
            "diplomacy.negotiate_peace",
            "logistics.dispatch_convoy",
            "logistics.reroute_convoy",
            "logistics.record_trade_delivery",
            "unit.issue_order"
        };

        private sealed class RecordedCommand
        {
            public readonly string Type;
            public readonly string Payload;

            public RecordedCommand(string type, string payload)
            {
                Type = type;
                Payload = payload;
            }
        }

        private readonly Dictionary<string, RecordedCommand> _seen =
            new Dictionary<string, RecordedCommand>(StringComparer.Ordinal);

        public long Revision { get; private set; }

        public string ExpectedCityId { get; set; } = "civitas.p1:city/metropolis_under_strain";

        public static bool IsSupportedType(string type)
        {
            return !string.IsNullOrEmpty(type) && SupportedTypes.Contains(type);
        }

        public CommandAdmissionResult Admit(CivisCommandEnvelope cmd, long currentTick)
        {
            if (cmd == null)
            {
                return new CommandAdmissionResult(CommandAdmissionStatus.Rejected, "null-command");
            }

            if (!string.Equals(cmd.Schema, "civitas.p1.command", StringComparison.Ordinal))
            {
                return new CommandAdmissionResult(CommandAdmissionStatus.Rejected, "invalid-schema");
            }

            if (cmd.Version != 1)
            {
                return new CommandAdmissionResult(CommandAdmissionStatus.Rejected, "unsupported-version");
            }

            if (!string.Equals(cmd.CityId, ExpectedCityId, StringComparison.Ordinal))
            {
                return new CommandAdmissionResult(CommandAdmissionStatus.Rejected, "city-mismatch");
            }

            if (string.IsNullOrWhiteSpace(cmd.CommandId))
            {
                return new CommandAdmissionResult(CommandAdmissionStatus.Rejected, "missing-id");
            }

            string canonical = string.IsNullOrEmpty(cmd.PayloadCanonical)
                ? BuildCanonicalPayload(cmd)
                : cmd.PayloadCanonical;

            if (_seen.TryGetValue(cmd.CommandId, out var prev))
            {
                if (string.Equals(prev.Type, cmd.Type, StringComparison.Ordinal)
                    && string.Equals(prev.Payload, canonical, StringComparison.Ordinal))
                {
                    return new CommandAdmissionResult(CommandAdmissionStatus.Replayed, "duplicate-id");
                }

                return new CommandAdmissionResult(
                    CommandAdmissionStatus.Rejected,
                    "payload-conflict:" + cmd.CommandId);
            }

            if (!IsSupportedType(cmd.Type))
            {
                return new CommandAdmissionResult(
                    CommandAdmissionStatus.Rejected,
                    "unsupported-type:" + (cmd.Type ?? "<null>"));
            }

            if (cmd.RequestedTick < currentTick)
            {
                return new CommandAdmissionResult(
                    CommandAdmissionStatus.Rejected,
                    "past-tick:" + cmd.RequestedTick + "<" + currentTick);
            }

            if (cmd.ExpectedRevision != Revision)
            {
                return new CommandAdmissionResult(
                    CommandAdmissionStatus.Rejected,
                    "stale-revision:" + cmd.ExpectedRevision);
            }

            _seen[cmd.CommandId] = new RecordedCommand(cmd.Type, canonical);
            Revision++;
            return new CommandAdmissionResult(CommandAdmissionStatus.Accepted, "ok");
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt64("revision", Revision);
            block.WriteString("expected_city_id", ExpectedCityId);
            block.WriteInt32("seen_count", _seen.Count);
            int idx = 0;
            foreach (var kv in _seen)
            {
                string keyPrefix = "cmd_" + idx;
                block.WriteBlock(keyPrefix, b =>
                {
                    b.WriteString("id", kv.Key);
                    b.WriteString("type", kv.Value.Type);
                    b.WriteString("payload", kv.Value.Payload);
                });
                idx++;
            }
        }

        public void LoadFrom(KeyedBlockReader block)
        {
            _seen.Clear();
            Revision = block.GetInt64("revision", 0);
            ExpectedCityId = block.GetString("expected_city_id", ExpectedCityId);
            int count = block.GetInt32("seen_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (block.TryGetBlock("cmd_" + i, out var entry))
                {
                    string id = entry.GetString("id", string.Empty);
                    string type = entry.GetString("type", string.Empty);
                    string payload = entry.GetString("payload", string.Empty);
                    if (!string.IsNullOrEmpty(id))
                    {
                        _seen[id] = new RecordedCommand(type, payload);
                    }
                }
            }
        }

        public static string BuildCanonicalPayload(CivisCommandEnvelope cmd)
        {
            return string.Concat(
                cmd.SourcePolityId.ToString(), "|",
                cmd.TargetPolityId.ToString(), "|",
                cmd.SiteId.ToString(), "|",
                ((byte)cmd.SiteType).ToString(), "|",
                cmd.UnitId.ToString(), "|",
                ((byte)cmd.UnitClass).ToString(), "|",
                ((byte)cmd.Order).ToString(), "|",
                ((byte)cmd.TreatyType).ToString(), "|",
                ((byte)cmd.WarGoalType).ToString(), "|",
                ((byte)cmd.CasusBelli).ToString(), "|",
                cmd.TradeRatioLoBp.ToString(), ",", cmd.TradeRatioHiBp.ToString(), ",",
                cmd.TariffBp.ToString(), "|",
                cmd.TributeMinorPerCycle.ToString(), ",", cmd.CycleTicks.ToString(), "|",
                cmd.MilitaryAccess.ToString(), cmd.CivilianTransit.ToString(),
                cmd.AirspaceAccess.ToString(), cmd.RadarSharing.ToString(), cmd.MutualDefense.ToString(), "|",
                ((byte)cmd.RelationState).ToString(), ",", cmd.RelationStanding.ToString(), "|",
                cmd.WarscoreBp.ToString(), "|",
                cmd.TileX.ToString(), ",", cmd.TileY.ToString(), "|",
                cmd.AggressionBp.ToString(), "|",
                cmd.PrefabId ?? string.Empty, "|",
                cmd.GoodId ?? string.Empty, "|",
                cmd.Quantity.ToString(), "|",
                cmd.DestSiteId.ToString(), "|",
                cmd.ConvoyId.ToString(), "|",
                cmd.IsTradeConvoy ? "1" : "0");
        }
    }
}
