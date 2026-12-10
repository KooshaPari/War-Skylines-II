using System;

namespace Wsii.Civis.Core
{
    public enum CombatLod : byte
    {
        Macro = 0,
        Tactical = 1
    }

    /// <summary>
    /// Authoritative technical state for one land unit. All canonical bp fields (health,
    /// morale, ammo, supply, sub-entity counts) live in UnitGroupState; this struct adds
    /// only integer position, heading, hull internals, cover, suppression and LOD. Switching
    /// LOD never mutates any conserved value.
    /// </summary>
    public sealed class CombatUnitState
    {
        public uint UnitId;
        public uint PolityId;
        public UnitClass Class;
        public CombatPoint Position;
        public CombatPoint Destination;
        public int HeadingIndex;
        public int CoverBp;
        public int FortificationBp;
        public int SuppressionBp;
        public int FiringSignatureBp;
        public long LastFireTick = -1L;
        public bool HullConfigured;
        public HullArmorState Hull;
        public CombatLod Lod = CombatLod.Macro;
        public bool Broken;
        public uint CaptureTargetSiteId;

        public static CombatUnitState FromGroup(UnitGroupState group)
        {
            if (group == null)
            {
                throw new ArgumentNullException(nameof(group));
            }

            CombatPoint pos = CombatPoint.FromTile(group.Tile);
            return new CombatUnitState
            {
                UnitId = group.UnitId,
                PolityId = group.PolityId,
                Class = group.Class,
                Position = pos,
                Destination = pos,
                HeadingIndex = 0,
                CaptureTargetSiteId = 0
            };
        }

        public int EffectiveCoverBp()
        {
            return ContractMath.Clamp(CoverBp + FortificationBp, 0, CombatConstants.MaxUrbanCoverBp +
                CombatConstants.FortificationCoverBp);
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteUInt32("unit_id", UnitId);
            block.WriteUInt32("polity_id", PolityId);
            block.WriteByte("class", (byte)Class);
            block.WriteInt64("x_cm", Position.XCm);
            block.WriteInt64("y_cm", Position.YCm);
            block.WriteInt64("dx_cm", Destination.XCm);
            block.WriteInt64("dy_cm", Destination.YCm);
            block.WriteInt32("heading", HeadingIndex);
            block.WriteInt32("cover_bp", CoverBp);
            block.WriteInt32("fort_bp", FortificationBp);
            block.WriteInt32("suppression_bp", SuppressionBp);
            block.WriteInt32("signature_bp", FiringSignatureBp);
            block.WriteInt64("last_fire", LastFireTick);
            block.WriteBool("hull", HullConfigured);
            if (HullConfigured)
            {
                block.WriteBlock("hull_state", Hull.SaveTo);
            }

            block.WriteByte("lod", (byte)Lod);
            block.WriteBool("broken", Broken);
            block.WriteUInt32("capture_target", CaptureTargetSiteId);
        }

        public static CombatUnitState LoadFrom(KeyedBlockReader block)
        {
            var state = new CombatUnitState
            {
                UnitId = block.GetUInt32("unit_id"),
                PolityId = block.GetUInt32("polity_id"),
                Class = (UnitClass)block.GetByte("class"),
                Position = new CombatPoint(block.GetInt64("x_cm"), block.GetInt64("y_cm")),
                Destination = new CombatPoint(block.GetInt64("dx_cm"), block.GetInt64("dy_cm")),
                HeadingIndex = block.GetInt32("heading", 0),
                CoverBp = block.GetInt32("cover_bp"),
                FortificationBp = block.GetInt32("fort_bp"),
                SuppressionBp = block.GetInt32("suppression_bp"),
                FiringSignatureBp = block.GetInt32("signature_bp"),
                LastFireTick = block.GetInt64("last_fire", -1L),
                HullConfigured = block.GetBool("hull"),
                Lod = (CombatLod)block.GetByte("lod"),
                Broken = block.GetBool("broken"),
                CaptureTargetSiteId = block.GetUInt32("capture_target")
            };
            if (state.HullConfigured && block.TryGetBlock("hull_state", out var hullBlock))
            {
                state.Hull = HullArmorState.LoadFrom(hullBlock);
            }

            return state;
        }
    }

    /// <summary>One observable combat event, kept as integers for deterministic replay.</summary>
    public readonly struct CombatEvent
    {
        public readonly string Type;
        public readonly uint UnitId;
        public readonly uint OtherId;
        public readonly int ValueBp;
        public readonly long Tick;

        public CombatEvent(string type, uint unitId, uint otherId, int valueBp, long tick)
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

    /// <summary>Conserved LOD snapshot: same canonical data at both levels, different detail.</summary>
    public readonly struct CombatLodSnapshot
    {
        public readonly CombatLod Lod;
        public readonly int HealthBp;
        public readonly int MoraleBp;
        public readonly int AmmoBp;
        public readonly int SupplyBp;
        public readonly byte SubEntityCount;
        public readonly byte ActiveSubEntities;
        public readonly int HullHealthBp;

        public CombatLodSnapshot(CombatLod lod, UnitGroupState group, int hullHealthBp)
        {
            Lod = lod;
            HealthBp = group.HealthBp;
            MoraleBp = group.MoraleBp;
            AmmoBp = group.AmmoBp;
            SupplyBp = group.SupplyBp;
            SubEntityCount = group.SubEntityCount;
            ActiveSubEntities = group.ActiveSubEntities;
            HullHealthBp = hullHealthBp;
        }

        public bool Conserves(CombatLodSnapshot other)
        {
            return HealthBp == other.HealthBp && MoraleBp == other.MoraleBp
                && AmmoBp == other.AmmoBp && SupplyBp == other.SupplyBp
                && SubEntityCount == other.SubEntityCount
                && ActiveSubEntities == other.ActiveSubEntities
                && HullHealthBp == other.HullHealthBp;
        }
    }
}
