using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    public readonly struct SliceWaterCell
    {
        public readonly int X;
        public readonly int Y;
        public readonly float DepthMeters;
        public readonly float SlopeDegrees;
        public readonly bool IsBeachhead;

        public SliceWaterCell(int x, int y, float depthMeters, float slopeDegrees, bool isBeachhead)
        {
            X = x;
            Y = y;
            DepthMeters = depthMeters;
            SlopeDegrees = slopeDegrees;
            IsBeachhead = isBeachhead;
        }
    }

    /// <summary>
    /// Draft-enforcing coastal & deep-water navigation grid derived from CS2 WaterSystem.
    /// </summary>
    public sealed class SliceWaterNavGrid
    {
        private readonly Dictionary<TileCoord, SliceWaterCell> _cells = new Dictionary<TileCoord, SliceWaterCell>();

        public int GridDimension { get; }

        public SliceWaterNavGrid(int gridDimension = 23)
        {
            if (gridDimension <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(gridDimension));
            }

            GridDimension = gridDimension;
        }

        public void SetCell(int x, int y, float depthMeters, float slopeDegrees, bool isBeachhead = false)
        {
            var coord = new TileCoord(x, y);
            _cells[coord] = new SliceWaterCell(x, y, depthMeters, slopeDegrees, isBeachhead);
        }

        public static float GetMinDraftMeters(UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.PatrolCraft:
                case UnitClass.LandingCraft:
                    return 2.0f;
                case UnitClass.Frigate:
                    return 5.0f;
                case UnitClass.Carrier:
                    return 8.0f;
                default:
                    return float.MaxValue;
            }
        }

        public bool CanNavigate(UnitClass unitClass, TileCoord coord)
        {
            if (!_cells.TryGetValue(coord, out var cell))
            {
                return false;
            }

            return cell.DepthMeters >= GetMinDraftMeters(unitClass);
        }

        public bool IsValidBeachhead(TileCoord coord)
        {
            if (!_cells.TryGetValue(coord, out var cell))
            {
                return false;
            }

            return cell.IsBeachhead && cell.SlopeDegrees < 15.0f;
        }

        public bool FindWaterPath(UnitClass unitClass, TileCoord from, TileCoord to, out List<TileCoord> path)
        {
            path = new List<TileCoord>();
            if (!CanNavigate(unitClass, from))
            {
                return false;
            }

            bool allowBeachTarget = unitClass == UnitClass.LandingCraft && IsValidBeachhead(to);
            if (!CanNavigate(unitClass, to) && !allowBeachTarget)
            {
                return false;
            }

            var queue = new Queue<TileCoord>();
            var prev = new Dictionary<TileCoord, TileCoord>();
            var visited = new HashSet<TileCoord> { from };
            queue.Enqueue(from);

            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };

            while (queue.Count > 0)
            {
                TileCoord cur = queue.Dequeue();
                if (cur.Equals(to))
                {
                    TileCoord step = to;
                    while (!step.Equals(from))
                    {
                        path.Add(step);
                        step = prev[step];
                    }
                    path.Add(from);
                    path.Reverse();
                    return true;
                }

                for (int d = 0; d < 4; d++)
                {
                    var next = new TileCoord(cur.X + dx[d], cur.Y + dy[d]);
                    if (visited.Contains(next))
                    {
                        continue;
                    }

                    bool isGoal = next.Equals(to);
                    bool passable = CanNavigate(unitClass, next) || (isGoal && allowBeachTarget);
                    if (!passable)
                    {
                        continue;
                    }

                    visited.Add(next);
                    prev[next] = cur;
                    queue.Enqueue(next);
                }
            }

            return false;
        }
    }

    /// <summary>
    /// On-map littoral navy & amphibious assault operations (embarkation, shoreline disembark,
    /// mid-transit LandingCraft interception with zero orphaned troops, and Frigate NGFS).
    /// </summary>
    public static class NavalEngine
    {
        public static bool EmbarkUnit(CivisWorldState world, uint landingCraftId, uint landUnitId)
        {
            if (world == null) return false;
            if (!world.Units.TryGetValue(landingCraftId, out var craft)
                || !world.Units.TryGetValue(landUnitId, out var landUnit))
            {
                return false;
            }

            if (craft.Class != UnitClass.LandingCraft
                || landUnit.Domain != Domain.Land
                || craft.PolityId != landUnit.PolityId
                || craft.HealthBp <= 0
                || landUnit.HealthBp <= 0
                || craft.EmbarkedUnitId != 0)
            {
                return false;
            }

            craft.EmbarkedUnitId = landUnitId;
            craft.Order = UnitOrder.AmphibiousAssault;
            landUnit.Order = UnitOrder.AmphibiousAssault;
            return true;
        }

        public static bool DisembarkAtBeachhead(
            CivisWorldState world,
            SliceWaterNavGrid waterGrid,
            uint landingCraftId,
            TileCoord beachheadTile)
        {
            if (world == null || waterGrid == null) return false;
            if (!waterGrid.IsValidBeachhead(beachheadTile)) return false;
            if (!world.Units.TryGetValue(landingCraftId, out var craft)
                || craft.Class != UnitClass.LandingCraft
                || craft.HealthBp <= 0
                || craft.EmbarkedUnitId == 0)
            {
                return false;
            }

            if (!world.Units.TryGetValue(craft.EmbarkedUnitId, out var landUnit))
            {
                craft.EmbarkedUnitId = 0;
                return false;
            }

            Vec3 landingPos = world.GetTileGrid().TileToWorldCenter(beachheadTile);
            craft.WorldPosition = landingPos;
            landUnit.WorldPosition = landingPos;
            landUnit.Order = UnitOrder.AttackMove;
            craft.EmbarkedUnitId = 0;
            craft.Order = UnitOrder.RTB;
            world.Events.Add("naval.amphibious.disembarked.v1:" + landUnit.UnitId);
            return true;
        }

        public static bool ResolveNavalStrike(CivisWorldState world, uint attackerUnitId, uint targetShipId, int damageBp)
        {
            if (world == null || damageBp <= 0) return false;
            if (!world.Units.TryGetValue(attackerUnitId, out var attacker)
                || !world.Units.TryGetValue(targetShipId, out var target))
            {
                return false;
            }

            if (attacker.PolityId == target.PolityId || attacker.HealthBp <= 0 || target.HealthBp <= 0)
            {
                return false;
            }

            var rel = world.GetOrCreateRelation(attacker.PolityId, target.PolityId);
            if (DiplomaticStateRules.HoldsFire(rel.State))
            {
                return false;
            }

            target.HealthBp = ContractMath.Clamp(target.HealthBp - damageBp, 0, CivisConstants.BasisPointsMax);
            if (target.HealthBp == 0)
            {
                target.ActiveSubEntities = 0;
                if (target.EmbarkedUnitId != 0)
                {
                    uint lostUnitId = target.EmbarkedUnitId;
                    if (world.Units.TryGetValue(lostUnitId, out var embarked))
                    {
                        embarked.HealthBp = 0;
                        embarked.ActiveSubEntities = 0;
                        world.Units.Remove(lostUnitId);
                    }

                    target.EmbarkedUnitId = 0;
                    world.Events.Add("naval.amphibious.lost_at_sea.v1:" + targetShipId + ":embarked:" + lostUnitId);
                }
            }

            return true;
        }

        public static bool ResolveShoreBombardment(CivisWorldState world, uint frigateUnitId, uint targetSiteId, int damageBp)
        {
            if (world == null || damageBp <= 0) return false;
            if (!world.Units.TryGetValue(frigateUnitId, out var frigate)
                || !world.Sites.TryGetValue(targetSiteId, out var site))
            {
                return false;
            }

            if (frigate.Class != UnitClass.Frigate || frigate.HealthBp <= 0 || frigate.AmmoBp <= 0)
            {
                return false;
            }

            if (frigate.PolityId == site.OwnerPolityId)
            {
                return false;
            }

            var rel = world.GetOrCreateRelation(frigate.PolityId, site.OwnerPolityId);
            if (DiplomaticStateRules.HoldsFire(rel.State))
            {
                return false;
            }

            frigate.AmmoBp = ContractMath.Clamp(frigate.AmmoBp - 500, 0, CivisConstants.BasisPointsMax);
            site.HealthBp = ContractMath.Clamp(site.HealthBp - damageBp, 0, CivisConstants.BasisPointsMax);

            foreach (var u in world.Units.Values)
            {
                if (u.PolityId == site.OwnerPolityId && u.HomeSiteId == targetSiteId && u.HealthBp > 0)
                {
                    u.MoraleBp = ContractMath.Clamp(u.MoraleBp - 1500, 0, CivisConstants.BasisPointsMax);
                    if (u.MoraleBp < CivisConstants.MoraleBreakThresholdBp)
                    {
                        u.Order = UnitOrder.RTB;
                    }
                }
            }

            return true;
        }
    }
}
