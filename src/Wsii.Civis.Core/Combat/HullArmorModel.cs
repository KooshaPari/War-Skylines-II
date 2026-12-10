using System;

namespace Wsii.Civis.Core
{
    public enum ArmorDamageKind : byte
    {
        KE = 0,
        CE = 1,
        HE = 2
    }

    /// <summary>Clean-room 13-zone RHA/ERA hull layout (WBS 3.1 / 04_COMBINED_ARMS_ECS.md).</summary>
    public enum ArmorZone : byte
    {
        TurretFront = 0,
        TurretLeft = 1,
        TurretRight = 2,
        TurretRear = 3,
        TurretTop = 4,
        Mantlet = 5,
        HullFront = 6,
        HullLeft = 7,
        HullRight = 8,
        HullRear = 9,
        HullTop = 10,
        HullBottom = 11,
        EngineDeck = 12
    }

    [Flags]
    public enum ArmorComponentKill : byte
    {
        None = 0,
        Mobility = 1 << 0,
        FireControl = 1 << 1,
        AmmoCookOff = 1 << 2
    }

    /// <summary>One hull zone's RHA thickness, explosive reactive tiles and remaining integrity.</summary>
    public struct ArmorZoneState
    {
        public int RhaMm;
        public int EraPanels;
        public int EraKeMm;
        public int EraCeMm;
        public int IntegrityBp;

        public int EffectiveArmorMm(ArmorDamageKind kind)
        {
            if (EraPanels <= 0)
            {
                return RhaMm;
            }

            int era = kind == ArmorDamageKind.CE ? EraCeMm : EraKeMm;
            return checked(RhaMm + era);
        }
    }

    /// <summary>One incoming hit. Penetration is millimetres; damage is basis points.</summary>
    public readonly struct ArmorShot
    {
        public readonly ArmorDamageKind Kind;
        public readonly ArmorZone Zone;
        public readonly int PenetrationMm;
        public readonly int DamageBp;

        public ArmorShot(ArmorDamageKind kind, ArmorZone zone, int penetrationMm, int damageBp)
        {
            Kind = kind;
            Zone = zone;
            PenetrationMm = Math.Max(0, penetrationMm);
            DamageBp = ContractMath.Clamp(damageBp, 0, CivisConstants.BasisPointsMax);
        }
    }

    public readonly struct ArmorHitResult
    {
        public readonly ArmorZone Zone;
        public readonly bool Penetrated;
        public readonly int DamageDealtBp;
        public readonly bool EraConsumed;
        public readonly ArmorComponentKill ComponentKill;

        public ArmorHitResult(ArmorZone zone, bool penetrated, int damageDealtBp,
            bool eraConsumed, ArmorComponentKill componentKill)
        {
            Zone = zone;
            Penetrated = penetrated;
            DamageDealtBp = damageDealtBp;
            EraConsumed = eraConsumed;
            ComponentKill = componentKill;
        }
    }

    /// <summary>
    /// Integer-only 13-zone hull. Hits consume one ERA tile per KE/CE impact, compare
    /// penetration against the resulting RHA+ERA stack, and summarise mobility/fire/ammo
    /// component kills into the standard 0..10000 HealthBp used by HUD, diplomacy and saves.
    /// </summary>
    public struct HullArmorState
    {
        public ArmorZoneState[] Zones;
        public ArmorComponentKill ComponentKills;

        public static HullArmorState CreateStandard(int rhaMm, int eraPanels, int eraKeMm, int eraCeMm)
        {
            if (rhaMm < 0 || eraPanels < 0 || eraKeMm < 0 || eraCeMm < 0)
            {
                throw new ArgumentException("Armor inputs must be non-negative.");
            }

            var hull = new HullArmorState
            {
                Zones = new ArmorZoneState[CombatConstants.ZoneCount],
                ComponentKills = ArmorComponentKill.None
            };
            for (int i = 0; i < hull.Zones.Length; i++)
            {
                var zone = (ArmorZone)i;
                int multiplier = ZoneMultiplierMilli(zone);
                hull.Zones[i] = new ArmorZoneState
                {
                    RhaMm = (int)CombatMath.MulDiv(rhaMm, multiplier, 1000L),
                    EraPanels = zone == ArmorZone.HullBottom ? 0 : eraPanels,
                    EraKeMm = eraKeMm,
                    EraCeMm = eraCeMm,
                    IntegrityBp = CivisConstants.BasisPointsMax
                };
            }

            return hull;
        }

        private static int ZoneMultiplierMilli(ArmorZone zone)
        {
            switch (zone)
            {
                case ArmorZone.TurretFront: return 1100;
                case ArmorZone.Mantlet: return 1200;
                case ArmorZone.HullFront: return 1000;
                case ArmorZone.HullLeft:
                case ArmorZone.HullRight: return 700;
                case ArmorZone.TurretLeft:
                case ArmorZone.TurretRight: return 600;
                case ArmorZone.TurretRear:
                case ArmorZone.HullRear: return 500;
                case ArmorZone.EngineDeck:
                case ArmorZone.HullTop:
                case ArmorZone.TurretTop: return 300;
                case ArmorZone.HullBottom: return 200;
                default: return 1000;
            }
        }

        public bool IsInitialized
        {
            get { return Zones != null && Zones.Length == CombatConstants.ZoneCount; }
        }

        public int HealthBp
        {
            get
            {
                if (!IsInitialized)
                {
                    return CivisConstants.BasisPointsMax;
                }

                long sum = 0L;
                for (int i = 0; i < Zones.Length; i++)
                {
                    sum += ContractMath.Clamp(Zones[i].IntegrityBp, 0, CivisConstants.BasisPointsMax);
                }

                return (int)(sum / CombatConstants.ZoneCount);
            }
        }

        /// <summary>
        /// Maps a clockwise attack bearing (24-step index) relative to target facing into
        /// one of the 13 physical zones. Top/bottom are only reachable via explicit shots.
        /// </summary>
        public static ArmorZone ZoneFromBearing(int relativeIndex)
        {
            int i = CombatDirections.Normalize(relativeIndex);
            if (i <= 1 || i >= 23) return ArmorZone.HullFront;
            if (i <= 9) return ArmorZone.HullLeft;
            if (i <= 14) return ArmorZone.HullRear;
            return ArmorZone.HullRight;
        }

        public static int BearingIndex(CombatPoint attacker, CombatPoint target)
        {
            long dx = attacker.XCm - target.XCm;
            long dy = attacker.YCm - target.YCm;
            int best = 0;
            long bestDot = long.MinValue;
            for (int i = 0; i < CombatDirections.Count; i++)
            {
                long dot = checked(dx * CombatDirections.XScaled(i) + dy * CombatDirections.YScaled(i));
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = i;
                }
            }

            return best;
        }

        public ArmorHitResult ApplyShot(ArmorShot shot)
        {
            if (!IsInitialized)
            {
                throw new InvalidOperationException("HullArmorState is not initialized.");
            }

            int index = (int)shot.Zone;
            ArmorZoneState zone = Zones[index];
            int effective = zone.EffectiveArmorMm(shot.Kind);
            bool eraConsumed = false;

            if (zone.EraPanels > 0 && shot.Kind != ArmorDamageKind.HE)
            {
                zone.EraPanels--;
                eraConsumed = true;
                effective = zone.EffectiveArmorMm(shot.Kind);
            }

            bool penetrated = effective <= 0 || shot.PenetrationMm >= effective;
            int damage = 0;
            if (penetrated)
            {
                damage = shot.DamageBp;
            }
            else if (shot.Kind != ArmorDamageKind.HE && shot.PenetrationMm >= effective / 2)
            {
                // Spall from a near-penetration is one third of the nominal hit, floored once.
                damage = shot.DamageBp / 3;
            }
            else if (shot.Kind == ArmorDamageKind.HE)
            {
                damage = shot.DamageBp / 5;
            }

            zone.IntegrityBp = ContractMath.Clamp(zone.IntegrityBp - damage, 0, CivisConstants.BasisPointsMax);
            Zones[index] = zone;

            ArmorComponentKill kill = ArmorComponentKill.None;
            if (penetrated && zone.IntegrityBp <= 0)
            {
                switch (shot.Zone)
                {
                    case ArmorZone.EngineDeck:
                    case ArmorZone.HullFront:
                        kill |= ArmorComponentKill.Mobility;
                        break;
                    case ArmorZone.TurretFront:
                    case ArmorZone.Mantlet:
                        kill |= ArmorComponentKill.FireControl;
                        break;
                    case ArmorZone.HullLeft:
                    case ArmorZone.HullRight:
                        kill |= ArmorComponentKill.AmmoCookOff;
                        break;
                    default:
                        break;
                }
            }

            if (kill == ArmorComponentKill.AmmoCookOff)
            {
                zone = Zones[index];
                zone.IntegrityBp = ContractMath.Clamp(zone.IntegrityBp - 500, 0, CivisConstants.BasisPointsMax);
                Zones[index] = zone;
            }

            ComponentKills |= kill;
            return new ArmorHitResult(shot.Zone, penetrated, damage, eraConsumed, kill);
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteByte("version", 1);
            block.WriteInt32("components", (int)ComponentKills);
            for (int i = 0; i < CombatConstants.ZoneCount; i++)
            {
                ArmorZoneState z = IsInitialized ? Zones[i] : default;
                block.WriteInt32("z" + i + "_rha", z.RhaMm);
                block.WriteInt32("z" + i + "_era", z.EraPanels);
                block.WriteInt32("z" + i + "_erake", z.EraKeMm);
                block.WriteInt32("z" + i + "_erace", z.EraCeMm);
                block.WriteInt32("z" + i + "_hp", z.IntegrityBp);
            }
        }

        public static HullArmorState LoadFrom(KeyedBlockReader block)
        {
            var hull = new HullArmorState
            {
                Zones = new ArmorZoneState[CombatConstants.ZoneCount],
                ComponentKills = (ArmorComponentKill)block.GetInt32("components", 0)
            };
            for (int i = 0; i < CombatConstants.ZoneCount; i++)
            {
                hull.Zones[i] = new ArmorZoneState
                {
                    RhaMm = block.GetInt32("z" + i + "_rha"),
                    EraPanels = block.GetInt32("z" + i + "_era"),
                    EraKeMm = block.GetInt32("z" + i + "_erake"),
                    EraCeMm = block.GetInt32("z" + i + "_erace"),
                    IntegrityBp = block.GetInt32("z" + i + "_hp", CivisConstants.BasisPointsMax)
                };
            }

            return hull;
        }
    }
}
