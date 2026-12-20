using System;
using System.Reflection;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Bridges
{
    /// <summary>
    /// Zero-hard-dependency reflection wrapper around WarSkylinesII.API.WarSkylinesExtensionApi
    /// (DefenseProfileApiVersion = 1). Enforces Civis DiplomaticState ROE and Airspace treaties
    /// when vendor WarSkylinesII.dll is loaded, and degrades cleanly without exceptions when absent (AC-19).
    /// </summary>
    public sealed class WsiiExtensionBridge
    {
        private bool _probed;

        public bool IsAvailable { get; private set; }
        public int DetectedApiVersion { get; private set; }

        public void ProbeOnce()
        {
            if (_probed)
            {
                return;
            }

            _probed = true;
            try
            {
                Assembly[] assemblies = AppDomain.CurrentDomain.GetAssemblies();
                for (int i = 0; i < assemblies.Length; i++)
                {
                    Assembly asm = assemblies[i];
                    string asmName = asm.GetName().Name ?? string.Empty;
                    if (!asmName.StartsWith("WarSkylinesII", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Type apiType = asm.GetType("WarSkylinesII.API.WarSkylinesExtensionApi", throwOnError: false);
                    if (apiType != null)
                    {
                        FieldInfo verField = apiType.GetField("DefenseProfileApiVersion", BindingFlags.Public | BindingFlags.Static);
                        if (verField != null && verField.GetValue(null) is int ver)
                        {
                            DetectedApiVersion = ver;
                        }
                        else
                        {
                            PropertyInfo verProp = apiType.GetProperty("DefenseProfileApiVersion", BindingFlags.Public | BindingFlags.Static);
                            if (verProp != null && verProp.GetValue(null) is int propVer)
                            {
                                DetectedApiVersion = propVer;
                            }
                        }

                        IsAvailable = true;
                        Mod.Log.Info("WsiiExtensionBridge bound apiVersion=" + DetectedApiVersion);
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Mod.Log.Warn("WsiiExtensionBridge probe fallback: " + ex.Message);
            }

            IsAvailable = false;
            DetectedApiVersion = 0;
        }

        public bool ShouldAllowWsiiEngagement(CivisWorldState world, uint defenderPolityId, uint targetPolityId)
        {
            if (world == null || defenderPolityId == targetPolityId)
            {
                return false;
            }

            var rel = world.GetOrCreateRelation(defenderPolityId, targetPolityId);
            if (DiplomaticStateRules.HoldsFire(rel.State))
            {
                return false;
            }

            return !AirCombatEngine.HasAirspaceAuthorization(world, targetPolityId, defenderPolityId);
        }
    }
}
