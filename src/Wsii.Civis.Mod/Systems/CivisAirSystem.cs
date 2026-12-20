using System;
using System.Collections.Concurrent;
using System.Reflection;
using Game;
using Wsii.Civis.Core;
using Wsii.Civis.Core.Air;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Thin CS2 bridge for WBS 3.3. All air rules live in Wsii.Civis.Core.Air; this system
    /// runs the deterministic core tick from GameSimulation and drains queued air commands.
    /// The vendor WarSkylinesExtensionApi is optional: when present, registration calls are
    /// reflected through an adapter; ROE remains exclusively in AirEngagementPolicy.
    /// </summary>
    public sealed partial class CivisAirSystem : GameSystemBase
    {
        private readonly ConcurrentQueue<AirCommand> _pending = new ConcurrentQueue<AirCommand>();
        private CivisSimulationSystem _sim;
        private AirCombatSystem _air;

        protected override void OnCreate()
        {
            base.OnCreate();
            _sim = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
            _air = _sim.State.AttachAir();
            _air.RegisterVendorApi(new VendorApiAdapter());
            Mod.Log.Info("CivisAirSystem created");
        }

        public void Enqueue(AirCommand command)
        {
            if (command != null)
            {
                _pending.Enqueue(command);
            }
        }

        protected override void OnUpdate()
        {
            if (_sim == null || _air == null)
            {
                return;
            }
            if (_air.Airfields.Count == 0)
            {
                foreach (var site in _sim.State.Sites.Values)
                {
                    if (site.Type == SiteType.Airfield)
                    {
                        _air.AddAirfield(site.SiteId);
                    }
                    else if (site.Type == SiteType.FOB)
                    {
                        _air.AddSamBattery(9000u + site.SiteId, site.SiteId);
                    }
                }
            }

            var commands = new System.Collections.Generic.List<AirCommand>();
            while (_pending.TryDequeue(out var cmd))
            {
                commands.Add(cmd);
            }

            try
            {
                _air.Tick(_sim.SimulationTicks, commands);
            }
            catch (Exception ex)
            {
                Mod.Log.Error(ex, "Civis air tick rejected command");
            }
        }

        /// <summary>
        /// Reflection-only adapter for installed WarSkylinesII.dll. No compile-time reference
        /// to the vendor assembly; missing API is a no-op with the clean-room core still live.
        /// </summary>
        private sealed class VendorApiAdapter : IAirDefenseRegistrationSink
        {
            private readonly object _api = ResolveApi();

            private static object ResolveApi()
            {
                try
                {
                    Type type = Type.GetType(
                        "WarSkylinesII.API.WarSkylinesExtensionApi, WarSkylinesII", false);
                    if (type == null)
                    {
                        return null;
                    }
                    PropertyInfo instance = type.GetProperty("Instance",
                        BindingFlags.Public | BindingFlags.Static);
                    return instance != null ? instance.GetValue(null) : Activator.CreateInstance(type);
                }
                catch (Exception)
                {
                    return null;
                }
            }

            private void Call(string name, params object[] args)
            {
                if (_api == null)
                {
                    return;
                }
                try
                {
                    MethodInfo method = _api.GetType().GetMethod(name,
                        BindingFlags.Public | BindingFlags.Instance);
                    if (method != null)
                    {
                        method.Invoke(_api, args);
                    }
                }
                catch (Exception ex)
                {
                    Mod.Log.Info("WSII extension call " + name + " unavailable: " + ex.Message);
                }
            }

            public void RegisterThreat(string threatId, uint ownerPolityId)
            {
                Call("RegisterThreat", threatId, ownerPolityId);
            }

            public void RegisterWeapon(string weaponId, uint ownerPolityId)
            {
                Call("RegisterWeapon", weaponId, ownerPolityId);
            }

            public void RegisterDefense(string defenseId, uint siteId, uint ownerPolityId)
            {
                Call("RegisterDefense", defenseId, siteId, ownerPolityId);
            }

            public void RegisterAttackPackage(string packageId, uint ownerPolityId)
            {
                Call("RegisterAttackPackage", packageId, ownerPolityId);
            }
        }
    }
}
