using Game;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Advances standing Land units (Infantry CaptureSite progression, RTB movement and rearm
    /// at physical HomeSite) during SystemUpdatePhase.GameSimulation.
    /// </summary>
    public sealed partial class CivisLandCombatSystem : GameSystemBase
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

            CivisWorldState world = _simSystem.State;
            foreach (var unit in world.Units.Values)
            {
                if (unit.Domain != Domain.Land || unit.HealthBp <= 0)
                {
                    continue;
                }

                if (unit.Order == UnitOrder.RTB && world.Sites.TryGetValue(unit.HomeSiteId, out var home))
                {
                    unit.WorldPosition = LandCombatEngine.ComputeDirectDriveStep(
                        unit.WorldPosition,
                        home.WorldPosition,
                        stepMeters: 25f,
                        isBlocked: null);

                    float dx = unit.WorldPosition.X - home.WorldPosition.X;
                    float dz = unit.WorldPosition.Z - home.WorldPosition.Z;
                    if ((dx * dx) + (dz * dz) <= 900f && ConvoyService.CanSiteSpawnOrRearm(world, home.SiteId))
                    {
                        unit.MoraleBp = ContractMath.Clamp(unit.MoraleBp + 500, 0, CivisConstants.BasisPointsMax);
                        unit.AmmoBp = CivisConstants.BasisPointsMax;
                        if (unit.MoraleBp >= 8000)
                        {
                            unit.Order = UnitOrder.Hold;
                        }
                    }
                }
            }
        }
    }
}
