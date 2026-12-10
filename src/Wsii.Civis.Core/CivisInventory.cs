using System;
using System.Collections.Generic;
using System.IO;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Mirrors p1r/inventory.py constants. All arithmetic is integer-only.
    /// </summary>
    public static class CivisInventoryRules
    {
        public const int FoodExpiryTicks = 168;
        public const int FoodLossBp = 500;
        public const int ColdGraceTicks = 2;
        public const int ColdLossBp = 1000;
        public const int BasisPoints = 10000;
    }

    /// <summary>
    /// FIFO lot ported from p1r.inventory.Lot. Receipt tick then stable lot id define
    /// consumption order; reservations are excluded from available stock.
    /// </summary>
    public sealed class CivisLot
    {
        public string Id = string.Empty;
        public string OwnerId = string.Empty;
        public string CustodianId = string.Empty;
        public string LocationId = string.Empty;
        public string ResourceId = string.Empty;
        public long Quantity;
        public long UnitCostMinor;
        public long ReceiptTick;
        public long Reserved;
        public int AgeTicks;
        public int WarmAgeTicks;

        public long Available { get { return Quantity - Reserved; } }

        public long MassKg(CivisGoodsCatalog goods)
        {
            return checked(Quantity * goods.Get(ResourceId).MassKg);
        }

        public long ValueMinor { get { return checked(Quantity * UnitCostMinor); } }
    }

    public readonly struct CivisLotTake
    {
        public readonly CivisLot Lot;
        public readonly long Quantity;

        public CivisLotTake(CivisLot lot, long quantity)
        {
            Lot = lot;
            Quantity = quantity;
        }
    }

    public readonly struct CivisConsumeResult
    {
        public readonly long CostMinor;
        public readonly CivisLotTake[] Taken;

        public CivisConsumeResult(long costMinor, CivisLotTake[] taken)
        {
            CostMinor = costMinor;
            Taken = taken ?? Array.Empty<CivisLotTake>();
        }
    }

    public readonly struct CivisSpoilageLoss
    {
        public readonly string LotId;
        public readonly string ResourceId;
        public readonly long UnitsLost;
        public readonly string Reason;

        public CivisSpoilageLoss(string lotId, string resourceId, long unitsLost, string reason)
        {
            LotId = lotId;
            ResourceId = resourceId;
            UnitsLost = unitsLost;
            Reason = reason ?? string.Empty;
        }
    }

    /// <summary>
    /// Declared capacity per location: total mass plus per-slot limits, matching
    /// p1r.inventory.LocationCapacity and CLASS_SLOT.
    /// </summary>
    public sealed class CivisLocationCapacity
    {
        public readonly long TotalKg;
        private readonly Dictionary<string, long> _slotKg =
            new Dictionary<string, long>(StringComparer.Ordinal);

        public CivisLocationCapacity(long totalKg)
        {
            if (totalKg < 0)
            {
                throw new InventoryException("capacity must be non-negative");
            }
            TotalKg = totalKg;
        }

        public CivisLocationCapacity SetSlot(string slot, long kg)
        {
            if (kg < 0)
            {
                throw new InventoryException("slot capacity must be non-negative");
            }
            _slotKg[slot ?? string.Empty] = kg;
            return this;
        }

        public long LimitFor(string storageClass)
        {
            string slot = CivisStorageClass.SlotFamily(storageClass);
            if (string.IsNullOrEmpty(slot))
            {
                return -1L;
            }
            return _slotKg.TryGetValue(slot, out long limit) ? limit : -1L;
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt64("total_kg", TotalKg);
            block.WriteInt32("slot_count", _slotKg.Count);
            int i = 0;
            foreach (var kv in _slotKg)
            {
                block.WriteString("slot_" + i, kv.Key);
                block.WriteInt64("limit_" + i, kv.Value);
                i++;
            }
        }

        public static CivisLocationCapacity LoadFrom(KeyedBlockReader block)
        {
            var cap = new CivisLocationCapacity(block.GetInt64("total_kg", 0));
            int count = block.GetInt32("slot_count", 0);
            for (int i = 0; i < count; i++)
            {
                string slot = block.GetString("slot_" + i, string.Empty);
                if (!string.IsNullOrEmpty(slot))
                {
                    cap.SetSlot(slot, block.GetInt64("limit_" + i, 0));
                }
            }
            return cap;
        }
    }

    public sealed class InventoryException : InvalidOperationException
    {
        public InventoryException(string message) : base(message)
        {
        }
    }

    /// <summary>
    /// Physical FIFO inventory ported from p1r/p1r/inventory.py. Non-teleporting custody
    /// is expressed through lot OwnerId/CustodianId/LocationId and stable lot ids.
    /// </summary>
    public sealed class CivisStore
    {
        private readonly CivisGoodsCatalog _goods;
        private readonly List<CivisLot> _lots = new List<CivisLot>();
        private long _seq;

        public CivisStore(CivisGoodsCatalog goods)
        {
            _goods = goods ?? throw new ArgumentNullException(nameof(goods));
        }

        public IReadOnlyList<CivisLot> Lots { get { return _lots; } }

        public CivisGoodsCatalog Goods { get { return _goods; } }

        public CivisLot Add(
            string ownerId,
            string custodianId,
            string locationId,
            string resourceId,
            long quantity,
            long unitCostMinor,
            long receiptTick,
            int ageTicks = 0,
            int warmAgeTicks = 0)
        {
            if (quantity < 0)
            {
                throw new InventoryException("negative quantity");
            }
            if (unitCostMinor < 0)
            {
                throw new InventoryException("negative unit cost");
            }
            if (!_goods.Contains(resourceId))
            {
                throw new InventoryException("unknown resource " + (resourceId ?? "<null>"));
            }

            _seq = checked(_seq + 1);
            var lot = new CivisLot
            {
                Id = "lot/" + _seq.ToString("D5", System.Globalization.CultureInfo.InvariantCulture),
                OwnerId = ownerId ?? string.Empty,
                CustodianId = custodianId ?? string.Empty,
                LocationId = locationId ?? string.Empty,
                ResourceId = resourceId,
                Quantity = quantity,
                UnitCostMinor = unitCostMinor,
                ReceiptTick = receiptTick,
                AgeTicks = ageTicks,
                WarmAgeTicks = warmAgeTicks
            };
            _lots.Add(lot);
            return lot;
        }

        public long Available(string resourceId, string ownerId = null, string locationId = null)
        {
            long total = 0L;
            foreach (CivisLot lot in Matching(resourceId, ownerId, locationId))
            {
                total = checked(total + lot.Available);
            }
            return total;
        }

        public long Total(string resourceId, string locationId = null)
        {
            long total = 0L;
            foreach (CivisLot lot in Matching(resourceId, null, locationId))
            {
                total = checked(total + lot.Quantity);
            }
            return total;
        }

        public long ValueMinor(string ownerId)
        {
            long total = 0L;
            foreach (CivisLot lot in _lots)
            {
                if (string.Equals(lot.OwnerId, ownerId ?? string.Empty, StringComparison.Ordinal))
                {
                    total = checked(total + lot.ValueMinor);
                }
            }
            return total;
        }

        public List<CivisLot> FifoOrder(string resourceId, string ownerId = null, string locationId = null)
        {
            var matching = new List<CivisLot>(Matching(resourceId, ownerId, locationId));
            matching.Sort(CompareFifo);
            return matching;
        }

        private static int CompareFifo(CivisLot a, CivisLot b)
        {
            int cmp = a.ReceiptTick.CompareTo(b.ReceiptTick);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.Id, b.Id);
        }

        private IEnumerable<CivisLot> Matching(string resourceId, string ownerId, string locationId)
        {
            foreach (CivisLot lot in _lots)
            {
                if (!string.Equals(lot.ResourceId, resourceId ?? string.Empty, StringComparison.Ordinal)
                    || lot.Quantity <= 0L)
                {
                    continue;
                }
                if (ownerId != null && !string.Equals(lot.OwnerId, ownerId, StringComparison.Ordinal))
                {
                    continue;
                }
                if (locationId != null && !string.Equals(lot.LocationId, locationId, StringComparison.Ordinal))
                {
                    continue;
                }
                yield return lot;
            }
        }

        public long MassUsedKg(string locationId)
        {
            long total = 0L;
            foreach (CivisLot lot in _lots)
            {
                if (lot.Quantity > 0L && string.Equals(lot.LocationId, locationId ?? string.Empty, StringComparison.Ordinal))
                {
                    total = checked(total + lot.MassKg(_goods));
                }
            }
            return total;
        }

        public long SlotUsedKg(string locationId, string storageClass)
        {
            string slot = CivisStorageClass.SlotFamily(storageClass);
            long total = 0L;
            foreach (CivisLot lot in _lots)
            {
                if (lot.Quantity <= 0L
                    || !string.Equals(lot.LocationId, locationId ?? string.Empty, StringComparison.Ordinal))
                {
                    continue;
                }
                if (string.Equals(CivisStorageClass.SlotFamily(_goods.Get(lot.ResourceId).StorageClass), slot, StringComparison.Ordinal))
                {
                    total = checked(total + lot.MassKg(_goods));
                }
            }
            return total;
        }

        public bool CanAccept(CivisLocationCapacity capacity, string locationId, string resourceId, long quantity, out string reason)
        {
            if (capacity == null)
            {
                throw new ArgumentNullException(nameof(capacity));
            }
            if (quantity < 0)
            {
                throw new InventoryException("negative quantity");
            }

            GoodDefinition good = _goods.Get(resourceId);
            long added = checked(good.MassKg * quantity);
            if (checked(MassUsedKg(locationId) + added) > capacity.TotalKg)
            {
                reason = "mass capacity exceeded";
                return false;
            }

            long slotLimit = capacity.LimitFor(good.StorageClass);
            if (slotLimit >= 0L)
            {
                long used = SlotUsedKg(locationId, good.StorageClass);
                if (checked(used + added) > slotLimit)
                {
                    reason = good.StorageClass + " slot capacity exceeded";
                    return false;
                }
            }

            reason = string.Empty;
            return true;
        }

        /// <summary>
        /// Consumes FIFO lots ordered by (receipt_tick, lot id). A shortfall rolls back
        /// every tentative take, so callers never observe partial consumption.
        /// </summary>
        public CivisConsumeResult Consume(string resourceId, long quantity, string ownerId = null, string locationId = null)
        {
            if (quantity <= 0L)
            {
                throw new InventoryException("consume quantity must be positive");
            }

            long remaining = quantity;
            long cost = 0L;
            var taken = new List<CivisLotTake>();
            foreach (CivisLot lot in FifoOrder(resourceId, ownerId, locationId))
            {
                if (remaining == 0L)
                {
                    break;
                }
                long amount = Math.Min(lot.Available, remaining);
                if (amount <= 0L)
                {
                    continue;
                }
                cost = checked(cost + amount * lot.UnitCostMinor);
                remaining -= amount;
                taken.Add(new CivisLotTake(lot, amount));
            }

            if (remaining != 0L)
            {
                // Nothing was mutated: the plan above is applied only after full validation.
                throw new InventoryException("insufficient " + resourceId + ": short by " + remaining + " units");
            }

            foreach (CivisLotTake entry in taken)
            {
                entry.Lot.Quantity -= entry.Quantity;
            }
            PruneEmptyUnreserved();
            return new CivisConsumeResult(cost, taken.ToArray());
        }

        public List<CivisSpoilageLoss> AdvanceSpoilage(long tick, Dictionary<string, bool> coldAvailable)
        {
            var losses = new List<CivisSpoilageLoss>();
            foreach (CivisLot lot in _lots)
            {
                if (lot.Quantity <= 0L)
                {
                    continue;
                }

                GoodDefinition good = _goods.Get(lot.ResourceId);
                lot.AgeTicks = checked(lot.AgeTicks + 1);
                if (string.Equals(good.StorageClass, CivisStorageClass.Cold, StringComparison.Ordinal))
                {
                    bool cold = coldAvailable != null
                        && coldAvailable.TryGetValue(lot.LocationId, out bool available)
                        && available;
                    if (cold)
                    {
                        lot.WarmAgeTicks = 0;
                    }
                    else
                    {
                        lot.WarmAgeTicks++;
                        if (lot.WarmAgeTicks > CivisInventoryRules.ColdGraceTicks)
                        {
                            long lost = CeilRatio(lot.Quantity, CivisInventoryRules.ColdLossBp);
                            if (lost > 0L)
                            {
                                lot.Quantity -= lost;
                                losses.Add(new CivisSpoilageLoss(lot.Id, lot.ResourceId, lost, "cold_chain"));
                            }
                        }
                    }
                }

                if (string.Equals(lot.ResourceId, "food", StringComparison.Ordinal)
                    && lot.AgeTicks > CivisInventoryRules.FoodExpiryTicks)
                {
                    long lost = CeilRatio(lot.Quantity, CivisInventoryRules.FoodLossBp);
                    if (lost > 0L)
                    {
                        lot.Quantity -= lost;
                        losses.Add(new CivisSpoilageLoss(lot.Id, lot.ResourceId, lost, "expiry"));
                    }
                }
            }
            PruneEmptyUnreserved();
            return losses;
        }

        private static long CeilRatio(long amount, int bp)
        {
            long product = checked(amount * bp);
            long loss = -((-product) / CivisInventoryRules.BasisPoints);
            return Math.Min(loss, amount);
        }

        private void PruneEmptyUnreserved()
        {
            for (int i = _lots.Count - 1; i >= 0; i--)
            {
                if (_lots[i].Quantity <= 0L && _lots[i].Reserved <= 0L)
                {
                    _lots.RemoveAt(i);
                }
            }
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt64("seq", _seq);
            block.WriteInt32("lot_count", _lots.Count);
            for (int i = 0; i < _lots.Count; i++)
            {
                CivisLot lot = _lots[i];
                block.WriteBlock("lot_" + i, b =>
                {
                    b.WriteString("id", lot.Id);
                    b.WriteString("owner", lot.OwnerId);
                    b.WriteString("custodian", lot.CustodianId);
                    b.WriteString("location", lot.LocationId);
                    b.WriteString("resource", lot.ResourceId);
                    b.WriteInt64("qty", lot.Quantity);
                    b.WriteInt64("cost", lot.UnitCostMinor);
                    b.WriteInt64("receipt", lot.ReceiptTick);
                    b.WriteInt64("reserved", lot.Reserved);
                    b.WriteInt32("age", lot.AgeTicks);
                    b.WriteInt32("warm", lot.WarmAgeTicks);
                });
            }
        }

        public static CivisStore LoadFrom(KeyedBlockReader block, CivisGoodsCatalog goods)
        {
            var store = new CivisStore(goods);
            store._seq = block.GetInt64("seq", 0);
            int count = block.GetInt32("lot_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (!block.TryGetBlock("lot_" + i, out var b))
                {
                    continue;
                }
                store._lots.Add(new CivisLot
                {
                    Id = b.GetString("id", string.Empty),
                    OwnerId = b.GetString("owner", string.Empty),
                    CustodianId = b.GetString("custodian", string.Empty),
                    LocationId = b.GetString("location", string.Empty),
                    ResourceId = b.GetString("resource", string.Empty),
                    Quantity = b.GetInt64("qty", 0),
                    UnitCostMinor = b.GetInt64("cost", 0),
                    ReceiptTick = b.GetInt64("receipt", 0),
                    Reserved = b.GetInt64("reserved", 0),
                    AgeTicks = b.GetInt32("age", 0),
                    WarmAgeTicks = b.GetInt32("warm", 0)
                });
            }
            return store;
        }

        /// <summary>
        /// p1r engine invariant: ledger inventory asset must equal lot value per owner.
        /// </summary>
        public List<string> ReconcileInventory(CivisLedger ledger)
        {
            if (ledger == null)
            {
                throw new ArgumentNullException(nameof(ledger));
            }

            var problems = new List<string>();
            var owners = new SortedSet<string>(StringComparer.Ordinal);
            foreach (CivisLot lot in _lots)
            {
                owners.Add(lot.OwnerId);
            }
            foreach (string owner in ledger.Owners)
            {
                owners.Add(owner);
            }

            foreach (string owner in owners)
            {
                long book = ledger.Balance(owner, "inventory");
                long actual = ValueMinor(owner);
                if (book != actual)
                {
                    problems.Add(owner + ": inventory account " + book + " != lot value " + actual);
                }
            }
            return problems;
        }
    }
}
