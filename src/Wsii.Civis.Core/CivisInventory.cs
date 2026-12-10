using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    public enum StorageClass : byte
    {
        Dry = 0,
        Fuel = 1,
        Cold = 2,
        Controlled = 3,
        Ordnance = 4
    }

    public sealed class GoodSpec
    {
        public readonly string GoodId;
        public readonly int UnitMassKg;
        public readonly long BasePriceMinor;
        public readonly StorageClass StorageClass;
        public readonly bool ColdChain;
        public readonly int ExpiryTicks;

        public GoodSpec(
            string goodId,
            int unitMassKg,
            long basePriceMinor,
            StorageClass storageClass,
            bool coldChain,
            int expiryTicks)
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

        public long TotalValueMinor => (long)Quantity * UnitCostMinor;
    }

    /// <summary>
    /// Physical FIFO lot inventory ported from p1r/p1r/inventory.py.
    /// Zero floats; enforces (ReceiptTick, LotId) FIFO order, atomic shortfall rollback,
    /// cold-chain/food spoilage synced to CivisLedger, and keyed persistence.
    /// </summary>
    public sealed class CivisInventoryStore
    {
        private static readonly Dictionary<string, GoodSpec> Catalog =
            new Dictionary<string, GoodSpec>(StringComparer.Ordinal)
            {
                { "food", new GoodSpec("food", 1, 1200, StorageClass.Dry, false, 168) },
                { "fuel", new GoodSpec("fuel", 1, 1800, StorageClass.Fuel, false, 0) },
                { "medicine", new GoodSpec("medicine", 1, 4500, StorageClass.Cold, true, 0) },
                { "construction_materials", new GoodSpec("construction_materials", 5, 1500, StorageClass.Dry, false, 0) },
                { "electrical_parts", new GoodSpec("electrical_parts", 2, 3600, StorageClass.Controlled, false, 0) },
                { "industrial_goods", new GoodSpec("industrial_goods", 3, 3000, StorageClass.Dry, false, 0) },
                { "small_arms_ammo", new GoodSpec("small_arms_ammo", 1, 2500, StorageClass.Ordnance, false, 0) },
                { "heavy_ordnance", new GoodSpec("heavy_ordnance", 4, 5000, StorageClass.Ordnance, false, 0) },
                { "air_munitions", new GoodSpec("air_munitions", 5, 8000, StorageClass.Ordnance, false, 0) }
            };

        private static readonly HashSet<string> CombatSupplyGoods = new HashSet<string>(StringComparer.Ordinal)
        {
            "food",
            "fuel",
            "small_arms_ammo",
            "heavy_ordnance",
            "air_munitions"
        };

        private readonly List<InventoryLot> _lots = new List<InventoryLot>();
        private int _nextLotSeq = 1;

        public IReadOnlyList<InventoryLot> Lots => _lots;

        public static bool IsKnownGood(string goodId)
        {
            return !string.IsNullOrEmpty(goodId) && Catalog.ContainsKey(goodId);
        }

        public static GoodSpec GetGoodSpec(string goodId)
        {
            if (string.IsNullOrEmpty(goodId) || !Catalog.TryGetValue(goodId, out var spec))
            {
                throw new InvalidOperationException("Unknown good_id: " + (goodId ?? "<null>"));
            }

            return spec;
        }

        public InventoryLot AddLot(
            string ownerId,
            string custodianId,
            uint siteId,
            string goodId,
            int quantity,
            long unitCostMinor,
            long receiptTick,
            string lotIdOverride = null)
        {
            if (string.IsNullOrWhiteSpace(ownerId)) throw new ArgumentException("ownerId required");
            if (string.IsNullOrWhiteSpace(custodianId)) throw new ArgumentException("custodianId required");
            if (!IsKnownGood(goodId)) throw new ArgumentException("Unknown goodId: " + goodId);
            if (quantity <= 0) throw new ArgumentOutOfRangeException(nameof(quantity), "Quantity must be positive.");
            if (unitCostMinor < 0) throw new ArgumentOutOfRangeException(nameof(unitCostMinor), "UnitCostMinor cannot be negative.");

            string lotId = !string.IsNullOrEmpty(lotIdOverride)
                ? lotIdOverride
                : "lot-" + (_nextLotSeq++).ToString("D6");

            var lot = new InventoryLot
            {
                LotId = lotId,
                OwnerId = ownerId,
                CustodianId = custodianId,
                SiteId = siteId,
                GoodId = goodId,
                Quantity = quantity,
                UnitCostMinor = unitCostMinor,
                ReceiptTick = receiptTick
            };
            _lots.Add(lot);
            return lot;
        }

        public int QuantityAtSite(uint siteId, string goodId)
        {
            string expectedCustodian = "site:" + siteId;
            int sum = 0;
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                if (lot.SiteId == siteId
                    && string.Equals(lot.CustodianId, expectedCustodian, StringComparison.Ordinal)
                    && string.Equals(lot.GoodId, goodId, StringComparison.Ordinal))
                {
                    sum += lot.Quantity;
                }
            }

            return sum;
        }

        public int ComputeSiteSupplyLevelBp(uint siteId, int targetUnits = 200)
        {
            if (targetUnits <= 0) return 0;
            string expectedCustodian = "site:" + siteId;
            int totalSupplyUnits = 0;
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                if (lot.SiteId == siteId
                    && string.Equals(lot.CustodianId, expectedCustodian, StringComparison.Ordinal)
                    && CombatSupplyGoods.Contains(lot.GoodId))
                {
                    totalSupplyUnits += lot.Quantity;
                }
            }

            long bp = ((long)totalSupplyUnits * CivisConstants.BasisPointsMax) / targetUnits;
            return ContractMath.Clamp((int)bp, 0, CivisConstants.BasisPointsMax);
        }

        public long ValueMinor(string ownerId)
        {
            if (string.IsNullOrEmpty(ownerId)) return 0L;
            long sum = 0L;
            for (int i = 0; i < _lots.Count; i++)
            {
                if (string.Equals(_lots[i].OwnerId, ownerId, StringComparison.Ordinal))
                {
                    sum = checked(sum + _lots[i].TotalValueMinor);
                }
            }

            return sum;
        }

        /// <summary>
        /// Consumes quantity in deterministic FIFO (ReceiptTick, LotId) order.
        /// Atomic: preflights available stock and returns false with zero mutation on shortfall.
        /// </summary>
        public bool ConsumeFifo(
            string ownerId,
            uint siteId,
            string goodId,
            int quantity,
            out List<InventoryLot> consumedSlices,
            out long totalCostMinor)
        {
            consumedSlices = new List<InventoryLot>();
            totalCostMinor = 0L;
            if (quantity <= 0)
            {
                return false;
            }

            string expectedCustodian = "site:" + siteId;
            var candidates = new List<InventoryLot>();
            int available = 0;
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                if (lot.Quantity > 0
                    && lot.SiteId == siteId
                    && string.Equals(lot.OwnerId, ownerId, StringComparison.Ordinal)
                    && string.Equals(lot.CustodianId, expectedCustodian, StringComparison.Ordinal)
                    && string.Equals(lot.GoodId, goodId, StringComparison.Ordinal))
                {
                    candidates.Add(lot);
                    available += lot.Quantity;
                }
            }

            if (available < quantity)
            {
                return false;
            }

            candidates.Sort((a, b) =>
            {
                int cmp = a.ReceiptTick.CompareTo(b.ReceiptTick);
                return cmp != 0 ? cmp : string.CompareOrdinal(a.LotId, b.LotId);
            });

            int remaining = quantity;
            for (int i = 0; i < candidates.Count && remaining > 0; i++)
            {
                var lot = candidates[i];
                int take = remaining < lot.Quantity ? remaining : lot.Quantity;
                lot.Quantity -= take;
                remaining -= take;
                long sliceCost = (long)take * lot.UnitCostMinor;
                totalCostMinor = checked(totalCostMinor + sliceCost);
                consumedSlices.Add(new InventoryLot
                {
                    LotId = lot.LotId + "#s" + (_nextLotSeq++),
                    OwnerId = lot.OwnerId,
                    CustodianId = lot.CustodianId,
                    SiteId = lot.SiteId,
                    GoodId = lot.GoodId,
                    Quantity = take,
                    UnitCostMinor = lot.UnitCostMinor,
                    ReceiptTick = lot.ReceiptTick,
                    AgeTicks = lot.AgeTicks,
                    WarmAgeTicks = lot.WarmAgeTicks
                });
            }

            PruneZeroLots();
            return true;
        }

        public List<InventoryLot> RemoveCustodyLots(string custodianId, out long removedValueMinor)
        {
            var removed = new List<InventoryLot>();
            removedValueMinor = 0L;
            for (int i = _lots.Count - 1; i >= 0; i--)
            {
                if (string.Equals(_lots[i].CustodianId, custodianId, StringComparison.Ordinal))
                {
                    removedValueMinor = checked(removedValueMinor + _lots[i].TotalValueMinor);
                    removed.Add(_lots[i]);
                    _lots.RemoveAt(i);
                }
            }

            return removed;
        }

        public void TransferCustodyLots(string fromCustodianId, string newOwnerId, string newCustodianId, uint newSiteId, long? overrideUnitCostMinor = null)
        {
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                if (string.Equals(lot.CustodianId, fromCustodianId, StringComparison.Ordinal))
                {
                    lot.OwnerId = newOwnerId;
                    lot.CustodianId = newCustodianId;
                    lot.SiteId = newSiteId;
                    if (overrideUnitCostMinor.HasValue)
                    {
                        lot.UnitCostMinor = overrideUnitCostMinor.Value;
                    }
                }
            }
        }

        /// <summary>
        /// Mirrors p1r/inventory.py spoilage: cold-chain 2 warm-tick grace then ceil 10% (1000 bp/tick);
        /// food 168-tick expiry then ceil 5% (500 bp/tick). Posts expense/inventory to keep book-to-lot exact.
        /// </summary>
        public long AdvanceSpoilage(CivisLedger ledger, long tick, bool coldChainAvailable = true)
        {
            long totalSpoiledMinor = 0L;
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                if (lot.Quantity <= 0 || !Catalog.TryGetValue(lot.GoodId, out var spec))
                {
                    continue;
                }

                lot.AgeTicks++;
                int lossBp = 0;
                if (spec.ColdChain)
                {
                    if (coldChainAvailable)
                    {
                        lot.WarmAgeTicks = 0;
                    }
                    else
                    {
                        lot.WarmAgeTicks++;
                        if (lot.WarmAgeTicks > 2)
                        {
                            lossBp = 1000;
                        }
                    }
                }
                else if (spec.ExpiryTicks > 0 && lot.AgeTicks > spec.ExpiryTicks)
                {
                    lossBp = 500;
                }

                if (lossBp > 0)
                {
                    int spoiledQty = (int)(((long)lot.Quantity * lossBp + CivisConstants.BasisPointsMax - 1) / CivisConstants.BasisPointsMax);
                    if (spoiledQty > lot.Quantity) spoiledQty = lot.Quantity;
                    if (spoiledQty > 0)
                    {
                        lot.Quantity -= spoiledQty;
                        long lossMinor = (long)spoiledQty * lot.UnitCostMinor;
                        if (lossMinor > 0 && ledger != null)
                        {
                            ledger.Post(lot.OwnerId, "expense", "inventory", lossMinor, "spoilage:" + lot.GoodId, tick);
                        }

                        totalSpoiledMinor = checked(totalSpoiledMinor + lossMinor);
                    }
                }
            }

            PruneZeroLots();
            return totalSpoiledMinor;
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt32("next_lot_seq", _nextLotSeq);
            block.WriteInt32("lot_count", _lots.Count);
            for (int i = 0; i < _lots.Count; i++)
            {
                var lot = _lots[i];
                block.WriteBlock("lot_" + i, b =>
                {
                    b.WriteString("lot_id", lot.LotId);
                    b.WriteString("owner_id", lot.OwnerId);
                    b.WriteString("custodian_id", lot.CustodianId);
                    b.WriteUInt32("site_id", lot.SiteId);
                    b.WriteString("good_id", lot.GoodId);
                    b.WriteInt32("quantity", lot.Quantity);
                    b.WriteInt64("unit_cost", lot.UnitCostMinor);
                    b.WriteInt64("receipt_tick", lot.ReceiptTick);
                    b.WriteInt32("age_ticks", lot.AgeTicks);
                    b.WriteInt32("warm_age_ticks", lot.WarmAgeTicks);
                });
            }
        }

        public void LoadFrom(KeyedBlockReader block)
        {
            _lots.Clear();
            _nextLotSeq = block.GetInt32("next_lot_seq", 1);
            int count = block.GetInt32("lot_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (block.TryGetBlock("lot_" + i, out var b))
                {
                    _lots.Add(new InventoryLot
                    {
                        LotId = b.GetString("lot_id"),
                        OwnerId = b.GetString("owner_id"),
                        CustodianId = b.GetString("custodian_id"),
                        SiteId = b.GetUInt32("site_id"),
                        GoodId = b.GetString("good_id"),
                        Quantity = b.GetInt32("quantity"),
                        UnitCostMinor = b.GetInt64("unit_cost"),
                        ReceiptTick = b.GetInt64("receipt_tick"),
                        AgeTicks = b.GetInt32("age_ticks"),
                        WarmAgeTicks = b.GetInt32("warm_age_ticks")
                    });
                }
            }
        }

        public void Clear()
        {
            _lots.Clear();
            _nextLotSeq = 1;
        }

        private void PruneZeroLots()
        {
            for (int i = _lots.Count - 1; i >= 0; i--)
            {
                if (_lots[i].Quantity <= 0)
                {
                    _lots.RemoveAt(i);
                }
            }
        }
    }
}
