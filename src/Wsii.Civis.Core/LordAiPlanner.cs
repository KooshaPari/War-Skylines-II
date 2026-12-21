using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    public sealed class LordAiDecision
    {
        public uint PolityId;
        public string Action = string.Empty;
        public uint TargetPolityId;
        public uint TargetSiteId;
        public string Detail = string.Empty;
    }

    /// <summary>
    /// Rule-symmetric autonomous AI planner for AI Lords and LocalFactions.
    /// Uses the exact same economic, logistics, diplomacy, and sortie rules as Player:
    /// neutral/cooperative polities never suicide-rush Player; strained borders trigger staging;
    /// ActiveConflict triggers combined-arms pushes and rational peace when WarGoal or supply breaks.
    /// </summary>
    public static class LordAiPlanner
    {
        public static List<LordAiDecision> EvaluateAll(CivisWorldState world, TileGrid grid)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (grid == null) throw new ArgumentNullException(nameof(grid));

            var decisions = new List<LordAiDecision>();
            var polityIds = new List<uint>(world.Polities.Keys);
            for (int i = 0; i < polityIds.Count; i++)
            {
                var perPolity = EvaluatePolity(world, grid, polityIds[i]);
                if (perPolity.Count > 0)
                {
                    decisions.AddRange(perPolity);
                }
            }

            return decisions;
        }

        public static List<LordAiDecision> EvaluatePolity(CivisWorldState world, TileGrid grid, uint polityId)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (grid == null) throw new ArgumentNullException(nameof(grid));

            var decisions = new List<LordAiDecision>();
            if (!world.Polities.TryGetValue(polityId, out var polity))
            {
                return decisions;
            }

            if (polity.Type == PolityType.Player
                || polity.Type == PolityType.Raider
                || (polity.Flags & PolityFlags.AiEnabled) == 0)
            {
                return decisions;
            }

            string ownerKey = "polity:" + polityId;

            // 1. Peacetime & wartime internal logistics: keep own forward sites supplied via physical convoys
            var resupplySources = CollectResupplySources(world, polity);
            if (resupplySources.Count > 0)
            {
                var ownedSiteIds = new List<uint>();
                foreach (var s in world.Sites.Values)
                {
                    if (s.OwnerPolityId == polityId && s.SiteId != polity.HqSiteId && s.HealthBp > 0)
                    {
                        ownedSiteIds.Add(s.SiteId);
                    }
                }

                for (int i = 0; i < ownedSiteIds.Count; i++)
                {
                    uint destSiteId = ownedSiteIds[i];
                    var destSite = world.Sites[destSiteId];
                    if (destSite.SupplyLevelBp >= 4000 || HasActiveSupplyConvoyTo(world, destSiteId))
                    {
                        continue;
                    }

                    for (int srcIdx = 0; srcIdx < resupplySources.Count; srcIdx++)
                    {
                        uint originSiteId = resupplySources[srcIdx];
                        if (originSiteId == destSiteId)
                        {
                            continue;
                        }

                        string goodToSend = PickFirstAvailableGood(world, originSiteId, 10, "small_arms_ammo", "fuel", "food");
                        if (goodToSend != null
                            && world.Routes.FindShortestPath(originSiteId, destSiteId, out var path, out int totalTicks))
                        {
                            long escrow = ConvoyService.QuoteEscrowMinor(path.Count, totalTicks);
                            if (world.Ledger.Balance(ownerKey, "cash") >= escrow)
                            {
                                var convoy = ConvoyService.DispatchSupplyConvoy(world, polityId, originSiteId, destSiteId, goodToSend, 10);
                                decisions.Add(new LordAiDecision
                                {
                                    PolityId = polityId,
                                    Action = "dispatch_resupply",
                                    TargetPolityId = polityId,
                                    TargetSiteId = destSiteId,
                                    Detail = "convoy:" + convoy.ConvoyId + ":" + goodToSend
                                });
                                break;
                            }
                        }
                    }
                }
            }

            bool diplomacyLocked = (polity.Flags & PolityFlags.DiplomacyLocked) != 0;
            bool tradeEnabled = (polity.Flags & PolityFlags.TradeEnabled) != 0;

            // 2. Peacetime trade proposals with Cooperative connected neighbors
            if (tradeEnabled && !diplomacyLocked && polity.HqSiteId != 0)
            {
                var otherIds = new List<uint>(world.Polities.Keys);
                for (int i = 0; i < otherIds.Count; i++)
                {
                    uint otherId = otherIds[i];
                    if (otherId == polityId || !world.Polities.TryGetValue(otherId, out var other))
                    {
                        continue;
                    }

                    if (other.Type == PolityType.Raider
                        || (other.Flags & PolityFlags.TradeEnabled) == 0
                        || (other.Flags & PolityFlags.DiplomacyLocked) != 0
                        || other.HqSiteId == 0)
                    {
                        continue;
                    }

                    var rel = world.GetOrCreateRelation(polityId, otherId);
                    if (rel.State == DiplomaticState.Cooperative
                        && rel.Standing >= 0
                        && !HasActiveTreaty(rel, TreatyType.Trade)
                        && world.Routes.FindShortestPath(polity.HqSiteId, other.HqSiteId, out _, out _))
                    {
                        rel.Treaties.Add(new TreatyRecord
                        {
                            TreatyId = world.AllocateTreatyId(),
                            Type = TreatyType.Trade,
                            Status = TreatyStatus.Active,
                            SignedTick = world.CurrentTick
                        });
                        rel.LastUpdatedTick = world.CurrentTick;
                        decisions.Add(new LordAiDecision
                        {
                            PolityId = polityId,
                            Action = "propose_trade",
                            TargetPolityId = otherId,
                            TargetSiteId = other.HqSiteId,
                            Detail = "treaty:Trade"
                        });
                    }
                }
            }

            // 2b. Peacetime automated TradeConvoy dispatch to trading neighbors
            if (tradeEnabled && polity.HqSiteId != 0
                && world.Sites.TryGetValue(polity.HqSiteId, out var sellerHq)
                && sellerHq.OwnerPolityId == polityId
                && sellerHq.HealthBp > 0)
            {
                var otherIds = new List<uint>(world.Polities.Keys);
                for (int i = 0; i < otherIds.Count; i++)
                {
                    uint otherId = otherIds[i];
                    if (otherId == polityId || !world.Polities.TryGetValue(otherId, out var other))
                    {
                        continue;
                    }

                    if (other.Type == PolityType.Raider
                        || (other.Flags & PolityFlags.TradeEnabled) == 0
                        || other.HqSiteId == 0
                        || !world.Sites.TryGetValue(other.HqSiteId, out var buyerHq)
                        || buyerHq.HealthBp <= 0)
                    {
                        continue;
                    }

                    var rel = world.GetOrCreateRelation(polityId, otherId);
                    if ((rel.State != DiplomaticState.Cooperative && rel.State != DiplomaticState.Alliance)
                        || !HasActiveTreaty(rel, TreatyType.Trade)
                        || HasActiveTradeConvoyBetween(world, polityId, otherId))
                    {
                        continue;
                    }

                    string tradeGood = PickFirstAvailableGood(world, sellerHq.SiteId, 20, "industrial_goods", "food");
                    if (tradeGood != null
                        && world.Routes.FindShortestPath(sellerHq.SiteId, buyerHq.SiteId, out var path, out int totalTicks))
                    {
                        long escrow = ConvoyService.QuoteEscrowMinor(path.Count, totalTicks);
                        if (world.Ledger.Balance("polity:" + otherId, "cash") >= escrow)
                        {
                            var convoy = ConvoyService.DispatchTradeConvoy(
                                world,
                                polityId,
                                otherId,
                                sellerHq.SiteId,
                                buyerHq.SiteId,
                                tradeGood,
                                10);
                            decisions.Add(new LordAiDecision
                            {
                                PolityId = polityId,
                                Action = "dispatch_trade",
                                TargetPolityId = otherId,
                                TargetSiteId = buyerHq.SiteId,
                                Detail = "convoy:" + convoy.ConvoyId + ":" + tradeGood
                            });
                        }
                    }
                }
            }

            // 3. Evaluate relations for Border Staging and ActiveConflict Combined-Arms
            bool hasStrainedOrEscalating = false;
            var activeConflicts = new List<DiplomaticRelationState>();

            foreach (var rel in world.Relations.Values)
            {
                if (!rel.Pair.Contains(polityId))
                {
                    continue;
                }

                uint otherId = rel.Pair.Lo == polityId ? rel.Pair.Hi : rel.Pair.Lo;
                if (!world.Polities.TryGetValue(otherId, out var other))
                {
                    continue;
                }

                if (rel.State == DiplomaticState.Strained || rel.State == DiplomaticState.Escalating)
                {
                    hasStrainedOrEscalating = true;
                }
                else if (rel.State == DiplomaticState.ActiveConflict)
                {
                    activeConflicts.Add(rel);
                }
            }

            if (activeConflicts.Count == 0 && hasStrainedOrEscalating)
            {
                bool stagedAny = false;
                foreach (var unit in world.Units.Values)
                {
                    if (unit.PolityId == polityId
                        && unit.Domain == Domain.Land
                        && unit.HealthBp > 0
                        && unit.Order == UnitOrder.Hold)
                    {
                        unit.Order = UnitOrder.Patrol;
                        stagedAny = true;
                    }
                }

                if (stagedAny)
                {
                    decisions.Add(new LordAiDecision
                    {
                        PolityId = polityId,
                        Action = "border_stage",
                        Detail = "patrol-border"
                    });
                }

                return decisions;
            }

            if (activeConflicts.Count == 0)
            {
                return decisions;
            }

            // 4. ActiveConflict: rational peace or combined-arms push
            int avgSupplyBp = ComputeAverageSupplyBp(world, polityId, out int operationalSites);
            bool supplyCollapsed = operationalSites > 0
                && avgSupplyBp < 1500
                && (polity.Flags & PolityFlags.InfiniteSupply) == 0;

            uint primaryEnemyId = uint.MaxValue;
            uint primaryTargetSiteId = 0;

            for (int i = 0; i < activeConflicts.Count; i++)
            {
                var rel = activeConflicts[i];
                uint enemyId = rel.Pair.Lo == polityId ? rel.Pair.Hi : rel.Pair.Lo;
                if (!world.Polities.TryGetValue(enemyId, out var enemy))
                {
                    continue;
                }

                if (enemy.Type != PolityType.Raider && !diplomacyLocked && (enemy.Flags & PolityFlags.DiplomacyLocked) == 0)
                {
                    bool goalMet = IsWarGoalMet(world, polityId, enemy, rel);
                    if (goalMet || supplyCollapsed)
                    {
                        uint victor = goalMet ? polityId : enemyId;
                        uint loser = goalMet ? enemyId : polityId;
                        WarGoalType goal = goalMet ? rel.ActiveWarGoal : WarGoalType.None;
                        DiplomacyEngine.ResolveWarGoalAndSignPeace(world, victor, loser, goal, rel.WarGoalTargetSiteId);
                        decisions.Add(new LordAiDecision
                        {
                            PolityId = polityId,
                            Action = "negotiate_peace",
                            TargetPolityId = enemyId,
                            TargetSiteId = rel.WarGoalTargetSiteId,
                            Detail = goalMet ? "goal-met" : "supply-collapsed"
                        });
                        continue;
                    }
                }

                if (primaryEnemyId == uint.MaxValue)
                {
                    primaryEnemyId = enemyId;
                    primaryTargetSiteId = rel.WarGoalTargetSiteId != 0
                        ? rel.WarGoalTargetSiteId
                        : PickEnemyTargetSite(world, enemyId);
                }
            }

            if (primaryEnemyId == uint.MaxValue)
            {
                return decisions;
            }

            // Coordinate available operational Air wings
            var unitIds = new List<uint>(world.Units.Keys);
            for (int i = 0; i < unitIds.Count; i++)
            {
                var unit = world.Units[unitIds[i]];
                if (unit.PolityId != polityId || unit.HealthBp <= 0 || unit.Order != UnitOrder.Hold)
                {
                    continue;
                }

                if (unit.Domain == Domain.Air)
                {
                    UnitOrder mission = UnitOrder.CAS;
                    if (unit.Class == UnitClass.SEAD) mission = UnitOrder.SEAD;
                    else if (unit.Class == UnitClass.Bomber) mission = UnitOrder.Strike;
                    else if (unit.Class == UnitClass.Fighter) mission = UnitOrder.CAP;
                    else if (unit.Class == UnitClass.Recon) mission = UnitOrder.Recon;

                    if (AirCombatEngine.LaunchSortie(world, unit.UnitId, mission, out _))
                    {
                        decisions.Add(new LordAiDecision
                        {
                            PolityId = polityId,
                            Action = "launch_air_sortie",
                            TargetPolityId = primaryEnemyId,
                            TargetSiteId = primaryTargetSiteId,
                            Detail = "unit:" + unit.UnitId + ":" + mission
                        });
                    }
                }
                else if (unit.Domain == Domain.Land)
                {
                    unit.Order = unit.Class == UnitClass.Infantry ? UnitOrder.CaptureSite : UnitOrder.AttackMove;
                    decisions.Add(new LordAiDecision
                    {
                        PolityId = polityId,
                        Action = "combined_arms_push",
                        TargetPolityId = primaryEnemyId,
                        TargetSiteId = primaryTargetSiteId,
                        Detail = "unit:" + unit.UnitId + ":" + unit.Order
                    });
                }
                else if (unit.Domain == Domain.Sea && unit.Class == UnitClass.Frigate)
                {
                    unit.Order = UnitOrder.Bombard;
                    decisions.Add(new LordAiDecision
                    {
                        PolityId = polityId,
                        Action = "combined_arms_push",
                        TargetPolityId = primaryEnemyId,
                        TargetSiteId = primaryTargetSiteId,
                        Detail = "unit:" + unit.UnitId + ":Bombard"
                    });
                }
            }

            return decisions;
        }

        private static List<uint> CollectResupplySources(CivisWorldState world, PolityState polity)
        {
            var sources = new List<uint>();
            if (polity.HqSiteId != 0
                && world.Sites.TryGetValue(polity.HqSiteId, out var hqSite)
                && hqSite.OwnerPolityId == polity.PolityId
                && hqSite.HealthBp > 0)
            {
                sources.Add(hqSite.SiteId);
            }

            foreach (var s in world.Sites.Values)
            {
                if (s.OwnerPolityId == polity.PolityId
                    && s.Type == SiteType.SupplyDepot
                    && s.HealthBp > 0
                    && s.SiteId != polity.HqSiteId)
                {
                    sources.Add(s.SiteId);
                }
            }

            return sources;
        }

        private static string PickFirstAvailableGood(CivisWorldState world, uint siteId, int minQuantity, params string[] goods)
        {
            for (int i = 0; i < goods.Length; i++)
            {
                if (world.Inventory.QuantityAtSite(siteId, goods[i]) >= minQuantity)
                {
                    return goods[i];
                }
            }

            return null;
        }

        private static bool HasActiveSupplyConvoyTo(CivisWorldState world, uint destSiteId)
        {
            foreach (var c in world.Convoys.Values)
            {
                if (c.Kind == SliceConvoyKind.Supply
                    && c.DestSiteId == destSiteId
                    && (c.Status == ConvoyStatus.InTransit || c.Status == ConvoyStatus.Held))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasActiveTradeConvoyBetween(CivisWorldState world, uint sellerPolityId, uint buyerPolityId)
        {
            foreach (var c in world.Convoys.Values)
            {
                if (c.Kind == SliceConvoyKind.Trade
                    && c.OwnerPolityId == sellerPolityId
                    && c.CounterpartyPolityId == buyerPolityId
                    && (c.Status == ConvoyStatus.InTransit || c.Status == ConvoyStatus.Held))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasActiveTreaty(DiplomaticRelationState rel, TreatyType type)
        {
            for (int i = 0; i < rel.Treaties.Count; i++)
            {
                if (rel.Treaties[i].Status == TreatyStatus.Active && rel.Treaties[i].Type == type)
                {
                    return true;
                }
            }

            return false;
        }

        private static int ComputeAverageSupplyBp(CivisWorldState world, uint polityId, out int count)
        {
            long sum = 0;
            count = 0;
            foreach (var s in world.Sites.Values)
            {
                if (s.OwnerPolityId == polityId && s.HealthBp > 0)
                {
                    sum += s.SupplyLevelBp;
                    count++;
                }
            }

            return count > 0 ? (int)(sum / count) : 0;
        }

        private static bool IsWarGoalMet(CivisWorldState world, uint polityId, PolityState enemy, DiplomaticRelationState rel)
        {
            if (rel.WarGoalInitiatorPolityId != uint.MaxValue && rel.WarGoalInitiatorPolityId != polityId)
            {
                return false;
            }

            if (rel.ActiveWarGoal == WarGoalType.AnnexTile
                && rel.WarGoalTargetSiteId != 0
                && world.Sites.TryGetValue(rel.WarGoalTargetSiteId, out var site))
            {
                return site.OwnerPolityId == polityId;
            }

            if (rel.ActiveWarGoal == WarGoalType.DestroyHQ
                && enemy.HqSiteId != 0
                && world.Sites.TryGetValue(enemy.HqSiteId, out var hq))
            {
                return hq.HealthBp <= 0 || hq.OwnerPolityId == polityId;
            }

            if (rel.ActiveWarGoal == WarGoalType.DemilitarizeSite
                && rel.WarGoalTargetSiteId != 0
                && world.Sites.TryGetValue(rel.WarGoalTargetSiteId, out var milSite))
            {
                return milSite.OwnerPolityId != polityId
                    && (milSite.HealthBp <= 0 || (milSite.SupplyLevelBp == 0 && milSite.GarrisonCap == 0));
            }

            return false;
        }

        private static uint PickEnemyTargetSite(CivisWorldState world, uint enemyId)
        {
            foreach (var s in world.Sites.Values)
            {
                if (s.OwnerPolityId == enemyId && s.HealthBp > 0)
                {
                    return s.SiteId;
                }
            }

            return 0;
        }
    }
}
