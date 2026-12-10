using System;
using System.Collections.Concurrent;
using System.Reflection;
using Game;
using Game.Simulation;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.Components;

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
            CivisPersistenceBridge.ActiveState = State;
            SyncDynamicWorldSize();
            Mod.Log.Info("CivisSimulationSystem created checksum=" + State.ComputeStateChecksum());
        }

        protected override void OnUpdate()
        {
            SimulationTicks++;
            State.CurrentTick = SimulationTicks;

            if (SimulationTicks % 24 == 0)
            {
                DiplomacyEngine.AdvanceDay(State, State.GetTileGrid());
            }

            if (SimulationTicks % 256 == 0)
            {
                Mod.Log.Info("heartbeat phase=GameSimulation ticks=" + SimulationTicks);
            }
        }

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
                CivisPersistenceBridge.ActiveState = restored;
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
            if (_simSystem != null)
            {
                if (CivisPersistenceBridge.ActiveState != null && !ReferenceEquals(CivisPersistenceBridge.ActiveState, _simSystem.State))
                {
                    _simSystem.ReplaceState(CivisPersistenceBridge.ActiveState);
                }

                if (_simSystem.State != null)
                {
                    _simSystem.State.EnsurePlayerPolitySeeded();
                    _simSystem.State.Ledger.AssertInvariants();
                    _simSystem.SyncDynamicWorldSize();
                }
            }
        }
    }
}
