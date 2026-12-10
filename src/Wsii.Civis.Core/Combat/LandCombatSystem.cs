using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core
{
    /// <summary>
    /// Failure raised when a combat input violates an authoritative rule (war gate, physical
    /// limit, unknown reference). The Mod layer turns these into rejected command responses.
    /// </summary>
    public sealed class CombatException : InvalidOperationException
    {
        public readonly string Code;

        public CombatException(string code, string message) : base(message)
        {
            Code = code ?? string.Empty;
        }
    }

    /// <summary>
    /// WBS 3.1 deterministic, Unity-free land combat system.
    ///
    /// Canonical conservation: all health/morale/ammo/supply/sub-entity fields live in the
    /// world's UnitGroupState. CombatUnitState adds only positions, hull internals, cover,
    /// suppression and LOD; switching LOD never changes conserved values. Combat is gated by
    /// the existing diplomacy FSM (only ActiveConflict permits damage), and supply/upkeep are
    /// consumed from the existing p1r-style CivisStore/CivisLedger economy.
    /// </summary>
    public sealed class LandCombatSystem
    {
        private readonly CivisWorldState _world;
        private readonly ITerrainHeightField _terrain;
        private readonly IUrbanCoverSampler _cover;
        private readonly CivisStore _store;
        private readonly CivisLedger _ledger;
        private readonly GroundDirectDriveController _driver;

        public readonly SortedDictionary<uint, CombatUnitState> Units =
            new SortedDictionary<uint, CombatUnitState>();
        public readonly List<CombatEvent> Events = new List<CombatEvent>();
        public CombatSettings Settings { get; private set; }

        public LandCombatSystem(CivisWorldState world, ITerrainHeightField terrain,
            IUrbanCoverSampler cover, CivisStore store, CivisLedger ledger)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _terrain = terrain ?? throw new ArgumentNullException(nameof(terrain));
            _cover = cover ?? throw new ArgumentNullException(nameof(cover));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _driver = new GroundDirectDriveController(_terrain);
            Settings = new CombatSettings();
        }

        public void EnsureUnit(uint unitId)
        {
            if (!_world.Units.TryGetValue(unitId, out var group))
            {
                throw new CombatException("unknown_unit", "unknown unit " + unitId);
            }

            if (group.Domain != Domain.Land)
            {
                throw new CombatException("not_land", "unit " + unitId + " is not a land unit");
            }

            if (Units.ContainsKey(unitId))
            {
                return;
            }

            var tech = CombatUnitState.FromGroup(group);
            if (group.Class == UnitClass.Armor)
            {
                ConfigureArmor(unitId, Settings.ArmorRhaMm, Settings.ArmorEraPanels,
                    Settings.ArmorEraKeMm, Settings.ArmorEraCeMm);
            }

            Units[unitId] = tech;
        }

        public void ConfigureArmor(uint unitId, int rhaMm, int eraPanels, int eraKeMm, int eraCeMm)
        {
            EnsureUnit(unitId);
            var tech = Units[unitId];
            tech.Hull = HullArmorState.CreateStandard(rhaMm, eraPanels, eraKeMm, eraCeMm);
            tech.HullConfigured = true;
            Units[unitId] = tech;
        }

        public void SetDestination(uint unitId, CombatPoint destination)
        {
            EnsureUnit(unitId);
            var tech = Units[unitId];
            tech.Destination = destination;
            Units[unitId] = tech;
        }

        public void SetCover(uint unitId, int coverBp, int fortificationBp)
        {
            EnsureUnit(unitId);
            var tech = Units[unitId];
            tech.CoverBp = ContractMath.Clamp(coverBp, 0, CombatConstants.MaxUrbanCoverBp);
            tech.FortificationBp = ContractMath.Clamp(fortificationBp, 0, CombatConstants.FortificationCoverBp);
            Units[unitId] = tech;
        }

        public void SampleCover(uint unitId)
        {
            EnsureUnit(unitId);
            var tech = Units[unitId];
            tech.CoverBp = ContractMath.Clamp(_cover.CoverBp(tech.Position), 0, CombatConstants.MaxUrbanCoverBp);
            Units[unitId] = tech;
        }

        public CombatLodSnapshot LodSnapshot(uint unitId)
        {
            EnsureUnit(unitId);
            var tech = Units[unitId];
            int hullHp = tech.HullConfigured ? tech.Hull.HealthBp : CivisConstants.BasisPointsMax;
            return new CombatLodSnapshot(tech.Lod, _world.Units[unitId], hullHp);
        }

        public CombatLod ResolveLod(uint unitId, CombatPoint camera)
        {
            EnsureUnit(unitId);
            var tech = Units[unitId];
            bool engaged = tech.FiringSignatureBp > 0 || tech.SuppressionBp > 0;
            long distance = CombatMath.DistanceCm(tech.Position, camera);
            var lod = !engaged && distance > CombatConstants.MacroLodRangeCm
                ? CombatLod.Macro : CombatLod.Tactical;
            if (tech.Lod != lod)
            {
                tech.Lod = lod;
                Units[unitId] = tech;
            }

            return lod;
        }

        public static bool IsWarActive(CivisWorldState world, uint a, uint b)
        {
            if (a == b)
            {
                return false;
            }

            if (world.Relations.TryGetValue(new PolityPair(a, b), out var rel))
            {
                return rel.State == DiplomaticState.ActiveConflict;
            }

            return false;
        }

        private static void SyncTile(UnitGroupState group, CombatUnitState tech)
        {
            int tx = (int)CombatMath.MulDiv(tech.Position.XCm, 1L, CombatConstants.TileSizeCm);
            int ty = (int)CombatMath.MulDiv(tech.Position.YCm, 1L, CombatConstants.TileSizeCm);
            if (tx != group.Tile.X || ty != group.Tile.Y)
            {
                group.Tile = new TileCoord(tx, ty);
            }
        }

        public void IssueOrder(uint unitId, UnitOrder order, uint siteId = 0)
        {
            EnsureUnit(unitId);
            if (!_world.Units.TryGetValue(unitId, out var group))
            {
                return;
            }

            group.Order = order;
            var tech = Units[unitId];
            if (order == UnitOrder.CaptureSite && siteId != 0)
            {
                tech.CaptureTargetSiteId = siteId;
                if (_world.Sites.TryGetValue(siteId, out var site))
                {
                    tech.Destination = CombatPoint.FromTile(site.Tile);
                }
            }
            else if (order == UnitOrder.RTB)
            {
                tech.Broken = true;
                if (_world.Sites.TryGetValue(group.HomeSiteId, out var home))
                {
                    tech.Destination = CombatPoint.FromTile(home.Tile);
                }
            }
            else if (order != UnitOrder.Hold && order != UnitOrder.Patrol)
            {
                tech.Broken = false;
            }

            Units[unitId] = tech;
        }

        /// <summary>Advances one deterministic core tick. Commands are applied in input order.</summary>
        public CombatTickResult Tick(long tick, IReadOnlyList<CombatCommand> commands = null,
            CombatPoint? camera = null)
        {
            var result = new CombatTickResult { Tick = tick };
            if (commands != null)
            {
                for (int i = 0; i < commands.Count; i++)
                {
                    ApplyCommand(commands[i], result);
                }
            }

            var ids = new List<uint>(Units.Keys);
            for (int i = 0; i < ids.Count; i++)
            {
                uint id = ids[i];
                if (!_world.Units.TryGetValue(id, out var group))
                {
                    continue;
                }

                var tech = Units[id];
                DecaySignals(tech);
                UpdateLod(tech, camera, result);

                long step = MoveStepCm(group.Class);
                if (tech.Position.Equals(tech.Destination) == false)
                {
                    DirectDriveResult drive = _driver.Step(tech.Position, tech.HeadingIndex,
                        tech.Destination, step);
                    tech.Position = drive.Position;
                    tech.HeadingIndex = drive.HeadingIndex;
                    SyncTile(group, tech);
                    result.Moves++;
                }

                int upkeep = group.ActiveSubEntities * CombatConstants.UpkeepMinorPerSubEntityPerTick;
                ConsumeSupply(group, tech, upkeep, tick, result);
                Units[id] = tech;
            }

            for (int i = 0; i < ids.Count; i++)
            {
                uint id = ids[i];
                if (!_world.Units.ContainsKey(id))
                {
                    continue;
                }

                var tech = Units[id];
                if (!tech.Broken && tech.FiringSignatureBp > 0)
                {
                    ResolveCounterBattery(id, tech, tick, result);
                    Units[id] = tech;
                }
            }

            for (int i = 0; i < ids.Count; i++)
            {
                uint id = ids[i];
                if (!_world.Units.ContainsKey(id))
                {
                    continue;
                }

                var group = _world.Units[id];
                var tech = Units[id];
                if (group.Order == UnitOrder.CaptureSite && tech.CaptureTargetSiteId != 0)
                {
                    ApplyCapture(id, group, tech, tick, result);
                }
            }

            return result;
        }

        private void ApplyCommand(CombatCommand cmd, CombatTickResult result)
        {
            EnsureUnit(cmd.UnitId);
            if (!_world.Units.TryGetValue(cmd.UnitId, out var actor))
            {
                return;
            }

            if (cmd.HasMoveDestination)
            {
                SetDestination(cmd.UnitId, cmd.MoveDestination);
            }

            if (cmd.Fire && cmd.TargetUnitId != 0)
            {
                ApplyFire(cmd, actor, result);
            }

            if (cmd.Bombard && cmd.TargetSiteId != 0)
            {
                ApplyBombard(cmd, actor, result);
            }
        }

        private void ApplyFire(CombatCommand cmd, UnitGroupState actor, CombatTickResult result)
        {
            if (!_world.Units.TryGetValue(cmd.TargetUnitId, out var targetGroup))
            {
                throw new CombatException("unknown_target", "unknown target " + cmd.TargetUnitId);
            }
            if (!IsWarActive(_world, actor.PolityId, targetGroup.PolityId))
            {
                throw new CombatException("war_gate", "target is not an active belligerent");
            }
            if (actor.AmmoBp < CombatConstants.FireConsumptionAmmoBp ||
                actor.SupplyBp < CombatConstants.LowSupplyThresholdBp)
            {
                return;
            }

            var attacker = Units[cmd.UnitId];
            long distance = CombatMath.DistanceCm(attacker.Position, Units[cmd.TargetUnitId].Position);
            if (distance > CombatConstants.DirectFireRangeCm)
            {
                throw new CombatException("out_of_range", "target outside direct-fire envelope");
            }
            if (cmd.Tick - attacker.LastFireTick < CombatConstants.DirectFireCooldownTicks)
            {
                return;
            }

            actor.AmmoBp -= CombatConstants.FireConsumptionAmmoBp;
            attacker.LastFireTick = cmd.Tick;
            attacker.FiringSignatureBp = CombatConstants.CounterBatterySignatureBp;
            result.DirectShots++;

            var defender = Units[cmd.TargetUnitId];
            ArmorZone zone = ArmorZone.TurretFront;
            int damage;
            bool eraConsumed = false;
            if (defender.HullConfigured)
            {
                int bearing = HullArmorState.BearingIndex(attacker.Position, defender.Position);
                zone = HullArmorState.ZoneFromBearing(bearing - defender.HeadingIndex);
                var shot = new ArmorShot(cmd.DamageKind, zone,
                    cmd.DamageKind == ArmorDamageKind.CE
                        ? CombatConstants.CePenetrationMm : CombatConstants.KePenetrationMm,
                    CombatConstants.DirectFireDamageBp);
                ArmorHitResult hit = defender.Hull.ApplyShot(shot);
                damage = hit.DamageDealtBp;
                eraConsumed = hit.EraConsumed;
            }
            else
            {
                damage = CombatMath.ApplyBp(CombatConstants.DirectFireDamageBp,
                    CivisConstants.BasisPointsMax - defender.EffectiveCoverBp());
            }

            ApplyDamage(targetGroup, defender, damage, cmd.TargetUnitId, cmd.Tick, result);
            AddSuppression(defender, CombatConstants.DirectFireSuppressionBp);
            Units[cmd.TargetUnitId] = defender;
            Events.Add(new CombatEvent("direct_fire:" + (eraConsumed ? "era" : "hit"),
                cmd.UnitId, cmd.TargetUnitId, damage, cmd.Tick));
        }

        private void ApplyBombard(CombatCommand cmd, UnitGroupState actor, CombatTickResult result)
        {
            if (actor.Class != UnitClass.Artillery)
            {
                throw new CombatException("not_artillery", "only artillery can bombard");
            }
            if (!_world.Sites.TryGetValue(cmd.TargetSiteId, out var site))
            {
                throw new CombatException("unknown_target", "unknown site " + cmd.TargetSiteId);
            }
            if (!IsWarActive(_world, actor.PolityId, site.OwnerPolityId))
            {
                throw new CombatException("war_gate", "site owner is not an active belligerent");
            }

            var attacker = Units[cmd.UnitId];
            long distance = CombatMath.DistanceCm(attacker.Position, CombatPoint.FromTile(site.Tile));
            if (distance < CombatConstants.ArtilleryMinRangeCm ||
                distance > CombatConstants.ArtilleryMaxRangeCm)
            {
                throw new CombatException("out_of_range", "site outside 1.5-3.6 km artillery arc");
            }
            if (actor.AmmoBp < CombatConstants.ArtilleryConsumptionAmmoBp ||
                actor.SupplyBp < CombatConstants.LowSupplyThresholdBp ||
                cmd.Tick - attacker.LastFireTick < CombatConstants.ArtilleryCooldownTicks)
            {
                return;
            }

            actor.AmmoBp -= CombatConstants.ArtilleryConsumptionAmmoBp;
            attacker.LastFireTick = cmd.Tick;
            attacker.FiringSignatureBp = CombatConstants.CounterBatterySignatureBp;
            result.ArtilleryShots++;

            site.HealthBp = ContractMath.Clamp(site.HealthBp - CombatConstants.ArtilleryDamageBp,
                0, site.MaxHealth);

            uint[] ids = new uint[Units.Keys.Count];
            Units.Keys.CopyTo(ids, 0);
            for (int i = 0; i < ids.Length; i++)
            {
                var other = Units[ids[i]];
                if (other.PolityId == site.OwnerPolityId &&
                    CombatMath.DistanceCm(other.Position, CombatPoint.FromTile(site.Tile)) <=
                        CombatConstants.CaptureRadiusCm)
                {
                    AddSuppression(other, CombatConstants.ArtillerySuppressionBp);
                    Units[ids[i]] = other;
                }
            }

            Events.Add(new CombatEvent("artillery_impact", cmd.UnitId, cmd.TargetSiteId,
                CombatConstants.ArtilleryDamageBp, cmd.Tick));
        }

        private void ResolveCounterBattery(uint id, CombatUnitState source, long tick,
            CombatTickResult result)
        {
            uint[] ids = new uint[Units.Keys.Count];
            Units.Keys.CopyTo(ids, 0);
            for (int i = 0; i < ids.Length; i++)
            {
                uint foeId = ids[i];
                if (foeId == id || !_world.Units.TryGetValue(foeId, out var foeGroup))
                {
                    continue;
                }
                if (foeGroup.Class != UnitClass.Artillery || foeGroup.AmmoBp <
                    CombatConstants.ArtilleryConsumptionAmmoBp)
                {
                    continue;
                }
                if (!IsWarActive(_world, foeGroup.PolityId, source.PolityId))
                {
                    continue;
                }

                var foe = Units[foeId];
                long distance = CombatMath.DistanceCm(foe.Position, source.Position);
                if (distance <= 0L || distance > CombatConstants.ArtilleryCounterBatteryRangeCm ||
                    tick - foe.LastFireTick < CombatConstants.ArtilleryCooldownTicks)
                {
                    continue;
                }

                foeGroup.AmmoBp -= CombatConstants.ArtilleryConsumptionAmmoBp;
                foe.LastFireTick = tick;
                result.CounterBatteryShots++;
                Events.Add(new CombatEvent("counter_battery", foeId, id,
                    CombatConstants.ArtilleryDamageBp, tick));

                if (source.HullConfigured)
                {
                    int bearing = HullArmorState.BearingIndex(foe.Position, source.Position);
                    ArmorZone zone = HullArmorState.ZoneFromBearing(bearing - source.HeadingIndex);
                    var hit = source.Hull.ApplyShot(new ArmorShot(ArmorDamageKind.HE, zone,
                        0, CombatConstants.ArtilleryDamageBp));
                    ApplyDamage(_world.Units[id], source, hit.DamageDealtBp, id, tick, result);
                }
                else
                {
                    ApplyDamage(_world.Units[id], source,
                        CombatConstants.ArtilleryDamageBp / 2, id, tick, result);
                }

                AddSuppression(source, CombatConstants.ArtillerySuppressionBp);
                break;
            }
        }

        private void ApplyCapture(uint id, UnitGroupState group, CombatUnitState tech, long tick,
            CombatTickResult result)
        {
            if (group.Class != UnitClass.Infantry)
            {
                throw new CombatException("not_infantry", "only infantry can CaptureSite");
            }
            if (!_world.Sites.TryGetValue(tech.CaptureTargetSiteId, out var site))
            {
                throw new CombatException("unknown_target", "missing capture site");
            }
            if (group.Order != UnitOrder.CaptureSite || group.MoraleBp < CombatConstants.MoraleBreakThresholdBp)
            {
                return;
            }
            if (!IsWarActive(_world, group.PolityId, site.OwnerPolityId))
            {
                return;
            }

            long distance = CombatMath.DistanceCm(tech.Position, CombatPoint.FromTile(site.Tile));
            if (distance > CombatConstants.CaptureRadiusCm)
            {
                return;
            }

            bool contested = false;
            uint[] ids = new uint[Units.Keys.Count];
            Units.Keys.CopyTo(ids, 0);
            for (int i = 0; i < ids.Length; i++)
            {
                if (ids[i] == id || !_world.Units.TryGetValue(ids[i], out var other))
                {
                    continue;
                }
                if (IsWarActive(_world, other.PolityId, group.PolityId) &&
                    CombatMath.DistanceCm(Units[ids[i]].Position, CombatPoint.FromTile(site.Tile)) <=
                        CombatConstants.CaptureRadiusCm)
                {
                    contested = true;
                    break;
                }
            }

            if (contested)
            {
                return;
            }

            int sign = site.CapturingPolityId == group.PolityId ? 1 : -1;
            if (site.CaptureProgressBp <= 0 && site.CapturingPolityId != group.PolityId)
            {
                site.CapturingPolityId = group.PolityId;
                site.CaptureProgressBp = 0;
                sign = 1;
            }

            int step = CombatConstants.CapturePerTickBp * group.ActiveSubEntities /
                Math.Max(1, (int)group.SubEntityCount);
            site.CaptureProgressBp = ContractMath.Clamp(
                site.CaptureProgressBp + sign * step, -CivisConstants.BasisPointsMax,
                CivisConstants.BasisPointsMax);
            result.CaptureSteps++;

            if (site.CaptureProgressBp >= CivisConstants.BasisPointsMax &&
                site.OwnerPolityId != group.PolityId)
            {
                site.OwnerPolityId = group.PolityId;
                site.CaptureProgressBp = CivisConstants.BasisPointsMax;
                site.CapturingPolityId = BaseSiteData.NoCapturer;
                Events.Add(new CombatEvent("capture_flip", id, site.SiteId,
                    CivisConstants.BasisPointsMax, tick));
            }
            else
            {
                Events.Add(new CombatEvent("capture", id, site.SiteId,
                    site.CaptureProgressBp, tick));
            }
        }

        private void ApplyDamage(UnitGroupState group, CombatUnitState tech, int damage,
            uint unitId, long tick, CombatTickResult result)
        {
            if (damage <= 0)
            {
                return;
            }

            int coverReduced = tech.HullConfigured
                ? damage
                : CombatMath.ApplyBp(damage, CivisConstants.BasisPointsMax - tech.EffectiveCoverBp());
            group.HealthBp = ContractMath.Clamp(group.HealthBp - coverReduced, 0,
                CivisConstants.BasisPointsMax);

            int moraleDamage = CombatMath.ApplyBp(coverReduced, 7000);
            group.MoraleBp = ContractMath.Clamp(group.MoraleBp - moraleDamage, 0,
                CivisConstants.BasisPointsMax);
            int casualties = (int)CombatMath.MulDiv(group.ActiveSubEntities, damage,
                CivisConstants.BasisPointsMax);
            group.ActiveSubEntities = (byte)ContractMath.Clamp(
                group.ActiveSubEntities - casualties, 0, group.SubEntityCount);

            if (group.HealthBp == 0 || group.MoraleBp == 0)
            {
                group.HealthBp = Math.Max(group.HealthBp, 1);
            }

            if (group.MoraleBp < CombatConstants.MoraleBreakThresholdBp && !tech.Broken)
            {
                tech.Broken = true;
                group.Order = UnitOrder.RTB;
                if (_world.Sites.TryGetValue(group.HomeSiteId, out var home))
                {
                    tech.Destination = CombatPoint.FromTile(home.Tile);
                }
                result.MoraleBreaks++;
                result.RtbOrders++;
                Events.Add(new CombatEvent("morale_break:rtb", unitId, group.HomeSiteId,
                    group.MoraleBp, tick));
            }
        }

        private void AddSuppression(CombatUnitState tech, int amount)
        {
            tech.SuppressionBp = ContractMath.Clamp(tech.SuppressionBp + amount, 0,
                CivisConstants.BasisPointsMax);
        }

        private void DecaySignals(CombatUnitState tech)
        {
            tech.SuppressionBp = ContractMath.Clamp(
                tech.SuppressionBp - CombatConstants.SuppressionDecayBpPerTick, 0,
                CivisConstants.BasisPointsMax);
            tech.FiringSignatureBp = ContractMath.Clamp(
                tech.FiringSignatureBp - CombatConstants.SignatureDecayBpPerTick, 0,
                CivisConstants.BasisPointsMax);
        }

        private void UpdateLod(CombatUnitState tech, CombatPoint? camera, CombatTickResult result)
        {
            if (!camera.HasValue)
            {
                return;
            }

            CombatLod lod = ResolveLod(tech.UnitId, camera.Value);
            if (lod == CombatLod.Tactical && tech.Lod == CombatLod.Tactical)
            {
                result.LodSwitches++;
            }
        }

        private long MoveStepCm(UnitClass unitClass)
        {
            int baseStep;
            switch (unitClass)
            {
                case UnitClass.Infantry: baseStep = CombatConstants.MoveInfantryCmPerTick; break;
                case UnitClass.Armor: baseStep = CombatConstants.MoveArmorCmPerTick; break;
                case UnitClass.Artillery: baseStep = CombatConstants.MoveArtilleryCmPerTick; break;
                default: baseStep = CombatConstants.MoveInfantryCmPerTick; break;
            }

            return CombatMath.MulDiv(baseStep, Settings.MovementSpeedBp, CivisConstants.BasisPointsMax);
        }

        private void ConsumeSupply(UnitGroupState group, CombatUnitState tech, int upkeepMinor,
            long tick, CombatTickResult result)
        {
            if (upkeepMinor > 0 && tick % CombatConstants.UpkeepCadenceTicks == 0)
            {
                string owner = "polity:" + group.PolityId;
                long cash = _ledger.Balance(owner, "cash");
                long paid = Math.Min(cash, upkeepMinor);
                if (paid > 0)
                {
                    _ledger.Post(owner, "expense", "cash", paid, "combat_upkeep", tick);
                    result.UpkeepMinor = checked(result.UpkeepMinor + paid);
                    result.UpkeepCashMinor = checked(result.UpkeepCashMinor + paid);
                }
            }

            int supplyStep = group.Class == UnitClass.Infantry
                ? CombatConstants.SupplyConsumptionPerTick : CombatConstants.SupplyConsumptionPerTick * 2;
            group.SupplyBp = ContractMath.Clamp(group.SupplyBp - supplyStep, 0,
                CivisConstants.BasisPointsMax);

            bool needsResupply = group.SupplyBp < CombatConstants.LowSupplyThresholdBp ||
                group.AmmoBp < CombatConstants.FireConsumptionAmmoBp;
            if (!needsResupply || !_world.Sites.TryGetValue(group.HomeSiteId, out var home) ||
                home.SupplyLevelBp <= 0 ||
                CombatMath.DistanceCm(tech.Position, CombatPoint.FromTile(home.Tile)) >
                    CombatConstants.CaptureRadiusCm)
            {
                return;
            }

            string siteKey = "site:" + home.SiteId;
            string ownerId = "polity:" + group.PolityId;
            long rations = _store.Available("food", ownerId, siteKey);
            long ammo = group.Class == UnitClass.Artillery
                ? _store.Available("heavy_ordnance", ownerId, siteKey)
                : _store.Available("small_arms_ammo", ownerId, siteKey);
            if (rations <= 0L || ammo <= 0L)
            {
                return;
            }

            CivisConsumeResult consumedFood = _store.Consume("food", 1L, ownerId, siteKey);
            CivisConsumeResult consumedAmmo = _store.Consume(
                group.Class == UnitClass.Artillery ? "heavy_ordnance" : "small_arms_ammo",
                1L, ownerId, siteKey);
            long cost = checked(consumedFood.CostMinor + consumedAmmo.CostMinor);
            if (cost > 0L)
            {
                _ledger.Post(ownerId, "inventory", "cash", cost, "combat_resupply", tick);
            }

            home.SupplyLevelBp = ContractMath.Clamp(home.SupplyLevelBp - 100, 0,
                CivisConstants.BasisPointsMax);
            group.SupplyBp = ContractMath.Clamp(
                group.SupplyBp + CombatConstants.ResupplyBpPerTick, 0, CivisConstants.BasisPointsMax);
            group.AmmoBp = ContractMath.Clamp(
                group.AmmoBp + CombatConstants.ResupplyBpPerTick, 0, CivisConstants.BasisPointsMax);
            group.MoraleBp = ContractMath.Clamp(
                group.MoraleBp + CombatConstants.MoraleResupplyBpPerTick, 0,
                CivisConstants.BasisPointsMax);
            tech.Broken = false;
            result.Resupplies++;
            result.ResupplyCashMinor = checked(result.ResupplyCashMinor + cost);
            Events.Add(new CombatEvent("resupply", group.UnitId, home.SiteId, cost > int.MaxValue
                ? int.MaxValue : (int)cost, tick));
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt32("combat_version", 1);
            block.WriteInt32("unit_count", Units.Count);
            int index = 0;
            foreach (var entry in Units)
            {
                block.WriteBlock("cu_" + index, entry.Value.SaveTo);
                index++;
            }

            block.WriteInt32("event_count", Events.Count);
            for (int i = 0; i < Events.Count; i++)
            {
                CombatEvent e = Events[i];
                block.WriteBlock("ce_" + i, b =>
                {
                    b.WriteString("type", e.Type);
                    b.WriteUInt32("unit", e.UnitId);
                    b.WriteUInt32("other", e.OtherId);
                    b.WriteInt32("bp", e.ValueBp);
                    b.WriteInt64("tick", e.Tick);
                });
            }
        }

        public static void LoadFrom(KeyedBlockReader block, LandCombatSystem system)
        {
            if (block == null || system == null)
            {
                throw new ArgumentNullException(block == null ? "block" : "system");
            }

            if (block.GetInt32("combat_version", 0) != 1)
            {
                return;
            }

            system.Units.Clear();
            system.Events.Clear();
            int count = block.GetInt32("unit_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (block.TryGetBlock("cu_" + i, out var ub))
                {
                    var tech = CombatUnitState.LoadFrom(ub);
                    system.Units[tech.UnitId] = tech;
                }
            }

            int eventCount = block.GetInt32("event_count", 0);
            for (int i = 0; i < eventCount; i++)
            {
                if (!block.TryGetBlock("ce_" + i, out var eb))
                {
                    continue;
                }
                system.Events.Add(new CombatEvent(
                    eb.GetString("type"), eb.GetUInt32("unit"), eb.GetUInt32("other"),
                    eb.GetInt32("bp"), eb.GetInt64("tick")));
            }
        }
    }

    /// <summary>Deterministic integer tuning knobs. No floats are stored in saves.</summary>
    public sealed class CombatSettings
    {
        public int ArmorRhaMm = 650;
        public int ArmorEraPanels = 2;
        public int ArmorEraKeMm = 120;
        public int ArmorEraCeMm = 220;
        public int MovementSpeedBp = CivisConstants.BasisPointsMax;
    }
}
