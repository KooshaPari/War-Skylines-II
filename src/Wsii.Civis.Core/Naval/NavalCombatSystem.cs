using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core.Naval
{
    /// <summary>
    /// WBS 3.2 Unity-free deterministic littoral navy. All rules are integer-only:
    /// WaterNavGrid draft checks gate movement, Frigate NGFS damages hostile coastal sites,
    /// Frigate coastal SAM engages hostile air tracks under the existing diplomacy ROE,
    /// Carrier maintains a physical basing capacity, and LandingCraft beaches on a valid
    /// shoreline then physically disembarks infantry into the existing land-combat platoon.
    /// Canonical hp/morale/ammo/supply/sub-entity values always live in UnitGroupState.
    /// </summary>
    public sealed class NavalCombatSystem
    {
        private readonly CivisWorldState _world;
        private readonly WaterNavGrid _grid;
        private readonly CivisStore _store;
        private readonly CivisLedger _ledger;

        public readonly SortedDictionary<uint, NavalUnitState> Units =
            new SortedDictionary<uint, NavalUnitState>();
        public readonly List<NavalEvent> Events = new List<NavalEvent>();

        public WaterNavGrid Grid { get { return _grid; } }

        public NavalCombatSystem(CivisWorldState world, WaterNavGrid grid,
            CivisStore store, CivisLedger ledger)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _grid = grid ?? throw new ArgumentNullException(nameof(grid));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        }

        public void EnsureUnit(uint unitId)
        {
            if (!_world.Units.TryGetValue(unitId, out var group))
            {
                throw new NavalException("unknown_unit", "unknown unit " + unitId);
            }

            if (group.Domain != Domain.Sea || !NavalConstants.IsNaval(group.Class))
            {
                throw new NavalException("not_naval", "unit " + unitId + " is not a naval vessel");
            }

            if (!Units.ContainsKey(unitId))
            {
                Units[unitId] = NavalUnitState.FromGroup(group, _grid);
            }
        }

        /// <summary>Set a navigable destination cell; a rejecting draft emits no path.</summary>
        public bool SetDestination(uint unitId, NavalCellCoord destination)
        {
            EnsureUnit(unitId);
            var tech = Units[unitId];
            if (!_grid.CanNavigate(destination, tech.Class))
            {
                tech.Route.Clear();
                tech.DestinationCell = null;
                Units[unitId] = tech;
                return false;
            }

            List<NavalCellCoord> route = _grid.Route(tech.Cell, destination, tech.Class);
            if (route.Count == 0)
            {
                return false;
            }

            tech.Route = route;
            tech.RouteIndex = 0;
            tech.DestinationCell = destination;
            tech.Rtb = false;
            Units[unitId] = tech;
            return true;
        }

        public void SetRtb(uint unitId)
        {
            EnsureUnit(unitId);
            var tech = Units[unitId];
            tech.Rtb = true;
            if (_world.Units.TryGetValue(unitId, out var group)
                && _world.Sites.TryGetValue(group.HomeSiteId, out var home))
            {
                SetDestination(unitId, _grid.CellOf(CombatPoint.FromTile(home.Tile)));
            }

            tech = Units[unitId];
            tech.Rtb = true;
            Units[unitId] = tech;
            if (_world.Units.TryGetValue(unitId, out group))
            {
                group.Order = UnitOrder.RTB;
            }
        }

        /// <summary>
        /// Loads a land platoon physically aboard a LandingCraft. The canonical land unit
        /// stays in the world with EmbarkedUnitId set, so save/load conserves it exactly.
        /// </summary>
        public void Embark(uint landingCraftId, uint landUnitId)
        {
            EnsureUnit(landingCraftId);
            var craft = Units[landingCraftId];
            if (craft.Class != UnitClass.LandingCraft)
            {
                throw new NavalException("not_landing_craft", "only LandingCraft can carry infantry");
            }

            if (craft.EmbarkedUnitId != 0)
            {
                throw new NavalException("already_loaded", "landing craft is already loaded");
            }

            if (!_world.Units.TryGetValue(landUnitId, out var passenger))
            {
                throw new NavalException("unknown_passenger", "unknown embarked unit " + landUnitId);
            }

            if (passenger.Domain != Domain.Land || passenger.EmbarkedUnitId != 0)
            {
                throw new NavalException("invalid_passenger", "passenger is not an available land unit");
            }

            craft.EmbarkedUnitId = landUnitId;
            Units[landingCraftId] = craft;
            passenger.EmbarkedUnitId = landingCraftId;
            passenger.Order = UnitOrder.Hold;
        }

        /// <summary>
        /// Beaches a LandingCraft on a validated shoreline and physically disembarks its
        /// infantry platoon onto the adjacent land cell. Conserves sub-entity counts and
        /// hands the platoon back to the existing land-combat runtime in AttackMove order.
        /// </summary>
        public bool BeachAndDisembark(uint landingCraftId, long tick)
        {
            EnsureUnit(landingCraftId);
            var craft = Units[landingCraftId];
            if (craft.Class != UnitClass.LandingCraft)
            {
                throw new NavalException("not_landing_craft", "only LandingCraft can beach");
            }

            if (craft.EmbarkedUnitId == 0)
            {
                throw new NavalException("empty_craft", "landing craft carries no platoon");
            }

            if (!_grid.IsBeachhead(craft.Cell, UnitClass.LandingCraft))
            {
                return false;
            }

            NavalCellCoord? landfall = _grid.LandfallCell(craft.Cell);
            if (!landfall.HasValue || !_world.Units.TryGetValue(craft.EmbarkedUnitId, out var platoon))
            {
                return false;
            }

            CombatPoint landingPoint = _grid.PointOf(landfall.Value);
            int tileX = (int)Math.Floor((double)landingPoint.XCm / CombatConstants.TileSizeCm);
            int tileY = (int)Math.Floor((double)landingPoint.YCm / CombatConstants.TileSizeCm);
            platoon.Tile = new TileCoord(tileX, tileY);
            platoon.WorldPosition = new Vec3((float)landingPoint.XCm / 100f, 0f,
                (float)landingPoint.YCm / 100f);
            platoon.EmbarkedUnitId = 0;
            platoon.Order = UnitOrder.AttackMove;

            if (_world.Combat != null && _world.Combat.Units.TryGetValue(platoon.UnitId, out var tactical))
            {
                tactical.Position = landingPoint;
                tactical.Destination = landingPoint;
                tactical.Broken = false;
                _world.Combat.Units[platoon.UnitId] = tactical;
            }

            uint passengerId = craft.EmbarkedUnitId;
            craft.EmbarkedUnitId = 0;
            craft.Beached = true;
            craft.Route.Clear();
            Units[landingCraftId] = craft;
            Events.Add(new NavalEvent("landing_craft_beached_disembark", landingCraftId,
                passengerId, platoon.ActiveSubEntities, tick));
            return true;
        }

        /// <summary>Carrier basing capacity: a sunk or starved Carrier cannot host sorties.</summary>
        public bool CarrierBasingAvailable(uint carrierId)
        {
            EnsureUnit(carrierId);
            var carrier = Units[carrierId];
            if (carrier.Class != UnitClass.Carrier || carrier.Sunk)
            {
                return false;
            }

            if (!_world.Units.TryGetValue(carrierId, out var group) || group.HealthBp <= 0
                || group.SupplyBp < NavalConstants.LowSupplyThresholdBp)
            {
                return false;
            }

            return carrier.WingCount <= NavalConstants.CarrierWingCapacity;
        }

        /// <summary>Binds or releases an air wing to a physical Carrier; air worker owns the FSM.</summary>
        public bool SetCarrierWing(uint carrierId, int wingCount)
        {
            EnsureUnit(carrierId);
            var carrier = Units[carrierId];
            if (carrier.Class != UnitClass.Carrier)
            {
                throw new NavalException("not_carrier", "only Carrier can host an air wing");
            }

            if (wingCount < 0 || wingCount > NavalConstants.CarrierWingCapacity)
            {
                return false;
            }

            carrier.WingCount = wingCount;
            Units[carrierId] = carrier;
            return true;
        }

        /// <summary>
        /// Protection bp available to a physical convoy from friendly PatrolCraft on EscortConvoy
        /// order. The convoy/convoy bridge calls this at interdiction time; no shared file edits.
        /// </summary>
        public int EscortProtectionBp(CombatPoint convoyPosition, uint convoyPolityId)
        {
            int total = 0;
            foreach (var entry in Units)
            {
                var craft = entry.Value;
                if (craft.Class != UnitClass.PatrolCraft || craft.Sunk
                    || !_world.Units.TryGetValue(entry.Key, out var group)
                    || group.PolityId != convoyPolityId || group.Order != UnitOrder.EscortConvoy)
                {
                    continue;
                }

                if (CombatMath.DistanceCm(craft.Position, convoyPosition) <= NavalConstants.EscortRadiusCm)
                {
                    total += NavalConstants.EscortProtectionBp;
                }
            }

            return ContractMath.Clamp(total, 0, CivisConstants.BasisPointsMax);
        }

        /// <summary>Advances one deterministic naval tick. Commands are applied in input order.</summary>
        public NavalTickResult Tick(long tick, IReadOnlyList<NavalCommand> commands = null)
        {
            var result = new NavalTickResult { Tick = tick };
            if (commands != null)
            {
                for (int i = 0; i < commands.Count; i++)
                {
                    ApplyCommand(commands[i], result);
                }
            }

            uint[] ids = new uint[Units.Keys.Count];
            Units.Keys.CopyTo(ids, 0);
            for (int i = 0; i < ids.Length; i++)
            {
                uint id = ids[i];
                if (!_world.Units.TryGetValue(id, out var group))
                {
                    continue;
                }

                var tech = Units[id];
                if (tech.Sunk)
                {
                    continue;
                }

                ConSupply(group, tech, tick, result);
                MoveOneStep(id, group, tech, result);
                Units[id] = tech;
            }

            for (int i = 0; i < ids.Length; i++)
            {
                uint id = ids[i];
                if (!_world.Units.TryGetValue(id, out var group) || Units[id].Sunk)
                {
                    continue;
                }

                ConsumeUpkeep(group, tick, result);
            }

            return result;
        }

        private void ApplyCommand(NavalCommand cmd, NavalTickResult result)
        {
            EnsureUnit(cmd.UnitId);
            if (cmd.HasDestination)
            {
                if (!SetDestination(cmd.UnitId, cmd.DestinationCell))
                {
                    result.DraftDenials++;
                }
            }

            if (cmd.Embark)
            {
                Embark(cmd.UnitId, cmd.EmbarkUnitId);
                result.Embarks++;
                Events.Add(new NavalEvent("embark", cmd.UnitId, cmd.EmbarkUnitId, 0, cmd.Tick));
            }

            if (cmd.Beach)
            {
                if (BeachAndDisembark(cmd.UnitId, cmd.Tick))
                {
                    result.Beaches++;
                    result.Disembarks++;
                }
                else
                {
                    result.DraftDenials++;
                }
            }
            else if (cmd.Disembark && Units[cmd.UnitId].Beached)
            {
                if (BeachAndDisembark(cmd.UnitId, cmd.Tick))
                {
                    result.Disembarks++;
                }
            }

            if (cmd.Ngfs)
            {
                ApplyNgfs(cmd, result);
            }

            if (cmd.Sam)
            {
                ApplySam(cmd, result);
            }

            if (cmd.Fire)
            {
                ApplyGunFire(cmd, result);
            }
        }

        private void ApplyNgfs(NavalCommand cmd, NavalTickResult result)
        {
            EnsureUnit(cmd.UnitId);
            var ship = Units[cmd.UnitId];
            if (ship.Class != UnitClass.Frigate)
            {
                throw new NavalException("not_frigate", "only Frigate can deliver NGFS");
            }

            if (!_world.Units.TryGetValue(cmd.UnitId, out var attacker))
            {
                return;
            }

            if (!_world.Sites.TryGetValue(cmd.TargetSiteId, out var site))
            {
                throw new NavalException("unknown_target", "unknown NGFS target site " + cmd.TargetSiteId);
            }

            if (!LandCombatSystem.IsWarActive(_world, attacker.PolityId, site.OwnerPolityId))
            {
                throw new NavalException("war_gate", "NGFS target is not an active belligerent");
            }

            long distance = CombatMath.DistanceCm(ship.Position, CombatPoint.FromTile(site.Tile));
            if (distance > NavalConstants.NgfsRangeCm)
            {
                throw new NavalException("out_of_range", "site outside NGFS envelope");
            }

            if (attacker.AmmoBp < NavalConstants.NgfsAmmoBp
                || attacker.SupplyBp < NavalConstants.LowSupplyThresholdBp
                || cmd.Tick - ship.LastNgfsTick < NavalConstants.NgfsCooldownTicks)
            {
                return;
            }

            attacker.AmmoBp -= NavalConstants.NgfsAmmoBp;
            ship.LastNgfsTick = cmd.Tick;
            ship.FiringSignatureBp = CombatConstants.CounterBatterySignatureBp;
            result.NgfsShots++;

            site.HealthBp = ContractMath.Clamp(site.HealthBp - NavalConstants.NgfsDamageBp, 0, site.MaxHealth);
            SuppressNear(site.Tile, site.OwnerPolityId);
            Events.Add(new NavalEvent("ngfs_impact", cmd.UnitId, cmd.TargetSiteId,
                NavalConstants.NgfsDamageBp, cmd.Tick));
        }

        private void ApplySam(NavalCommand cmd, NavalTickResult result)
        {
            EnsureUnit(cmd.UnitId);
            var ship = Units[cmd.UnitId];
            if (ship.Class != UnitClass.Frigate)
            {
                throw new NavalException("not_frigate", "only Frigate carries coastal SAM");
            }

            if (!_world.Units.TryGetValue(cmd.UnitId, out var attacker)
                || !_world.Units.TryGetValue(cmd.TargetUnitId, out var target))
            {
                return;
            }

            if (target.Domain != Domain.Air)
            {
                throw new NavalException("not_air", "coastal SAM tracks only air targets");
            }

            // Same ROE as the existing IADS wrapper: hold fire unless ActiveConflict.
            if (!LandCombatSystem.IsWarActive(_world, attacker.PolityId, target.PolityId))
            {
                return;
            }

            var targetTech = EnsureAirTrack(cmd.TargetUnitId);
            long distance = CombatMath.DistanceCm(ship.Position, targetTech);
            if (distance > NavalConstants.SamRangeCm)
            {
                throw new NavalException("out_of_range", "air track outside SAM envelope");
            }

            if (attacker.AmmoBp < NavalConstants.SamAmmoBp
                || attacker.SupplyBp < NavalConstants.LowSupplyThresholdBp
                || cmd.Tick - ship.LastSamTick < NavalConstants.SamCooldownTicks)
            {
                return;
            }

            attacker.AmmoBp -= NavalConstants.SamAmmoBp;
            ship.LastSamTick = cmd.Tick;
            result.SamShots++;
            int damage = NavalConstants.SamDamageBp;
            target.HealthBp = ContractMath.Clamp(target.HealthBp - damage, 0, CivisConstants.BasisPointsMax);
            target.MoraleBp = ContractMath.Clamp(target.MoraleBp - CivisConstants.BasisPointsMax / 2, 0,
                CivisConstants.BasisPointsMax);
            Events.Add(new NavalEvent("sam_engagement", cmd.UnitId, cmd.TargetUnitId, damage, cmd.Tick));
        }

        private void ApplyGunFire(NavalCommand cmd, NavalTickResult result)
        {
            EnsureUnit(cmd.UnitId);
            var ship = Units[cmd.UnitId];
            if (!_world.Units.TryGetValue(cmd.UnitId, out var attacker)
                || !_world.Units.TryGetValue(cmd.TargetUnitId, out var target))
            {
                return;
            }

            if (target.Domain != Domain.Sea)
            {
                throw new NavalException("not_sea", "naval gun targets a surface vessel");
            }

            if (!LandCombatSystem.IsWarActive(_world, attacker.PolityId, target.PolityId))
            {
                throw new NavalException("war_gate", "gun target is not an active belligerent");
            }

            EnsureUnit(cmd.TargetUnitId);
            long distance = CombatMath.DistanceCm(ship.Position, Units[cmd.TargetUnitId].Position);
            if (distance > NavalConstants.PatrolGunRangeCm)
            {
                throw new NavalException("out_of_range", "target outside naval gun envelope");
            }

            if (attacker.AmmoBp < NavalConstants.GunAmmoBp
                || attacker.SupplyBp < NavalConstants.LowSupplyThresholdBp
                || cmd.Tick - ship.LastGunTick < NavalConstants.GunCooldownTicks)
            {
                return;
            }

            attacker.AmmoBp -= NavalConstants.GunAmmoBp;
            ship.LastGunTick = cmd.Tick;
            result.GunShots++;
            ApplyShipDamage(cmd.TargetUnitId, target, NavalConstants.GunDamageBp, cmd.Tick, result);
            Events.Add(new NavalEvent("naval_gun_hit", cmd.UnitId, cmd.TargetUnitId,
                NavalConstants.GunDamageBp, cmd.Tick));
        }

        private void ApplyShipDamage(uint unitId, UnitGroupState group, int damage, long tick,
            NavalTickResult result)
        {
            group.HealthBp = ContractMath.Clamp(group.HealthBp - damage, 0, CivisConstants.BasisPointsMax);
            group.MoraleBp = ContractMath.Clamp(group.MoraleBp - damage / 2, 0,
                CivisConstants.BasisPointsMax);
            int casualties = (int)CombatMath.MulDiv(group.ActiveSubEntities, damage,
                CivisConstants.BasisPointsMax);
            group.ActiveSubEntities = (byte)ContractMath.Clamp(
                group.ActiveSubEntities - casualties, 0, group.SubEntityCount);

            if (group.HealthBp > 0)
            {
                return;
            }

            var ship = Units[unitId];
            ship.Sunk = true;
            ship.Route.Clear();
            Units[unitId] = ship;
            group.Order = UnitOrder.RTB;
            result.Sunk++;

            // Physical conservation: sinking a loaded LandingCraft kills its embarked platoon.
            uint passengerId = ship.EmbarkedUnitId;
            ship.EmbarkedUnitId = 0;
            if (passengerId != 0
                && _world.Units.TryGetValue(passengerId, out var platoon))
            {
                platoon.HealthBp = 0;
                platoon.ActiveSubEntities = 0;
                platoon.MoraleBp = 0;
                platoon.EmbarkedUnitId = 0;
            }

            if (ship.Class == UnitClass.Carrier)
            {
                ship.WingCount = 0;
            }

            Units[unitId] = ship;

            Events.Add(new NavalEvent("vessel_sunk", unitId, passengerId, 0, tick));
        }

        private CombatPoint EnsureAirTrack(uint unitId)
        {
            if (!_world.Units.TryGetValue(unitId, out var group))
            {
                throw new NavalException("unknown_target", "unknown air track " + unitId);
            }

            if (group.Domain != Domain.Air)
            {
                throw new NavalException("not_air", "unit is not an air track");
            }

            // Air worker owns air state; adapt its public CombatUnitState if attached, otherwise
            // fall back to the canonical tile centre. No shared air files are edited here.
            if (_world.Combat != null && _world.Combat.Units.TryGetValue(unitId, out var tactical))
            {
                return tactical.Position;
            }

            return CombatPoint.FromTile(group.Tile);
        }

        private void SuppressNear(TileCoord tile, uint ownerPolityId)
        {
            if (_world.Combat == null)
            {
                return;
            }

            CombatPoint centre = CombatPoint.FromTile(tile);
            uint[] ids = new uint[_world.Combat.Units.Keys.Count];
            _world.Combat.Units.Keys.CopyTo(ids, 0);
            for (int i = 0; i < ids.Length; i++)
            {
                if (!_world.Units.TryGetValue(ids[i], out var group) || group.PolityId != ownerPolityId)
                {
                    continue;
                }

                var tactical = _world.Combat.Units[ids[i]];
                if (CombatMath.DistanceCm(tactical.Position, centre) > CombatConstants.CaptureRadiusCm)
                {
                    continue;
                }

                tactical.SuppressionBp = ContractMath.Clamp(
                    tactical.SuppressionBp + NavalConstants.NgfsSuppressionBp, 0,
                    CivisConstants.BasisPointsMax);
                _world.Combat.Units[ids[i]] = tactical;
            }
        }

        private void MoveOneStep(uint id, UnitGroupState group, NavalUnitState tech,
            NavalTickResult result)
        {
            if (tech.Beached || tech.Route.Count == 0 || tech.RouteIndex >= tech.Route.Count)
            {
                return;
            }

            NavalCellCoord next = tech.Route[tech.RouteIndex];
            if (!_grid.CanNavigate(next, tech.Class))
            {
                result.DraftDenials++;
                tech.Route.Clear();
                return;
            }

            long step = NavalConstants.MoveCmPerTick(tech.Class);
            step = CombatMath.MulDiv(step, group.SupplyBp < NavalConstants.LowSupplyThresholdBp
                ? 5000 : CivisConstants.BasisPointsMax, CivisConstants.BasisPointsMax);
            CombatPoint target = _grid.PointOf(next);
            tech.Position = CombatMath.AdvanceTowards(tech.Position, target, step);
            result.Moves++;

            if (!tech.Position.Equals(target))
            {
                return;
            }

            tech.Cell = next;
            tech.RouteIndex++;
            group.Tile = new TileCoord(
                (int)Math.Floor((double)tech.Position.XCm / CombatConstants.TileSizeCm),
                (int)Math.Floor((double)tech.Position.YCm / CombatConstants.TileSizeCm));
            group.WorldPosition = new Vec3((float)tech.Position.XCm / 100f, 0f,
                (float)tech.Position.YCm / 100f);

            if (tech.RouteIndex >= tech.Route.Count)
            {
                tech.DestinationCell = null;
                if (tech.Rtb)
                {
                    tech.Rtb = false;
                }
            }
        }

        private void ConsumeUpkeep(UnitGroupState group, long tick, NavalTickResult result)
        {
            if (tick % NavalConstants.UpkeepCadenceTicks != 0)
            {
                return;
            }

            string owner = "polity:" + group.PolityId;
            long cash = _ledger.Balance(owner, "cash");
            int upkeep = Math.Max(1, group.ActiveSubEntities / 2);
            long paid = Math.Min(cash, upkeep);
            if (paid <= 0L)
            {
                return;
            }

            _ledger.Post(owner, "expense", "cash", paid, "naval_upkeep", tick);
            result.UpkeepMinor = checked(result.UpkeepMinor + paid);
            Events.Add(new NavalEvent("naval_upkeep", group.UnitId, 0, (int)paid, tick));
        }

        private void ConSupply(UnitGroupState group, NavalUnitState tech, long tick,
            NavalTickResult result)
        {
            group.SupplyBp = ContractMath.Clamp(
                group.SupplyBp - NavalConstants.SupplyConsumptionPerTick, 0,
                CivisConstants.BasisPointsMax);
            tech.FiringSignatureBp = ContractMath.Clamp(tech.FiringSignatureBp - 250, 0,
                CivisConstants.BasisPointsMax);

            if (group.SupplyBp >= NavalConstants.LowSupplyThresholdBp
                || !_world.Sites.TryGetValue(group.HomeSiteId, out var home)
                || home.SupplyLevelBp <= 0
                || CombatMath.DistanceCm(tech.Position, CombatPoint.FromTile(home.Tile)) >
                    CombatConstants.CaptureRadiusCm * 4L)
            {
                return;
            }

            string siteKey = "site:" + home.SiteId;
            string ownerId = "polity:" + group.PolityId;
            if (_store.Available("fuel", ownerId, siteKey) <= 0L)
            {
                return;
            }

            CivisConsumeResult consumed = _store.Consume("fuel", 1L, ownerId, siteKey);
            if (consumed.CostMinor > 0L)
            {
                _ledger.Post(ownerId, "inventory", "cash", consumed.CostMinor, "naval_resupply", tick);
            }

            home.SupplyLevelBp = ContractMath.Clamp(home.SupplyLevelBp - 100, 0,
                CivisConstants.BasisPointsMax);
            group.SupplyBp = ContractMath.Clamp(
                group.SupplyBp + NavalConstants.ResupplyBpPerTick, 0, CivisConstants.BasisPointsMax);
            group.AmmoBp = ContractMath.Clamp(
                group.AmmoBp + NavalConstants.ResupplyBpPerTick, 0, CivisConstants.BasisPointsMax);
            Events.Add(new NavalEvent("naval_resupply", group.UnitId, home.SiteId,
                consumed.CostMinor > int.MaxValue ? int.MaxValue : (int)consumed.CostMinor, tick));
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt32("naval_version", NavalConstants.SaveVersion);
            block.WriteInt32("grid_width", _grid.Width);
            block.WriteInt32("grid_height", _grid.Height);
            block.WriteInt32("grid_cell_cm", _grid.CellSizeCm);
            block.WriteInt32("grid_cell_count", _grid.Cells.Count);
            int index = 0;
            foreach (var cell in _grid.Cells)
            {
                block.WriteBlock("nc_" + index, b =>
                {
                    b.WriteInt32("x", cell.Coord.X);
                    b.WriteInt32("y", cell.Coord.Y);
                    b.WriteInt32("depth_cm", cell.DepthCm);
                    b.WriteBool("beach", cell.ShorelineBeachhead);
                });
                index++;
            }

            block.WriteInt32("unit_count", Units.Count);
            index = 0;
            foreach (var entry in Units)
            {
                block.WriteBlock("nu_" + index, entry.Value.SaveTo);
                index++;
            }

            int eventCount = Math.Min(Events.Count, NavalConstants.MaxSavedEvents);
            int eventOffset = Events.Count - eventCount;
            block.WriteInt32("event_count", eventCount);
            for (int i = 0; i < eventCount; i++)
            {
                NavalEvent e = Events[eventOffset + i];
                block.WriteBlock("ne_" + i, b =>
                {
                    b.WriteString("type", e.Type);
                    b.WriteUInt32("unit", e.UnitId);
                    b.WriteUInt32("other", e.OtherId);
                    b.WriteInt32("bp", e.ValueBp);
                    b.WriteInt64("tick", e.Tick);
                });
            }
        }

        public static NavalCombatSystem LoadFrom(KeyedBlockReader block, CivisWorldState world,
            CivisStore store)
        {
            if (block == null || world == null)
            {
                throw new ArgumentNullException(block == null ? "block" : "world");
            }

            if (block.GetInt32("naval_version", 0) != NavalConstants.SaveVersion)
            {
                return null;
            }

            int savedCellSizeCm = block.GetInt32("grid_cell_cm", NavalConstants.CellSizeCm);
            var depths = new SampledWaterField(savedCellSizeCm);
            var shore = new SampledShoreline(savedCellSizeCm);
            int cellCount = block.GetInt32("grid_cell_count", 0);
            for (int i = 0; i < cellCount; i++)
            {
                if (!block.TryGetBlock("nc_" + i, out var cb))
                {
                    continue;
                }

                var coord = new NavalCellCoord(cb.GetInt32("x"), cb.GetInt32("y"));
                depths.Set(coord, cb.GetInt32("depth_cm"));
                shore.SetBeachhead(coord, cb.GetBool("beach"));
            }

            var grid = new WaterNavGrid(block.GetInt32("grid_width", 1),
                block.GetInt32("grid_height", 1), depths, shore, savedCellSizeCm);
            var system = new NavalCombatSystem(world, grid, store ?? new CivisStore(new CivisGoodsCatalog()),
                world.Ledger);
            system.Units.Clear();
            system.Events.Clear();

            int units = block.GetInt32("unit_count", 0);
            for (int i = 0; i < units; i++)
            {
                if (block.TryGetBlock("nu_" + i, out var ub))
                {
                    var state = NavalUnitState.LoadFrom(ub);
                    system.Units[state.UnitId] = state;
                }
            }

            int events = block.GetInt32("event_count", 0);
            for (int i = 0; i < events; i++)
            {
                if (!block.TryGetBlock("ne_" + i, out var eb))
                {
                    continue;
                }

                system.Events.Add(new NavalEvent(eb.GetString("type"), eb.GetUInt32("unit"),
                    eb.GetUInt32("other"), eb.GetInt32("bp"), eb.GetInt64("tick")));
            }

            return system;
        }
    }
}
