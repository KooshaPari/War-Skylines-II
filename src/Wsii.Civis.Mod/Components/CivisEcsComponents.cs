using Unity.Entities;
using Unity.Mathematics;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Components
{
    public struct PolityData : IComponentData
    {
        public uint PolityId;
        public PolityType Type;
        public Entity HqSiteEntity;
        public long TreasuryMinor;
        public int AggressionBp;
        public int LegitimacyMilli;
        public int UnrestMilli;
        public int CohesionMilli;
        public PolityFlags Flags;
        public uint CultureSeed;
    }

    public struct BaseSiteData : IComponentData
    {
        public uint SiteId;
        public SiteType Type;
        public uint OwnerPolityId;
        public int TileX;
        public int TileY;
        public float3 WorldPosition;
        public int HealthBp;
        public int MaxHealth;
        public int SupplyLevelBp;
        public int CaptureProgressBp;
        public uint CapturingPolityId;
        public byte GarrisonCap;
    }
}
