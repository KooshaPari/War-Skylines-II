using System;
using System.Globalization;
using System.Reflection;
using Game;
using Game.Simulation;
using Wsii.Civis.Core;

namespace Wsii.Civis.Mod.Systems
{
    /// <summary>
    /// Thin CS2 bridge for WBS 3.1. All tactical rules live in Wsii.Civis.Core; this class
    /// only samples CS2 terrain height to integer centimetres and runs the core tick from
    /// GameSimulation. If the terrain API is unavailable, the core uses its flat fallback.
    /// It also advances standing Land units (RTB movement and rearm at HomeSite) folded in
    /// from the main slice line, using the canonical core types.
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
            if (_sim == null || _sim.State == null)
            {
                return;
            }

            CivisWorldState world = _sim.State;
            if (world.Combat != null)
            {
                world.Combat.Tick(_sim.SimulationTicks);
            }

            // Folded in from main slice-3: advance standing Land units toward HomeSite on RTB
            // and rearm there using canonical WorldPosition/TileCoord state.
            foreach (var unit in world.Units.Values)
            {
                if (unit.Domain != Domain.Land || unit.HealthBp <= 0)
                {
                    continue;
                }

                if (unit.Order == UnitOrder.RTB && world.Sites.TryGetValue(unit.HomeSiteId, out var home))
                {
                    // Canonical integer steering: Vec3 -> CombatPoint(cm) -> AdvanceTowards -> Vec3.
                    var from = new CombatPoint(
                        (long)Math.Round(unit.WorldPosition.X * 100.0, MidpointRounding.AwayFromZero),
                        (long)Math.Round(unit.WorldPosition.Z * 100.0, MidpointRounding.AwayFromZero));
                    var target = new CombatPoint(
                        (long)Math.Round(home.WorldPosition.X * 100.0, MidpointRounding.AwayFromZero),
                        (long)Math.Round(home.WorldPosition.Z * 100.0, MidpointRounding.AwayFromZero));
                    var next = CombatMath.AdvanceTowards(from, target, maxStepCm: 2500L);
                    unit.WorldPosition = new Vec3(next.XCm / 100f, unit.WorldPosition.Y, next.YCm / 100f);

                    long dx = next.XCm - target.XCm;
                    long dz = next.YCm - target.YCm;
                    if ((dx * dx) + (dz * dz) <= 90000L * 9L)
                    {
                        unit.MoraleBp = ContractMath.Clamp(unit.MoraleBp + 500, 0, CivisConstants.BasisPointsMax);
                        unit.AmmoBp = CivisConstants.BasisPointsMax;
                        if (unit.MoraleBp >= 8000)
                        {
                            unit.Order = UnitOrder.Hold;
                        }
                    }
                }
            }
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
