using System;
using System.Collections.Generic;
using System.IO;

namespace Wsii.Civis.Core
{
    public enum ConvoyKind : byte { Supply = 0, Trade = 1 }

    /// <summary>
    /// p1r freight states plus Lost for physical interdiction. String form matches
    /// p1r/freight.py so BDD assertions and oracle cross-checks are literal.
    /// </summary>
    public enum ConvoyState : byte
    {
        Dispatched = 0,
        Held = 1,
        Delivered = 2,
        Returning = 3,
        Returned = 4,
        Cancelled = 5,
        Lost = 6
    }

    public enum ConvoyDomain : byte { Land = 0, Sea = 1 }
    public enum ConvoyVehicleClass : byte { Heavy = 0, Light = 1, Barge = 2 }

    public static class ConvoyStateRules
    {
        public static string Name(ConvoyState state) { return state.ToString().ToLowerInvariant(); }
        public static bool IsActive(ConvoyState state)
        {
            return state == ConvoyState.Dispatched || state == ConvoyState.Held || state == ConvoyState.Returning;
        }
    }

    public sealed class ConvoyException : InvalidOperationException
    {
        public readonly string Code;

        public ConvoyException(string code, string detail) : base(detail)
        {
            Code = code ?? string.Empty;
        }
    }

    [Serializable]
    public sealed class CivisRouteEdge
    {
        public string Id = string.Empty;
        public string A = string.Empty;
        public string B = string.Empty;
        public long TravelTicks;
        public int HeavySlots;
        public int LightSlots;
        public ConvoyDomain Domain = ConvoyDomain.Land;

        public string Other(string node)
        {
            if (string.Equals(node, A, StringComparison.Ordinal)) return B;
            if (string.Equals(node, B, StringComparison.Ordinal)) return A;
            throw new ConvoyException("no_route", "edge " + Id + " does not touch " + node);
        }

        public int Slots(ConvoyVehicleClass vehicleClass)
        {
            switch (vehicleClass)
            {
                case ConvoyVehicleClass.Heavy: return HeavySlots;
                case ConvoyVehicleClass.Light: return LightSlots;
                default: return LightSlots;
            }
        }
    }

    /// <summary>
    /// Pathing abstraction: the core never references Game.Pathfind or WaterSystem.
    /// The Mod supplies a thin adapter backed by Game.Pathfind / WaterSystem.
    /// </summary>
    public interface ICivisConvoyPathing
    {
        IReadOnlyList<CivisRouteEdge> Edges { get; }
        IReadOnlyList<string> Route(string source, string dest, ConvoyVehicleClass vehicleClass,
            ISet<string> closedEdges, ConvoyDomain domain);
        long PathTicks(IReadOnlyList<string> edgePath);
    }

    /// <summary>
    /// Optional water-depth check abstraction (WaterSystem adapter lives in the Mod).
    /// Returns integer centimetres so no float enters simulation rules.
    /// </summary>
    public interface ICivisWaterDepthProbe
    {
        int DepthCentimetres(string node);
    }

    /// <summary>
    /// Deterministic bidirectional graph, shortest ticks then edge-id/path signature,
    /// mirroring p1r/freight.py RouteNetwork exactly.
    /// </summary>
    public sealed class CivisConvoyNetwork : ICivisConvoyPathing
    {
        private readonly Dictionary<string, CivisRouteEdge> _edges =
            new Dictionary<string, CivisRouteEdge>(StringComparer.Ordinal);
        private readonly Dictionary<string, List<CivisRouteEdge>> _adjacency =
            new Dictionary<string, List<CivisRouteEdge>>(StringComparer.Ordinal);

        public CivisConvoyNetwork(IEnumerable<CivisRouteEdge> edges)
        {
            if (edges == null)
            {
                throw new ArgumentNullException(nameof(edges));
            }
            foreach (CivisRouteEdge edge in edges)
            {
                AddEdge(edge);
            }
        }

        public IReadOnlyList<CivisRouteEdge> Edges
        {
            get
            {
                var list = new List<CivisRouteEdge>(_edges.Values);
                list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                return list;
            }
        }

        public void AddEdge(CivisRouteEdge edge)
        {
            if (edge == null || string.IsNullOrWhiteSpace(edge.Id))
            {
                throw new ConvoyException("invalid_route", "edge id required");
            }
            _edges[edge.Id] = edge;
            foreach (string node in new[] { edge.A, edge.B })
            {
                if (!_adjacency.TryGetValue(node, out var list))
                {
                    list = new List<CivisRouteEdge>();
                    _adjacency[node] = list;
                }
                if (!list.Contains(edge))
                {
                    list.Add(edge);
                }
            }
        }

        public IReadOnlyList<string> Route(string source, string dest, ConvoyVehicleClass vehicleClass,
            ISet<string> closedEdges, ConvoyDomain domain)
        {
            if (string.Equals(source, dest, StringComparison.Ordinal))
            {
                return Array.Empty<string>();
            }

            var closed = closedEdges ?? new HashSet<string>(StringComparer.Ordinal);
            var best = new Dictionary<string, KeyValuePair<long, string>>(StringComparer.Ordinal);
            // Queue items: (ticks, path signature, node). Deterministic by signature tie-break.
            var queue = new List<RouteCandidate> { new RouteCandidate(0L, string.Empty, source) };
            best[source] = new KeyValuePair<long, string>(0L, string.Empty);

            while (queue.Count > 0)
            {
                int bestIndex = 0;
                for (int i = 1; i < queue.Count; i++)
                {
                    if (CompareCandidate(queue[i], queue[bestIndex]) < 0)
                    {
                        bestIndex = i;
                    }
                }
                RouteCandidate current = queue[bestIndex];
                queue.RemoveAt(bestIndex);

                if (string.Equals(current.Node, dest, StringComparison.Ordinal))
                {
                    return SplitSignature(current.Signature);
                }

                var known = best.TryGetValue(current.Node, out var knownValue)
                    ? knownValue
                    : new KeyValuePair<long, string>(long.MaxValue, string.Empty);
                if (current.Ticks > known.Key
                    || (current.Ticks == known.Key && string.CompareOrdinal(current.Signature, known.Value) > 0))
                {
                    continue;
                }

                if (!_adjacency.TryGetValue(current.Node, out var edges))
                {
                    continue;
                }
                var sorted = new List<CivisRouteEdge>(edges);
                sorted.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                foreach (CivisRouteEdge edge in sorted)
                {
                    if (closed.Contains(edge.Id) || edge.Slots(vehicleClass) <= 0 || edge.Domain != domain)
                    {
                        continue;
                    }
                    string next = edge.Other(current.Node);
                    string signature = current.Signature.Length == 0
                        ? edge.Id
                        : current.Signature + "\u001f" + edge.Id;
                    long candidateTicks = checked(current.Ticks + edge.TravelTicks);
                    if (!best.TryGetValue(next, out var previous)
                        || candidateTicks < previous.Key
                        || (candidateTicks == previous.Key && string.CompareOrdinal(signature, previous.Value) < 0))
                    {
                        best[next] = new KeyValuePair<long, string>(candidateTicks, signature);
                        queue.Add(new RouteCandidate(candidateTicks, signature, next));
                    }
                }
            }

            throw new ConvoyException("no_route", "no route " + source + " -> " + dest + " for " + vehicleClass);
        }

        private static int CompareCandidate(RouteCandidate a, RouteCandidate b)
        {
            int cmp = a.Ticks.CompareTo(b.Ticks);
            return cmp != 0 ? cmp : string.CompareOrdinal(a.Signature, b.Signature);
        }

        private static IReadOnlyList<string> SplitSignature(string signature)
        {
            if (signature.Length == 0)
            {
                return Array.Empty<string>();
            }
            return signature.Split('\u001f');
        }

        public long PathTicks(IReadOnlyList<string> edgePath)
        {
            long total = 0L;
            foreach (string edgeId in edgePath)
            {
                if (!_edges.TryGetValue(edgeId, out var edge))
                {
                    throw new ConvoyException("no_route", "unknown edge " + edgeId);
                }
                total = checked(total + edge.TravelTicks);
            }
            return total;
        }

        private readonly struct RouteCandidate
        {
            public readonly long Ticks;
            public readonly string Signature;
            public readonly string Node;

            public RouteCandidate(long ticks, string signature, string node)
            {
                Ticks = ticks;
                Signature = signature;
                Node = node;
            }
        }
    }

    public sealed class CivisConvoyVehicle
    {
        public string Id = string.Empty;
        public string OwnerId = string.Empty;
        public ConvoyVehicleClass VehicleClass;
        public long CapacityKg;
        public readonly HashSet<string> StorageClasses = new HashSet<string>(StringComparer.Ordinal);
        public string Node = string.Empty;
        public string HomeNode = string.Empty;
        public bool Busy;
    }

    public sealed class CivisConvoyDriver
    {
        public string Id = string.Empty;
        public string EmployerId = string.Empty;
        public bool OnStrike;
        public string AssignedVehicleId = string.Empty;

        public bool Available { get { return !OnStrike && string.IsNullOrEmpty(AssignedVehicleId); } }
    }

    /// <summary>
    /// A physical convoy contract: source/destination nodes, goods, price, and settlement
    /// accounts. Supply convoys use zero price (internal custody transfer).
    /// </summary>
    public sealed class CivisConvoyContract
    {
        public string Id = string.Empty;
        public ConvoyKind Kind;
        public string BuyerId = string.Empty;
        public string SellerId = string.Empty;
        public string ResourceId = string.Empty;
        public long Quantity;
        public long UnitPriceMinor;
        public string SourceNode = string.Empty;
        public string DestNode = string.Empty;
        public string SourceLocationId = string.Empty;
        public string DestLocationId = string.Empty;
        public uint SourceSiteId;
        public uint DestSiteId;
        public bool AllowPartial = true;
        public long DueTick = -1L;
        public long DeliveredUnits;
        public long InFlightUnits;

        public long OutstandingUnits { get { return Quantity - DeliveredUnits - InFlightUnits; } }
    }

    /// <summary>
    /// Physical, non-teleporting convoy entity. Cargo custodian is the vehicle until
    /// delivery; the transit ledger holds FIFO cost basis and escrow in integer minors.
    /// </summary>
    public sealed class CivisConvoy
    {
        public string Id = string.Empty;
        public string ContractId = string.Empty;
        public string VehicleId = string.Empty;
        public string DriverId = string.Empty;
        public ConvoyKind Kind;
        public ConvoyDomain Domain;
        public string ResourceId = string.Empty;
        public long Quantity;
        public string SourceNode = string.Empty;
        public string DestNode = string.Empty;
        public string[] EdgePath = Array.Empty<string>();
        public long RemainingTicks;
        public long EscrowMinor;
        public long TransitCostMinor;
        public string Custody = string.Empty;
        public ConvoyState State = ConvoyState.Dispatched;
        public long DepartTick;
        public long HoldTicks;
        public uint SourceSiteId;
        public uint DestSiteId;
        public int InterdictionBp;
    }

    public readonly struct ConvoyEvent
    {
        public readonly long Tick;
        public readonly string Type;
        public readonly string ConvoyId;

        public ConvoyEvent(long tick, string type, string convoyId)
        {
            Tick = tick;
            Type = type ?? string.Empty;
            ConvoyId = convoyId ?? string.Empty;
        }
    }

    /// <summary>
    /// WBS 2.3 convoy movement and settlement. Mirrors p1r/freight.py F1/F2 contracts:
    /// escrow reservation at dispatch, custody transfer, closure -> Held with stopped clock,
    /// reroute with escrow top-up, exactly-once delivery, return legs, and cancel/interdict.
    /// </summary>
    public sealed class CivisConvoyService
    {
        private const long HeavyHandlingMinor = 1000L;
        private const long LightHandlingMinor = 500L;
        private const long FuelPerEdge = 1L;
        private const long DriverWageMinorPerTick = 100L;

        private readonly ICivisConvoyPathing _pathing;
        private readonly CivisGoodsCatalog _goods;
        private readonly CivisStore _store;
        private readonly CivisLedger _ledger;

        private readonly Dictionary<string, CivisConvoyVehicle> _vehicles =
            new Dictionary<string, CivisConvoyVehicle>(StringComparer.Ordinal);
        private readonly Dictionary<string, CivisConvoyDriver> _drivers =
            new Dictionary<string, CivisConvoyDriver>(StringComparer.Ordinal);
        private readonly Dictionary<string, CivisConvoyContract> _contracts =
            new Dictionary<string, CivisConvoyContract>(StringComparer.Ordinal);
        private readonly SortedDictionary<string, CivisConvoy> _convoys =
            new SortedDictionary<string, CivisConvoy>(StringComparer.Ordinal);

        private long _seq;

        public CivisConvoyService(ICivisConvoyPathing pathing, CivisGoodsCatalog goods,
            CivisStore store, CivisLedger ledger)
        {
            _pathing = pathing ?? throw new ArgumentNullException(nameof(pathing));
            _goods = goods ?? throw new ArgumentNullException(nameof(goods));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        }

        public IReadOnlyDictionary<string, CivisConvoyVehicle> Vehicles { get { return _vehicles; } }
        public IReadOnlyDictionary<string, CivisConvoyDriver> Drivers { get { return _drivers; } }
        public IReadOnlyDictionary<string, CivisConvoyContract> Contracts { get { return _contracts; } }
        public IReadOnlyDictionary<string, CivisConvoy> Convoys { get { return _convoys; } }

        public void AddVehicle(CivisConvoyVehicle vehicle)
        {
            if (vehicle == null || string.IsNullOrWhiteSpace(vehicle.Id))
            {
                throw new ConvoyException("unknown_reference", "vehicle id required");
            }
            _vehicles[vehicle.Id] = vehicle;
        }

        public void AddDriver(CivisConvoyDriver driver)
        {
            if (driver == null || string.IsNullOrWhiteSpace(driver.Id))
            {
                throw new ConvoyException("unknown_reference", "driver id required");
            }
            _drivers[driver.Id] = driver;
        }

        public CivisConvoyContract AddContract(CivisConvoyContract contract)
        {
            if (contract == null || string.IsNullOrWhiteSpace(contract.Id))
            {
                throw new ConvoyException("invalid_command", "contract id required");
            }
            if (_contracts.ContainsKey(contract.Id))
            {
                throw new ConvoyException("invalid_command", "duplicate contract " + contract.Id);
            }
            if (!_goods.Contains(contract.ResourceId))
            {
                throw new ConvoyException("unknown_reference", "unknown resource " + contract.ResourceId);
            }
            if (contract.Quantity <= 0L)
            {
                throw new ConvoyException("invalid_command", "quantity must be positive");
            }
            _contracts[contract.Id] = contract;
            return contract;
        }

        public void SetStrike(string employerId, bool onStrike)
        {
            foreach (CivisConvoyDriver driver in _drivers.Values)
            {
                if (string.Equals(driver.EmployerId, employerId, StringComparison.Ordinal))
                {
                    driver.OnStrike = onStrike;
                }
            }
        }

        public long Quote(CivisConvoyContract contract, CivisConvoyVehicle vehicle, IReadOnlyList<string> edgePath)
        {
            long travel = _pathing.PathTicks(edgePath);
            long handling = vehicle.VehicleClass == ConvoyVehicleClass.Heavy ? HeavyHandlingMinor : LightHandlingMinor;
            long fuelUnit = _goods.Get("fuel").BasePriceMinor;
            long edges = edgePath.Count * 2L;
            long ticks = travel * 2L;
            return checked(handling + edges * FuelPerEdge * fuelUnit + ticks * DriverWageMinorPerTick);
        }

        public CivisConvoy Dispatch(string contractId, string vehicleId, long quantity, long tick,
            ISet<string> closedEdges, ConvoyDomain domain)
        {
            if (!_contracts.TryGetValue(contractId ?? string.Empty, out var contract))
            {
                throw new ConvoyException("unknown_reference", "unknown contract " + contractId);
            }
            if (quantity <= 0L || quantity > contract.OutstandingUnits)
            {
                throw new ConvoyException("invalid_command", "quantity outside outstanding units");
            }
            if (!contract.AllowPartial && quantity != contract.OutstandingUnits)
            {
                throw new ConvoyException("invalid_command", "partial delivery is not allowed");
            }
            if (!_vehicles.TryGetValue(vehicleId ?? string.Empty, out var vehicle))
            {
                throw new ConvoyException("unknown_reference", "unknown vehicle " + vehicleId);
            }
            if (vehicle.Busy)
            {
                throw new ConvoyException("no_crew", "vehicle " + vehicleId + " is already committed");
            }

            GoodDefinition good = _goods.Get(contract.ResourceId);
            long mass = checked(good.MassKg * quantity);
            if (mass > vehicle.CapacityKg)
            {
                throw new ConvoyException("incompatible_vehicle", "cargo mass exceeds vehicle capacity");
            }
            if (!vehicle.StorageClasses.Contains(CivisStorageClass.SlotFamily(good.StorageClass))
                && !vehicle.StorageClasses.Contains(good.StorageClass))
            {
                throw new ConvoyException("incompatible_vehicle", "vehicle cannot carry " + good.StorageClass);
            }

            CivisConvoyDriver driver = PickDriver(vehicle.OwnerId);
            if (driver == null)
            {
                throw new ConvoyException("no_crew", "no available driver for " + vehicle.OwnerId);
            }

            long available = _store.Available(contract.ResourceId, contract.SellerId, contract.SourceLocationId);
            if (available < quantity)
            {
                throw new ConvoyException("insufficient_accessible_stock", available + " < " + quantity);
            }

            IReadOnlyList<string> reposition = _pathing.Route(vehicle.Node, contract.SourceNode,
                vehicle.VehicleClass, closedEdges, domain);
            IReadOnlyList<string> edgePath = _pathing.Route(contract.SourceNode, contract.DestNode,
                vehicle.VehicleClass, closedEdges, domain);
            long escrow = Quote(contract, vehicle, edgePath);
            ReserveEscrow(contract.BuyerId, escrow, tick);

            CivisConsumeResult consumed = _store.Consume(
                contract.ResourceId, quantity, contract.SellerId, contract.SourceLocationId);

            _seq = checked(_seq + 1);
            string convoyId = "convoy/" + _seq.ToString("D5", System.Globalization.CultureInfo.InvariantCulture);
            var convoy = new CivisConvoy
            {
                Id = convoyId,
                ContractId = contract.Id,
                VehicleId = vehicle.Id,
                DriverId = driver.Id,
                Kind = contract.Kind,
                Domain = domain,
                ResourceId = contract.ResourceId,
                Quantity = quantity,
                SourceNode = contract.SourceNode,
                DestNode = contract.DestNode,
                EdgePath = ToArray(edgePath),
                RemainingTicks = checked(_pathing.PathTicks(reposition) + _pathing.PathTicks(edgePath)),
                EscrowMinor = escrow,
                TransitCostMinor = consumed.CostMinor,
                Custody = "custody/" + vehicle.Id,
                State = ConvoyState.Dispatched,
                DepartTick = tick,
                SourceSiteId = contract.SourceSiteId,
                DestSiteId = contract.DestSiteId
            };
            _convoys[convoyId] = convoy;
            vehicle.Busy = true;
            vehicle.Node = contract.SourceNode;
            driver.AssignedVehicleId = vehicle.Id;
            contract.InFlightUnits = checked(contract.InFlightUnits + quantity);
            return convoy;
        }

        private CivisConvoyDriver PickDriver(string employerId)
        {
            string selected = null;
            foreach (CivisConvoyDriver driver in _drivers.Values)
            {
                if (string.Equals(driver.EmployerId, employerId, StringComparison.Ordinal)
                    && driver.Available
                    && (selected == null || string.CompareOrdinal(driver.Id, selected) < 0))
                {
                    selected = driver.Id;
                }
            }
            return selected == null ? null : _drivers[selected];
        }

        private void ReserveEscrow(string ownerId, long amount, long tick)
        {
            if (_ledger.Balance(ownerId, "cash") < amount)
            {
                throw new ConvoyException("insufficient_liquidity",
                    ownerId + " has " + _ledger.Balance(ownerId, "cash") + " < " + amount);
            }
            _ledger.Post(ownerId, "escrow", "cash", amount, "freight_escrow", tick);
        }

        public List<ConvoyEvent> AdvanceTick(long tick, ISet<string> closedEdges)
        {
            var events = new List<ConvoyEvent>();
            var closed = closedEdges ?? new HashSet<string>(StringComparer.Ordinal);
            foreach (CivisConvoy convoy in _convoys.Values)
            {
                if (!ConvoyStateRules.IsActive(convoy.State))
                {
                    continue;
                }

                bool blocked = false;
                foreach (string edgeId in convoy.EdgePath)
                {
                    if (closed.Contains(edgeId))
                    {
                        blocked = true;
                        break;
                    }
                }

                if (blocked)
                {
                    if (convoy.State != ConvoyState.Held)
                    {
                        convoy.State = ConvoyState.Held;
                        events.Add(new ConvoyEvent(tick, "held", convoy.Id));
                    }
                    convoy.HoldTicks = checked(convoy.HoldTicks + 1);
                    continue;
                }

                if (convoy.State == ConvoyState.Held)
                {
                    convoy.State = ConvoyState.Dispatched;
                    events.Add(new ConvoyEvent(tick, "resumed", convoy.Id));
                }

                convoy.RemainingTicks--;
                if (convoy.RemainingTicks > 0L)
                {
                    continue;
                }

                if (convoy.State == ConvoyState.Dispatched)
                {
                    Deliver(convoy, tick);
                    events.Add(new ConvoyEvent(tick, "delivered", convoy.Id));
                    convoy.State = ConvoyState.Returning;
                    convoy.RemainingTicks = _pathing.PathTicks(convoy.EdgePath);
                }
                else if (convoy.State == ConvoyState.Returning)
                {
                    CompleteReturn(convoy);
                    events.Add(new ConvoyEvent(tick, "returned", convoy.Id));
                }
            }
            return events;
        }

        private void Deliver(CivisConvoy convoy, long tick)
        {
            if (!_contracts.TryGetValue(convoy.ContractId, out var contract))
            {
                throw new ConvoyException("unknown_reference", "unknown contract " + convoy.ContractId);
            }

            long unitCost = convoy.TransitCostMinor / Math.Max(convoy.Quantity, 1L);
            _store.Add(contract.BuyerId, contract.BuyerId, contract.DestLocationId,
                convoy.ResourceId, convoy.Quantity, unitCost, tick);

            long commodity = checked(convoy.Quantity * contract.UnitPriceMinor);
            if (commodity > 0L)
            {
                // Buyer books inventory at cost and the markup as expense.
                if (convoy.TransitCostMinor > 0L)
                {
                    _ledger.Post(contract.BuyerId, "inventory", "cash", convoy.TransitCostMinor, "goods_in", tick);
                }
                if (commodity > convoy.TransitCostMinor)
                {
                    _ledger.Post(contract.BuyerId, "expense", "cash",
                        commodity - convoy.TransitCostMinor, "commodity_markup", tick);
                }

                // Seller removes inventory at cost and recognises revenue as cash.
                if (convoy.TransitCostMinor > 0L)
                {
                    _ledger.Post(contract.SellerId, "expense", "inventory",
                        convoy.TransitCostMinor, "cogs", tick);
                }
                _ledger.Post(contract.SellerId, "cash", "revenue", commodity, "sale", tick);
            }
            else if (convoy.TransitCostMinor > 0L)
            {
                // Supply convoys are internal custody transfers: no commodity sale,
                // but the FIFO cost basis must still move between owners' books.
                _ledger.Post(contract.SellerId, "expense", "inventory",
                    convoy.TransitCostMinor, "supply_out", tick);
                _ledger.Post(contract.BuyerId, "inventory", "opening_equity",
                    convoy.TransitCostMinor, "supply_in", tick);
            }

            if (convoy.EscrowMinor > 0L)
            {
                _ledger.Post(contract.BuyerId, "expense", "escrow", convoy.EscrowMinor, "freight", tick);
            }

            convoy.State = ConvoyState.Delivered;
            contract.DeliveredUnits = checked(contract.DeliveredUnits + convoy.Quantity);
            contract.InFlightUnits -= convoy.Quantity;
            convoy.Custody = "custody/" + contract.BuyerId;
        }

        public CivisConvoy Reroute(string convoyId, ISet<string> closedEdges, long tick,
            string requiredEdgeId = null)
        {
            if (!_convoys.TryGetValue(convoyId ?? string.Empty, out var convoy))
            {
                throw new ConvoyException("unknown_reference", "unknown convoy " + convoyId);
            }
            if (convoy.State != ConvoyState.Held && convoy.State != ConvoyState.Dispatched)
            {
                throw new ConvoyException("invalid_command", "convoy " + convoyId + " is " + convoy.State);
            }
            if (!_contracts.TryGetValue(convoy.ContractId, out var contract))
            {
                throw new ConvoyException("unknown_reference", "unknown contract " + convoy.ContractId);
            }
            if (!_vehicles.TryGetValue(convoy.VehicleId, out var vehicle))
            {
                throw new ConvoyException("unknown_reference", "unknown vehicle " + convoy.VehicleId);
            }

            IReadOnlyList<string> newPath = _pathing.Route(
                convoy.SourceNode, convoy.DestNode, vehicle.VehicleClass, closedEdges, convoy.Domain);
            if (SamePath(newPath, convoy.EdgePath))
            {
                throw new ConvoyException("no_route", "no alternative path avoids the closure");
            }
            if (!string.IsNullOrEmpty(requiredEdgeId))
            {
                bool found = false;
                foreach (string edge in newPath)
                {
                    if (string.Equals(edge, requiredEdgeId, StringComparison.Ordinal)) found = true;
                }
                if (!found)
                {
                    throw new ConvoyException("no_route", "route " + requiredEdgeId + " is not on the new path");
                }
            }

            long newTotal = Quote(contract, vehicle, newPath);
            long extra = Math.Max(0L, newTotal - convoy.EscrowMinor);
            if (extra > 0L)
            {
                ReserveEscrow(contract.BuyerId, extra, tick);
                convoy.EscrowMinor = checked(convoy.EscrowMinor + extra);
            }
            convoy.EdgePath = ToArray(newPath);
            convoy.RemainingTicks = _pathing.PathTicks(convoy.EdgePath);
            convoy.State = ConvoyState.Dispatched;
            return convoy;
        }

        public CivisConvoy Cancel(string convoyId, long tick)
        {
            if (!_convoys.TryGetValue(convoyId ?? string.Empty, out var convoy))
            {
                throw new ConvoyException("unknown_reference", "unknown convoy " + convoyId);
            }
            if (convoy.State != ConvoyState.Dispatched)
            {
                throw new ConvoyException("invalid_command", "convoy " + convoyId + " cannot be cancelled");
            }
            if (!_contracts.TryGetValue(convoy.ContractId, out var contract))
            {
                throw new ConvoyException("unknown_reference", "unknown contract " + convoy.ContractId);
            }

            long unitCost = convoy.TransitCostMinor / Math.Max(convoy.Quantity, 1L);
            _store.Add(contract.SellerId, contract.SellerId, contract.SourceLocationId,
                convoy.ResourceId, convoy.Quantity, unitCost, tick);
            if (convoy.EscrowMinor > 0L)
            {
                _ledger.Post(contract.BuyerId, "cash", "escrow", convoy.EscrowMinor, "cancel_refund", tick);
            }
            FreeVehicleAndDriver(convoy);
            contract.InFlightUnits -= convoy.Quantity;
            convoy.State = ConvoyState.Cancelled;
            convoy.Custody = string.Empty;
            return convoy;
        }

        /// <summary>
        /// Interdiction/ambush: cargo in custody is lost, escrow settles as a transport loss,
        /// and no destination stock or phantom payment is created.
        /// </summary>
        public CivisConvoy Interdict(string convoyId, long tick, int damageBp)
        {
            if (!_convoys.TryGetValue(convoyId ?? string.Empty, out var convoy))
            {
                throw new ConvoyException("unknown_reference", "unknown convoy " + convoyId);
            }
            if (!ConvoyStateRules.IsActive(convoy.State))
            {
                throw new ConvoyException("invalid_command", "convoy " + convoyId + " is not in transit");
            }
            if (!_contracts.TryGetValue(convoy.ContractId, out var contract))
            {
                throw new ConvoyException("unknown_reference", "unknown contract " + convoy.ContractId);
            }

            // Cargo leaves custody permanently. FIFO cost basis is expensed by the seller;
            // commodity revenue never accrues and escrow is consumed by the loss.
            int bp = ContractMath.Clamp(damageBp, 0, CivisConstants.BasisPointsMax);
            long lostCost = CivisMoney.ApplyBp(convoy.TransitCostMinor, bp);
            if (lostCost > 0L)
            {
                _ledger.Post(contract.SellerId, "expense", "inventory", lostCost, "convoy_lost", tick);
            }
            if (convoy.EscrowMinor > 0L)
            {
                _ledger.Post(contract.BuyerId, "expense", "escrow", convoy.EscrowMinor, "freight_lost", tick);
            }
            FreeVehicleAndDriver(convoy);
            contract.InFlightUnits -= convoy.Quantity;
            convoy.State = ConvoyState.Lost;
            convoy.Custody = string.Empty;
            convoy.InterdictionBp = bp;
            return convoy;
        }

        private void CompleteReturn(CivisConvoy convoy)
        {
            FreeVehicleAndDriver(convoy);
            convoy.State = ConvoyState.Returned;
            convoy.Custody = string.Empty;
        }

        private void FreeVehicleAndDriver(CivisConvoy convoy)
        {
            if (_vehicles.TryGetValue(convoy.VehicleId, out var vehicle))
            {
                vehicle.Busy = false;
                vehicle.Node = convoy.SourceNode;
            }
            if (_drivers.TryGetValue(convoy.DriverId, out var driver))
            {
                driver.AssignedVehicleId = string.Empty;
            }
        }

        private static bool SamePath(IReadOnlyList<string> a, IReadOnlyList<string> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++)
            {
                if (!string.Equals(a[i], b[i], StringComparison.Ordinal)) return false;
            }
            return true;
        }

        private static string[] ToArray(IReadOnlyList<string> values)
        {
            var result = new string[values.Count];
            for (int i = 0; i < values.Count; i++)
            {
                result[i] = values[i];
            }
            return result;
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt64("seq", _seq);
            block.WriteInt32("vehicle_count", _vehicles.Count);
            int idx = 0;
            foreach (var kv in _vehicles)
            {
                var v = kv.Value;
                block.WriteBlock("veh_" + idx, b =>
                {
                    b.WriteString("id", v.Id);
                    b.WriteString("owner", v.OwnerId);
                    b.WriteByte("class", (byte)v.VehicleClass);
                    b.WriteInt64("capacity_kg", v.CapacityKg);
                    int s = 0;
                    foreach (string cls in v.StorageClasses)
                    {
                        b.WriteString("class_" + s++, cls);
                    }
                    b.WriteInt32("class_count", s);
                    b.WriteString("node", v.Node);
                    b.WriteString("home", v.HomeNode);
                    b.WriteBool("busy", v.Busy);
                });
                idx++;
            }

            block.WriteInt32("driver_count", _drivers.Count);
            idx = 0;
            foreach (var kv in _drivers)
            {
                var d = kv.Value;
                block.WriteBlock("drv_" + idx, b =>
                {
                    b.WriteString("id", d.Id);
                    b.WriteString("employer", d.EmployerId);
                    b.WriteBool("strike", d.OnStrike);
                    b.WriteString("assigned", d.AssignedVehicleId);
                });
                idx++;
            }

            block.WriteInt32("contract_count", _contracts.Count);
            idx = 0;
            foreach (var kv in _contracts)
            {
                var c = kv.Value;
                block.WriteBlock("ctr_" + idx, b =>
                {
                    b.WriteString("id", c.Id);
                    b.WriteByte("kind", (byte)c.Kind);
                    b.WriteString("buyer", c.BuyerId);
                    b.WriteString("seller", c.SellerId);
                    b.WriteString("resource", c.ResourceId);
                    b.WriteInt64("qty", c.Quantity);
                    b.WriteInt64("price", c.UnitPriceMinor);
                    b.WriteString("source_node", c.SourceNode);
                    b.WriteString("dest_node", c.DestNode);
                    b.WriteString("source_loc", c.SourceLocationId);
                    b.WriteString("dest_loc", c.DestLocationId);
                    b.WriteUInt32("source_site", c.SourceSiteId);
                    b.WriteUInt32("dest_site", c.DestSiteId);
                    b.WriteBool("partial", c.AllowPartial);
                    b.WriteInt64("due", c.DueTick);
                    b.WriteInt64("delivered", c.DeliveredUnits);
                    b.WriteInt64("in_flight", c.InFlightUnits);
                });
                idx++;
            }

            block.WriteInt32("convoy_count", _convoys.Count);
            idx = 0;
            foreach (var kv in _convoys)
            {
                var c = kv.Value;
                block.WriteBlock("cnv_" + idx, b =>
                {
                    b.WriteString("id", c.Id);
                    b.WriteString("contract", c.ContractId);
                    b.WriteString("vehicle", c.VehicleId);
                    b.WriteString("driver", c.DriverId);
                    b.WriteByte("kind", (byte)c.Kind);
                    b.WriteByte("domain", (byte)c.Domain);
                    b.WriteString("resource", c.ResourceId);
                    b.WriteInt64("qty", c.Quantity);
                    b.WriteString("source_node", c.SourceNode);
                    b.WriteString("dest_node", c.DestNode);
                    b.WriteInt32("path_count", c.EdgePath.Length);
                    for (int e = 0; e < c.EdgePath.Length; e++)
                    {
                        b.WriteString("edge_" + e, c.EdgePath[e]);
                    }
                    b.WriteInt64("remaining", c.RemainingTicks);
                    b.WriteInt64("escrow", c.EscrowMinor);
                    b.WriteInt64("transit_cost", c.TransitCostMinor);
                    b.WriteString("custody", c.Custody);
                    b.WriteByte("state", (byte)c.State);
                    b.WriteInt64("depart", c.DepartTick);
                    b.WriteInt64("hold_ticks", c.HoldTicks);
                    b.WriteUInt32("source_site", c.SourceSiteId);
                    b.WriteUInt32("dest_site", c.DestSiteId);
                    b.WriteInt32("interdiction_bp", c.InterdictionBp);
                });
                idx++;
            }
        }

        public void LoadFrom(KeyedBlockReader block)
        {
            _vehicles.Clear();
            _drivers.Clear();
            _contracts.Clear();
            _convoys.Clear();

            _seq = block.GetInt64("seq", 0);
            int vCount = block.GetInt32("vehicle_count", 0);
            for (int i = 0; i < vCount; i++)
            {
                if (!block.TryGetBlock("veh_" + i, out var b)) continue;
                var v = new CivisConvoyVehicle
                {
                    Id = b.GetString("id", string.Empty),
                    OwnerId = b.GetString("owner", string.Empty),
                    VehicleClass = (ConvoyVehicleClass)b.GetByte("class", 0),
                    CapacityKg = b.GetInt64("capacity_kg", 0),
                    Node = b.GetString("node", string.Empty),
                    HomeNode = b.GetString("home", string.Empty),
                    Busy = b.GetBool("busy")
                };
                int count = b.GetInt32("class_count", 0);
                for (int s = 0; s < count; s++)
                {
                    v.StorageClasses.Add(b.GetString("class_" + s, string.Empty));
                }
                _vehicles[v.Id] = v;
            }

            int dCount = block.GetInt32("driver_count", 0);
            for (int i = 0; i < dCount; i++)
            {
                if (!block.TryGetBlock("drv_" + i, out var b)) continue;
                var d = new CivisConvoyDriver
                {
                    Id = b.GetString("id", string.Empty),
                    EmployerId = b.GetString("employer", string.Empty),
                    OnStrike = b.GetBool("strike"),
                    AssignedVehicleId = b.GetString("assigned", string.Empty)
                };
                _drivers[d.Id] = d;
            }

            int cCount = block.GetInt32("contract_count", 0);
            for (int i = 0; i < cCount; i++)
            {
                if (!block.TryGetBlock("ctr_" + i, out var b)) continue;
                var c = new CivisConvoyContract
                {
                    Id = b.GetString("id", string.Empty),
                    Kind = (ConvoyKind)b.GetByte("kind", 0),
                    BuyerId = b.GetString("buyer", string.Empty),
                    SellerId = b.GetString("seller", string.Empty),
                    ResourceId = b.GetString("resource", string.Empty),
                    Quantity = b.GetInt64("qty", 0),
                    UnitPriceMinor = b.GetInt64("price", 0),
                    SourceNode = b.GetString("source_node", string.Empty),
                    DestNode = b.GetString("dest_node", string.Empty),
                    SourceLocationId = b.GetString("source_loc", string.Empty),
                    DestLocationId = b.GetString("dest_loc", string.Empty),
                    SourceSiteId = b.GetUInt32("source_site", 0),
                    DestSiteId = b.GetUInt32("dest_site", 0),
                    AllowPartial = b.GetBool("partial", true),
                    DueTick = b.GetInt64("due", -1L),
                    DeliveredUnits = b.GetInt64("delivered", 0),
                    InFlightUnits = b.GetInt64("in_flight", 0)
                };
                _contracts[c.Id] = c;
            }

            int cnvCount = block.GetInt32("convoy_count", 0);
            for (int i = 0; i < cnvCount; i++)
            {
                if (!block.TryGetBlock("cnv_" + i, out var b)) continue;
                int pathCount = b.GetInt32("path_count", 0);
                var path = new string[pathCount];
                for (int e = 0; e < pathCount; e++)
                {
                    path[e] = b.GetString("edge_" + e, string.Empty);
                }
                var c = new CivisConvoy
                {
                    Id = b.GetString("id", string.Empty),
                    ContractId = b.GetString("contract", string.Empty),
                    VehicleId = b.GetString("vehicle", string.Empty),
                    DriverId = b.GetString("driver", string.Empty),
                    Kind = (ConvoyKind)b.GetByte("kind", 0),
                    Domain = (ConvoyDomain)b.GetByte("domain", 0),
                    ResourceId = b.GetString("resource", string.Empty),
                    Quantity = b.GetInt64("qty", 0),
                    SourceNode = b.GetString("source_node", string.Empty),
                    DestNode = b.GetString("dest_node", string.Empty),
                    EdgePath = path,
                    RemainingTicks = b.GetInt64("remaining", 0),
                    EscrowMinor = b.GetInt64("escrow", 0),
                    TransitCostMinor = b.GetInt64("transit_cost", 0),
                    Custody = b.GetString("custody", string.Empty),
                    State = (ConvoyState)b.GetByte("state", 0),
                    DepartTick = b.GetInt64("depart", 0),
                    HoldTicks = b.GetInt64("hold_ticks", 0),
                    SourceSiteId = b.GetUInt32("source_site", 0),
                    DestSiteId = b.GetUInt32("dest_site", 0),
                    InterdictionBp = b.GetInt32("interdiction_bp", 0)
                };
                _convoys[c.Id] = c;
            }
        }
    }
}
