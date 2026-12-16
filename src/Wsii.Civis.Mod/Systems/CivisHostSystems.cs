using System;
using System.Collections.Concurrent;
using System.Reflection;
using Colossal.Serialization.Entities;
using Game;
using Game.Simulation;
using Unity.Mathematics;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.Persistence;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Authoritative simulation clock and in-memory CivisWorldState host running at GameSimulation.
    /// Persists full Civis state natively via IDefaultSerializable and ColossalFramedCodec.
    /// </summary>
    public sealed partial class CivisSimulationSystem : GameSystemBase, IDefaultSerializable
    {
        public CivisWorldState State { get; private set; }
        public long SimulationTicks { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            State = new CivisWorldState();
            SyncDynamicWorldSize();
            Mod.Log.Info("CivisSimulationSystem created checksum=" + State.ComputeStateChecksum());
        }

        public void SetDefaults(Context context)
        {
            State = new CivisWorldState();
            SimulationTicks = 0;
            SyncDynamicWorldSize();
        }

        public void Serialize<TWriter>(TWriter writer) where TWriter : IWriter
        {
            ColossalFramedCodec.WriteFramed(writer, State ?? new CivisWorldState());
        }

        public void Deserialize<TReader>(TReader reader) where TReader : IReader
        {
            try
            {
                CivisWorldState restored = ColossalFramedCodec.ReadFramed(reader);
                State = restored;
                SimulationTicks = restored.CurrentTick;
            }
            catch (Exception ex)
            {
                Mod.Log.Error(ex, "CivisSimulationSystem Deserialize fallback to defaults");
                State = new CivisWorldState();
                SimulationTicks = 0;
            }
        }

        protected override void OnUpdate()
        {
            SimulationTicks++;
            State.CurrentTick = SimulationTicks;

            // WBS 2.1: run the deterministic 4-signal diplomacy cadence on its integer tick.
            if (SimulationTicks % CivisConstants.DiplomacyCadenceTicks == 0)
            {
                State.RunDiplomacyCadence();
            }

            if (SimulationTicks % 256 == 0)
            {
                Mod.Log.Info("heartbeat phase=GameSimulation ticks=" + SimulationTicks);
            }
        }

        /// <summary>Folded in from main: sample TerrainSystem.worldSize for MapExt2-scaled maps.
        /// Falls back to the canonical 14336m default when the game API is unavailable.</summary>
        internal void SyncDynamicWorldSize()
        {
            try
            {
                TerrainSystem terrain = World.GetExistingSystemManaged<TerrainSystem>();
                if (terrain != null)
                {
                    PropertyInfo prop = typeof(TerrainSystem).GetProperty("worldSize", BindingFlags.Public | BindingFlags.Instance);
                    FieldInfo field = prop == null ? typeof(TerrainSystem).GetField("worldSize", BindingFlags.Public | BindingFlags.Instance) : null;
                    object raw = prop != null ? prop.GetValue(terrain) : (field != null ? field.GetValue(terrain) : null);
                    if (raw != null)
                    {
                        PropertyInfo xProp = raw.GetType().GetProperty("x");
                        FieldInfo xField = xProp == null ? raw.GetType().GetField("x") : null;
                        object xVal = xProp != null ? xProp.GetValue(raw) : (xField != null ? xField.GetValue(raw) : raw);
                        float meters = Convert.ToSingle(xVal);
                        if (meters > 100f)
                        {
                            State.WorldSizeMeters = meters;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Keep default 14336m when TerrainSystem is unavailable.
            }
        }

        internal void ReplaceState(CivisWorldState restored)
        {
            if (restored != null)
            {
                State = restored;
                SimulationTicks = restored.CurrentTick;
            }
        }
    }

    /// <summary>
    /// Drains queued WorldBox God / Player commands during ModificationEnd so commands work
    /// safely even when the CS2 simulation is paused (Axiom 14).
    /// </summary>
    public sealed partial class CivisCommandBarrierSystem : GameSystemBase
    {
        private readonly ConcurrentQueue<CivisCommandEnvelope> _pending =
            new ConcurrentQueue<CivisCommandEnvelope>();

        private CivisSimulationSystem _simSystem;

        public long ModificationEndTicks { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            _simSystem = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
        }

        public void Enqueue(CivisCommandEnvelope command)
        {
            if (command != null)
            {
                _pending.Enqueue(command);
            }
        }

        protected override void OnUpdate()
        {
            ModificationEndTicks++;
            while (_pending.TryDequeue(out var cmd))
            {
                _simSystem.State.AdmitAndApply(cmd);
            }
        }
    }

    /// <summary>
    /// Validates restored CivisWorldState invariants (ledger zero-sum, non-negative assets)
    /// after save deserialization.
    /// </summary>
    public sealed partial class CivisPostLoadValidationSystem : GameSystemBase
    {
        private CivisSimulationSystem _simSystem;

        protected override void OnCreate()
        {
            base.OnCreate();
            _simSystem = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
        }

        protected override void OnUpdate()
        {
            if (_simSystem == null || _simSystem.State == null)
            {
                return;
            }

            _simSystem.State.EnsurePlayerPolitySeeded();
            _simSystem.State.AssertAllInvariants();
            _simSystem.SyncDynamicWorldSize();

            var terrain = World.GetOrCreateSystemManaged<TerrainSystem>();
            var grid = WorldGrid.FromTerrain(new GameTerrainWorldSize(terrain.worldSize));
            var findings = PostLoadValidation.Validate(_simSystem.State, grid);
            foreach (var finding in findings)
            {
                if (finding.Error)
                {
                    Mod.Log.Error("Civis post-load " + finding.Code + ": " + finding.Message);
                }
            }
        }

        private sealed class GameTerrainWorldSize : ITerrainWorldSize
        {
            private readonly float2 _worldSize;

            public GameTerrainWorldSize(float2 worldSize)
            {
                _worldSize = worldSize;
            }

            public int Width { get { return GridAxis(_worldSize.x); } }
            public int Height { get { return GridAxis(_worldSize.y); } }

            private static int GridAxis(float worldExtent)
            {
                if (float.IsNaN(worldExtent) || float.IsInfinity(worldExtent) || worldExtent <= 0f)
                {
                    return 0;
                }

                float tiles = worldExtent /
                    (CivisConstants.VanillaWorldSizeMeters / (float)WorldGrid.DefaultWidth);
                return System.Math.Max(1, (int)System.Math.Round(tiles));
            }
        }
    }
}
