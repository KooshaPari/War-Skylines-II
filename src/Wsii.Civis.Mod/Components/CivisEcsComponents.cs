using Colossal.Serialization.Entities;
using Unity.Entities;
using Unity.Mathematics;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.Persistence;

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

    /// <summary>
    /// Singleton bridge holding the live CivisWorldState reference for ISerializable persistence
    /// and PostLoadValidationSystem rehydration.
    /// </summary>
    public static class CivisPersistenceBridge
    {
        public static CivisWorldState ActiveState { get; set; } = new CivisWorldState();
    }

    /// <summary>
    /// Attached to the Civis singleton entity so CS2 save/load persists unbounded Polities,
    /// BaseSites, Treaties, Relations, Units, and double-entry Ledger postings via KeyedCodec.
    /// </summary>
    public struct CivisPersistenceState : IComponentData, ISerializable
    {
        public int SchemaVersion;

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            SchemaVersion = CivisConstants.SaveFormatVersion;
            CivisWorldState state = CivisPersistenceBridge.ActiveState ?? new CivisWorldState();
            state.Save(new ColossalKeyedWriter(writer));
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            CivisWorldState restored = CivisWorldState.Load(new ColossalKeyedReader(reader));
            SchemaVersion = CivisConstants.SaveFormatVersion;
            CivisPersistenceBridge.ActiveState = restored;
        }
    }
}
