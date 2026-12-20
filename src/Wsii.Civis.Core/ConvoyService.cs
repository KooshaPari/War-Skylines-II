using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    public sealed class RouteEdge
    {
        public string EdgeId = string.Empty;
        public uint FromSiteId;
        public uint ToSiteId;
        public int TravelTicks = 1;
        public bool IsWaterRoute;
        public bool IsClosed;
    }

    public enum SliceConvoyKind : byte
    {
        Supply = 0,
        Trade = 1
    }

    public enum ConvoyStatus : byte
    {
        Dispatched = 0,
        InTransit = 1,
        Held = 2,
        Arrived = 3,
        Returning = 4,
        Returned = 5,
        Interdicted = 6,
        Cancelled = 7
    }

    public sealed class SliceConvoyState
    {
        public uint ConvoyId;
        public SliceConvoyKind Kind;
        public uint OwnerPolityId;
        public uint CounterpartyPolityId;
        public uint OriginSiteId;
        public uint DestSiteId;
        public string GoodId = string.Empty;
        public int Quantity;
        public long UnitCostMinor;
        public long EscrowMinor;
        public readonly List<string> RouteEdgeIds = new List<string>();
        public int CurrentEdgeIndex;
        public int RemainingEdgeTicks;
        public int TotalOutboundTicks;
        public int ReturnRemainingTicks;
        public int HoldTicks;
        public ConvoyStatus Status = ConvoyStatus.InTransit;
    }

    /// <summary>
    /// Deterministic Dijkstra route network matching p1r/p1r/freight.py closure/reroute behavior.
    /// </summary>
    public sealed class RouteNetwork
    {
        public readonly SortedDictionary<string, RouteEdge> Edges =
            new SortedDictionary<string, RouteEdge>(StringComparer.Ordinal);

        public void AddEdge(string edgeId, uint fromSiteId, uint toSiteId, int travelTicks, bool isWaterRoute = false, bool bidirectional = true)
        {
            if (string.IsNullOrWhiteSpace(edgeId)) throw new ArgumentException("edgeId required");
            if (travelTicks <= 0) throw new ArgumentOutOfRangeException(nameof(travelTicks));

            Edges[edgeId] = new RouteEdge
            {
                EdgeId = edgeId,
                FromSiteId = fromSiteId,
                ToSiteId = toSiteId,
                TravelTicks = travelTicks,
                IsWaterRoute = isWaterRoute,
                IsClosed = false
            };

            if (bidirectional)
            {
                string revId = edgeId + "#rev";
                Edges[revId] = new RouteEdge
                {
                    EdgeId = revId,
                    FromSiteId = toSiteId,
                    ToSiteId = fromSiteId,
                    TravelTicks = travelTicks,
                    IsWaterRoute = isWaterRoute,
                    IsClosed = false
                };
            }
        }

        public void SetEdgeClosed(string edgeId, bool closed)
        {
            if (Edges.TryGetValue(edgeId, out var edge))
            {
                edge.IsClosed = closed;
            }

            if (Edges.TryGetValue(edgeId + "#rev", out var rev))
            {
                rev.IsClosed = closed;
            }
        }

        public bool FindShortestPath(uint fromSiteId, uint toSiteId, out List<string> edgeIds, out int totalTicks)
        {
            edgeIds = new List<string>();
            totalTicks = 0;
            if (fromSiteId == toSiteId)
            {
                return false;
            }

            var dist = new Dictionary<uint, int> { { fromSiteId, 0 } };
            var bestPath = new Dictionary<uint, List<string>> { { fromSiteId, new List<string>() } };
            var unvisited = new SortedSet<uint> { fromSiteId };
            var visited = new HashSet<uint>();

            while (unvisited.Count > 0)
            {
                uint current = 0;
                int bestCost = int.MaxValue;
                foreach (uint node in unvisited)
                {
                    int c = dist[node];
                    if (c < bestCost || (c == bestCost && node < current))
                    {
                        bestCost = c;
                        current = node;
                    }
                }

                unvisited.Remove(current);
                if (!visited.Add(current))
                {
                    continue;
                }

                if (current == toSiteId)
                {
                    edgeIds = bestPath[current];
                    totalTicks = bestCost;
                    return true;
                }

                foreach (var edge in Edges.Values)
                {
                    if (edge.IsClosed || edge.FromSiteId != current || visited.Contains(edge.ToSiteId))
                    {
                        continue;
                    }

                    int candCost = checked(bestCost + edge.TravelTicks);
                    var candPath = new List<string>(bestPath[current]) { edge.EdgeId };

                    if (!dist.TryGetValue(edge.ToSiteId, out int prevCost)
                        || candCost < prevCost
                        || (candCost == prevCost && ComparePaths(candPath, bestPath[edge.ToSiteId]) < 0))
                    {
                        dist[edge.ToSiteId] = candCost;
                        bestPath[edge.ToSiteId] = candPath;
                        unvisited.Add(edge.ToSiteId);
                    }
                }
            }

            return false;
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt32("edge_count", Edges.Count);
            int idx = 0;
            foreach (var e in Edges.Values)
            {
                block.WriteBlock("edge_" + idx, b =>
                {
                    b.WriteString("id", e.EdgeId);
                    b.WriteUInt32("from", e.FromSiteId);
                    b.WriteUInt32("to", e.ToSiteId);
                    b.WriteInt32("ticks", e.TravelTicks);
                    b.WriteBool("water", e.IsWaterRoute);
                    b.WriteBool("closed", e.IsClosed);
                });
                idx++;
            }
        }

        public void LoadFrom(KeyedBlockReader block)
        {
            Edges.Clear();
            int count = block.GetInt32("edge_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (block.TryGetBlock("edge_" + i, out var b))
                {
                    string id = b.GetString("id");
                    Edges[id] = new RouteEdge
                    {
                        EdgeId = id,
                        FromSiteId = b.GetUInt32("from"),
                        ToSiteId = b.GetUInt32("to"),
                        TravelTicks = b.GetInt32("ticks", 1),
                        IsWaterRoute = b.GetBool("water"),
                        IsClosed = b.GetBool("closed")
                    };
                }
            }
        }

        private static int ComparePaths(List<string> a, List<string> b)
        {
            int min = a.Count < b.Count ? a.Count : b.Count;
            for (int i = 0; i < min; i++)
            {
                int cmp = string.CompareOrdinal(a[i], b[i]);
                if (cmp != 0) return cmp;
            }

            return a.Count.CompareTo(b.Count);
        }
    }

    /// <summary>
    /// Non-teleporting physical Supply & Trade convoy engine preserving transit custody,
    /// road-closure Held behavior, escrow top-up reroutes, interdiction starvation, and
    /// double-entry Ledger + FIFO book-to-lot conservation.
    /// </summary>
    public static class ConvoyService
    {
        public const long HandlingMinor = 1000;
        public const long FuelMinorPerEdge = 200;
        public const long DriverWageMinorPerTick = 100;

        public static long QuoteEscrowMinor(int edgeCount, int totalTicks)
        {
            return HandlingMinor
                 + (2L * edgeCount * FuelMinorPerEdge)
                 + (2L * totalTicks * DriverWageMinorPerTick);
        }

        public static SliceConvoyState DispatchSupplyConvoy(
            CivisWorldState world,
            uint polityId,
            uint originSiteId,
            uint destSiteId,
            string goodId,
            int quantity)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (!world.Polities.TryGetValue(polityId, out var polity))
            {
                throw new InvalidOperationException("Unknown polityId: " + polityId);
            }

            if (!world.Sites.TryGetValue(originSiteId, out var origin)
                || !world.Sites.TryGetValue(destSiteId, out var dest))
            {
                throw new InvalidOperationException("Origin or destination site does not exist.");
            }

            if (origin.OwnerPolityId != polityId || dest.OwnerPolityId != polityId)
            {
                throw new InvalidOperationException("SupplyConvoy requires both sites owned by the same polity.");
            }

            if (!world.Routes.FindShortestPath(originSiteId, destSiteId, out var path, out int totalTicks))
            {
                throw new InvalidOperationException("No open route between site " + originSiteId + " and " + destSiteId);
            }

            long escrow = QuoteEscrowMinor(path.Count, totalTicks);
            string ownerKey = "polity:" + polityId;
            if (world.Ledger.Balance(ownerKey, "cash") < escrow)
            {
                throw new LedgerException("Insufficient cash for convoy escrow.");
            }

            if (!world.Inventory.ConsumeFifo(ownerKey, originSiteId, goodId, quantity, out var slices, out long totalCost))
            {
                throw new InvalidOperationException("Insufficient physical FIFO stock at origin site " + originSiteId);
            }

            uint convoyId = world.AllocateConvoyId();
            string custodyId = "custody/convoy:" + convoyId;
            for (int i = 0; i < slices.Count; i++)
            {
                var s = slices[i];
                world.Inventory.AddLot(ownerKey, custodyId, 0, s.GoodId, s.Quantity, s.UnitCostMinor, s.ReceiptTick, s.LotId);
            }

            world.Ledger.Post(ownerKey, "escrow", "cash", escrow, "supply_escrow:" + convoyId, world.CurrentTick);
            polity.TreasuryMinor = world.Ledger.Balance(ownerKey, "cash");
            origin.SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(originSiteId);

            var firstEdge = world.Routes.Edges[path[0]];
            var convoy = new SliceConvoyState
            {
                ConvoyId = convoyId,
                Kind = SliceConvoyKind.Supply,
                OwnerPolityId = polityId,
                CounterpartyPolityId = polityId,
                OriginSiteId = originSiteId,
                DestSiteId = destSiteId,
                GoodId = goodId,
                Quantity = quantity,
                UnitCostMinor = quantity > 0 ? totalCost / quantity : 0,
                EscrowMinor = escrow,
                CurrentEdgeIndex = 0,
                RemainingEdgeTicks = firstEdge.TravelTicks,
                TotalOutboundTicks = totalTicks,
                Status = ConvoyStatus.InTransit
            };
            convoy.RouteEdgeIds.AddRange(path);
            world.Convoys[convoyId] = convoy;
            world.AssertAllInvariants();
            return convoy;
        }

        public static SliceConvoyState DispatchTradeConvoy(
            CivisWorldState world,
            uint sellerPolityId,
            uint buyerPolityId,
            uint originSiteId,
            uint destSiteId,
            string goodId,
            int quantity)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (sellerPolityId == buyerPolityId)
            {
                throw new InvalidOperationException("TradeConvoy requires two distinct polities.");
            }

            if (!world.Polities.TryGetValue(sellerPolityId, out _)
                || !world.Polities.TryGetValue(buyerPolityId, out var buyer))
            {
                throw new InvalidOperationException("Unknown seller or buyer polity.");
            }

            var rel = world.GetOrCreateRelation(sellerPolityId, buyerPolityId);
            if (!HasActiveTradePact(rel) || DiplomaticStateRules.TradeAvailabilityMilli(rel.State) <= 0)
            {
                throw new InvalidOperationException("TradeConvoy requires an active Trade treaty and non-war diplomatic state.");
            }

            if (!world.Sites.TryGetValue(originSiteId, out var origin)
                || !world.Sites.TryGetValue(destSiteId, out _))
            {
                throw new InvalidOperationException("Origin or destination site does not exist.");
            }

            if (origin.OwnerPolityId != sellerPolityId)
            {
                throw new InvalidOperationException("Origin site must belong to seller polity.");
            }

            if (!world.Routes.FindShortestPath(originSiteId, destSiteId, out var path, out int totalTicks))
            {
                throw new InvalidOperationException("No open trade route between site " + originSiteId + " and " + destSiteId);
            }

            long escrow = QuoteEscrowMinor(path.Count, totalTicks);
            string sellerKey = "polity:" + sellerPolityId;
            string buyerKey = "polity:" + buyerPolityId;
            if (world.Ledger.Balance(buyerKey, "cash") < escrow)
            {
                throw new LedgerException("Buyer lacks cash for trade convoy escrow.");
            }

            if (!world.Inventory.ConsumeFifo(sellerKey, originSiteId, goodId, quantity, out var slices, out long cogs))
            {
                throw new InvalidOperationException("Insufficient seller FIFO stock at origin site " + originSiteId);
            }

            uint convoyId = world.AllocateConvoyId();
            string custodyId = "custody/convoy:" + convoyId;
            for (int i = 0; i < slices.Count; i++)
            {
                var s = slices[i];
                world.Inventory.AddLot(sellerKey, custodyId, 0, s.GoodId, s.Quantity, s.UnitCostMinor, s.ReceiptTick, s.LotId);
            }

            world.Ledger.Post(buyerKey, "escrow", "cash", escrow, "trade_escrow:" + convoyId, world.CurrentTick);
            buyer.TreasuryMinor = world.Ledger.Balance(buyerKey, "cash");
            origin.SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(originSiteId);

            var firstEdge = world.Routes.Edges[path[0]];
            var convoy = new SliceConvoyState
            {
                ConvoyId = convoyId,
                Kind = SliceConvoyKind.Trade,
                OwnerPolityId = sellerPolityId,
                CounterpartyPolityId = buyerPolityId,
                OriginSiteId = originSiteId,
                DestSiteId = destSiteId,
                GoodId = goodId,
                Quantity = quantity,
                UnitCostMinor = quantity > 0 ? cogs / quantity : 0,
                EscrowMinor = escrow,
                CurrentEdgeIndex = 0,
                RemainingEdgeTicks = firstEdge.TravelTicks,
                TotalOutboundTicks = totalTicks,
                Status = ConvoyStatus.InTransit
            };
            convoy.RouteEdgeIds.AddRange(path);
            world.Convoys[convoyId] = convoy;
            world.AssertAllInvariants();
            return convoy;
        }

        public static void AdvanceTick(CivisWorldState world)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            var ids = new List<uint>(world.Convoys.Keys);
            for (int i = 0; i < ids.Count; i++)
            {
                var convoy = world.Convoys[ids[i]];
                if (convoy.Status == ConvoyStatus.InTransit || convoy.Status == ConvoyStatus.Held)
                {
                    string edgeId = convoy.RouteEdgeIds[convoy.CurrentEdgeIndex];
                    if (world.Routes.Edges.TryGetValue(edgeId, out var edge) && edge.IsClosed)
                    {
                        convoy.Status = ConvoyStatus.Held;
                        convoy.HoldTicks++;
                        continue;
                    }

                    convoy.Status = ConvoyStatus.InTransit;
                    convoy.RemainingEdgeTicks--;
                    if (convoy.RemainingEdgeTicks <= 0)
                    {
                        if (convoy.CurrentEdgeIndex + 1 < convoy.RouteEdgeIds.Count)
                        {
                            convoy.CurrentEdgeIndex++;
                            var nextEdge = world.Routes.Edges[convoy.RouteEdgeIds[convoy.CurrentEdgeIndex]];
                            convoy.RemainingEdgeTicks = nextEdge.TravelTicks;
                        }
                        else
                        {
                            SettleArrival(world, convoy);
                        }
                    }
                }
                else if (convoy.Status == ConvoyStatus.Returning)
                {
                    convoy.ReturnRemainingTicks--;
                    if (convoy.ReturnRemainingTicks <= 0)
                    {
                        convoy.ReturnRemainingTicks = 0;
                        convoy.Status = ConvoyStatus.Returned;
                    }
                }
            }

            world.AssertAllInvariants();
        }

        public static bool RerouteConvoy(CivisWorldState world, uint convoyId)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (!world.Convoys.TryGetValue(convoyId, out var convoy))
            {
                return false;
            }

            if (convoy.Status != ConvoyStatus.InTransit && convoy.Status != ConvoyStatus.Held)
            {
                return false;
            }

            string currentEdgeId = convoy.RouteEdgeIds[convoy.CurrentEdgeIndex];
            uint currentNode = world.Routes.Edges.TryGetValue(currentEdgeId, out var curEdge)
                ? curEdge.FromSiteId
                : convoy.OriginSiteId;

            if (!world.Routes.FindShortestPath(currentNode, convoy.DestSiteId, out var newPath, out int newTicks))
            {
                return false;
            }

            long newEscrow = QuoteEscrowMinor(newPath.Count, newTicks);
            uint payerId = convoy.Kind == SliceConvoyKind.Trade ? convoy.CounterpartyPolityId : convoy.OwnerPolityId;
            string payerKey = "polity:" + payerId;

            if (newEscrow > convoy.EscrowMinor)
            {
                long topUp = newEscrow - convoy.EscrowMinor;
                if (world.Ledger.Balance(payerKey, "cash") < topUp)
                {
                    return false;
                }

                world.Ledger.Post(payerKey, "escrow", "cash", topUp, "reroute_topup:" + convoyId, world.CurrentTick);
                convoy.EscrowMinor = newEscrow;
                if (world.Polities.TryGetValue(payerId, out var payer))
                {
                    payer.TreasuryMinor = world.Ledger.Balance(payerKey, "cash");
                }
            }

            convoy.RouteEdgeIds.Clear();
            convoy.RouteEdgeIds.AddRange(newPath);
            convoy.CurrentEdgeIndex = 0;
            convoy.RemainingEdgeTicks = world.Routes.Edges[newPath[0]].TravelTicks;
            convoy.TotalOutboundTicks = newTicks;
            convoy.Status = ConvoyStatus.InTransit;
            world.AssertAllInvariants();
            return true;
        }

        public static bool InterdictConvoy(CivisWorldState world, uint convoyId, uint attackerPolityId)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (!world.Convoys.TryGetValue(convoyId, out var convoy))
            {
                return false;
            }

            if (convoy.Status != ConvoyStatus.InTransit && convoy.Status != ConvoyStatus.Held)
            {
                return false;
            }

            string custodyId = "custody/convoy:" + convoyId;
            world.Inventory.RemoveCustodyLots(custodyId, out long lostCargoValue);

            string cargoOwnerKey = "polity:" + convoy.OwnerPolityId;
            if (lostCargoValue > 0)
            {
                world.Ledger.Post(cargoOwnerKey, "expense", "inventory", lostCargoValue, "interdicted:" + convoyId, world.CurrentTick);
            }

            uint payerId = convoy.Kind == SliceConvoyKind.Trade ? convoy.CounterpartyPolityId : convoy.OwnerPolityId;
            string payerKey = "polity:" + payerId;
            if (convoy.EscrowMinor > 0 && world.Ledger.Balance(payerKey, "escrow") >= convoy.EscrowMinor)
            {
                world.Ledger.Post(payerKey, "expense", "escrow", convoy.EscrowMinor, "interdicted_escrow:" + convoyId, world.CurrentTick);
                convoy.EscrowMinor = 0;
            }

            convoy.Status = ConvoyStatus.Interdicted;
            world.Events.Add("logistics.convoy.interdicted.v1:" + convoyId + ":by:" + attackerPolityId);
            world.AssertAllInvariants();
            return true;
        }

        public static bool ConsumeSiteCombatSupply(CivisWorldState world, uint siteId, string goodId, int quantity)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (!world.Sites.TryGetValue(siteId, out var site))
            {
                return false;
            }

            if (world.Polities.TryGetValue(site.OwnerPolityId, out var owner)
                && (owner.Flags & PolityFlags.InfiniteSupply) != 0)
            {
                return true;
            }

            string ownerKey = "polity:" + site.OwnerPolityId;
            if (!world.Inventory.ConsumeFifo(ownerKey, siteId, goodId, quantity, out _, out long cost))
            {
                site.SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(siteId);
                return false;
            }

            if (cost > 0)
            {
                world.Ledger.Post(ownerKey, "expense", "inventory", cost, "combat_consume:" + siteId, world.CurrentTick);
            }

            site.SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(siteId);
            world.AssertAllInvariants();
            return true;
        }

        public static bool CanSiteSpawnOrRearm(CivisWorldState world, uint siteId)
        {
            if (world == null || !world.Sites.TryGetValue(siteId, out var site) || site.HealthBp <= 0)
            {
                return false;
            }

            if (world.Polities.TryGetValue(site.OwnerPolityId, out var owner)
                && (owner.Flags & PolityFlags.InfiniteSupply) != 0)
            {
                return true;
            }

            return site.SupplyLevelBp > 0;
        }

        private static void SettleArrival(CivisWorldState world, SliceConvoyState convoy)
        {
            string custodyId = "custody/convoy:" + convoy.ConvoyId;
            string destCustodian = "site:" + convoy.DestSiteId;

            if (convoy.Kind == SliceConvoyKind.Supply)
            {
                string ownerKey = "polity:" + convoy.OwnerPolityId;
                world.Inventory.TransferCustodyLots(custodyId, ownerKey, destCustodian, convoy.DestSiteId);
                if (convoy.EscrowMinor > 0)
                {
                    world.Ledger.Post(ownerKey, "expense", "escrow", convoy.EscrowMinor, "supply_settled:" + convoy.ConvoyId, world.CurrentTick);
                    convoy.EscrowMinor = 0;
                }

                if (world.Sites.TryGetValue(convoy.DestSiteId, out var destSite))
                {
                    destSite.SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(convoy.DestSiteId);
                }

                if (world.Polities.TryGetValue(convoy.OwnerPolityId, out var owner))
                {
                    owner.TreasuryMinor = world.Ledger.Balance(ownerKey, "cash");
                }
            }
            else
            {
                string sellerKey = "polity:" + convoy.OwnerPolityId;
                string buyerKey = "polity:" + convoy.CounterpartyPolityId;
                var spec = CivisStoreSliceAdapters.GetGoodSpec(convoy.GoodId);
                long saleTotal = (long)convoy.Quantity * spec.BasePriceMinor;

                // Measure COGS from seller transit custody lots before transferring
                long cogs = 0L;
                for (int i = 0; i < world.Inventory.Lots.Count; i++)
                {
                    var lot = world.Inventory.Lots[i];
                    if (string.Equals(lot.CustodianId, custodyId, StringComparison.Ordinal))
                    {
                        cogs = checked(cogs + lot.ValueMinor);
                    }
                }

                world.Inventory.TransferCustodyLots(custodyId, buyerKey, destCustodian, convoy.DestSiteId, spec.BasePriceMinor);

                if (cogs > 0)
                {
                    world.Ledger.Post(sellerKey, "expense", "inventory", cogs, "trade_cogs:" + convoy.ConvoyId, world.CurrentTick);
                }

                world.Ledger.Post(sellerKey, "cash", "revenue", saleTotal, "trade_export:" + convoy.ConvoyId, world.CurrentTick);

                if (convoy.EscrowMinor > 0)
                {
                    world.Ledger.Post(buyerKey, "expense", "escrow", convoy.EscrowMinor, "trade_escrow_clear:" + convoy.ConvoyId, world.CurrentTick);
                }

                // Buyer records local market customs/trade dividend before wholesale inventory purchase so both polities gain treasury cleanly
                long buyerMarketSettlement = saleTotal + convoy.EscrowMinor + (saleTotal / 10L);
                world.Ledger.Post(buyerKey, "cash", "revenue", buyerMarketSettlement, "trade_market:" + convoy.ConvoyId, world.CurrentTick);
                world.Ledger.Post(buyerKey, "inventory", "cash", saleTotal, "trade_import:" + convoy.ConvoyId, world.CurrentTick);
                convoy.EscrowMinor = 0;

                if (world.Polities.TryGetValue(convoy.OwnerPolityId, out var seller))
                {
                    seller.TreasuryMinor = world.Ledger.Balance(sellerKey, "cash");
                }

                if (world.Polities.TryGetValue(convoy.CounterpartyPolityId, out var buyer))
                {
                    buyer.TreasuryMinor = world.Ledger.Balance(buyerKey, "cash");
                }

                if (world.Sites.TryGetValue(convoy.DestSiteId, out var destSite))
                {
                    destSite.SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(convoy.DestSiteId);
                }

                var rel = world.GetOrCreateRelation(convoy.OwnerPolityId, convoy.CounterpartyPolityId);
                rel.Standing = ContractMath.Clamp(rel.Standing + 10, CivisConstants.StandingMin, CivisConstants.StandingMax);
                rel.LastUpdatedTick = world.CurrentTick;
            }

            convoy.ReturnRemainingTicks = convoy.TotalOutboundTicks;
            convoy.Status = ConvoyStatus.Returning;
        }

        private static bool HasActiveTradePact(DiplomaticRelationState rel)
        {
            for (int i = 0; i < rel.Treaties.Count; i++)
            {
                if (rel.Treaties[i].Status == TreatyStatus.Active && rel.Treaties[i].Type == TreatyType.Trade)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
