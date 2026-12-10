using System.Collections.Concurrent;
using Game;
using Unity.Mathematics;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Authoritative simulation clock and in-memory CivisWorldState host running at GameSimulation.
    /// </summary>
    public sealed partial class CivisSimulationSystem : GameSystemBase
    {
        public CivisWorldState State { get; private set; }
        public long SimulationTicks { get; private set; }

        protected override void OnCreate()
        {
            base.OnCreate();
            State = new CivisWorldState();
            Mod.Log.Info("CivisSimulationSystem created checksum=" + State.ComputeStateChecksum());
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
            _simSystem.State.Ledger.AssertInvariants();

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
