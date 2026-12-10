using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core.Air
{
    /// <summary>
    /// Thin wrapper around the vendor WarSkylinesExtensionApi v1 registration surface. The
    /// core never references WarSkylinesII.dll: the Mod host supplies an adapter implementing
    /// IAirDefenseRegistrationSink, and every engagement is filtered through AirEngagementPolicy.
    /// </summary>
    public sealed class AirDefenseApiWrapper
    {
        private readonly List<IAirDefenseRegistrationSink> _sinks =
            new List<IAirDefenseRegistrationSink>();

        public int RegisteredThreats { get; private set; }
        public int RegisteredWeapons { get; private set; }
        public int RegisteredDefenses { get; private set; }
        public int RegisteredPackages { get; private set; }

        public void AddSink(IAirDefenseRegistrationSink sink)
        {
            if (sink != null && !_sinks.Contains(sink))
            {
                _sinks.Add(sink);
            }
        }

        public AirRoeAction CheckEngagement(CivisWorldState world, uint defenderPolityId,
            uint trackedPolityId, long tick)
        {
            return AirEngagementPolicy.Decide(world, defenderPolityId, trackedPolityId, tick);
        }

        public void RegisterSortie(uint unitId, uint polityId)
        {
            foreach (var sink in _sinks)
            {
                sink.RegisterThreat("civis.air.unit." + unitId, polityId);
            }
            RegisteredThreats++;
        }

        public void RegisterMunitions(uint polityId)
        {
            foreach (var sink in _sinks)
            {
                sink.RegisterWeapon("civis.air.air_munitions.v1", polityId);
                sink.RegisterAttackPackage("civis.air.sortie.v1", polityId);
            }
            RegisteredWeapons++;
            RegisteredPackages++;
        }

        public void RegisterSam(uint siteId, uint polityId)
        {
            foreach (var sink in _sinks)
            {
                sink.RegisterDefense("civis.air.sam_battery.v1", siteId, polityId);
            }
            RegisteredDefenses++;
        }
    }
}
