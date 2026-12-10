using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    public readonly struct CultureProfile
    {
        public readonly int Axis0;
        public readonly int Axis1;
        public readonly int Axis2;
        public readonly int Axis3;

        public CultureProfile(int a0, int a1, int a2, int a3)
        {
            Axis0 = ContractMath.Clamp(a0, 0, CivisConstants.MilliMax);
            Axis1 = ContractMath.Clamp(a1, 0, CivisConstants.MilliMax);
            Axis2 = ContractMath.Clamp(a2, 0, CivisConstants.MilliMax);
            Axis3 = ContractMath.Clamp(a3, 0, CivisConstants.MilliMax);
        }

        public static CultureProfile FromSeed(uint seed)
        {
            uint s = seed;
            int a0 = (int)(NextU32(ref s) % 1001u);
            int a1 = (int)(NextU32(ref s) % 1001u);
            int a2 = (int)(NextU32(ref s) % 1001u);
            int a3 = (int)(NextU32(ref s) % 1001u);
            return new CultureProfile(a0, a1, a2, a3);
        }

        /// <summary>
        /// Integer RMS cultural distance across 4 axes in [0, 1000] (zero floats).
        /// </summary>
        public static int CulturalDistanceMilli(uint seedA, uint seedB)
        {
            if (seedA == seedB)
            {
                return 0;
            }

            var a = FromSeed(seedA);
            var b = FromSeed(seedB);
            long d0 = a.Axis0 - b.Axis0;
            long d1 = a.Axis1 - b.Axis1;
            long d2 = a.Axis2 - b.Axis2;
            long d3 = a.Axis3 - b.Axis3;
            long meanSq = (d0 * d0 + d1 * d1 + d2 * d2 + d3 * d3) / 4L;
            return ContractMath.Clamp((int)IntegerSqrt(meanSq), 0, CivisConstants.MilliMax);
        }

        /// <summary>
        /// Peace threshold bonus in [0, 3000] matching Civis N2_CULTURE_DIPLOMACY_SPEC.
        /// </summary>
        public static int CulturePeaceBias(uint seedA, uint seedB)
        {
            int dist = CulturalDistanceMilli(seedA, seedB);
            return ((CivisConstants.MilliMax - dist) * 3000) / CivisConstants.MilliMax;
        }

        private static uint NextU32(ref uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            if (state == 0) state = 0x9E3779B9u;
            return state;
        }

        private static long IntegerSqrt(long n)
        {
            if (n <= 0) return 0;
            long x = n;
            long y = (x + 1) >> 1;
            while (y < x)
            {
                x = y;
                y = (x + n / x) >> 1;
            }

            return x;
        }
    }

    public sealed class DiplomacyTickSummary
    {
        public int RelationsEvaluated;
        public int TreatiesExpired;
        public int TributeTransfers;
        public int EscalationsTriggered;
        public int DeescalationsCompleted;
    }

    /// <summary>
    /// 4-signal emergent on-map diplomacy engine (border friction, trade interdependence,
    /// shared enemies, Civis N2 cultural peace bias) + treaty lifecycle & WarGoal resolution.
    /// Guarantees neutral-by-default polities never spontaneously suicide-rush Player.
    /// </summary>
    public static class DiplomacyEngine
    {
        public static DiplomacyTickSummary AdvanceDay(CivisWorldState world, TileGrid grid)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (grid == null) throw new ArgumentNullException(nameof(grid));

            var summary = new DiplomacyTickSummary();
            var polityIds = new List<uint>(world.Polities.Keys);

            // Ensure every pair has a relation record
            for (int i = 0; i < polityIds.Count; i++)
            {
                for (int j = i + 1; j < polityIds.Count; j++)
                {
                    world.GetOrCreateRelation(polityIds[i], polityIds[j]);
                }
            }

            var pairs = new List<PolityPair>(world.Relations.Keys);
            for (int i = 0; i < pairs.Count; i++)
            {
                var pair = pairs[i];
                if (!world.Polities.TryGetValue(pair.Lo, out var pLo)
                    || !world.Polities.TryGetValue(pair.Hi, out var pHi))
                {
                    continue;
                }

                var rel = world.Relations[pair];
                summary.RelationsEvaluated++;

                // 1. Expire timed treaties
                for (int t = 0; t < rel.Treaties.Count; t++)
                {
                    var treaty = rel.Treaties[t];
                    if (treaty.Status == TreatyStatus.Active
                        && treaty.ExpirationTick >= 0
                        && world.CurrentTick >= treaty.ExpirationTick)
                    {
                        treaty.Status = TreatyStatus.Expired;
                        summary.TreatiesExpired++;
                    }
                }

                // 2. Process active periodic tribute / vassalage transfers via double-entry Ledger
                for (int t = 0; t < rel.Treaties.Count; t++)
                {
                    var treaty = rel.Treaties[t];
                    if (treaty.Status == TreatyStatus.Active
                        && (treaty.Type == TreatyType.Tribute || treaty.Type == TreatyType.Vassalage)
                        && treaty.TributeMinorPerCycle > 0)
                    {
                        // By convention in slice 1, higher PolityId is vassal/payer unless Lo has lower standing;
                        // positive tribute transfers from Hi -> Lo.
                        long amount = treaty.TributeMinorPerCycle;
                        if (pHi.TreasuryMinor >= amount && world.Ledger.Balance("polity:" + pHi.PolityId, "cash") >= amount)
                        {
                            world.Ledger.Post("polity:" + pHi.PolityId, "expense", "cash", amount, "tribute_paid", world.CurrentTick);
                            world.Ledger.Post("polity:" + pLo.PolityId, "cash", "revenue", amount, "tribute_received", world.CurrentTick);
                            pHi.TreasuryMinor -= amount;
                            pLo.TreasuryMinor += amount;
                            summary.TributeTransfers++;
                        }
                        else
                        {
                            rel.BorderTensionMilli = ContractMath.Clamp(rel.BorderTensionMilli + 75, 0, CivisConstants.MilliMax);
                        }
                    }
                }

                bool locked = (pLo.Flags & PolityFlags.DiplomacyLocked) != 0
                           || (pHi.Flags & PolityFlags.DiplomacyLocked) != 0;
                bool hasRaider = pLo.Type == PolityType.Raider || pHi.Type == PolityType.Raider;
                if (locked || hasRaider || rel.State == DiplomaticState.ActiveConflict)
                {
                    rel.LastUpdatedTick = world.CurrentTick;
                    continue;
                }

                bool hasOpenBorders = HasActiveTreaty(rel, TreatyType.OpenBorders) || HasActiveTreaty(rel, TreatyType.Alliance);
                bool hasTrade = HasActiveTreaty(rel, TreatyType.Trade);

                // Signal 1: Border friction (adjacencies + massed border military sites)
                int adjacencies = TileGrid.CountBorderAdjacencies(pLo.OwnedTiles, pHi.OwnedTiles);
                var sitesLo = CollectSitesForPolity(world, pLo.PolityId);
                var sitesHi = CollectSitesForPolity(world, pHi.PolityId);
                int nearMilitary = TileGrid.CountProximitySites(sitesLo, pHi.OwnedTiles, 1)
                                 + TileGrid.CountProximitySites(sitesHi, pLo.OwnedTiles, 1);

                int tensionDelta = hasOpenBorders
                    ? -40
                    : (adjacencies * 20) + (nearMilitary * 80) - 25;

                // Signal 2: Trade interdependence cools tension & builds standing
                int standingDelta = 0;
                if (hasTrade)
                {
                    standingDelta += 15;
                    tensionDelta -= 30;
                }

                // Signal 3: Shared active conflict enemies
                if (ShareActiveEnemy(world, pLo.PolityId, pHi.PolityId))
                {
                    standingDelta += 20;
                    tensionDelta -= 20;
                }

                // Signal 4: N2 Cultural distance peace bias softens tension escalation
                int peaceBias = CultureProfile.CulturePeaceBias(pLo.CultureSeed, pHi.CultureSeed);
                int tensionThreshold = 700 + (peaceBias / 15); // 700..900 milli

                rel.BorderTensionMilli = ContractMath.Clamp(rel.BorderTensionMilli + tensionDelta, 0, CivisConstants.MilliMax);
                if (tensionDelta > 0 && nearMilitary > 0)
                {
                    standingDelta -= 15 * nearMilitary;
                }

                rel.Standing = ContractMath.Clamp(rel.Standing + standingDelta, CivisConstants.StandingMin, CivisConstants.StandingMax);

                if (rel.State == DiplomaticState.Deescalating && rel.BorderTensionMilli < 300)
                {
                    rel.State = DiplomaticState.Cooperative;
                    summary.DeescalationsCompleted++;
                }
                else if (rel.State == DiplomaticState.Cooperative && rel.BorderTensionMilli >= 500 && nearMilitary > 0)
                {
                    rel.State = DiplomaticState.Strained;
                    summary.EscalationsTriggered++;
                }
                else if (rel.State == DiplomaticState.Strained
                    && rel.BorderTensionMilli >= tensionThreshold
                    && rel.Standing <= -200)
                {
                    rel.State = DiplomaticState.Escalating;
                    summary.EscalationsTriggered++;
                }
                else if (rel.State == DiplomaticState.Strained && rel.BorderTensionMilli < 200 && rel.Standing >= 0)
                {
                    rel.State = DiplomaticState.Cooperative;
                    summary.DeescalationsCompleted++;
                }

                rel.LastUpdatedTick = world.CurrentTick;
            }

            world.Ledger.AssertInvariants();
            return summary;
        }

        public static void ResolveWarGoalAndSignPeace(
            CivisWorldState world,
            uint victorId,
            uint loserId,
            WarGoalType goal,
            uint targetSiteId)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));
            if (victorId == loserId) return;

            if (goal == WarGoalType.AnnexTile && world.Sites.TryGetValue(targetSiteId, out var site))
            {
                TransferSiteAndTile(world, site, victorId);
            }
            else if (goal == WarGoalType.DestroyHQ)
            {
                if (world.Polities.TryGetValue(loserId, out var loser)
                    && world.Sites.TryGetValue(loser.HqSiteId, out var hq))
                {
                    TransferSiteAndTile(world, hq, victorId);
                }
            }
            else if (goal == WarGoalType.DemilitarizeSite && world.Sites.TryGetValue(targetSiteId, out var milSite))
            {
                milSite.SupplyLevelBp = 0;
                milSite.GarrisonCap = 0;
            }
            else if (goal == WarGoalType.Vassalize)
            {
                var vasRel = world.GetOrCreateRelation(victorId, loserId);
                vasRel.Treaties.Add(new TreatyRecord
                {
                    TreatyId = world.NextTreatyId,
                    Type = TreatyType.Vassalage,
                    Status = TreatyStatus.Active,
                    SignedTick = world.CurrentTick,
                    TributeMinorPerCycle = 50000,
                    AirspaceAccess = true
                });
            }
            else if (goal == WarGoalType.ClearRaiders && world.Sites.TryGetValue(targetSiteId, out var camp))
            {
                camp.HealthBp = 0;
                camp.SupplyLevelBp = 0;
                RecordRaiderClearedBonus(world, victorId, camp.Tile);
            }

            var rel = world.GetOrCreateRelation(victorId, loserId);
            rel.State = DiplomaticState.Cooperative;
            rel.Standing = Math.Max(rel.Standing, 100);
            rel.BorderTensionMilli = 0;
            rel.ActiveCasusBelli = CasusBelli.None;
            rel.ActiveWarGoal = WarGoalType.None;
            rel.WarGoalTargetSiteId = 0;
            rel.WarGoalInitiatorPolityId = uint.MaxValue;
            rel.LastUpdatedTick = world.CurrentTick;

            rel.Treaties.Add(new TreatyRecord
            {
                TreatyId = (uint)(rel.Treaties.Count + 2000),
                Type = TreatyType.Peace,
                Status = TreatyStatus.Active,
                SignedTick = world.CurrentTick,
                ExpirationTick = world.CurrentTick + 240
            });

            foreach (var unit in world.Units.Values)
            {
                if ((unit.PolityId == victorId || unit.PolityId == loserId)
                    && (unit.Order == UnitOrder.AttackMove
                        || unit.Order == UnitOrder.CaptureSite
                        || unit.Order == UnitOrder.Bombard
                        || unit.Order == UnitOrder.AmphibiousAssault
                        || unit.Order == UnitOrder.CAS
                        || unit.Order == UnitOrder.SEAD
                        || unit.Order == UnitOrder.Strike))
                {
                    unit.Order = UnitOrder.RTB;
                }
            }

            world.Events.Add("diplomacy.peace.resolved.v1:" + victorId + ":" + loserId + ":" + goal);
        }

        public static int RecordRaiderClearedBonus(
            CivisWorldState world,
            uint clearerPolityId,
            TileCoord raiderTile,
            int bonusStanding = 100)
        {
            int rewarded = 0;
            foreach (var polity in world.Polities.Values)
            {
                if (polity.PolityId == clearerPolityId || polity.Type == PolityType.Raider)
                {
                    continue;
                }

                bool nearby = false;
                foreach (var tile in polity.OwnedTiles)
                {
                    if (TileGrid.ChebyshevDistance(tile, raiderTile) <= 6)
                    {
                        nearby = true;
                        break;
                    }
                }

                if (!nearby) continue;

                var rel = world.GetOrCreateRelation(clearerPolityId, polity.PolityId);
                if (rel.State != DiplomaticState.ActiveConflict)
                {
                    rel.Standing = ContractMath.Clamp(rel.Standing + bonusStanding, CivisConstants.StandingMin, CivisConstants.StandingMax);
                    rewarded++;
                }
            }

            return rewarded;
        }

        private static void TransferSiteAndTile(CivisWorldState world, BaseSiteState site, uint newOwnerId)
        {
            if (world.Polities.TryGetValue(site.OwnerPolityId, out var oldOwner))
            {
                oldOwner.OwnedTiles.Remove(site.Tile);
            }

            if (world.Polities.TryGetValue(newOwnerId, out var newOwner))
            {
                newOwner.OwnedTiles.Add(site.Tile);
            }

            site.OwnerPolityId = newOwnerId;
            site.CaptureProgressBp = CivisConstants.BasisPointsMax;
            site.CapturingPolityId = uint.MaxValue;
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

        private static List<BaseSiteState> CollectSitesForPolity(CivisWorldState world, uint polityId)
        {
            var list = new List<BaseSiteState>();
            foreach (var site in world.Sites.Values)
            {
                if (site.OwnerPolityId == polityId)
                {
                    list.Add(site);
                }
            }

            return list;
        }

        private static bool ShareActiveEnemy(CivisWorldState world, uint a, uint b)
        {
            foreach (var pid in world.Polities.Keys)
            {
                if (pid == a || pid == b) continue;
                var pairA = new PolityPair(a, pid);
                var pairB = new PolityPair(b, pid);
                if (world.Relations.TryGetValue(pairA, out var ra)
                    && world.Relations.TryGetValue(pairB, out var rb)
                    && ra.State == DiplomaticState.ActiveConflict
                    && rb.State == DiplomaticState.ActiveConflict)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
