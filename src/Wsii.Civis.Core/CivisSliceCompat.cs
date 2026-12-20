using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Reconciliation bridge: main-slice inventory API surface layered over the canonical
    /// CivisStore. Canonical types remain authoritative; these adapters translate main's
    /// physical-site lot vocabulary onto canonical CivisLot fields so ConvoyService and
    /// slice-2/3/4 tests keep working without a second inventory implementation.
    /// </summary>
    public static class CivisStoreSliceAdapters
    {
        private static readonly HashSet<string> CombatSupplyGoods = new HashSet<string>(StringComparer.Ordinal)
        {
            "food", "fuel", "small_arms_ammo", "heavy_ordnance", "air_munitions"
        };

        public static bool IsKnownGood(string goodId)
        {
            return !string.IsNullOrEmpty(goodId) && new CivisGoodsCatalog().Contains(goodId);
        }

        public static GoodSpec GetGoodSpec(string goodId)
        {
            var catalog = new CivisGoodsCatalog();
            if (string.IsNullOrEmpty(goodId) || !catalog.Contains(goodId))
            {
                throw new InvalidOperationException("Unknown good_id: " + (goodId ?? "<null>"));
            }

            var def = catalog.Get(goodId);
            return new GoodSpec(
                def.Id,
                def.MassKg,
                def.BasePriceMinor,
                ToStorageClass(def.StorageClass),
                string.Equals(def.StorageClass, "cold", StringComparison.Ordinal),
                string.Equals(def.Id, "food", StringComparison.Ordinal) ? CivisInventoryRules.FoodExpiryTicks : 0);
        }

        private static StorageClass ToStorageClass(string canonicalClass)
        {
            switch (canonicalClass)
            {
                case "fuel": return StorageClass.Fuel;
                case "cold": return StorageClass.Cold;
                case "controlled":
                case "electronics": return StorageClass.Controlled;
                case "construction":
                case "heavy": return StorageClass.Ordnance;
                default: return StorageClass.Dry;
            }
        }

        /// <summary>main's AddLot(owner, custodian, siteId, good, qty, cost, tick, lotId).</summary>
        public static CivisLot AddLot(this CivisStore store, string ownerId, string custodianId,
            uint siteId, string goodId, int quantity, long unitCostMinor, long receiptTick, string lotId = null)
        {
            return store.Add(ownerId, custodianId, "site:" + siteId, goodId,
                quantity, unitCostMinor, receiptTick);
        }

        public static int QuantityAtSite(this CivisStore store, uint siteId, string goodId)
        {
            string location = "site:" + siteId;
            long total = 0L;
            foreach (var lot in store.Lots)
            {
                if (string.Equals(lot.LocationId, location, StringComparison.Ordinal)
                    && string.Equals(lot.ResourceId, goodId, StringComparison.Ordinal))
                {
                    total += lot.Quantity;
                }
            }
            return (int)total;
        }

        public static int ComputeSiteSupplyLevelBp(this CivisStore store, uint siteId, int targetUnits = 200)
        {
            if (targetUnits <= 0) return 0;
            string location = "site:" + siteId;
            long units = 0L;
            foreach (var lot in store.Lots)
            {
                if (string.Equals(lot.LocationId, location, StringComparison.Ordinal)
                    && CombatSupplyGoods.Contains(lot.ResourceId))
                {
                    units += lot.Quantity;
                }
            }
            return ContractMath.Clamp((int)((units * CivisConstants.BasisPointsMax) / targetUnits),
                0, CivisConstants.BasisPointsMax);
        }

        /// <summary>Atomic FIFO consumption with main's out parameters, over canonical lots.</summary>
        public static bool ConsumeFifo(this CivisStore store, string ownerId, uint siteId, string goodId,
            int quantity, out List<InventoryLot> consumedSlices, out long totalCostMinor)
        {
            consumedSlices = new List<InventoryLot>();
            totalCostMinor = 0L;
            if (quantity <= 0) return false;
            string location = "site:" + siteId;
            var chosen = new List<CivisLot>();
            long available = 0L;
            foreach (var lot in store.Lots)
            {
                if (lot.Quantity > 0L
                    && string.Equals(lot.OwnerId, ownerId, StringComparison.Ordinal)
                    && string.Equals(lot.LocationId, location, StringComparison.Ordinal)
                    && string.Equals(lot.ResourceId, goodId, StringComparison.Ordinal))
                {
                    chosen.Add(lot);
                    available += lot.Quantity;
                }
            }
            if (available < quantity) return false;
            chosen.Sort((a, b) =>
            {
                int cmp = a.ReceiptTick.CompareTo(b.ReceiptTick);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.Id, b.Id);
            });
            long remaining = quantity;
            foreach (var lot in chosen)
            {
                if (remaining <= 0L) break;
                long take = Math.Min(remaining, lot.Quantity);
                lot.Quantity -= take;
                remaining -= take;
                long sliceCost = checked(take * lot.UnitCostMinor);
                totalCostMinor = checked(totalCostMinor + sliceCost);
                consumedSlices.Add(new InventoryLot
                {
                    LotId = lot.Id,
                    OwnerId = lot.OwnerId,
                    CustodianId = lot.CustodianId,
                    SiteId = siteId,
                    GoodId = lot.ResourceId,
                    Quantity = (int)take,
                    UnitCostMinor = lot.UnitCostMinor,
                    ReceiptTick = lot.ReceiptTick,
                    AgeTicks = lot.AgeTicks,
                    WarmAgeTicks = lot.WarmAgeTicks
                });
            }
            return true;
        }

        public static List<InventoryLot> RemoveCustodyLots(this CivisStore store, string custodianId,
            out long removedValueMinor)
        {
            removedValueMinor = 0L;
            var removed = new List<InventoryLot>();
            foreach (var lot in store.Lots)
            {
                if (!string.Equals(lot.CustodianId, custodianId, StringComparison.Ordinal)) continue;
                removed.Add(new InventoryLot
                {
                    LotId = lot.Id,
                    OwnerId = lot.OwnerId,
                    CustodianId = lot.CustodianId,
                    GoodId = lot.ResourceId,
                    Quantity = (int)lot.Quantity,
                    UnitCostMinor = lot.UnitCostMinor,
                    ReceiptTick = lot.ReceiptTick,
                    AgeTicks = lot.AgeTicks,
                    WarmAgeTicks = lot.WarmAgeTicks
                });
                removedValueMinor = checked(removedValueMinor + lot.ValueMinor);
                lot.Quantity = 0L;
            }
            return removed;
        }

        /// <summary>main's ledger-aware spoilage overload over canonical lots.</summary>
        public static long AdvanceSpoilage(this CivisStore store, CivisLedger ledger, long tick,
            bool coldChainAvailable = true)
        {
            var cold = new Dictionary<string, bool>();
            foreach (var lot in store.Lots)
            {
                cold[lot.LocationId] = coldChainAvailable;
            }
            var before = new Dictionary<string, long>();
            foreach (var lot in store.Lots)
            {
                before[lot.Id] = lot.Quantity;
            }
            store.AdvanceSpoilage(tick, cold);
            long total = 0L;
            foreach (var lot in store.Lots)
            {
                long lost = before.TryGetValue(lot.Id, out long prior) ? prior - lot.Quantity : 0L;
                if (lost <= 0L) continue;
                long lossMinor = checked(lost * lot.UnitCostMinor);
                if (lossMinor > 0L && ledger != null)
                {
                    ledger.Post(lot.OwnerId, "expense", "inventory", lossMinor,
                        "spoilage:" + lot.ResourceId, tick);
                }
                total = checked(total + lossMinor);
            }
            return total;
        }

        public static void TransferCustodyLots(this CivisStore store, string fromCustodianId,
            string newOwnerId, string newCustodianId, uint newSiteId, long? overrideUnitCostMinor = null)
        {
            foreach (var lot in store.Lots)
            {
                if (!string.Equals(lot.CustodianId, fromCustodianId, StringComparison.Ordinal)) continue;
                lot.OwnerId = newOwnerId;
                lot.CustodianId = newCustodianId;
                lot.LocationId = "site:" + newSiteId;
                if (overrideUnitCostMinor.HasValue) lot.UnitCostMinor = overrideUnitCostMinor.Value;
            }
        }
    }

    /// <summary>main's StorageClass/GoodSpec/InventoryLot vocabulary mapped onto canonical goods.</summary>
    public enum StorageClass : byte { Dry = 0, Fuel = 1, Cold = 2, Controlled = 3, Ordnance = 4 }

    public sealed class GoodSpec
    {
        public readonly string GoodId;
        public readonly int UnitMassKg;
        public readonly long BasePriceMinor;
        public readonly StorageClass StorageClass;
        public readonly bool ColdChain;
        public readonly int ExpiryTicks;

        public GoodSpec(string goodId, int unitMassKg, long basePriceMinor, StorageClass storageClass,
            bool coldChain, int expiryTicks)
        {
            GoodId = goodId;
            UnitMassKg = unitMassKg;
            BasePriceMinor = basePriceMinor;
            StorageClass = storageClass;
            ColdChain = coldChain;
            ExpiryTicks = expiryTicks;
        }
    }

    public sealed class InventoryLot
    {
        public string LotId = string.Empty;
        public string OwnerId = string.Empty;
        public string CustodianId = string.Empty;
        public uint SiteId;
        public string GoodId = string.Empty;
        public int Quantity;
        public long UnitCostMinor;
        public long ReceiptTick;
        public int AgeTicks;
        public int WarmAgeTicks;
        public long TotalValueMinor { get { return (long)Quantity * UnitCostMinor; } }
    }
}
