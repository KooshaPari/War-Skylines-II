using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core.Naval
{
    public sealed class NavalException : InvalidOperationException
    {
        public readonly string Code;

        public NavalException(string code, string message) : base(message)
        {
            Code = code ?? string.Empty;
        }
    }

    /// <summary>One accepted naval command. Values are integers; no floats cross the boundary.</summary>
    public sealed class NavalCommand
    {
        public uint UnitId;
        public long Tick;
        public NavalCellCoord DestinationCell;
        public bool HasDestination;
        public bool Fire;
        public bool Ngfs;
        public bool Sam;
        public uint TargetUnitId;
        public uint TargetSiteId;
        public bool Embark;
        public uint EmbarkUnitId;
        public bool Disembark;
        public bool Beach;
    }

    /// <summary>Deterministic per-tick tally of naval actions and conserved quantities.</summary>
    public sealed class NavalTickResult
    {
        public long Tick;
        public int Moves;
        public int DraftDenials;
        public int NgfsShots;
        public int SamShots;
        public int GunShots;
        public int Embarks;
        public int Disembarks;
        public int Beaches;
        public int Sunk;
        public int RtbOrders;
        public long UpkeepMinor;
    }

    /// <summary>One observable naval event, replayable as integers.</summary>
    public readonly struct NavalEvent
    {
        public readonly string Type;
        public readonly uint UnitId;
        public readonly uint OtherId;
        public readonly int ValueBp;
        public readonly long Tick;

        public NavalEvent(string type, uint unitId, uint otherId, int valueBp, long tick)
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

    /// <summary>
    /// Authoritative technical state for one naval unit. Conserved health/morale/ammo/supply
    /// and sub-entity counts live in the canonical UnitGroupState; this adds navigation,
    /// beach/disembark state, NGFS/SAM cooldowns, and carrier wing identity.
    /// </summary>
    public sealed class NavalUnitState
    {
        public uint UnitId;
        public uint PolityId;
        public UnitClass Class;
        public CombatPoint Position;
        public NavalCellCoord Cell;
        public NavalCellCoord? DestinationCell;
        public List<NavalCellCoord> Route = new List<NavalCellCoord>();
        public int RouteIndex;
        public long LastNgfsTick = -1L;
        public long LastSamTick = -1L;
        public long LastGunTick = -1L;
        public bool Beached;
        public bool Sunk;
        public bool Rtb;
        public uint EmbarkedUnitId;
        public int WingCount;
        public int FiringSignatureBp;

        public static NavalUnitState FromGroup(UnitGroupState group, WaterNavGrid grid)
        {
            if (group == null || grid == null)
            {
                throw new ArgumentNullException(group == null ? "group" : "grid");
            }

            CombatPoint position = CombatPoint.FromTile(group.Tile);
            return new NavalUnitState
            {
                UnitId = group.UnitId,
                PolityId = group.PolityId,
                Class = group.Class,
                Position = position,
                Cell = grid.CellOf(position),
                EmbarkedUnitId = group.EmbarkedUnitId
            };
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteUInt32("unit_id", UnitId);
            block.WriteUInt32("polity_id", PolityId);
            block.WriteByte("class", (byte)Class);
            block.WriteInt64("x_cm", Position.XCm);
            block.WriteInt64("y_cm", Position.YCm);
            block.WriteInt32("cell_x", Cell.X);
            block.WriteInt32("cell_y", Cell.Y);
            block.WriteBool("has_dest", DestinationCell.HasValue);
            block.WriteInt32("dest_x", DestinationCell.HasValue ? DestinationCell.Value.X : 0);
            block.WriteInt32("dest_y", DestinationCell.HasValue ? DestinationCell.Value.Y : 0);
            block.WriteInt32("route_index", RouteIndex);
            block.WriteInt32("route_count", Route.Count);
            for (int i = 0; i < Route.Count; i++)
            {
                block.WriteInt32("rx_" + i, Route[i].X);
                block.WriteInt32("ry_" + i, Route[i].Y);
            }

            block.WriteInt64("last_ngfs", LastNgfsTick);
            block.WriteInt64("last_sam", LastSamTick);
            block.WriteInt64("last_gun", LastGunTick);
            block.WriteBool("beached", Beached);
            block.WriteBool("sunk", Sunk);
            block.WriteBool("rtb", Rtb);
            block.WriteUInt32("embarked", EmbarkedUnitId);
            block.WriteInt32("wing", WingCount);
            block.WriteInt32("signature_bp", FiringSignatureBp);
        }

        public static NavalUnitState LoadFrom(KeyedBlockReader block)
        {
            var result = new NavalUnitState
            {
                UnitId = block.GetUInt32("unit_id"),
                PolityId = block.GetUInt32("polity_id"),
                Class = (UnitClass)block.GetByte("class"),
                Position = new CombatPoint(block.GetInt64("x_cm"), block.GetInt64("y_cm")),
                Cell = new NavalCellCoord(block.GetInt32("cell_x"), block.GetInt32("cell_y")),
                RouteIndex = block.GetInt32("route_index", 0),
                LastNgfsTick = block.GetInt64("last_ngfs", -1L),
                LastSamTick = block.GetInt64("last_sam", -1L),
                LastGunTick = block.GetInt64("last_gun", -1L),
                Beached = block.GetBool("beached"),
                Sunk = block.GetBool("sunk"),
                Rtb = block.GetBool("rtb"),
                EmbarkedUnitId = block.GetUInt32("embarked"),
                WingCount = block.GetInt32("wing"),
                FiringSignatureBp = block.GetInt32("signature_bp", 0)
            };
            if (block.GetBool("has_dest"))
            {
                result.DestinationCell = new NavalCellCoord(block.GetInt32("dest_x"), block.GetInt32("dest_y"));
            }

            int count = block.GetInt32("route_count", 0);
            for (int i = 0; i < count; i++)
            {
                result.Route.Add(new NavalCellCoord(block.GetInt32("rx_" + i), block.GetInt32("ry_" + i)));
            }

            return result;
        }
    }
}
