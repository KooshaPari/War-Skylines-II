using Game;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.Bridges;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Advances on-map Airbase/Carrier air wings during SystemUpdatePhase.GameSimulation:
    /// flies RTB sorties back to their physical Airfield/Carrier, consumes FIFO air_munitions
    /// and fuel to rearm cleanly, and initializes WsiiExtensionBridge ROE integration.
    /// </summary>
    public sealed partial class CivisAirbaseSystem : GameSystemBase
    {
        private CivisSimulationSystem _simSystem;
        private WsiiExtensionBridge _wsiiBridge;

        public WsiiExtensionBridge WsiiBridge => _wsiiBridge;

        protected override void OnCreate()
        {
            base.OnCreate();
            _simSystem = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
            _wsiiBridge = new WsiiExtensionBridge();
            _wsiiBridge.ProbeOnce();
        }

        protected override void OnUpdate()
        {
            if (_simSystem == null || _simSystem.State == null)
            {
                return;
            }

            CivisWorldState world = _simSystem.State;
            foreach (var unit in world.Units.Values)
            {
                if (unit.Domain != Domain.Air || unit.HealthBp <= 0)
                {
                    continue;
                }

                if (unit.Order != UnitOrder.RTB)
                {
                    continue;
                }

                Vec3 homePos;
                if (world.Sites.TryGetValue(unit.HomeSiteId, out var airfield)
                    && airfield.HealthBp > 0)
                {
                    homePos = airfield.WorldPosition;
                }
                else if (world.Units.TryGetValue(unit.HomeSiteId, out var carrier)
                    && carrier.Class == UnitClass.Carrier
                    && carrier.HealthBp > 0)
                {
                    homePos = carrier.WorldPosition;
                }
                else
                {
                    continue;
                }

                unit.WorldPosition = LandCombatEngine.ComputeDirectDriveStep(
                    unit.WorldPosition,
                    homePos,
                    stepMeters: 60f,
                    isBlocked: null);

                float dx = unit.WorldPosition.X - homePos.X;
                float dz = unit.WorldPosition.Z - homePos.Z;
                if ((dx * dx) + (dz * dz) <= 3600f)
                {
                    AirCombatEngine.ExecuteAirRtbAndRearm(world, unit.UnitId);
                }
            }
        }
    }
}
