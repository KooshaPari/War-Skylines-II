using Game;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Runs rule-symmetric autonomous Lord AI planning every 60 simulation ticks
    /// and bounds transient event/convoy history for continuous long-term saves.
    /// </summary>
    public sealed partial class CivisLordAiSystem : GameSystemBase
    {
        private const int EvaluationIntervalTicks = 60;
        private CivisSimulationSystem _simSystem;
        private long _lastEvaluatedTick = -1;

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

            CivisWorldState world = _simSystem.State;
            if (_lastEvaluatedTick >= 0 && (world.CurrentTick - _lastEvaluatedTick) < EvaluationIntervalTicks)
            {
                return;
            }

            _lastEvaluatedTick = world.CurrentTick;
            LordAiPlanner.EvaluateAll(world, world.GetTileGrid());
            world.PruneTransientState();
        }
    }
}
