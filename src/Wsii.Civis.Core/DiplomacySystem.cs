using System;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Four-axis cultural seed (N2_CULTURE_DIPLOMACY_SPEC). Every axis is an integer in [0, 1000].
    /// Axes are derived deterministically from the four 8-bit lanes of a uint CultureSeed, so no
    /// floating point, hash ordering, or platform-dependent behaviour enters diplomacy.
    /// </summary>
    public readonly struct CultureProfile : IEquatable<CultureProfile>
    {
        public readonly int Egalitarian;
        public readonly int Traditional;
        public readonly int Militant;
        public readonly int Nature;

        public CultureProfile(int egalitarian, int traditional, int militant, int nature)
        {
            Egalitarian = ContractMath.Clamp(egalitarian, 0, CivisConstants.MilliMax);
            Traditional = ContractMath.Clamp(traditional, 0, CivisConstants.MilliMax);
            Militant = ContractMath.Clamp(militant, 0, CivisConstants.MilliMax);
            Nature = ContractMath.Clamp(nature, 0, CivisConstants.MilliMax);
        }

        public static CultureProfile FromSeed(uint seed)
        {
            return new CultureProfile(
                ByteToMilli((byte)(seed & 0xFF)),
                ByteToMilli((byte)((seed >> 8) & 0xFF)),
                ByteToMilli((byte)((seed >> 16) & 0xFF)),
                ByteToMilli((byte)((seed >> 24) & 0xFF)));
        }

        private static int ByteToMilli(byte value)
        {
            return value * CivisConstants.MilliMax / 255;
        }

        /// <summary>Integer RMS delta in [0, 1000]; no floating point is used.</summary>
        public int DistanceMilliTo(CultureProfile other)
        {
            long d0 = Egalitarian - (long)other.Egalitarian;
            long d1 = Traditional - (long)other.Traditional;
            long d2 = Militant - (long)other.Militant;
            long d3 = Nature - (long)other.Nature;
            long sumSquares = d0 * d0 + d1 * d1 + d2 * d2 + d3 * d3;
            return ContractMath.Clamp((int)IntegerSqrt(sumSquares / 4L), 0, CivisConstants.MilliMax);
        }

        public bool Equals(CultureProfile other)
        {
            return Egalitarian == other.Egalitarian
                && Traditional == other.Traditional
                && Militant == other.Militant
                && Nature == other.Nature;
        }

        public override bool Equals(object obj)
        {
            return obj is CultureProfile other && Equals(other);
        }

        public override int GetHashCode()
        {
            unchecked
            {
                int hash = Egalitarian;
                hash = (hash * 397) ^ Traditional;
                hash = (hash * 397) ^ Militant;
                hash = (hash * 397) ^ Nature;
                return hash;
            }
        }

        /// <summary>Exact integer square root (floor) via binary search; deterministic on all hosts.</summary>
        public static long IntegerSqrt(long value)
        {
            if (value <= 0)
            {
                return 0;
            }

            long lo = 1;
            long hi = Math.Min(value, 3037000499L);
            long answer = 0;
            while (lo <= hi)
            {
                long mid = lo + ((hi - lo) / 2L);
                if (mid <= value / mid)
                {
                    answer = mid;
                    lo = mid + 1L;
                }
                else
                {
                    hi = mid - 1L;
                }
            }

            return answer;
        }
    }

    /// <summary>
    /// Legal-transition guard for the existing 8-state DiplomaticState enum (CIV-0105).
    /// This reuses Primitives.DiplomaticState rather than introducing a second FSM.
    /// </summary>
    public static class DiplomacyFsm
    {
        public static bool IsValidState(DiplomaticState state)
        {
            return (byte)state <= (byte)DiplomaticState.Alliance;
        }

        public static bool CanTransition(DiplomaticState from, DiplomaticState to)
        {
            if (!IsValidState(from) || !IsValidState(to))
            {
                return false;
            }

            if (from == to)
            {
                return true;
            }

            // War declaration is always admissible, then de-escalation is the only exit.
            if (to == DiplomaticState.ActiveConflict)
            {
                return true;
            }

            switch (from)
            {
                case DiplomaticState.Cooperative:
                    return to == DiplomaticState.Strained
                        || to == DiplomaticState.Sanctioned
                        || to == DiplomaticState.Alliance;
                case DiplomaticState.Strained:
                    return to == DiplomaticState.Cooperative
                        || to == DiplomaticState.Sanctioned
                        || to == DiplomaticState.Alliance;
                case DiplomaticState.Sanctioned:
                    return to == DiplomaticState.Strained
                        || to == DiplomaticState.Escalating
                        || to == DiplomaticState.ColdWar;
                case DiplomaticState.Escalating:
                    return to == DiplomaticState.Sanctioned
                        || to == DiplomaticState.Deescalating;
                case DiplomaticState.ActiveConflict:
                    return to == DiplomaticState.Deescalating
                        || to == DiplomaticState.ColdWar;
                case DiplomaticState.Deescalating:
                    return to == DiplomaticState.Cooperative
                        || to == DiplomaticState.ColdWar
                        || to == DiplomaticState.Escalating;
                case DiplomaticState.ColdWar:
                    return to == DiplomaticState.Sanctioned
                        || to == DiplomaticState.Deescalating
                        || to == DiplomaticState.Cooperative;
                case DiplomaticState.Alliance:
                    return to == DiplomaticState.Cooperative
                        || to == DiplomaticState.Strained;
                default:
                    return false;
            }
        }

        public static DiplomaticState DeclareWar(DiplomaticState from)
        {
            return CanTransition(from, DiplomaticState.ActiveConflict)
                ? DiplomaticState.ActiveConflict
                : from;
        }

        public static DiplomaticState ForcePeace(DiplomaticState from)
        {
            // ActiveConflict -> Deescalating -> Cooperative: both legal steps, no leftover state.
            if (from == DiplomaticState.ActiveConflict)
            {
                return DiplomaticState.Cooperative;
            }

            return CanTransition(from, DiplomaticState.Cooperative)
                ? DiplomaticState.Cooperative
                : from;
        }

        /// <summary>
        /// Emergent cadence transition. No scripted timers: tension, standing, and the cultural
        /// peace-threshold bias are the only inputs.
        /// </summary>
        public static DiplomaticState NextOnCadence(
            DiplomaticState current,
            int tensionMilli,
            int standing,
            int peaceThresholdBiasBp,
            bool bindingTreatyActive)
        {
            int escalationThreshold = ContractMath.Clamp(
                CivisConstants.EscalationTensionBaseMilli - (peaceThresholdBiasBp / 6),
                CivisConstants.EscalationTensionFloorMilli,
                CivisConstants.EscalationTensionBaseMilli);

            DiplomaticState target;
            if (current == DiplomaticState.ActiveConflict)
            {
                if (bindingTreatyActive && standing >= 200 && tensionMilli < 400)
                {
                    target = DiplomaticState.Deescalating;
                }
                else
                {
                    target = current;
                }
            }
            else if (current == DiplomaticState.Deescalating)
            {
                target = tensionMilli < 200 && standing >= 100
                    ? DiplomaticState.Cooperative
                    : tensionMilli >= escalationThreshold
                        ? DiplomaticState.Escalating
                        : current;
            }
            else if (current == DiplomaticState.Alliance)
            {
                target = bindingTreatyActive ? current : DiplomaticState.Cooperative;
            }
            else if (tensionMilli >= escalationThreshold)
            {
                target = DiplomaticState.Escalating;
            }
            else if (tensionMilli >= CivisConstants.SanctionTensionMilli)
            {
                target = DiplomaticState.Sanctioned;
            }
            else if (tensionMilli >= CivisConstants.StrainedTensionMilli)
            {
                target = DiplomaticState.Strained;
            }
            else if (current != DiplomaticState.Cooperative && standing >= 100)
            {
                target = DiplomaticState.Cooperative;
            }
            else
            {
                target = current;
            }

            return CanTransition(current, target) ? target : current;
        }
    }

    /// <summary>Observable on-map signals collected for one pair during a diplomacy cadence.</summary>
    public struct BorderFrictionSignals
    {
        public int AdjacentBorderEdges;
        public int MilitaryUnitsNearBorder;
        public int FortsNearBorder;
    }

    /// <summary>
    /// The four observable, integer-only signals from 03_DIPLOMACY_AND_WORLDBOX.md section 1.
    /// All helpers are pure so the cadence is deterministic and trivially unit-testable.
    /// </summary>
    public static class DiplomacySignals
    {
        public static int BorderFrictionTensionDelta(BorderFrictionSignals s, bool openBorders)
        {
            long raw = (long)Math.Max(0, s.AdjacentBorderEdges) * CivisConstants.TensionPerBorderEdgeMilli
                + (long)Math.Max(0, s.MilitaryUnitsNearBorder) * CivisConstants.TensionPerUnitNearBorderMilli
                + (long)Math.Max(0, s.FortsNearBorder) * CivisConstants.TensionPerFortNearBorderMilli;
            if (openBorders)
            {
                raw -= CivisConstants.OpenBordersTensionReliefMilli;
            }

            return (int)ContractMath.Clamp(raw, 0L, CivisConstants.MaxTensionDeltaPerCadenceMilli);
        }

        public static int TradeStandingBonus(long deliveredVolumeMinor)
        {
            if (deliveredVolumeMinor <= 0)
            {
                return 0;
            }

            long bonus = deliveredVolumeMinor / CivisConstants.TradeVolumeMinorPerStandingPoint;
            return (int)ContractMath.Clamp(bonus, 0L, CivisConstants.MaxTradeStandingBonus);
        }

        public static int SharedEnemyStandingBonus(int sharedEnemies)
        {
            return ContractMath.Clamp(
                Math.Max(0, sharedEnemies) * CivisConstants.StandingPerSharedEnemy,
                0,
                CivisConstants.MaxSharedEnemyStandingBonus);
        }

        /// <summary>Cultural distance produces a peace-threshold bias in [0, 3000] bp.</summary>
        public static int PeaceThresholdBiasBp(int cultureDistanceMilli)
        {
            return ContractMath.Clamp(
                CivisConstants.MaxPeaceThresholdBiasBp - (3 * ContractMath.Clamp(cultureDistanceMilli, 0, CivisConstants.MilliMax)),
                0,
                CivisConstants.MaxPeaceThresholdBiasBp);
        }

        public static int CulturalTrustStandingBonus(int peaceThresholdBiasBp)
        {
            return ContractMath.Clamp(peaceThresholdBiasBp / 30, 0, 100);
        }
    }

    /// <summary>Diagnostic record of one deterministic cadence step (safe to log or persist).</summary>
    public readonly struct DiplomacyCadenceResult
    {
        public readonly int PairsUpdated;
        public readonly int PairsLocked;
        public readonly int StateTransitions;

        public DiplomacyCadenceResult(int pairsUpdated, int pairsLocked, int stateTransitions)
        {
            PairsUpdated = pairsUpdated;
            PairsLocked = pairsLocked;
            StateTransitions = stateTransitions;
        }
    }
}
