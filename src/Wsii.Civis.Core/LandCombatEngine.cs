using System;

namespace Wsii.Civis.Core
{
    public enum SliceArmorZone : byte
    {
        Front = 0,
        Side = 1,
        Rear = 2,
        Top = 3,
        EraFront = 4
    }

    public sealed class LandEngagementResult
    {
        public bool Engaged;
        public string Reason = string.Empty;
        public int DamageDealtBp;
        public int MoraleShockBp;
        public bool DefenderBrokenToRtb;
        public bool DefenderDestroyed;
        public bool CounterBatteryTriggered;
    }

    /// <summary>
    /// Clean-room pure-C# tactical Land Warfare engine (Infantry w/ urban cover & capture,
    /// Armor w/ directional RHA/ERA zones & zero-A* ray-fan direct drive, Artillery w/ counter-battery).
    /// Zero floats in combat health/morale/ammo/capture bp; zero despawn on break (always RTB).
    /// </summary>
    public static class LandCombatEngine
    {
        private static readonly int[] DetourDegrees = { 0, 15, -15, 30, -30, 50, -50, 75, -75, 110, -110 };

        public static int EvaluateUrbanCoverBp(int nearbyBuildingDensity, bool garrisonedInFort)
        {
            int density = nearbyBuildingDensity < 0 ? 0 : nearbyBuildingDensity;
            int bonus = (density * 500) + (garrisonedInFort ? 2000 : 0);
            return ContractMath.Clamp(bonus, 0, 5000);
        }

        public static int EvaluateArmorMultiplierBp(UnitClass attackerClass, UnitClass defenderClass, SliceArmorZone zone)
        {
            if (defenderClass != UnitClass.Armor)
            {
                return CivisConstants.BasisPointsMax;
            }

            if (attackerClass == UnitClass.Infantry)
            {
                switch (zone)
                {
                    case SliceArmorZone.Rear:
                        return 4500;
                    case SliceArmorZone.Side:
                        return 3000;
                    default:
                        return 1500;
                }
            }

            if (attackerClass == UnitClass.Artillery && zone == SliceArmorZone.Top)
            {
                return 13000;
            }

            switch (zone)
            {
                case SliceArmorZone.EraFront:
                    return 5500;
                case SliceArmorZone.Front:
                    return 7500;
                case SliceArmorZone.Side:
                    return 10000;
                case SliceArmorZone.Rear:
                    return 14000;
                case SliceArmorZone.Top:
                    return 12500;
                default:
                    return CivisConstants.BasisPointsMax;
            }
        }

        public static LandEngagementResult ResolveEngagement(
            CivisWorldState world,
            uint attackerUnitId,
            uint defenderUnitId,
            int defenderBuildingDensity = 0,
            bool defenderInFort = false,
            SliceArmorZone hitZone = SliceArmorZone.Front)
        {
            if (world == null) throw new ArgumentNullException(nameof(world));

            if (!world.Units.TryGetValue(attackerUnitId, out var attacker)
                || !world.Units.TryGetValue(defenderUnitId, out var defender))
            {
                return new LandEngagementResult { Engaged = false, Reason = "missing-unit" };
            }

            if (attacker.PolityId == defender.PolityId)
            {
                return new LandEngagementResult { Engaged = false, Reason = "friendly-unit" };
            }

            var rel = world.GetOrCreateRelation(attacker.PolityId, defender.PolityId);
            if (DiplomaticStateRules.HoldsFire(rel.State))
            {
                return new LandEngagementResult { Engaged = false, Reason = "roe-hold-fire" };
            }

            if (attacker.HealthBp <= 0 || defender.HealthBp <= 0)
            {
                return new LandEngagementResult { Engaged = false, Reason = "unit-destroyed" };
            }

            if (attacker.AmmoBp <= 0)
            {
                return new LandEngagementResult { Engaged = false, Reason = "out-of-ammo" };
            }

            GetBaseWeaponStats(attacker.Class, out int baseDmgBp, out int baseMoraleShockBp, out int ammoCostBp);

            int effectiveDmgBp = baseDmgBp;
            if (defender.Class == UnitClass.Armor)
            {
                effectiveDmgBp = (int)(((long)effectiveDmgBp * EvaluateArmorMultiplierBp(attacker.Class, defender.Class, hitZone)) / CivisConstants.BasisPointsMax);
            }
            else if (defender.Class == UnitClass.Infantry)
            {
                int coverBp = EvaluateUrbanCoverBp(defenderBuildingDensity, defenderInFort);
                effectiveDmgBp = (int)(((long)effectiveDmgBp * (CivisConstants.BasisPointsMax - coverBp)) / CivisConstants.BasisPointsMax);
            }

            if (effectiveDmgBp < 50)
            {
                effectiveDmgBp = 50;
            }

            attacker.AmmoBp = ContractMath.Clamp(attacker.AmmoBp - ammoCostBp, 0, CivisConstants.BasisPointsMax);
            defender.HealthBp = ContractMath.Clamp(defender.HealthBp - effectiveDmgBp, 0, CivisConstants.BasisPointsMax);
            defender.MoraleBp = ContractMath.Clamp(defender.MoraleBp - baseMoraleShockBp, 0, CivisConstants.BasisPointsMax);

            // Conserve active visual sub-entities proportionally across LOD
            if (defender.HealthBp == 0)
            {
                defender.ActiveSubEntities = 0;
            }
            else
            {
                int ceilSub = ((defender.SubEntityCount * defender.HealthBp) + CivisConstants.BasisPointsMax - 1) / CivisConstants.BasisPointsMax;
                defender.ActiveSubEntities = (byte)ContractMath.Clamp(ceilSub, 1, defender.SubEntityCount);
            }

            bool brokenToRtb = false;
            if (defender.HealthBp > 0 && defender.MoraleBp < CivisConstants.MoraleBreakThresholdBp)
            {
                defender.Order = UnitOrder.RTB;
                brokenToRtb = true;
            }

            bool counterBattery = attacker.Class == UnitClass.Artillery;
            if (counterBattery)
            {
                world.Events.Add("combat.counter_battery.signature.v1:" + attackerUnitId);
            }

            return new LandEngagementResult
            {
                Engaged = true,
                Reason = "ok",
                DamageDealtBp = effectiveDmgBp,
                MoraleShockBp = baseMoraleShockBp,
                DefenderBrokenToRtb = brokenToRtb,
                DefenderDestroyed = defender.HealthBp == 0,
                CounterBatteryTriggered = counterBattery
            };
        }

        /// <summary>
        /// Only Infantry executing CaptureSite can contest and flip an intact BaseSite.
        /// Undefeated, non-RTB defending Land units stationed at the site block capture.
        /// </summary>
        public static bool AdvanceSiteCapture(CivisWorldState world, uint unitId, uint siteId, int stepBp = 2500)
        {
            if (world == null || stepBp <= 0) return false;
            if (!world.Units.TryGetValue(unitId, out var unit) || !world.Sites.TryGetValue(siteId, out var site))
            {
                return false;
            }

            if (unit.Class != UnitClass.Infantry || unit.Order != UnitOrder.CaptureSite || unit.HealthBp <= 0)
            {
                return false;
            }

            if (unit.PolityId == site.OwnerPolityId)
            {
                return false;
            }

            var rel = world.GetOrCreateRelation(unit.PolityId, site.OwnerPolityId);
            if (DiplomaticStateRules.HoldsFire(rel.State))
            {
                return false;
            }

            // Defending healthy, non-RTB Land garrison units block capture until suppressed or broken
            foreach (var other in world.Units.Values)
            {
                if (other.PolityId == site.OwnerPolityId
                    && other.Domain == Domain.Land
                    && other.HomeSiteId == siteId
                    && other.HealthBp > 0
                    && other.Order != UnitOrder.RTB)
                {
                    return false;
                }
            }

            site.CapturingPolityId = unit.PolityId;
            site.CaptureProgressBp = ContractMath.Clamp(site.CaptureProgressBp - stepBp, -CivisConstants.BasisPointsMax, CivisConstants.BasisPointsMax);

            if (site.CaptureProgressBp <= -CivisConstants.BasisPointsMax)
            {
                if (world.Polities.TryGetValue(site.OwnerPolityId, out var oldOwner))
                {
                    oldOwner.OwnedTiles.Remove(site.Tile);
                }

                if (world.Polities.TryGetValue(unit.PolityId, out var newOwner))
                {
                    newOwner.OwnedTiles.Add(site.Tile);
                }

                site.OwnerPolityId = unit.PolityId;
                site.CaptureProgressBp = CivisConstants.BasisPointsMax;
                site.CapturingPolityId = uint.MaxValue;
                world.Events.Add("combat.site.captured.v1:" + siteId + ":by:" + unit.PolityId);
            }

            return true;
        }

        /// <summary>
        /// Zero-A* ray-fan direct-drive steering mirroring v1.5 GroundDirectDriveController.
        /// </summary>
        public static Vec3 ComputeDirectDriveStep(Vec3 pos, Vec3 dest, float stepMeters, Func<Vec3, bool> isBlocked)
        {
            if (stepMeters <= 0f) return pos;
            float dx = dest.X - pos.X;
            float dz = dest.Z - pos.Z;
            float dist = (float)Math.Sqrt((dx * dx) + (dz * dz));
            if (dist < 1e-4f)
            {
                return pos;
            }

            float actualStep = dist < stepMeters ? dist : stepMeters;
            float dirX = dx / dist;
            float dirZ = dz / dist;

            for (int i = 0; i < DetourDegrees.Length; i++)
            {
                float rad = DetourDegrees[i] * ((float)Math.PI / 180f);
                float cos = (float)Math.Cos(rad);
                float sin = (float)Math.Sin(rad);
                float rx = (dirX * cos) - (dirZ * sin);
                float rz = (dirX * sin) + (dirZ * cos);
                var cand = new Vec3(pos.X + (rx * actualStep), pos.Y, pos.Z + (rz * actualStep));
                if (isBlocked == null || !isBlocked(cand))
                {
                    return cand;
                }
            }

            return pos;
        }

        private static void GetBaseWeaponStats(UnitClass unitClass, out int damageBp, out int moraleShockBp, out int ammoCostBp)
        {
            switch (unitClass)
            {
                case UnitClass.Armor:
                    damageBp = 2600;
                    moraleShockBp = 2200;
                    ammoCostBp = 800;
                    break;
                case UnitClass.Artillery:
                    damageBp = 2400;
                    moraleShockBp = 3000;
                    ammoCostBp = 1000;
                    break;
                default:
                    damageBp = 1200;
                    moraleShockBp = 1000;
                    ammoCostBp = 500;
                    break;
            }
        }
    }
}
