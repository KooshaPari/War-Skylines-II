using System;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Bridges
{
    /// <summary>
    /// Tracks net Player (PolityId 0) treasury deltas from trade/supply convoys and tribute
    /// so CS2's BudgetApplySystem remains the sole recurring PlayerMoney writer (WarEconomySystem pattern).
    /// </summary>
    public sealed class BudgetUpkeepBridge
    {
        private long _lastSettledPlayerTreasuryMinor;
        private bool _initialized;

        public long PendingVanillaDeltaMinor { get; private set; }

        public void SyncFromWorld(CivisWorldState world)
        {
            if (world == null || !world.Polities.TryGetValue(0, out var player))
            {
                return;
            }

            if (!_initialized)
            {
                _lastSettledPlayerTreasuryMinor = player.TreasuryMinor;
                _initialized = true;
                return;
            }

            long delta = player.TreasuryMinor - _lastSettledPlayerTreasuryMinor;
            if (delta != 0)
            {
                PendingVanillaDeltaMinor = checked(PendingVanillaDeltaMinor + delta);
                _lastSettledPlayerTreasuryMinor = player.TreasuryMinor;
            }
        }

        public long ConsumePendingDeltaMinor()
        {
            long val = PendingVanillaDeltaMinor;
            PendingVanillaDeltaMinor = 0;
            return val;
        }
    }
}
