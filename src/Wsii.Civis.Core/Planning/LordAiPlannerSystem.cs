using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Wsii.Civis.Core.Air;
using Wsii.Civis.Core.Naval;

namespace Wsii.Civis.Core.Planning
{
    /// <summary>
    /// WBS 4.1 Rule-Symmetric Lord AI Planner. Every action it emits is a normal
    /// CivisCommandEnvelope submitted through CivisWorldState.AdmitAndApply: identical
    /// schema, command ledger, revision, budget, and diplomacy rules as a player. Domain
    /// commands are proposals for the Mod's land/navy/air adapters; no Unity type, wall
    /// clock, random number, or language model is read in this tick path.
    /// </summary>
    public sealed class LordAiPlannerSystem
    {
        private readonly CivisWorldState _world;
        private readonly SortedDictionary<uint, PlannerMemory> _memory =
            new SortedDictionary<uint, PlannerMemory>();
        private readonly List<PlannerDecision> _decisions = new List<PlannerDecision>();
        private readonly List<PlannerDomainCommand> _domainCommands = new List<PlannerDomainCommand>();
        private long _lastPlannedTick = -1L;

        public LordAiPlannerSystem(CivisWorldState world)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
        }

        public CivisWorldState World { get { return _world; } }
        public IReadOnlyList<PlannerDecision> Decisions { get { return _decisions; } }
        public IReadOnlyList<PlannerDomainCommand> DomainCommands { get { return _domainCommands; } }
        public IReadOnlyDictionary<uint, PlannerMemory> Memory { get { return _memory; } }

        /// <summary>Advances one deterministic planner cadence and returns a stable tally.</summary>
        public PlannerTickResult Tick(long tick)
        {
            var result = new PlannerTickResult { Tick = tick };
            if (tick < 0L)
            {
                throw new ArgumentOutOfRangeException(nameof(tick), "Planner tick must be non-negative.");
            }

            _world.CurrentTick = Math.Max(_world.CurrentTick, tick);
            if (tick == _lastPlannedTick)
            {
                return result;
            }
            _lastPlannedTick = tick;

            uint[] ids = new uint[_world.Polities.Count];
            _world.Polities.Keys.CopyTo(ids, 0);
            for (int i = 0; i < ids.Length; i++)
            {
                PolityState polity = _world.Polities[ids[i]];
                if (polity.Type == PolityType.Player || (polity.Flags & PolityFlags.AiEnabled) == 0)
                {
                    continue;
                }

                PlannerMemory memory = GetMemory(polity.PolityId, tick);
                if (tick < memory.NextActionTick)
                {
                    continue;
                }

                memory.NextActionTick = checked(tick + PlannerConstants.CadenceTicks);
                result.PolitiesPlanned++;
                PlanPolity(polity, memory, tick, result);
            }

            _world.Ledger.AssertInvariants();
            return result;
        }

        private PlannerMemory GetMemory(uint polityId, long tick)
        {
            if (!_memory.TryGetValue(polityId, out var memory))
            {
                memory = new PlannerMemory { PolityId = polityId, NextActionTick = tick };
                _memory[polityId] = memory;
            }
            return memory;
        }

        private void PlanPolity(PolityState polity, PlannerMemory memory, long tick, PlannerTickResult result)
        {
            List<DiplomaticRelationState> wars = new List<DiplomaticRelationState>();
            List<DiplomaticRelationState> strained = new List<DiplomaticRelationState>();

            foreach (DiplomaticRelationState rel in _world.Relations.Values)
            {
                if (!rel.Pair.Contains(polity.PolityId))
                {
                    continue;
                }
                if (rel.State == DiplomaticState.ActiveConflict)
                {
                    wars.Add(rel);
                }
                else if (rel.State == DiplomaticState.Strained || rel.State == DiplomaticState.Escalating
                    || (rel.State == DiplomaticState.Sanctioned
                        && polity.AggressionBp >= CivisConstants.BasisPointsMax / 2))
                {
                    strained.Add(rel);
                }
            }

            if (wars.Count > 0)
            {
                DiplomaticRelationState war = PickRelation(wars, r => StableScore(r.Pair));
                if (CanNegotiate(war, polity, tick))
                {
                    bool achieved = IsWarGoalAchieved(polity, war);
                    bool collapsed = IsSupplyCollapsed(polity);
                    if (achieved || collapsed)
                    {
                        memory.Mode = PlannerMode.Peace;
                        memory.PeaceTicks++;
                        OfferPeace(polity, war, achieved, tick, result);
                        return;
                    }
                }

                memory.Mode = PlannerMode.War;
                memory.WarTicks++;
                CollectTaxes(polity, tick, result);
                ExecuteWar(polity, war, tick, result);
                return;
            }

            if (strained.Count > 0)
            {
                DiplomaticRelationState frontier = PickRelation(strained, r => StableScore(r.Pair));
                memory.Mode = PlannerMode.BorderStaging;
                memory.StagingTicks++;
                CollectTaxes(polity, tick, result);
                StageAtBorder(polity, frontier, tick, result);
                return;
            }

            memory.Mode = PlannerMode.Peacetime;
            memory.PeacetimeTicks++;
            CollectTaxes(polity, tick, result);
            GrowPeacetime(polity, tick, result);
        }

        private static long StableScore(PolityPair pair)
        {
            return ((long)pair.Lo << 32) | pair.Hi;
        }

        private static DiplomaticRelationState PickRelation(
            List<DiplomaticRelationState> candidates, Func<DiplomaticRelationState, long> score)
        {
            DiplomaticRelationState best = candidates[0];
            long bestScore = score(best);
            for (int i = 1; i < candidates.Count; i++)
            {
                long candidate = score(candidates[i]);
                if (candidate < bestScore)
                {
                    best = candidates[i];
                    bestScore = candidate;
                }
            }
            return best;
        }

        private bool CanNegotiate(DiplomaticRelationState rel, PolityState polity, long tick)
        {
            if (rel.WarGoalInitiatorId != polity.PolityId)
            {
                return false;
            }
            return tick - _memory[polity.PolityId].LastNegotiationTick >= PlannerConstants.NegotiationCooldownTicks;
        }

        private bool IsWarGoalAchieved(PolityState polity, DiplomaticRelationState rel)
        {
            if (rel.WarGoalTargetSiteId == 0u ||
                !_world.Sites.TryGetValue(rel.WarGoalTargetSiteId, out var target))
            {
                return false;
            }

            if (rel.ActiveWarGoal == WarGoalType.AnnexTile)
            {
                if (polity.OwnedTiles.Contains(target.Tile))
                {
                    return true;
                }
                foreach (UnitGroupState unit in _world.Units.Values)
                {
                    if (unit.PolityId == polity.PolityId && unit.Tile.Equals(target.Tile)
                        && (unit.Order == UnitOrder.CaptureSite || unit.Order == UnitOrder.AttackMove))
                    {
                        return true;
                    }
                }
                return false;
            }

            if (polity.OwnedTiles.Contains(target.Tile))
            {
                return true;
            }

            if (target.OwnerPolityId == polity.PolityId)
            {
                return rel.ActiveWarGoal == WarGoalType.DemilitarizeSite || rel.ActiveWarGoal == WarGoalType.Vassalize;
            }

            if (rel.ActiveWarGoal == WarGoalType.DestroyHQ || rel.ActiveWarGoal == WarGoalType.DemilitarizeSite)
            {
                return target.HealthBp <= 0 || target.CaptureProgressBp <= 0;
            }

            return false;
        }

        private bool IsSupplyCollapsed(PolityState polity)
        {
            int sites = 0;
            int totalBp = 0;
            foreach (BaseSiteState site in _world.Sites.Values)
            {
                if (site.OwnerPolityId != polity.PolityId)
                {
                    continue;
                }
                sites++;
                totalBp = checked(totalBp + ContractMath.Clamp(site.SupplyLevelBp, 0, CivisConstants.BasisPointsMax));
            }
            if (sites == 0)
            {
                return true;
            }
            return totalBp / sites < PlannerConstants.SupplyCollapseBp;
        }

        private void OfferPeace(PolityState polity, DiplomaticRelationState rel, bool achieved,
            long tick, PlannerTickResult result)
        {
            uint enemy = rel.Pair.Lo == polity.PolityId ? rel.Pair.Hi : rel.Pair.Lo;
            var cmd = NewCommand(polity, "diplomacy.negotiate_peace", tick);
            cmd.TargetPolityId = enemy;
            cmd.TreatyType = TreatyType.Peace;
            cmd.WarscoreBp = achieved ? CivisConstants.BasisPointsMax : rel.WarscoreBp;
            cmd.TileX = achieved && _world.Sites.TryGetValue(rel.WarGoalTargetSiteId, out var target)
                ? target.Tile.X : 0;
            cmd.TileY = achieved && _world.Sites.TryGetValue(rel.WarGoalTargetSiteId, out var goal)
                ? goal.Tile.Y : 0;
            cmd.Name = achieved ? "planner:goal_achieved" : "planner:supply_collapse";

            CommandAdmissionResult admission = Submit(cmd, result);
            if (admission.Status != CommandAdmissionStatus.Accepted)
            {
                return;
            }

            _memory[polity.PolityId].LastNegotiationTick = tick;
            result.PeaceOffers++;
            EmitDecision(polity.PolityId, "peace", achieved ? "goal_achieved" : "supply_collapse",
                enemy, rel.WarGoalTargetSiteId, cmd.WarscoreBp, tick);
        }

        private void CollectTaxes(PolityState polity, long tick, PlannerTickResult result)
        {
            string ownerId = OwnerKey(polity.PolityId);
            long cash = _world.Ledger.Balance(ownerId, "cash");
            if (cash < PlannerConstants.MinTaxReserveMinor)
            {
                return;
            }

            long gross = 0L;
            foreach (TileCoord tile in polity.OwnedTiles)
            {
                int bp = polity.Type == PolityType.LocalFaction
                    ? PlannerConstants.TaxPerTileVassalBp : PlannerConstants.TaxPerTileOwnerBp;
                gross = checked(gross + CivisMoney.ApplyBp(PlannerConstants.TaxBaseMinorPerTile, bp));
            }
            if (gross <= 0L)
            {
                return;
            }

            long tax = Math.Min(gross, cash);
            _world.Ledger.Post(ownerId, "fund/operating", "revenue", tax, "planner:tile_tax", tick);
            result.TaxesCollected++;
            EmitDecision(polity.PolityId, "tax", "tile_revenue", 0, 0, (int)Math.Min(tax, int.MaxValue), tick);
        }

        private void GrowPeacetime(PolityState polity, long tick, PlannerTickResult result)
        {
            string ownerId = OwnerKey(polity.PolityId);
            long cash = _world.Ledger.Balance(ownerId, "cash");
            if (cash < PlannerConstants.MinTaxReserveMinor + PlannerConstants.GarrisonCostMinor)
            {
                return;
            }

            int garrisons = 0;
            foreach (UnitGroupState unit in _world.Units.Values)
            {
                if (unit.PolityId == polity.PolityId && unit.Domain == Domain.Land
                    && unit.Order == UnitOrder.Hold)
                {
                    garrisons++;
                }
            }

            if (garrisons < CountSites(polity.PolityId) && TrySpend(polity, PlannerConstants.GarrisonCostMinor,
                    "planner:garrison", tick, result))
            {
                var unitCmd = NewCommand(polity, "god.spawn_unit", tick);
                uint site = PickSite(polity.PolityId, 0);
                BaseSiteState home = site != 0u ? _world.Sites[site] : null;
                unitCmd.SiteId = site;
                unitCmd.UnitClass = UnitClass.Infantry;
                unitCmd.Order = UnitOrder.Hold;
                if (home != null)
                {
                    unitCmd.TileX = home.Tile.X;
                    unitCmd.TileY = home.Tile.Y;
                }
                if (Submit(unitCmd, result).Status == CommandAdmissionStatus.Accepted)
                {
                    result.GarrisonsPlanned++;
                    EmitDecision(polity.PolityId, "garrison", "defensive_build", 0, site, 0, tick);
                }
            }

            foreach (DiplomaticRelationState rel in _world.Relations.Values)
            {
                if (!rel.Pair.Contains(polity.PolityId)
                    || rel.State == DiplomaticState.ActiveConflict
                    || rel.State == DiplomaticState.Sanctioned
                    || rel.State == DiplomaticState.Escalating)
                {
                    continue;
                }
                if (HasActiveTreaty(rel, TreatyType.Trade))
                {
                    continue;
                }

                uint other = rel.Pair.Lo == polity.PolityId ? rel.Pair.Hi : rel.Pair.Lo;
                if (!CanTrade(polity, other))
                {
                    continue;
                }
                if (!TrySpend(polity, PlannerConstants.TradePactCostMinor, "planner:trade_pact", tick, result))
                {
                    continue;
                }

                var pact = NewCommand(polity, "diplomacy.propose_treaty", tick);
                pact.TargetPolityId = other;
                pact.TreatyType = TreatyType.Trade;
                pact.CycleTicks = PlannerConstants.CadenceTicks;
                pact.CivilianTransit = true;
                pact.TradeRatioLoBp = CivisConstants.BasisPointsMax / 2;
                pact.TradeRatioHiBp = CivisConstants.BasisPointsMax / 2;
                pact.Name = "planner:trade_pact";
                if (Submit(pact, result).Status != CommandAdmissionStatus.Accepted)
                {
                    continue;
                }
                result.TradePactsPlanned++;

                var delivery = NewCommand(polity, "logistics.record_trade_delivery", tick);
                delivery.TargetPolityId = other;
                delivery.TributeMinorPerCycle = PlannerConstants.TradePactRevenueMinor;
                delivery.Name = "planner:trade_delivery";
                Submit(delivery, result);
                EmitDecision(polity.PolityId, "trade_pact", "cooperative_neighbor", other, 0,
                    PlannerConstants.TradePactRevenueMinor, tick);
            }

            foreach (BaseSiteState site in _world.Sites.Values)
            {
                if (site.OwnerPolityId != polity.PolityId || site.SupplyLevelBp >= CivisConstants.BasisPointsMax
                    || !TrySpend(polity, PlannerConstants.ConvoyCostMinor, "planner:supply_convoy", tick, result))
                {
                    continue;
                }
                var convoy = NewCommand(polity, "logistics.dispatch_convoy", tick);
                convoy.SiteId = site.SiteId;
                convoy.TargetPolityId = polity.PolityId;
                convoy.Name = "planner:supply_convoy";
                if (Submit(convoy, result).Status == CommandAdmissionStatus.Accepted)
                {
                    result.ConvoysPlanned++;
                    EmitDecision(polity.PolityId, "supply_convoy", "site_resupply", 0, site.SiteId,
                        site.SupplyLevelBp, tick);
                }
            }
        }

        private bool CanTrade(PolityState self, uint otherId)
        {
            if (!_world.Polities.TryGetValue(otherId, out var other))
            {
                return false;
            }
            if ((self.Flags & PolityFlags.TradeEnabled) == 0 || (other.Flags & PolityFlags.TradeEnabled) == 0)
            {
                return false;
            }
            return self.Type != PolityType.Raider && other.Type != PolityType.Raider;
        }

        private static bool HasActiveTreaty(DiplomaticRelationState rel, TreatyType type)
        {
            foreach (TreatyRecord treaty in rel.Treaties)
            {
                if (treaty.Type == type && treaty.Status == TreatyStatus.Active)
                {
                    return true;
                }
            }
            return false;
        }

        private void StageAtBorder(PolityState polity, DiplomaticRelationState rel, long tick,
            PlannerTickResult result)
        {
            uint other = rel.Pair.Lo == polity.PolityId ? rel.Pair.Hi : rel.Pair.Lo;
            BaseSiteState forward = PickForwardSite(polity, other);
            if (forward == null)
            {
                return;
            }

            foreach (UnitGroupState unit in _world.Units.Values)
            {
                if (unit.PolityId != polity.PolityId || unit.Domain != Domain.Land
                    || unit.Order != UnitOrder.Hold || !IsGarrisonClass(unit.Class))
                {
                    continue;
                }

                int dx = Math.Sign(forward.Tile.X - unit.Tile.X);
                int dy = Math.Sign(forward.Tile.Y - unit.Tile.Y);
                if (dx == 0 && dy == 0)
                {
                    continue;
                }

                var move = NewCommand(polity, "unit.issue_order", tick);
                move.UnitId = unit.UnitId;
                move.Order = UnitOrder.AttackMove;
                move.TileX = unit.Tile.X + dx * PlannerConstants.StagingAdvanceTiles;
                move.TileY = unit.Tile.Y + dy * PlannerConstants.StagingAdvanceTiles;
                if (Submit(move, result).Status != CommandAdmissionStatus.Accepted)
                {
                    continue;
                }
                result.StagingOrders++;
                EmitDecision(polity.PolityId, "border_staging", "strained_or_escalating", other, unit.UnitId,
                    rel.BorderTensionMilli, tick);
                QueueDomain("land.advance", unit.UnitId, other, tick, new TileCoord(move.TileX, move.TileY),
                    UnitOrder.AttackMove);
            }
        }

        private BaseSiteState PickForwardSite(PolityState polity, uint otherId)
        {
            if (_world.Polities.TryGetValue(otherId, out var other)
                && _world.Sites.TryGetValue(other.HqSiteId, out var enemyHq))
            {
                BaseSiteState best = null;
                int bestDistance = int.MaxValue;
                foreach (BaseSiteState site in _world.Sites.Values)
                {
                    if (site.OwnerPolityId != polity.PolityId)
                    {
                        continue;
                    }
                    int distance = TileDistance(site.Tile, enemyHq.Tile);
                    if (distance < bestDistance || (distance == bestDistance && best != null
                        && site.SiteId < best.SiteId))
                    {
                        best = site;
                        bestDistance = distance;
                    }
                }
                if (best != null)
                {
                    return best;
                }
            }
            uint siteId = PickSite(polity.PolityId, 0);
            return siteId != 0u && _world.Sites.TryGetValue(siteId, out var fallback) ? fallback : null;
        }

        private void ExecuteWar(PolityState polity, DiplomaticRelationState rel, long tick,
            PlannerTickResult result)
        {
            uint enemy = rel.Pair.Lo == polity.PolityId ? rel.Pair.Hi : rel.Pair.Lo;
            LandCombatSystem combat = _world.Combat;
            BaseSiteState goal = null;
            _world.Sites.TryGetValue(rel.WarGoalTargetSiteId, out goal);
            if (goal == null)
            {
                goal = PickEnemyTarget(enemy);
            }
            if (goal == null)
            {
                return;
            }

            foreach (UnitGroupState unit in _world.Units.Values)
            {
                if (unit.PolityId != polity.PolityId || unit.SupplyBp <= 0 || unit.HealthBp <= 0)
                {
                    continue;
                }

                if (unit.Domain == Domain.Land)
                {
                    UnitOrder order = unit.Class == UnitClass.Artillery ? UnitOrder.Bombard : UnitOrder.CaptureSite;
                    var cmd = NewCommand(polity, "unit.issue_order", tick);
                    cmd.UnitId = unit.UnitId;
                    cmd.SiteId = goal.SiteId;
                    cmd.Order = order;
                    if (Submit(cmd, result).Status != CommandAdmissionStatus.Accepted)
                    {
                        continue;
                    }
                    if (combat != null && unit.Class != UnitClass.Armor)
                    {
                        combat.EnsureUnit(unit.UnitId);
                        if (order == UnitOrder.CaptureSite)
                        {
                            combat.SetDestination(unit.UnitId, CombatPoint.FromTile(goal.Tile));
                            var combatUnit = combat.Units[unit.UnitId];
                            combatUnit.CaptureTargetSiteId = goal.SiteId;
                            combat.Units[unit.UnitId] = combatUnit;
                        }
                        if (order == UnitOrder.Bombard && combat.Units.TryGetValue(unit.UnitId, out var gun))
                        {
                            gun.FiringSignatureBp = 0;
                            combat.Units[unit.UnitId] = gun;
                        }
                    }
                    result.WarOrders++;
                    EmitDecision(polity.PolityId, "war.land", "combined_arms", enemy, goal.SiteId,
                        (int)unit.Class, tick);
                    QueueDomain("land." + (unit.Class == UnitClass.Artillery ? "artillery" :
                        unit.Class == UnitClass.Armor ? "armor" : "infantry"), unit.UnitId, enemy, tick,
                        goal.Tile, order);
                }
                else if (unit.Domain == Domain.Sea)
                {
                    PlanNavalUnit(unit, goal, enemy, polity, tick, result);
                }
                else if (unit.Domain == Domain.Air)
                {
                    PlanAirUnit(unit, goal, enemy, polity, tick, result);
                }
            }

            ProtectConvoys(polity, enemy, tick, result);
        }

        private void PlanNavalUnit(UnitGroupState unit, BaseSiteState goal, uint enemy, PolityState polity,
            long tick, PlannerTickResult result)
        {
            NavalCombatSystem navy = _world.Navy;
            if (navy != null && navy.Units.TryGetValue(unit.UnitId, out var ship))
            {
                if (ship.Sunk)
                {
                    return;
                }
                NavalCellCoord? destination = null;
                if (unit.Class == UnitClass.LandingCraft)
                {
                    NavalCellCoord? beach = navy.Grid.NearestBeachhead(ship.Cell, unit.Class);
                    if (beach.HasValue)
                    {
                        destination = beach.Value;
                    }
                }
                if (!destination.HasValue)
                {
                    NavalCellCoord target = navy.Grid.CellOf(CombatPoint.FromTile(goal.Tile));
                    destination = navy.Grid.CanNavigate(target, unit.Class)
                        ? target
                        : navy.Grid.NearestBeachhead(ship.Cell, unit.Class);
                }
                if (destination.HasValue)
                {
                    navy.SetDestination(unit.UnitId, destination.Value);
                }
                if (unit.Class == UnitClass.LandingCraft)
                {
                    uint escortId = PickNavalEscort(polity.PolityId);
                    if (escortId != 0u && navy.Units.TryGetValue(escortId, out var frigate))
                    {
                        navy.SetDestination(escortId, destination ?? frigate.Cell);
                    }
                }
            }

            UnitOrder order;
            uint escort = 0u;
            switch (unit.Class)
            {
                case UnitClass.LandingCraft:
                    order = UnitOrder.AmphibiousAssault;
                    escort = PickNavalEscort(polity.PolityId);
                    break;
                case UnitClass.Frigate:
                    order = unit.AmmoBp > 0 ? UnitOrder.Bombard : UnitOrder.EscortConvoy;
                    break;
                case UnitClass.Carrier:
                    order = UnitOrder.CAP;
                    break;
                default:
                    order = UnitOrder.Patrol;
                    break;
            }

            var cmd = NewCommand(polity, "unit.issue_order", tick);
            cmd.UnitId = unit.UnitId;
            cmd.SiteId = goal.SiteId;
            cmd.Order = order;
            if (Submit(cmd, result).Status != CommandAdmissionStatus.Accepted)
            {
                return;
            }
            string kind = unit.Class == UnitClass.LandingCraft ? "navy.amphibious"
                : unit.Class == UnitClass.Frigate ? "navy.escort_ngfs" : "navy.patrol";
            result.WarOrders++;
            EmitDecision(polity.PolityId, kind, "littoral_combined_arms", enemy, goal.SiteId,
                (int)unit.Class, tick);
            QueueDomain(kind, unit.UnitId, enemy, tick, goal.Tile, order, escort);
        }

        private uint PickNavalEscort(uint polityId)
        {
            foreach (UnitGroupState unit in _world.Units.Values)
            {
                if (unit.PolityId == polityId && unit.Domain == Domain.Sea
                    && unit.Class == UnitClass.Frigate && unit.HealthBp > 0)
                {
                    return unit.UnitId;
                }
            }
            return 0u;
        }

        private void PlanAirUnit(UnitGroupState unit, BaseSiteState goal, uint enemy, PolityState polity,
            long tick, PlannerTickResult result)
        {
            AirCombatSystem air = _world.Air;
            if (air == null || !air.Sorties.ContainsKey(unit.UnitId))
            {
                return;
            }
            AirSortieState sortie = air.Sorties[unit.UnitId];
            if (sortie.IsAirborne)
            {
                return;
            }

            UnitOrder order;
            AirTargetKind targetKind = AirTargetKind.GroundUnit;
            string kind;
            switch (unit.Class)
            {
                case UnitClass.Fighter:
                    order = UnitOrder.CAP;
                    targetKind = AirTargetKind.Aircraft;
                    kind = "air.cap";
                    break;
                case UnitClass.SEAD:
                    order = UnitOrder.SEAD;
                    targetKind = AirTargetKind.SamBattery;
                    kind = "air.sead";
                    break;
                case UnitClass.Bomber:
                    order = UnitOrder.Strike;
                    targetKind = AirTargetKind.BaseSite;
                    kind = "air.strike";
                    break;
                case UnitClass.CAS:
                    order = UnitOrder.CAS;
                    kind = "air.cas";
                    break;
                default:
                    order = UnitOrder.Recon;
                    kind = "air.recon";
                    break;
            }

            var cmd = NewCommand(polity, "unit.issue_order", tick);
            cmd.UnitId = unit.UnitId;
            cmd.SiteId = goal.SiteId;
            cmd.Order = order;
            if (Submit(cmd, result).Status != CommandAdmissionStatus.Accepted)
            {
                return;
            }
            result.WarOrders++;
            var airCommand = new AirCommand
            {
                UnitId = unit.UnitId,
                Mission = order,
                TargetKind = targetKind,
                TargetSiteId = targetKind == AirTargetKind.BaseSite ? goal.SiteId : 0u,
                HasStation = true,
                StationCm = CombatPoint.FromTile(goal.Tile),
                Launch = true,
                Tick = tick
            };
            air.Tick(tick, new[] { airCommand });
            EmitDecision(polity.PolityId, kind, "airfield_basing", enemy, goal.SiteId,
                (int)targetKind, tick);
            QueueDomain(kind, unit.UnitId, enemy, tick, goal.Tile, order);
        }

        private bool HasOperationalAirfield(uint polityId)
        {
            foreach (BaseSiteState site in _world.Sites.Values)
            {
                if (site.OwnerPolityId == polityId && site.Type == SiteType.Airfield
                    && site.HealthBp > 0 && site.SupplyLevelBp > 0)
                {
                    return true;
                }
            }
            return false;
        }

        private BaseSiteState PickEnemyTarget(uint enemyId)
        {
            BaseSiteState best = null;
            uint bestScore = uint.MaxValue;
            foreach (BaseSiteState site in _world.Sites.Values)
            {
                if (site.OwnerPolityId != enemyId)
                {
                    continue;
                }
                uint score = site.Type == SiteType.MainHQ ? 0u : (uint)site.Type;
                if (best == null || score < bestScore || (score == bestScore && site.SiteId < best.SiteId))
                {
                    best = site;
                    bestScore = score;
                }
            }
            return best;
        }

        private void ProtectConvoys(PolityState polity, uint enemy, long tick, PlannerTickResult result)
        {
            foreach (UnitGroupState unit in _world.Units.Values)
            {
                if (unit.PolityId != polity.PolityId || unit.Domain != Domain.Sea
                    || unit.Class != UnitClass.Frigate || unit.Order == UnitOrder.EscortConvoy)
                {
                    continue;
                }
                var cmd = NewCommand(polity, "unit.issue_order", tick);
                cmd.UnitId = unit.UnitId;
                cmd.Order = UnitOrder.EscortConvoy;
                if (Submit(cmd, result).Status != CommandAdmissionStatus.Accepted)
                {
                    continue;
                }
                result.SupplyEscorts++;
                EmitDecision(polity.PolityId, "convoy.protection", "frigate_escort", enemy, unit.UnitId,
                    unit.SupplyBp, tick);
                QueueDomain("navy.convoy_escort", unit.UnitId, enemy, tick, null, UnitOrder.EscortConvoy);
            }
        }

        private void QueueDomain(string kind, uint unitId, uint counterparty, long tick,
            TileCoord? destination, UnitOrder order, uint escort = 0u)
        {
            _domainCommands.Add(new PlannerDomainCommand
            {
                Kind = kind,
                UnitId = unitId,
                CounterpartyId = counterparty,
                SiteId = 0u,
                EscortUnitId = escort,
                Tick = tick,
                HasDestination = destination.HasValue,
                Destination = destination.HasValue ? destination.Value : new TileCoord(0, 0),
                Order = order
            });
        }

        private bool TrySpend(PolityState polity, long cost, string memo, long tick, PlannerTickResult result)
        {
            string ownerId = OwnerKey(polity.PolityId);
            if (_world.Ledger.Balance(ownerId, "cash") < cost)
            {
                return false;
            }
            _world.Ledger.Post(ownerId, "expense", "cash", cost, memo, tick);
            return true;
        }

        private CivisCommandEnvelope NewCommand(PolityState polity, string type, long tick)
        {
            return new CivisCommandEnvelope
            {
                CommandId = "planner/" + polity.PolityId.ToString(CultureInfo.InvariantCulture)
                    + "/" + type + "/" + tick.ToString(CultureInfo.InvariantCulture)
                    + "/" + _world.Commands.Revision.ToString(CultureInfo.InvariantCulture),
                ActorKind = CommandActorKind.Delegate,
                ActorId = "lord_planner_" + polity.PolityId.ToString(CultureInfo.InvariantCulture),
                SourcePolityId = polity.PolityId,
                ExpectedRevision = _world.Commands.Revision,
                RequestedTick = tick,
                Type = type,
                PolityFlags = polity.Flags
            };
        }

        private CommandAdmissionResult Submit(CivisCommandEnvelope cmd, PlannerTickResult result)
        {
            result.ActionsSubmitted++;
            CommandAdmissionResult admission = _world.AdmitAndApply(cmd);
            if (admission.Status == CommandAdmissionStatus.Accepted)
            {
                result.ActionsAccepted++;
            }
            else if (admission.Status == CommandAdmissionStatus.Replayed)
            {
                result.ActionsReplayed++;
            }
            else
            {
                result.ActionsRejected++;
            }
            return admission;
        }

        private void EmitDecision(uint polityId, string kind, string reason, uint counterparty,
            uint targetId, int valueBp, long tick)
        {
            _decisions.Add(new PlannerDecision
            {
                Tick = tick,
                PolityId = polityId,
                Kind = kind,
                Reason = reason,
                CounterpartyId = counterparty,
                TargetId = targetId,
                ValueBp = valueBp
            });
        }

        private int CountSites(uint polityId)
        {
            int count = 0;
            foreach (BaseSiteState site in _world.Sites.Values)
            {
                if (site.OwnerPolityId == polityId)
                {
                    count++;
                }
            }
            return count;
        }

        private uint PickSite(uint polityId, uint excludedSiteId)
        {
            uint best = 0u;
            int bestScore = int.MaxValue;
            foreach (BaseSiteState site in _world.Sites.Values)
            {
                if (site.OwnerPolityId != polityId || site.SiteId == excludedSiteId)
                {
                    continue;
                }
                int score = ((int)site.Type * 10000) + (int)(site.SiteId & 0xffff);
                if (score < bestScore)
                {
                    best = site.SiteId;
                    bestScore = score;
                }
            }
            return best;
        }

        private static bool IsGarrisonClass(UnitClass unitClass)
        {
            return unitClass == UnitClass.Infantry || unitClass == UnitClass.Armor
                || unitClass == UnitClass.Artillery;
        }

        private static int TileDistance(TileCoord a, TileCoord b)
        {
            int dx = Math.Abs(a.X - b.X);
            int dy = Math.Abs(a.Y - b.Y);
            return Math.Max(dx, dy);
        }

        private static string OwnerKey(uint polityId)
        {
            return "polity:" + polityId.ToString(CultureInfo.InvariantCulture);
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt32("version", PlannerConstants.SaveVersion);
            block.WriteInt64("last_planned_tick", _lastPlannedTick);
            block.WriteInt32("memory_count", _memory.Count);
            int index = 0;
            foreach (var entry in _memory)
            {
                block.WriteBlock("mem_" + index.ToString(CultureInfo.InvariantCulture),
                    entry.Value.SaveTo);
                index++;
            }
            block.WriteInt32("decision_count", _decisions.Count);
            for (int i = 0; i < _decisions.Count; i++)
            {
                PlannerDecision decision = _decisions[i];
                block.WriteBlock("dec_" + i.ToString(CultureInfo.InvariantCulture), b =>
                {
                    b.WriteInt64("tick", decision.Tick);
                    b.WriteUInt32("polity", decision.PolityId);
                    b.WriteString("kind", decision.Kind);
                    b.WriteString("reason", decision.Reason);
                    b.WriteUInt32("counterparty", decision.CounterpartyId);
                    b.WriteUInt32("target", decision.TargetId);
                    b.WriteInt32("value_bp", decision.ValueBp);
                });
            }
        }

        public static LordAiPlannerSystem LoadFrom(KeyedBlockReader block, CivisWorldState world)
        {
            var system = new LordAiPlannerSystem(world);
            int version = block.GetInt32("version", 0);
            if (version != PlannerConstants.SaveVersion)
            {
                throw new InvalidDataException("Unsupported planner version " + version);
            }
            system._lastPlannedTick = block.GetInt64("last_planned_tick", -1L);
            int memoryCount = block.GetInt32("memory_count", 0);
            for (int i = 0; i < memoryCount; i++)
            {
                if (block.TryGetBlock("mem_" + i.ToString(CultureInfo.InvariantCulture), out var memBlock))
                {
                    PlannerMemory memory = PlannerMemory.LoadFrom(memBlock);
                    system._memory[memory.PolityId] = memory;
                }
            }
            int decisionCount = block.GetInt32("decision_count", 0);
            for (int i = 0; i < decisionCount; i++)
            {
                if (block.TryGetBlock("dec_" + i.ToString(CultureInfo.InvariantCulture), out var decBlock))
                {
                    system._decisions.Add(new PlannerDecision
                    {
                        Tick = decBlock.GetInt64("tick"),
                        PolityId = decBlock.GetUInt32("polity"),
                        Kind = decBlock.GetString("kind"),
                        Reason = decBlock.GetString("reason"),
                        CounterpartyId = decBlock.GetUInt32("counterparty"),
                        TargetId = decBlock.GetUInt32("target"),
                        ValueBp = decBlock.GetInt32("value_bp")
                    });
                }
            }
            return system;
        }
    }
}
