using System;

namespace Wsii.Civis.Core
{
    public sealed class IadsEngagementResult
    {
        public bool Tracked;
        public bool Fired;
        public bool CountermeasureEvaded;
        public bool TargetHit;
        public bool TargetDestroyed;
        public bool TargetForcedRtb;
        public int DamageDealtBp;
        public string Reason = string.Empty;
    }

    public sealed class AirMissionResult
    {
        public bool Executed;
        public string Reason = string.Empty;
        public int DamageDealtBp;
        public bool TargetSiteDisabled;
        public bool TargetUnitDestroyed;
        public bool AirspaceWarningIssued;
        public bool ForcedRtb;
    }

    /// <summary>
    /// On-map Airfield/Carrier sortie lifecycle and Faction-Scoped IADS ROE engine.
    /// Enforces physical FIFO air_munitions + fuel consumption, DiplomaticState ROE
    /// hold-fire/Airspace treaty checks, deterministic flare/chaff countermeasures,
    /// and proportional ActiveSubEntities conservation.
    /// </summary>
    public static class AirCombatEngine
    {
        public static bool HasAirspaceAuthorization(CivisWorldState world, uint aircraftPolityId, uint defenderPolityId)
        {
            if (world == null) return false;
            if (aircraftPolityId == defenderPolityId) return true;

            var rel = world.GetOrCreateRelation(aircraftPolityId, defenderPolityId);
            for (int i = 0; i < rel.Treaties.Count; i++)
            {
                var t = rel.Treaties[i];
                if (t.Status == TreatyStatus.Active
                    && (t.Type == TreatyType.Airspace
                        || t.Type == TreatyType.Alliance
                        || t.Type == TreatyType.Vassalage
                        || t.AirspaceAccess))
                {
                    return true;
                }
            }

            return false;
        }

        public static bool CanLaunchSortie(CivisWorldState world, uint airUnitId, out string reason)
        {
            if (world == null)
            {
                reason = "null-world";
                return false;
            }

            if (!world.Units.TryGetValue(airUnitId, out var airUnit))
            {
                reason = "missing-unit";
                return false;
            }

            if (airUnit.Domain != Domain.Air)
            {
                reason = "not-air-unit";
                return false;
            }

            if (airUnit.HealthBp <= 0)
            {
                reason = "unit-destroyed";
                return false;
            }

            if (world.Sites.TryGetValue(airUnit.HomeSiteId, out var homeSite)
                && homeSite.Type == SiteType.Airfield
                && homeSite.OwnerPolityId == airUnit.PolityId)
            {
                if (homeSite.HealthBp <= 0)
                {
                    reason = "airfield-destroyed";
                    return false;
                }

                if (!ConvoyService.CanSiteSpawnOrRearm(world, homeSite.SiteId))
                {
                    reason = "airfield-unsupplied";
                    return false;
                }

                reason = "ok";
                return true;
            }

            if (world.Units.TryGetValue(airUnit.HomeSiteId, out var carrier)
                && carrier.Class == UnitClass.Carrier
                && carrier.PolityId == airUnit.PolityId)
            {
                if (carrier.HealthBp <= 0)
                {
                    reason = "carrier-sunk";
                    return false;
                }

                bool infiniteSupply = world.Polities.TryGetValue(airUnit.PolityId, out var owner)
                    && (owner.Flags & PolityFlags.InfiniteSupply) != 0;
                if (!infiniteSupply && carrier.SupplyBp <= 0)
                {
                    reason = "carrier-unsupplied";
                    return false;
                }

                reason = "ok";
                return true;
            }

            reason = "missing-airbase";
            return false;
        }

        public static bool LaunchSortie(CivisWorldState world, uint airUnitId, UnitOrder missionOrder, out string reason)
        {
            if (missionOrder != UnitOrder.CAP
                && missionOrder != UnitOrder.CAS
                && missionOrder != UnitOrder.SEAD
                && missionOrder != UnitOrder.Strike
                && missionOrder != UnitOrder.Recon)
            {
                reason = "invalid-air-order";
                return false;
            }

            if (!CanLaunchSortie(world, airUnitId, out reason))
            {
                return false;
            }

            var unit = world.Units[airUnitId];
            unit.Order = missionOrder;
            unit.SupplyBp = ContractMath.Clamp(unit.SupplyBp - 1500, 0, CivisConstants.BasisPointsMax);
            world.Events.Add("air.sortie.launched.v1:" + airUnitId + ":" + missionOrder);
            reason = "ok";
            return true;
        }

        public static IadsEngagementResult EvaluateIadsEngagement(
            CivisWorldState world,
            uint batteryPolityId,
            uint batterySiteId,
            uint airUnitId,
            int samDamageBp = 2800,
            int countermeasureSuccessBp = 4500)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (!world.Units.TryGetValue(airUnitId, out var airUnit)
                || airUnit.Domain != Domain.Air
                || airUnit.HealthBp <= 0)
            {
                return new IadsEngagementResult { Tracked = false, Fired = false, Reason = "missing-or-destroyed-target" };
            }

            if (batterySiteId != 0)
            {
                if (!world.Sites.TryGetValue(batterySiteId, out var batterySite)
                    || batterySite.OwnerPolityId != batteryPolityId
                    || batterySite.HealthBp <= 0)
                {
                    return new IadsEngagementResult { Tracked = false, Fired = false, Reason = "battery-disabled" };
                }
            }

            if (batteryPolityId == airUnit.PolityId)
            {
                return new IadsEngagementResult { Tracked = true, Fired = false, Reason = "friendly-aircraft" };
            }

            world.Events.Add("air.iads.tracked.v1:" + batteryPolityId + ":" + airUnitId);

            var rel = world.GetOrCreateRelation(batteryPolityId, airUnit.PolityId);
            if (DiplomaticStateRules.HoldsFire(rel.State)
                || HasAirspaceAuthorization(world, airUnit.PolityId, batteryPolityId))
            {
                return new IadsEngagementResult { Tracked = true, Fired = false, Reason = "roe-hold-fire" };
            }

            int cmBp = ContractMath.Clamp(countermeasureSuccessBp, 0, CivisConstants.BasisPointsMax);
            if (cmBp > 0)
            {
                world.Events.Add("air.countermeasures.deployed.v1:" + airUnitId);
            }

            int roll = (int)(unchecked((uint)((world.CurrentTick * 397L) ^ (airUnitId * 31u) ^ (batterySiteId * 17u))) % 10000u);
            bool evaded = cmBp >= CivisConstants.BasisPointsMax || (cmBp > 0 && roll < cmBp);
            if (evaded)
            {
                return new IadsEngagementResult
                {
                    Tracked = true,
                    Fired = true,
                    CountermeasureEvaded = true,
                    Reason = "evaded-countermeasures"
                };
            }

            int dmg = samDamageBp < 0 ? 0 : samDamageBp;
            airUnit.HealthBp = ContractMath.Clamp(airUnit.HealthBp - dmg, 0, CivisConstants.BasisPointsMax);
            UpdateSubEntities(airUnit);

            bool forcedRtb = false;
            if (airUnit.HealthBp > 0 && airUnit.HealthBp <= 4000)
            {
                airUnit.Order = UnitOrder.RTB;
                forcedRtb = true;
            }

            world.Events.Add("air.iads.engaged.v1:" + batteryPolityId + ":" + airUnitId);

            return new IadsEngagementResult
            {
                Tracked = true,
                Fired = true,
                CountermeasureEvaded = false,
                TargetHit = true,
                TargetDestroyed = airUnit.HealthBp == 0,
                TargetForcedRtb = forcedRtb,
                DamageDealtBp = dmg,
                Reason = "hit"
            };
        }

        public static AirMissionResult ResolveAirMission(
            CivisWorldState world,
            uint airUnitId,
            uint targetUnitId = 0,
            uint targetSiteId = 0)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (!world.Units.TryGetValue(airUnitId, out var airUnit)
                || airUnit.Domain != Domain.Air
                || airUnit.HealthBp <= 0)
            {
                return new AirMissionResult { Executed = false, Reason = "missing-or-destroyed-aircraft" };
            }

            if (airUnit.Order == UnitOrder.Recon)
            {
                airUnit.SupplyBp = ContractMath.Clamp(airUnit.SupplyBp - 1000, 0, CivisConstants.BasisPointsMax);
                bool warningIssued = false;
                if (targetSiteId != 0
                    && world.Sites.TryGetValue(targetSiteId, out var reconSite)
                    && reconSite.OwnerPolityId != airUnit.PolityId
                    && !HasAirspaceAuthorization(world, airUnit.PolityId, reconSite.OwnerPolityId))
                {
                    world.Events.Add("air.airspace.warning.v1:" + airUnit.PolityId + ":" + reconSite.OwnerPolityId);
                    warningIssued = true;
                }

                bool reconRtb = airUnit.SupplyBp <= 2000;
                if (reconRtb)
                {
                    airUnit.Order = UnitOrder.RTB;
                }

                return new AirMissionResult
                {
                    Executed = true,
                    Reason = "recon-complete",
                    AirspaceWarningIssued = warningIssued,
                    ForcedRtb = reconRtb
                };
            }

            if (airUnit.Order != UnitOrder.CAS
                && airUnit.Order != UnitOrder.SEAD
                && airUnit.Order != UnitOrder.Strike
                && airUnit.Order != UnitOrder.CAP)
            {
                return new AirMissionResult { Executed = false, Reason = "non-combat-order" };
            }

            if (airUnit.AmmoBp <= 0)
            {
                airUnit.Order = UnitOrder.RTB;
                return new AirMissionResult { Executed = false, Reason = "winchester-rtb", ForcedRtb = true };
            }

            int damageDealt = 0;
            bool siteDisabled = false;
            bool unitDestroyed = false;

            if (airUnit.Order == UnitOrder.CAS || airUnit.Order == UnitOrder.CAP)
            {
                if (targetUnitId == 0 || !world.Units.TryGetValue(targetUnitId, out var targetUnit) || targetUnit.HealthBp <= 0)
                {
                    return new AirMissionResult { Executed = false, Reason = "missing-target-unit" };
                }

                Domain expectedDomain = airUnit.Order == UnitOrder.CAS ? Domain.Land : Domain.Air;
                if (targetUnit.Domain != expectedDomain)
                {
                    return new AirMissionResult { Executed = false, Reason = "domain-mismatch" };
                }

                if (targetUnit.PolityId == airUnit.PolityId)
                {
                    return new AirMissionResult { Executed = false, Reason = "friendly-target" };
                }

                var rel = world.GetOrCreateRelation(airUnit.PolityId, targetUnit.PolityId);
                if (DiplomaticStateRules.HoldsFire(rel.State))
                {
                    return new AirMissionResult { Executed = false, Reason = "roe-hold-fire" };
                }

                damageDealt = airUnit.Order == UnitOrder.CAS ? 2800 : 3500;
                targetUnit.HealthBp = ContractMath.Clamp(targetUnit.HealthBp - damageDealt, 0, CivisConstants.BasisPointsMax);
                if (airUnit.Order == UnitOrder.CAS)
                {
                    targetUnit.MoraleBp = ContractMath.Clamp(targetUnit.MoraleBp - 2500, 0, CivisConstants.BasisPointsMax);
                    if (targetUnit.HealthBp > 0 && targetUnit.MoraleBp < CivisConstants.MoraleBreakThresholdBp)
                    {
                        targetUnit.Order = UnitOrder.RTB;
                    }
                }

                UpdateSubEntities(targetUnit);
                unitDestroyed = targetUnit.HealthBp == 0;
                airUnit.AmmoBp = ContractMath.Clamp(airUnit.AmmoBp - 2500, 0, CivisConstants.BasisPointsMax);
                airUnit.SupplyBp = ContractMath.Clamp(airUnit.SupplyBp - 1500, 0, CivisConstants.BasisPointsMax);
            }
            else
            {
                if (targetSiteId == 0 || !world.Sites.TryGetValue(targetSiteId, out var targetSite) || targetSite.HealthBp <= 0)
                {
                    return new AirMissionResult { Executed = false, Reason = "missing-target-site" };
                }

                if (targetSite.OwnerPolityId == airUnit.PolityId)
                {
                    return new AirMissionResult { Executed = false, Reason = "friendly-target" };
                }

                var rel = world.GetOrCreateRelation(airUnit.PolityId, targetSite.OwnerPolityId);
                if (DiplomaticStateRules.HoldsFire(rel.State))
                {
                    return new AirMissionResult { Executed = false, Reason = "roe-hold-fire" };
                }

                damageDealt = airUnit.Order == UnitOrder.SEAD ? 4000 : 5500;
                targetSite.HealthBp = ContractMath.Clamp(targetSite.HealthBp - damageDealt, 0, CivisConstants.BasisPointsMax);
                if (targetSite.HealthBp == 0)
                {
                    siteDisabled = true;
                    world.Events.Add("air.site.disabled.v1:" + targetSiteId);
                }

                airUnit.AmmoBp = ContractMath.Clamp(airUnit.AmmoBp - 3500, 0, CivisConstants.BasisPointsMax);
                airUnit.SupplyBp = ContractMath.Clamp(airUnit.SupplyBp - 1500, 0, CivisConstants.BasisPointsMax);
            }

            bool forcedRtb = false;
            if (airUnit.AmmoBp == 0 || airUnit.SupplyBp <= 2000)
            {
                airUnit.Order = UnitOrder.RTB;
                forcedRtb = true;
            }

            return new AirMissionResult
            {
                Executed = true,
                Reason = "ok",
                DamageDealtBp = damageDealt,
                TargetSiteDisabled = siteDisabled,
                TargetUnitDestroyed = unitDestroyed,
                ForcedRtb = forcedRtb
            };
        }

        public static bool ExecuteAirRtbAndRearm(
            CivisWorldState world,
            uint airUnitId,
            int airMunitionsQty = 2,
            int fuelQty = 2)
        {
            if (world == null || airMunitionsQty < 0 || fuelQty < 0) return false;
            if (!world.Units.TryGetValue(airUnitId, out var airUnit)
                || airUnit.Domain != Domain.Air
                || airUnit.HealthBp <= 0)
            {
                return false;
            }

            bool infiniteSupply = world.Polities.TryGetValue(airUnit.PolityId, out var owner)
                && (owner.Flags & PolityFlags.InfiniteSupply) != 0;

            if (world.Sites.TryGetValue(airUnit.HomeSiteId, out var airfield)
                && airfield.Type == SiteType.Airfield
                && airfield.OwnerPolityId == airUnit.PolityId
                && airfield.HealthBp > 0)
            {
                if (TryRearmAtAirfield(world, airUnit, airfield, infiniteSupply, airMunitionsQty, fuelQty))
                {
                    return true;
                }

                return TryDivertAndRearm(world, airUnit, infiniteSupply, airMunitionsQty, fuelQty);
            }

            if (world.Units.TryGetValue(airUnit.HomeSiteId, out var carrier)
                && carrier.Class == UnitClass.Carrier
                && carrier.PolityId == airUnit.PolityId
                && carrier.HealthBp > 0)
            {
                if (!infiniteSupply)
                {
                    if (carrier.SupplyBp <= 0)
                    {
                        return false;
                    }

                    carrier.SupplyBp = ContractMath.Clamp(carrier.SupplyBp - 1000, 0, CivisConstants.BasisPointsMax);
                }

                airUnit.WorldPosition = carrier.WorldPosition;
                airUnit.AmmoBp = CivisConstants.BasisPointsMax;
                airUnit.SupplyBp = CivisConstants.BasisPointsMax;
                airUnit.Order = UnitOrder.Hold;
                world.Events.Add("air.rtb.rearmed.v1:" + airUnitId);
                return true;
            }

            return TryDivertAndRearm(world, airUnit, infiniteSupply, airMunitionsQty, fuelQty);
        }

        private static bool TryDivertAndRearm(
            CivisWorldState world,
            UnitGroupState airUnit,
            bool infiniteSupply,
            int airMunitionsQty,
            int fuelQty)
        {
            foreach (var candidate in world.Sites.Values)
            {
                if (candidate.SiteId == airUnit.HomeSiteId
                    || candidate.Type != SiteType.Airfield
                    || candidate.OwnerPolityId != airUnit.PolityId
                    || candidate.HealthBp <= 0)
                {
                    continue;
                }

                if (TryRearmAtAirfield(world, airUnit, candidate, infiniteSupply, airMunitionsQty, fuelQty, updateHomeAndEmitDivert: true))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool TryRearmAtAirfield(
            CivisWorldState world,
            UnitGroupState airUnit,
            BaseSiteState airfield,
            bool infiniteSupply,
            int airMunitionsQty,
            int fuelQty,
            bool updateHomeAndEmitDivert = false)
        {
            if (!infiniteSupply)
            {
                if (world.Inventory.QuantityAtSite(airfield.SiteId, "air_munitions") < airMunitionsQty
                    || world.Inventory.QuantityAtSite(airfield.SiteId, "fuel") < fuelQty)
                {
                    return false;
                }

                if (airMunitionsQty > 0
                    && !ConvoyService.ConsumeSiteCombatSupply(world, airfield.SiteId, "air_munitions", airMunitionsQty))
                {
                    return false;
                }

                if (fuelQty > 0
                    && !ConvoyService.ConsumeSiteCombatSupply(world, airfield.SiteId, "fuel", fuelQty))
                {
                    return false;
                }
            }

            if (updateHomeAndEmitDivert)
            {
                airUnit.HomeSiteId = airfield.SiteId;
                world.Events.Add("air.rtb.diverted.v1:" + airUnit.UnitId + ":" + airfield.SiteId);
            }

            airUnit.WorldPosition = airfield.WorldPosition;
            airUnit.AmmoBp = CivisConstants.BasisPointsMax;
            airUnit.SupplyBp = CivisConstants.BasisPointsMax;
            airUnit.Order = UnitOrder.Hold;
            world.Events.Add("air.rtb.rearmed.v1:" + airUnit.UnitId);
            world.AssertAllInvariants();
            return true;
        }

        private static void UpdateSubEntities(UnitGroupState unit)
        {
            if (unit.HealthBp == 0)
            {
                unit.ActiveSubEntities = 0;
                return;
            }

            int ceilSub = ((unit.SubEntityCount * unit.HealthBp) + CivisConstants.BasisPointsMax - 1) / CivisConstants.BasisPointsMax;
            unit.ActiveSubEntities = (byte)ContractMath.Clamp(ceilSub, 1, unit.SubEntityCount);
        }
    }
}
