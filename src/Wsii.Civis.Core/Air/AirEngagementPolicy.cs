using System;

namespace Wsii.Civis.Core.Air
{
    /// <summary>
    /// WBS 3.3 policy gate shared by every track/shot decision: built-in FOB SAMs and the
    /// vendor WarSkylinesExtensionApi IADS wrapper both call Decide(). Neutral/cooperative,
    /// allied, airspace-treaty and raider-of-neither parties are tracked only. Hostile
    /// belligerents and raiders are engaged. This wraps existing CivisWorldState relations
    /// and TreatyRecord.AirspaceAccess rather than inventing a second diplomacy store.
    /// </summary>
    public static class AirEngagementPolicy
    {
        public static AirRoeAction Decide(CivisWorldState world, uint defenderPolityId,
            uint trackedPolityId, long tick)
        {
            if (world == null)
            {
                throw new ArgumentNullException(nameof(world));
            }

            if (defenderPolityId == trackedPolityId)
            {
                return AirRoeAction.Track;
            }

            if (!world.Polities.TryGetValue(defenderPolityId, out var defender))
            {
                return AirRoeAction.Track;
            }

            bool trackedIsRaider = world.Polities.TryGetValue(trackedPolityId, out var tracked)
                && tracked.Type == PolityType.Raider;
            bool defenderIsRaider = defender.Type == PolityType.Raider;
            if (trackedIsRaider || defenderIsRaider)
            {
                return trackedIsRaider && defenderIsRaider
                    ? AirRoeAction.Track
                    : AirRoeAction.Engage;
            }

            if (!world.Relations.TryGetValue(new PolityPair(defenderPolityId, trackedPolityId),
                out var relation))
            {
                // Neutral-by-default: no friction, no fire.
                return AirRoeAction.Track;
            }

            if (relation.State == DiplomaticState.ActiveConflict
                || relation.State == DiplomaticState.Escalating)
            {
                return AirRoeAction.Engage;
            }

            if (HasAirspaceAccess(relation, tick))
            {
                return AirRoeAction.Track;
            }

            if (DiplomaticStateRules.HoldsFire(relation.State))
            {
                return AirRoeAction.Track;
            }

            // Sanctioned/ColdWar aircraft without an Airspace treaty get a warn + hold fire.
            return AirRoeAction.Warn;
        }

        public static bool HasAirspaceAccess(DiplomaticRelationState relation, long tick)
        {
            if (relation == null)
            {
                return false;
            }

            if (relation.State == DiplomaticState.Alliance)
            {
                return true;
            }

            foreach (TreatyRecord treaty in relation.Treaties)
            {
                if (treaty.Status != TreatyStatus.Active)
                {
                    continue;
                }
                if (treaty.ExpirationTick >= 0L && tick > treaty.ExpirationTick)
                {
                    continue;
                }
                if (treaty.AirspaceAccess)
                {
                    return true;
                }
            }

            return false;
        }

        public static bool MayEngage(AirRoeAction action)
        {
            return action == AirRoeAction.Engage;
        }

        public static bool ShouldWarn(AirRoeAction action)
        {
            return action == AirRoeAction.Warn || action == AirRoeAction.Engage;
        }

        /// <summary>
        /// Deterministic countermeasure roll: no System.Random, no float. The chance is
        /// reduced by repeated deployments and increased for SEAD/Strike aircraft flaring
        /// a SAM shot. Returns true when the incoming seeker misses.
        /// </summary>
        public static bool CountermeasureSucceeds(UnitClass aircraftClass, long tick,
            int previousDeployments)
        {
            int chanceBp = AirConstants.CountermeasureChanceBp;
            if (aircraftClass == UnitClass.SEAD || aircraftClass == UnitClass.Bomber)
            {
                chanceBp += 1500;
            }
            chanceBp -= previousDeployments * 800;
            if (chanceBp < 0)
            {
                chanceBp = 0;
            }

            unchecked
            {
                uint hash = (uint)tick * 2654435761u
                    ^ (uint)aircraftClass * 2246822519u
                    ^ (uint)previousDeployments * 3266489917u;
                hash ^= hash >> 16;
                return (int)(hash % 10000u) < chanceBp;
            }
        }
    }
}
