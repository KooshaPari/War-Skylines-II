using System;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Unity-free ECS-facing Polity component. Variable-length state (name, owned tiles,
    /// ledger accounts, FIFO lots) stays in CivisWorldState keyed by PolityId.
    /// Entity references are stable numeric ids; 0 means "no entity".
    /// </summary>
    public struct PolityData
    {
        public uint PolityId;
        public PolityType Type;
        public uint HqSiteEntity;
        public long TreasuryMinor;
        public int AggressionBp;
        public int LegitimacyMilli;
        public int UnrestMilli;
        public int CohesionMilli;
        public uint ColorRgba;
        public PolityFlags Flags;
        public uint CultureSeed;

        public const uint NoEntity = 0;

        public static PolityData FromState(PolityState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            return new PolityData
            {
                PolityId = state.PolityId,
                Type = state.Type,
                HqSiteEntity = state.HqSiteId,
                TreasuryMinor = state.TreasuryMinor,
                AggressionBp = state.AggressionBp,
                LegitimacyMilli = state.LegitimacyMilli,
                UnrestMilli = state.UnrestMilli,
                CohesionMilli = state.CohesionMilli,
                ColorRgba = ColorHex.ToRgba(state.ColorHex),
                Flags = state.Flags,
                CultureSeed = state.CultureSeed
            };
        }

        public void ApplyTo(PolityState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            state.Type = Type;
            state.HqSiteId = HqSiteEntity;
            state.TreasuryMinor = TreasuryMinor;
            state.AggressionBp = AggressionBp;
            state.LegitimacyMilli = LegitimacyMilli;
            state.UnrestMilli = UnrestMilli;
            state.CohesionMilli = CohesionMilli;
            state.ColorHex = ColorHex.FromRgba(ColorRgba);
            state.Flags = Flags;
            state.CultureSeed = CultureSeed;
        }
    }

    /// <summary>
    /// Unity-free ECS-facing BaseSite component. World geometry uses core Vec3/TileCoord
    /// rather than Unity float3/int2 so the same type compiles in net9 tests and net48 Mod.
    /// </summary>
    public struct BaseSiteData
    {
        public uint SiteId;
        public SiteType Type;
        public uint OwnerPolityId;
        public TileCoord TileCoord;
        public Vec3 WorldPosition;
        public int HealthBp;
        public int MaxHealth;
        public int SupplyLevelBp;
        public int CaptureProgressBp;
        public uint CapturingPolityId;
        public uint LinkedCs2Building;
        public uint ParentDistrict;
        public byte GarrisonCap;

        public const uint NoEntity = 0;
        public const uint NoCapturer = uint.MaxValue;

        public static BaseSiteData FromState(BaseSiteState state)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            return new BaseSiteData
            {
                SiteId = state.SiteId,
                Type = state.Type,
                OwnerPolityId = state.OwnerPolityId,
                TileCoord = state.Tile,
                WorldPosition = state.WorldPosition,
                HealthBp = state.HealthBp,
                MaxHealth = state.MaxHealth,
                SupplyLevelBp = state.SupplyLevelBp,
                CaptureProgressBp = state.CaptureProgressBp,
                CapturingPolityId = state.CapturingPolityId,
                GarrisonCap = state.GarrisonCap
            };
        }
    }

    /// <summary>
    /// 6-digit RGB hex conversion helper. No 8-digit alpha for Coherent Chrome-49 safety.
    /// </summary>
    public static class ColorHex
    {
        public static uint ToRgba(string hex)
        {
            string value = hex ?? string.Empty;
            if (value.Length != 7 || value[0] != '#' ||
                !byte.TryParse(value.Substring(1, 2), System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out byte r) ||
                !byte.TryParse(value.Substring(3, 2), System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out byte g) ||
                !byte.TryParse(value.Substring(5, 2), System.Globalization.NumberStyles.HexNumber,
                    System.Globalization.CultureInfo.InvariantCulture, out byte b))
            {
                return 0u;
            }

            return (uint)((r << 16) | (g << 8) | b);
        }

        public static string FromRgba(uint rgba)
        {
            return "#" +
                ((rgba >> 16) & 0xFF).ToString("X2", System.Globalization.CultureInfo.InvariantCulture) +
                ((rgba >> 8) & 0xFF).ToString("X2", System.Globalization.CultureInfo.InvariantCulture) +
                (rgba & 0xFF).ToString("X2", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
