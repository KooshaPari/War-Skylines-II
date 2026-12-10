using System;
using System.Globalization;
using System.Reflection;
using Game;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Thin CS2 bridge for WBS 3.1. All tactical rules live in Wsii.Civis.Core; this class
    /// only samples CS2 terrain height to integer centimetres and runs the core tick from
    /// GameSimulation. If the terrain API is unavailable, the core uses its flat fallback.
    /// </summary>
    public sealed partial class CivisLandCombatSystem : GameSystemBase
    {
        private CivisSimulationSystem _sim;
        private ITerrainHeightField _terrain;

        protected override void OnCreate()
        {
            base.OnCreate();
            _sim = World.GetOrCreateSystemManaged<CivisSimulationSystem>();
            _terrain = new Cs2TerrainHeightBridge(World.GetOrCreateSystemManaged<TerrainSystem>());
            if (_sim.State.Combat == null)
            {
                _sim.State.AttachCombat(_terrain, new NoUrbanCoverSampler(),
                    new CivisStore(new CivisGoodsCatalog()));
            }
        }

        protected override void OnUpdate()
        {
            if (_sim == null || _sim.State == null || _sim.State.Combat == null)
            {
                return;
            }

            _sim.State.Combat.Tick(_sim.SimulationTicks);
        }

        /// <summary>
        /// Reflects the installed CS2 TerrainSystem height surface. No game type is referenced
        /// directly, so this adapter stays compilable across CS2 versions; failures fall back
        /// to the deterministic flat field in core.
        /// </summary>
        private sealed class Cs2TerrainHeightBridge : ITerrainHeightField
        {
            private readonly object _terrainSystem;
            private readonly MethodInfo _sample;

            public Cs2TerrainHeightBridge(object terrainSystem)
            {
                _terrainSystem = terrainSystem;
                _sample = FindSampleMethod(terrainSystem);
            }

            public long HeightCm(CombatPoint point)
            {
                if (_sample == null || _terrainSystem == null)
                {
                    return 0L;
                }

                try
                {
                    object result = _sample.Invoke(_terrainSystem, new object[] { XZ(point) });
                    float metres = Convert.ToSingle(result, CultureInfo.InvariantCulture);
                    if (float.IsNaN(metres) || float.IsInfinity(metres))
                    {
                        return 0L;
                    }

                    // One explicit float -> integer conversion at the Unity boundary only.
                    return (long)Math.Round(metres * 100.0, MidpointRounding.AwayFromZero);
                }
                catch (Exception)
                {
                    return 0L;
                }
            }

            private static object XZ(CombatPoint point)
            {
                // Game.XZ uses float2/float3; construct it reflectively to avoid compile refs.
                Type float2 = Type.GetType("Unity.Mathematics.float2, Unity.Mathematics");
                if (float2 == null)
                {
                    return null;
                }

                return Activator.CreateInstance(float2,
                    (float)point.XCm / 100f, (float)point.YCm / 100f);
            }

            private static MethodInfo FindSampleMethod(object terrainSystem)
            {
                if (terrainSystem == null)
                {
                    return null;
                }

                foreach (MethodInfo m in terrainSystem.GetType().GetMethods(
                    BindingFlags.Public | BindingFlags.Instance))
                {
                    ParameterInfo[] p = m.GetParameters();
                    if (p.Length == 1 && p[0].ParameterType.Name.StartsWith("float", StringComparison.Ordinal)
                        && (m.Name.IndexOf("Height", StringComparison.OrdinalIgnoreCase) >= 0
                            || m.Name.IndexOf("Surface", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return m;
                    }
                }

                return null;
            }
        }
    }
}
