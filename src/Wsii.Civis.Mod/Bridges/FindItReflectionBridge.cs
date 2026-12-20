using System;
using System.Collections.Generic;
using System.Reflection;

namespace Wsii.Civis.Mod.Bridges
{
    public sealed class PrefabCatalogEntry
    {
        public readonly string PrefabId;
        public readonly string DisplayName;
        public readonly string Category;

        public PrefabCatalogEntry(string prefabId, string displayName, string category)
        {
            PrefabId = prefabId;
            DisplayName = displayName;
            Category = category;
        }
    }

    /// <summary>
    /// Zero-hard-dependency reflection wrapper for Find It (TDW, PDX 77240).
    /// Degrades gracefully to the built-in CS2/Civis fallback catalog when Find It is absent (AC-19).
    /// </summary>
    public sealed class FindItReflectionBridge
    {
        private static readonly PrefabCatalogEntry[] FallbackCatalog =
        {
            new PrefabCatalogEntry("cs2:CityHall01", "Lord / City Main HQ", "MainHQ"),
            new PrefabCatalogEntry("cs2:IndustrialManufacturing01", "Auxiliary Manor / Outpost", "AuxBase"),
            new PrefabCatalogEntry("cs2:Harbor01", "Coastal Commercial Port", "Port"),
            new PrefabCatalogEntry("cs2:CargoHarbor01", "Military Naval Base", "NavalBase"),
            new PrefabCatalogEntry("cs2:Airport01", "Forward Airfield", "Airfield"),
            new PrefabCatalogEntry("cs2:IndustrialWarehouse01", "Logistics Supply Depot", "SupplyDepot"),
            new PrefabCatalogEntry("civis:FobCompound01", "Forward Operating Base (FOB)", "FOB"),
            new PrefabCatalogEntry("civis:FortBastion01", "Fortified Bastion / SAM Site", "Fort"),
            new PrefabCatalogEntry("civis:RaiderCamp01", "Raider Encampment", "RaiderCamp")
        };

        private MethodInfo _selectPrefabMethod;
        private MethodInfo _getSelectedPrefabsMethod;
        private bool _probed;

        public bool IsAvailable { get; private set; }
        public string LastSelectedPrefabId { get; private set; } = FallbackCatalog[0].PrefabId;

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
                    if (!asmName.StartsWith("FindIt", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    Type[] types = asm.GetTypes();
                    for (int t = 0; t < types.Length; t++)
                    {
                        MethodInfo select = types[t].GetMethod("SelectPrefab", BindingFlags.Public | BindingFlags.Static);
                        MethodInfo getSel = types[t].GetMethod("GetSelectedPrefabs", BindingFlags.Public | BindingFlags.Static);
                        if (select != null || getSel != null)
                        {
                            _selectPrefabMethod = select;
                            _getSelectedPrefabsMethod = getSel;
                            IsAvailable = true;
                            Mod.Log.Info("FindItReflectionBridge bound to " + types[t].FullName);
                            return;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Mod.Log.Warn("FindItReflectionBridge probe fallback: " + ex.Message);
            }

            IsAvailable = false;
        }

        public bool TryOpenPrefabPicker(string prefabIdOrFilter)
        {
            ProbeOnce();
            if (!IsAvailable || _selectPrefabMethod == null)
            {
                if (!string.IsNullOrEmpty(prefabIdOrFilter))
                {
                    LastSelectedPrefabId = prefabIdOrFilter;
                }

                return false;
            }

            try
            {
                ParameterInfo[] parms = _selectPrefabMethod.GetParameters();
                object[] args = parms.Length == 1
                    ? new object[] { prefabIdOrFilter ?? string.Empty }
                    : Array.Empty<object>();
                _selectPrefabMethod.Invoke(null, args);
                return true;
            }
            catch (Exception ex)
            {
                Mod.Log.Warn("FindItReflectionBridge picker fallback: " + ex.Message);
                return false;
            }
        }

        public IReadOnlyList<PrefabCatalogEntry> GetFallbackCatalog()
        {
            return FallbackCatalog;
        }
    }
}
