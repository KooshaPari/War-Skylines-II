using Game;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.Bridges;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Advances physical Supply & Trade convoys, spoilage, and BudgetUpkeepBridge settlement
    /// during SystemUpdatePhase.GameSimulation.
    /// </summary>
    public sealed partial class CivisConvoySystem : GameSystemBase
    {
        private CivisSimulationSystem _simSystem;
        private readonly BudgetUpkeepBridge _budgetBridge = new BudgetUpkeepBridge();

        public BudgetUpkeepBridge BudgetBridge => _budgetBridge;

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
            ConvoyService.AdvanceTick(world);

            if (world.CurrentTick % 24 == 0)
            {
                world.Inventory.AdvanceSpoilage(world.Ledger, world.CurrentTick, coldChainAvailable: true);
                world.AssertAllInvariants();
            }

            _budgetBridge.SyncFromWorld(world);
        }
    }
}
