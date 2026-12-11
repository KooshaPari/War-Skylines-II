using Game;
using Wsii.Civis.Core;
using Wsii.Civis.Core.Naval;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Maintains the WaterNavGrid synced to CivisWorldState.GridDimension and advances
    /// standing naval & amphibious units during SystemUpdatePhase.GameSimulation.
    /// </summary>
    public sealed partial class CivisNavalSystem : GameSystemBase
    {
        private CivisSimulationSystem _simSystem;
        private WaterNavGrid _waterGrid;

        public WaterNavGrid WaterGrid => _waterGrid;

        protected override void OnCreate()
        {
            base.OnCreate();
            _simSystem = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
            int dim = _simSystem != null && _simSystem.State != null ? _simSystem.State.GridDimension : 23;
            _waterGrid = new WaterNavGrid(dim, dim, new DeepWaterDepthField(),
                new OpenShorelineSampler(), NavalConstants.CellSizeCm);
        }

        protected override void OnUpdate()
        {
            if (_simSystem == null || _simSystem.State == null)
            {
                return;
            }

            CivisWorldState world = _simSystem.State;
            if (_waterGrid == null || _waterGrid.Width != world.GridDimension
                || _waterGrid.Height != world.GridDimension)
            {
                _waterGrid = new WaterNavGrid(world.GridDimension, world.GridDimension,
                    new DeepWaterDepthField(), new OpenShorelineSampler(), NavalConstants.CellSizeCm);
            }

            foreach (var unit in world.Units.Values)
            {
                if (unit.Domain != Domain.Sea || unit.HealthBp <= 0)
                {
                    continue;
                }

                if (unit.Order == UnitOrder.RTB && world.Sites.TryGetValue(unit.HomeSiteId, out var home))
                {
                    unit.WorldPosition = LandCombatEngine.ComputeDirectDriveStep(
                        unit.WorldPosition,
                        home.WorldPosition,
                        stepMeters: 20f,
                        isBlocked: null);
                }
            }
        }
    }
}
