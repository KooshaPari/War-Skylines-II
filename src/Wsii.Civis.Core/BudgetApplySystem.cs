using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Unity-free port of the WSII WarEconomySystem -> Game.Simulation.BudgetApplySystem
    /// upkeep bridge pattern. The Mod registers a virtual service-upkeep ledger entry and
    /// runs this system after BudgetApplySystem so the vanilla budget panel stays consistent.
    /// BudgetApplySystem owns the recurring PlayerMoney write; Civis only posts integer
    /// minor-unit changes to its own double-entry ledger and reports the native delta.
    /// </summary>
    public sealed class CivisBudgetApplySystem
    {
        private readonly CivisLedger _ledger;

        public CivisBudgetApplySystem(CivisLedger ledger)
        {
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        }

        /// <summary>
        /// Applies one civil upkeep cycle. Every amount is integer minor units; bp factors
        /// use a single integer floor at the p1r boundary. Returns the net delta posted to
        /// the player's operating fund (negative = upkeep, positive = revenue).
        /// </summary>
        public long ApplyUpkeep(
            string ownerId,
            long baseUpkeepMinor,
            long standingPayrollMinor,
            long siteUpkeepMinor,
            long tradeRevenueMinor,
            int serviceLevelBp,
            long tick,
            string memo)
        {
            if (string.IsNullOrWhiteSpace(ownerId))
            {
                throw new LedgerException("OwnerId must be non-empty.");
            }
            if (baseUpkeepMinor < 0L || standingPayrollMinor < 0L || siteUpkeepMinor < 0L || tradeRevenueMinor < 0L)
            {
                throw new LedgerException("Upkeep inputs must be non-negative.");
            }

            long fundedBase = CivisMoney.ApplyBp(baseUpkeepMinor, ContractMath.Clamp(serviceLevelBp, 0, CivisConstants.BasisPointsMax));
            long totalUpkeep = checked(fundedBase + standingPayrollMinor + siteUpkeepMinor);
            long operating = checked(tradeRevenueMinor - totalUpkeep);

            // fund/operating is an asset: posting it as the asset side never allows a
            // negative fund balance, matching p1r's non-negative-asset invariant.
            if (operating < 0L)
            {
                long deficit = -operating;

                long fromOperating = Math.Min(_ledger.Balance(ownerId, "fund/operating"), deficit);
                if (fromOperating > 0L)
                {
                    _ledger.Post(ownerId, "expense", "fund/operating", fromOperating,
                        "upkeep:operating:" + memo, tick);
                    deficit -= fromOperating;
                }

                long fromEmergency = Math.Min(_ledger.Balance(ownerId, "fund/emergency"), deficit);
                if (fromEmergency > 0L)
                {
                    _ledger.Post(ownerId, "expense", "fund/emergency", fromEmergency,
                        "upkeep:emergency:" + memo, tick);
                    deficit -= fromEmergency;
                }

                if (deficit > 0L)
                {
                    _ledger.Post(ownerId, "expense", "cash", deficit,
                        "upkeep:cash:" + memo, tick);
                }
            }
            else if (operating > 0L)
            {
                _ledger.Post(ownerId, "fund/operating", "revenue", operating,
                    "upkeep:surplus:" + memo, tick);
            }

            return operating;
        }

        /// <summary>
        /// Derives the recurring virtual-service line the Mod publishes to the vanilla
        /// budget system. Native write stays with BudgetApplySystem; this is advisory.
        /// </summary>
        public static long NativeServiceDeltaMinor(
            long baseUpkeepMinor,
            long standingPayrollMinor,
            long siteUpkeepMinor,
            long tradeRevenueMinor,
            int serviceLevelBp)
        {
            long fundedBase = CivisMoney.ApplyBp(baseUpkeepMinor,
                ContractMath.Clamp(serviceLevelBp, 0, CivisConstants.BasisPointsMax));
            return checked(tradeRevenueMinor - fundedBase - standingPayrollMinor - siteUpkeepMinor);
        }
    }

    /// <summary>
    /// Upkeep inputs extracted from authoritative world state. No Unity types are used.
    /// </summary>
    public sealed class CivisUpkeepInputs
    {
        public long BaseUpkeepMinor;
        public long StandingPayrollMinor;
        public long SiteUpkeepMinor;
        public long TradeRevenueMinor;
        public int ServiceLevelBp = CivisConstants.BasisPointsMax;
    }
}
