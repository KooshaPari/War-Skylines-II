using System;
using System.Collections.Generic;

namespace Wsii.Civis.Core.Air
{
    /// <summary>
    /// WBS 3.3 deterministic, Unity-free air core. All canonical conserved values
    /// (health/morale/ammo/supply) stay in CivisWorldState.UnitGroupState; AirSortieState adds
    /// only the FSM, route and fire-control counters. Airfields and carriers are physical
    /// basing objects; launch/rearm consume real p1r-style FIFO 'fuel' and 'air_munitions' lots.
    /// Every shot is filtered by AirEngagementPolicy using existing diplomacy/treaty state.
    /// </summary>
    public sealed class AirCombatSystem
    {
        private readonly CivisWorldState _world;
        private readonly CivisStore _store;
        private readonly CivisLedger _ledger;
        private readonly ITerrainFlightAvoidance _flight;

        public readonly SortedDictionary<uint, AirfieldState> Airfields =
            new SortedDictionary<uint, AirfieldState>();
        public readonly SortedDictionary<uint, AirSortieState> Sorties =
            new SortedDictionary<uint, AirSortieState>();
        public readonly SortedDictionary<uint, SamBatteryState> SamBatteries =
            new SortedDictionary<uint, SamBatteryState>();
        public readonly List<AirEvent> Events = new List<AirEvent>();

        public AirSettings Settings { get; private set; }

        public AirCombatSystem(CivisWorldState world, CivisStore store, CivisLedger ledger,
            ITerrainFlightAvoidance flight = null)
        {
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _flight = flight ?? new FlatFlightAvoidance();
            Settings = new AirSettings();
        }

        public void RegisterVendorApi(IAirDefenseRegistrationSink sink)
        {
            AirApi.AddSink(sink);
        }

        public AirDefenseApiWrapper AirApi { get; } = new AirDefenseApiWrapper();

        public void AddAirfield(uint siteId)
        {
            if (!_world.Sites.TryGetValue(siteId, out var site))
            {
                throw new AirException("unknown_site", "unknown site " + siteId);
            }

            if (Airfields.ContainsKey(siteId))
            {
                return;
            }

            AirfieldState field = AirfieldState.FromSite(site);
            Airfields[siteId] = field;
            AirApi.RegisterSam(siteId, field.OwnerPolityId);
        }

        public void AddSamBattery(uint batteryId, uint siteId)
        {
            if (!_world.Sites.TryGetValue(siteId, out var site))
            {
                throw new AirException("unknown_site", "unknown site " + siteId);
            }

            if (SamBatteries.ContainsKey(batteryId))
            {
                return;
            }

            SamBatteries[batteryId] = new SamBatteryState
            {
                BatteryId = batteryId,
                SiteId = siteId,
                OwnerPolityId = site.OwnerPolityId,
                PositionCm = CombatPoint.FromTile(site.Tile)
            };
            AirApi.RegisterSam(siteId, site.OwnerPolityId);
        }

        public void EnsureSortie(uint unitId, UnitOrder mission = UnitOrder.CAP)
        {
            if (!_world.Units.TryGetValue(unitId, out var group))
            {
                throw new AirException("unknown_unit", "unknown unit " + unitId);
            }
            if (group.Domain != Domain.Air)
            {
                throw new AirException("not_air", "unit " + unitId + " is not an aircraft");
            }

            if (!Sorties.ContainsKey(unitId))
            {
                Sorties[unitId] = AirSortieState.FromGroup(group, mission);
                AirApi.RegisterSortie(unitId, group.PolityId);
            }
        }

        /// <summary>Attaches an aircraft to an ICarrierDeck-style basing object supplied by
        /// the navy lane. No navy type or code is referenced here.</summary>
        public void AssignCarrier(uint unitId, ICarrierDeck deck)
        {
            EnsureSortie(unitId);
            if (deck == null)
            {
                throw new AirException("no_carrier", "carrier deck is null");
            }
            if (deck.OwnerPolityId != Sorties[unitId].PolityId)
            {
                throw new AirException("carrier_owner", "carrier belongs to another polity");
            }

            AirSortieState sortie = Sorties[unitId];
            sortie.CarrierUnitId = deck.UnitId;
            sortie.HomeSiteId = 0u;
            sortie.PositionCm = deck.DeckPositionCm;
            sortie.StationCm = deck.DeckPositionCm;
            Sorties[unitId] = sortie;
        }

        public CombatPoint BasingPosition(AirSortieState sortie, ICarrierDeck deck = null)
        {
            if (sortie.IsCarrierBased)
            {
                if (deck == null || deck.UnitId != sortie.CarrierUnitId)
                {
                    throw new AirException("carrier_missing", "carrier deck not available");
                }
                return deck.DeckPositionCm;
            }
            if (_world.Sites.TryGetValue(sortie.HomeSiteId, out var home))
            {
                return CombatPoint.FromTile(home.Tile);
            }
            return sortie.PositionCm;
        }

        public AirTickResult Tick(long tick, IReadOnlyList<AirCommand> commands = null,
            ICarrierDeck deck = null)
        {
            var result = new AirTickResult { Tick = tick };
            if (commands != null)
            {
                for (int i = 0; i < commands.Count; i++)
                {
                    ApplyCommand(commands[i], result, deck);
                }
            }

            uint[] ids = new uint[Sorties.Keys.Count];
            Sorties.Keys.CopyTo(ids, 0);
            for (int i = 0; i < ids.Length; i++)
            {
                if (!_world.Units.TryGetValue(ids[i], out var group))
                {
                    continue;
                }
                EnsureSortieInternal(ids[i], group);
                Advance(ids[i], group, tick, result, deck);
            }

            ResolveSamFire(tick, result);

            // Rearm is physical: landed aircraft consume FIFO fuel/munitions at the base
            // before they become ReadyOnPad again. Runs on the same deterministic tick.
            for (int i = 0; i < ids.Length; i++)
            {
                AutoRearm(ids[i], tick);
            }
            return result;
        }

        private void EnsureSortieInternal(uint unitId, UnitGroupState group)
        {
            if (!Sorties.ContainsKey(unitId))
            {
                Sorties[unitId] = AirSortieState.FromGroup(group, group.Order);
                AirApi.RegisterSortie(unitId, group.PolityId);
            }
        }

        private void ApplyCommand(AirCommand cmd, AirTickResult result, ICarrierDeck deck)
        {
            EnsureSortie(cmd.UnitId);
            AirSortieState sortie = Sorties[cmd.UnitId];

            if (!_world.Units.TryGetValue(cmd.UnitId, out var group))
            {
                return;
            }

            if (cmd.HasStation)
            {
                sortie.StationCm = cmd.HasStation ? cmd.StationCm : sortie.StationCm;
            }
            if (cmd.TargetKind != AirTargetKind.None || cmd.TargetUnitId != 0u ||
                cmd.TargetSiteId != 0u || cmd.TargetBatteryId != 0u)
            {
                sortie.TargetKind = cmd.TargetKind;
                sortie.TargetId = TargetId(cmd);
            }

            if (cmd.Mission != UnitOrder.Hold)
            {
                if (!IsAirMission(cmd.Mission))
                {
                    throw new AirException("bad_mission", "unsupported air mission " + cmd.Mission);
                }
                sortie.Mission = cmd.Mission;
                group.Order = cmd.Mission;
            }

            if (cmd.Launch)
            {
                Launch(cmd.UnitId, group, sortie, cmd.Tick, result, deck);
            }
            if (cmd.ForceRtb && sortie.IsAirborne)
            {
                OrderRtb(cmd.UnitId, sortie, group, cmd.Tick, "forced_rtb", result);
            }

            Sorties[cmd.UnitId] = sortie;
        }

        private static uint TargetId(AirCommand cmd)
        {
            switch (cmd.TargetKind)
            {
                case AirTargetKind.Aircraft: return cmd.TargetUnitId;
                case AirTargetKind.GroundUnit: return cmd.TargetUnitId;
                case AirTargetKind.BaseSite: return cmd.TargetSiteId;
                case AirTargetKind.SamBattery: return cmd.TargetBatteryId;
                default: return 0u;
            }
        }

        public static bool IsAirMission(UnitOrder order)
        {
            return order == UnitOrder.CAP || order == UnitOrder.CAS || order == UnitOrder.SEAD
                || order == UnitOrder.Strike || order == UnitOrder.Recon || order == UnitOrder.RTB;
        }

        private void Launch(uint unitId, UnitGroupState group, AirSortieState sortie, long tick,
            AirTickResult result, ICarrierDeck deck)
        {
            if (sortie.IsAirborne)
            {
                return;
            }
            if (sortie.Phase == AirSortiePhase.Rearming)
            {
                if (tick < sortie.RearmReadyTick)
                {
                    return;
                }
                sortie.Phase = AirSortiePhase.ReadyOnPad;
            }

            if (sortie.IsCarrierBased)
            {
                if (deck == null || deck.UnitId != sortie.CarrierUnitId || !deck.CanLaunchAircraft)
                {
                    throw new AirException("carrier_unavailable", "carrier deck cannot launch");
                }
            }
            else if (!Airfields.TryGetValue(sortie.HomeSiteId, out var field) ||
                !field.CanLaunch(_world, _store))
            {
                throw new AirException("airfield_unavailable", "airfield destroyed or starved");
            }

            CombatPoint basePos = BasingPosition(sortie, deck);
            string owner = "polity:" + sortie.PolityId.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            string location = sortie.IsCarrierBased
                ? "carrier:" + sortie.CarrierUnitId.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
                : "site:" + sortie.HomeSiteId.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);

            CivisConsumeResult fuel = _store.Consume(CivisAirResources.Fuel,
                AirConstants.FuelUnitsPerLaunch, owner, location);
            CivisConsumeResult ammo = _store.Consume(CivisAirResources.AirMunitions,
                AirConstants.MunitionsPerLaunch, owner, location);
            long cost = checked(fuel.CostMinor + ammo.CostMinor);
            if (cost > 0L)
            {
                _ledger.Post(owner, "inventory", "cash", cost, "air_sortie_launch", tick);
            }

            if (_world.Sites.TryGetValue(sortie.HomeSiteId, out var home))
            {
                home.SupplyLevelBp = ContractMath.Clamp(home.SupplyLevelBp - 100, 0,
                    CivisConstants.BasisPointsMax);
            }

            sortie.Phase = AirSortiePhase.Takeoff;
            sortie.PositionCm = basePos;
            sortie.LaunchTick = tick;
            sortie.AirspaceWarningIssued = false;
            sortie.CountermeasureCharges = AirConstants.CountermeasureCharges;
            group.SupplyBp = ContractMath.Clamp(group.SupplyBp + AirConstants.FuelPerLaunchBp, 0,
                CivisConstants.BasisPointsMax);
            group.AmmoBp = ContractMath.Clamp(group.AmmoBp + AirConstants.MunitionsPerLaunchBp, 0,
                CivisConstants.BasisPointsMax);
            group.MoraleBp = ContractMath.Clamp(group.MoraleBp + 500, 0,
                CivisConstants.BasisPointsMax);
            group.Order = sortie.Mission;

            if (!sortie.IsCarrierBased && Airfields.TryGetValue(sortie.HomeSiteId, out var launchField))
            {
                launchField.SortiesLaunched++;
            }
            result.Launches++;
            AirApi.RegisterMunitions(sortie.PolityId);
            Events.Add(new AirEvent("air.launch", unitId, sortie.HomeSiteId,
                (int)CivisConstants.BasisPointsMax, tick));
        }

        private void Advance(uint unitId, UnitGroupState group, long tick, AirTickResult result,
            ICarrierDeck deck)
        {
            AirSortieState sortie = Sorties[unitId];
            if (sortie.Phase == AirSortiePhase.Rearming)
            {
                // AutoRearm() performs physical FIFO consumption and the phase change.
                return;
            }
            if (!sortie.IsAirborne)
            {
                return;
            }

            CombatPoint destination = sortie.Phase == AirSortiePhase.Rtb
                ? BasingPosition(sortie, deck)
                : sortie.StationCm;
            sortie.PositionCm = CombatMath.AdvanceTowards(sortie.PositionCm, destination,
                AirConstants.SortieSpeedCmPerTick);
            long ground = _flight.MinimumAltitudeCm(sortie.PositionCm);
            sortie.AltitudeCm = Math.Max(AirConstants.CruiseAltitudeCm,
                ground + AirConstants.MinAgLCm);

            group.SupplyBp = ContractMath.Clamp(group.SupplyBp - AirConstants.FuelBurnPerTickBp, 0,
                CivisConstants.BasisPointsMax);
            int tx = (int)CombatMath.MulDiv(sortie.PositionCm.XCm, 1L, CombatConstants.TileSizeCm);
            int ty = (int)CombatMath.MulDiv(sortie.PositionCm.YCm, 1L, CombatConstants.TileSizeCm);
            group.Tile = new TileCoord(tx, ty);
            group.WorldPosition = new Vec3(sortie.PositionCm.XCm / 100f,
                sortie.AltitudeCm / 100f, sortie.PositionCm.YCm / 100f);

            if (sortie.Phase == AirSortiePhase.Takeoff)
            {
                sortie.Phase = AirSortiePhase.Ingress;
            }
            if (sortie.Phase == AirSortiePhase.Ingress &&
                sortie.PositionCm.Equals(sortie.StationCm))
            {
                sortie.Phase = AirSortiePhase.OnStation;
            }

            if (sortie.Phase == AirSortiePhase.Rtb)
            {
                if (sortie.PositionCm.Equals(BasingPosition(sortie, deck)))
                {
                    Land(unitId, sortie, group, tick, result, deck);
                }
                Sorties[unitId] = sortie;
                return;
            }

            long rangeFromBase = CombatMath.DistanceCm(sortie.PositionCm,
                BasingPosition(sortie, deck));
            if (group.SupplyBp <= AirConstants.BingoFuelBp ||
                group.AmmoBp <= AirConstants.WinchesterAmmoBp ||
                group.HealthBp <= AirConstants.HeavyDamageBp ||
                group.MoraleBp < CivisConstants.MoraleBreakThresholdBp ||
                rangeFromBase > AirConstants.MissionRangeCm ||
                ForcePeaceActive(sortie.PolityId, tick))
            {
                OrderRtb(unitId, sortie, group, tick, "rtb", result);
                Sorties[unitId] = sortie;
                return;
            }

            if (sortie.Phase == AirSortiePhase.OnStation)
            {
                ExecuteMission(unitId, sortie, group, tick, result);
            }
            Sorties[unitId] = sortie;
        }

        private bool ForcePeaceActive(uint polityId, long tick)
        {
            foreach (var relation in _world.Relations.Values)
            {
                if (!relation.Pair.Contains(polityId))
                {
                    continue;
                }
                foreach (var treaty in relation.Treaties)
                {
                    if (treaty.Type == TreatyType.Peace && treaty.Status == TreatyStatus.Active
                        && tick >= treaty.SignedTick)
                    {
                        return true;
                    }
                }
            }
            return false;
        }

        private void ExecuteMission(uint unitId, AirSortieState sortie, UnitGroupState group,
            long tick, AirTickResult result)
        {
            switch (sortie.Mission)
            {
                case UnitOrder.CAP:
                    CapIntercept(unitId, sortie, group, tick, result);
                    break;
                case UnitOrder.CAS:
                    GroundStrike(unitId, sortie, group, tick, AirTargetKind.GroundUnit,
                        AirConstants.AirToGroundDamageBp, "cas", result);
                    break;
                case UnitOrder.SEAD:
                    SeadStrike(unitId, sortie, group, tick, result);
                    break;
                case UnitOrder.Strike:
                    SiteStrike(unitId, sortie, group, tick, result);
                    break;
                case UnitOrder.Recon:
                    if (tick - sortie.LastFireTick >= 8L)
                    {
                        sortie.LastFireTick = tick;
                        result.ReconSweeps++;
                        Events.Add(new AirEvent("recon.sweep", unitId, 0u,
                            CivisConstants.BasisPointsMax, tick));
                    }
                    break;
            }
        }

        private void CapIntercept(uint unitId, AirSortieState sortie, UnitGroupState group,
            long tick, AirTickResult result)
        {
            uint[] ids = new uint[Sorties.Keys.Count];
            Sorties.Keys.CopyTo(ids, 0);
            for (int i = 0; i < ids.Length; i++)
            {
                uint foeId = ids[i];
                if (foeId == unitId || !Sorties.TryGetValue(foeId, out var foe) ||
                    !foe.IsAirborne || foe.PolityId == sortie.PolityId)
                {
                    continue;
                }
                if (CombatMath.DistanceCm(sortie.PositionCm, foe.PositionCm) >
                    AirConstants.CapInterceptRangeCm)
                {
                    continue;
                }
                if (!AirEngagementPolicy.MayEngage(AirEngagementPolicy.Decide(
                    _world, sortie.PolityId, foe.PolityId, tick)))
                {
                    continue;
                }
                if (tick - sortie.LastFireTick < 4L || group.AmmoBp < AirConstants.WinchesterAmmoBp)
                {
                    return;
                }

                sortie.LastFireTick = tick;
                group.AmmoBp = ContractMath.Clamp(group.AmmoBp - 100, 0,
                    CivisConstants.BasisPointsMax);
                if (_world.Units.TryGetValue(foeId, out var foeGroup))
                {
                    foeGroup.HealthBp = ContractMath.Clamp(foeGroup.HealthBp -
                        AirConstants.AirToAirDamageBp, 0, CivisConstants.BasisPointsMax);
                    foeGroup.MoraleBp = ContractMath.Clamp(foeGroup.MoraleBp -
                        AirConstants.MoraleHitBp, 0, CivisConstants.BasisPointsMax);
                }
                result.CapIntercepts++;
                Events.Add(new AirEvent("cap.intercept", unitId, foeId,
                    AirConstants.AirToAirDamageBp, tick));
                return;
            }
        }

        private void GroundStrike(uint unitId, AirSortieState sortie, UnitGroupState group,
            long tick, AirTargetKind kind, int damage, string eventType, AirTickResult result)
        {
            if (sortie.TargetKind != kind || sortie.TargetId == 0u)
            {
                return;
            }
            if (!_world.Units.TryGetValue(sortie.TargetId, out var target))
            {
                return;
            }
            if (target.Domain == Domain.Air || target.PolityId == sortie.PolityId)
            {
                return;
            }
            if (CombatMath.DistanceCm(sortie.PositionCm, CombatPoint.FromTile(target.Tile)) >
                AirConstants.CasAttackRangeCm)
            {
                return;
            }
            if (!AirEngagementPolicy.MayEngage(AirEngagementPolicy.Decide(
                _world, sortie.PolityId, target.PolityId, tick)))
            {
                return;
            }
            if (tick - sortie.LastFireTick < 4L || group.AmmoBp < AirConstants.WinchesterAmmoBp)
            {
                return;
            }

            sortie.LastFireTick = tick;
            group.AmmoBp = ContractMath.Clamp(group.AmmoBp - 200, 0,
                CivisConstants.BasisPointsMax);
            target.HealthBp = ContractMath.Clamp(target.HealthBp - damage, 0,
                CivisConstants.BasisPointsMax);
            target.MoraleBp = ContractMath.Clamp(target.MoraleBp - AirConstants.MoraleHitBp, 0,
                CivisConstants.BasisPointsMax);
            if (target.MoraleBp < CivisConstants.MoraleBreakThresholdBp &&
                target.Order != UnitOrder.RTB)
            {
                target.Order = UnitOrder.RTB;
            }
            result.CasStrikes++;
            Events.Add(new AirEvent(eventType, unitId, sortie.TargetId, damage, tick));
        }

        private void SeadStrike(uint unitId, AirSortieState sortie, UnitGroupState group,
            long tick, AirTickResult result)
        {
            if (sortie.TargetKind != AirTargetKind.SamBattery || sortie.TargetId == 0u)
            {
                return;
            }
            if (!SamBatteries.TryGetValue(sortie.TargetId, out var battery))
            {
                return;
            }
            if (battery.OwnerPolityId == sortie.PolityId ||
                CombatMath.DistanceCm(sortie.PositionCm, battery.PositionCm) >
                    AirConstants.CasAttackRangeCm)
            {
                return;
            }
            if (!AirEngagementPolicy.MayEngage(AirEngagementPolicy.Decide(
                _world, sortie.PolityId, battery.OwnerPolityId, tick)))
            {
                return;
            }
            if (tick - sortie.LastFireTick < 8L || group.AmmoBp < AirConstants.WinchesterAmmoBp)
            {
                return;
            }

            sortie.LastFireTick = tick;
            group.AmmoBp = ContractMath.Clamp(group.AmmoBp - 300, 0,
                CivisConstants.BasisPointsMax);
            battery.AmmoBp = ContractMath.Clamp(battery.AmmoBp - AirConstants.SeadDamageBp, 0,
                CivisConstants.BasisPointsMax);
            battery.RadarDownUntilTick = tick + AirConstants.SeadRadarDownTicks;
            result.SeadStrikes++;
            Events.Add(new AirEvent("sead.strike", unitId, battery.BatteryId,
                AirConstants.SeadDamageBp, tick));
        }

        private void SiteStrike(uint unitId, AirSortieState sortie, UnitGroupState group,
            long tick, AirTickResult result)
        {
            if (sortie.TargetKind != AirTargetKind.BaseSite || sortie.TargetId == 0u)
            {
                return;
            }
            if (!_world.Sites.TryGetValue(sortie.TargetId, out var site) ||
                site.OwnerPolityId == sortie.PolityId ||
                CombatMath.DistanceCm(sortie.PositionCm, CombatPoint.FromTile(site.Tile)) >
                    AirConstants.CasAttackRangeCm)
            {
                return;
            }
            if (!AirEngagementPolicy.MayEngage(AirEngagementPolicy.Decide(
                _world, sortie.PolityId, site.OwnerPolityId, tick)))
            {
                return;
            }
            if (tick - sortie.LastFireTick < 8L || group.AmmoBp < AirConstants.WinchesterAmmoBp)
            {
                return;
            }

            sortie.LastFireTick = tick;
            group.AmmoBp = ContractMath.Clamp(group.AmmoBp - 400, 0,
                CivisConstants.BasisPointsMax);
            site.HealthBp = ContractMath.Clamp(site.HealthBp - AirConstants.StrikeDamageBp, 0,
                site.MaxHealth);
            result.SiteStrikes++;
            Events.Add(new AirEvent("strike.site", unitId, site.SiteId,
                AirConstants.StrikeDamageBp, tick));
        }

        private void ResolveSamFire(long tick, AirTickResult result)
        {
            uint[] batteries = new uint[SamBatteries.Keys.Count];
            SamBatteries.Keys.CopyTo(batteries, 0);
            uint[] sortieIds = new uint[Sorties.Keys.Count];
            Sorties.Keys.CopyTo(sortieIds, 0);

            for (int b = 0; b < batteries.Length; b++)
            {
                SamBatteryState battery = SamBatteries[batteries[b]];
                if (battery.AmmoBp < AirConstants.SamAmmoPerShotBp ||
                    !battery.RadarActive(tick) ||
                    tick - battery.LastFireTick < AirConstants.SamCooldownTicks ||
                    _world.Sites.TryGetValue(battery.SiteId, out var site) && site.HealthBp <= 0)
                {
                    continue;
                }

                for (int s = 0; s < sortieIds.Length; s++)
                {
                    AirSortieState sortie = Sorties[sortieIds[s]];
                    if (!sortie.IsAirborne || sortie.PolityId == battery.OwnerPolityId ||
                        CombatMath.DistanceCm(battery.PositionCm, sortie.PositionCm) >
                            AirConstants.SamEngagementRangeCm)
                    {
                        continue;
                    }

                    AirRoeAction roe = AirEngagementPolicy.Decide(_world, battery.OwnerPolityId,
                        sortie.PolityId, tick);
                    if (roe == AirRoeAction.Warn || (roe == AirRoeAction.Engage &&
                        CombatMath.DistanceCm(battery.PositionCm, sortie.PositionCm) <=
                            AirConstants.CountermeasureWarnRangeCm && !sortie.AirspaceWarningIssued))
                    {
                        sortie.AirspaceWarningIssued = true;
                        Sorties[sortieIds[s]] = sortie;
                        result.AirspaceWarnings++;
                        if (Airfields.TryGetValue(battery.SiteId, out var field))
                        {
                            field.RadarWarnings++;
                        }
                        Events.Add(new AirEvent("sam.radar_warning", sortie.UnitId,
                            battery.BatteryId, 0, tick));
                    }
                    if (!AirEngagementPolicy.MayEngage(roe))
                    {
                        continue;
                    }

                    battery.LastFireTick = tick;
                    battery.AmmoBp = ContractMath.Clamp(battery.AmmoBp -
                        AirConstants.SamAmmoPerShotBp, 0, CivisConstants.BasisPointsMax);
                    battery.ShotsFired++;
                    result.SamShots++;
                    Events.Add(new AirEvent("sam.launch", sortie.UnitId, battery.BatteryId,
                        AirConstants.SamDamageBp, tick));

                    bool defended = DeployCountermeasure(sortieIds[s], sortie, tick, result);
                    if (defended)
                    {
                        SamBatteries[batteries[b]] = battery;
                        break;
                    }

                    if (_world.Units.TryGetValue(sortie.UnitId, out var group))
                    {
                        group.HealthBp = ContractMath.Clamp(group.HealthBp -
                            AirConstants.SamDamageBp, 0, CivisConstants.BasisPointsMax);
                        group.MoraleBp = ContractMath.Clamp(group.MoraleBp -
                            AirConstants.MoraleHitBp, 0, CivisConstants.BasisPointsMax);
                    }
                    Sorties[sortieIds[s]] = sortie;
                    Events.Add(new AirEvent("sam.hit", sortie.UnitId, battery.BatteryId,
                        AirConstants.SamDamageBp, tick));
                    SamBatteries[batteries[b]] = battery;
                    break;
                }
            }
        }

        private bool DeployCountermeasure(uint unitId, AirSortieState sortie, long tick,
            AirTickResult result)
        {
            if (sortie.CountermeasureCharges <= 0 || tick - sortie.LastCountermeasureTick < 4L)
            {
                return false;
            }

            int previous = AirConstants.CountermeasureCharges - sortie.CountermeasureCharges;
            sortie.CountermeasureCharges--;
            sortie.LastCountermeasureTick = tick;
            result.Countermeasures++;
            bool success = AirEngagementPolicy.CountermeasureSucceeds(
                sortie.Class, tick, previous);
            Events.Add(new AirEvent(success ? "air.cm_decoy" : "air.cm_failed",
                unitId, 0u, success ? 1 : 0, tick));
            return success;
        }

        private void OrderRtb(uint unitId, AirSortieState sortie, UnitGroupState group, long tick,
            string reason, AirTickResult result)
        {
            sortie.Phase = AirSortiePhase.Rtb;
            sortie.TargetKind = AirTargetKind.None;
            sortie.TargetId = 0u;
            group.Order = UnitOrder.RTB;
            result.RtbOrders++;
            Events.Add(new AirEvent("air." + reason, unitId, sortie.HomeSiteId, 0, tick));
        }

        private void Land(uint unitId, AirSortieState sortie, UnitGroupState group, long tick,
            AirTickResult result, ICarrierDeck deck)
        {
            sortie.Phase = AirSortiePhase.Landed;
            if (sortie.IsCarrierBased)
            {
                if (deck == null || !deck.CanRecoverAircraft)
                {
                    return;
                }
            }
            else if (!Airfields.TryGetValue(sortie.HomeSiteId, out var field))
            {
                return;
            }
            else
            {
                field.SortiesRecovered++;
            }

            CombatPoint basePos = BasingPosition(sortie, deck);
            sortie.PositionCm = basePos;
            group.Tile = new TileCoord((int)CombatMath.MulDiv(basePos.XCm, 1L,
                CombatConstants.TileSizeCm), (int)CombatMath.MulDiv(basePos.YCm, 1L,
                CombatConstants.TileSizeCm));
            group.Order = UnitOrder.Hold;
            sortie.RearmReadyTick = tick + AirConstants.RearmTicks;
            sortie.Phase = AirSortiePhase.Rearming;
            Events.Add(new AirEvent("air.land", unitId, sortie.HomeSiteId, 0, tick));
        }

        public void AutoRearm(uint unitId, long tick)
        {
            if (!Sorties.TryGetValue(unitId, out var sortie) ||
                sortie.Phase != AirSortiePhase.Rearming || tick < sortie.RearmReadyTick)
            {
                return;
            }
            if (!_world.Units.TryGetValue(unitId, out var group))
            {
                return;
            }

            string owner = "polity:" + sortie.PolityId.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
            string location = sortie.IsCarrierBased
                ? "carrier:" + sortie.CarrierUnitId.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
                : "site:" + sortie.HomeSiteId.ToString(
                    System.Globalization.CultureInfo.InvariantCulture);
            if (_store.Available(CivisAirResources.Fuel, owner, location) <
                    AirConstants.FuelUnitsPerLaunch ||
                _store.Available(CivisAirResources.AirMunitions, owner, location) <
                    AirConstants.MunitionsPerLaunch)
            {
                return;
            }

            CivisConsumeResult fuel = _store.Consume(CivisAirResources.Fuel,
                AirConstants.FuelUnitsPerLaunch, owner, location);
            CivisConsumeResult ammo = _store.Consume(CivisAirResources.AirMunitions,
                AirConstants.MunitionsPerLaunch, owner, location);
            long cost = checked(fuel.CostMinor + ammo.CostMinor);
            if (cost > 0L)
            {
                _ledger.Post(owner, "inventory", "cash", cost, "air_rearm", tick);
            }

            group.AmmoBp = CivisConstants.BasisPointsMax;
            group.SupplyBp = CivisConstants.BasisPointsMax;
            group.MoraleBp = CivisConstants.BasisPointsMax;
            sortie.Phase = AirSortiePhase.ReadyOnPad;
            sortie.CountermeasureCharges = AirConstants.CountermeasureCharges;
            sortie.RearmReadyTick = -1L;
            Sorties[unitId] = sortie;
            Events.Add(new AirEvent("air.rearm", unitId, sortie.HomeSiteId,
                CivisConstants.BasisPointsMax, tick));
        }

        public void SaveTo(KeyedBlockWriter block)
        {
            block.WriteInt32("air_version", AirConstants.SaveVersion);
            block.WriteInt32("airfield_count", Airfields.Count);
            int i = 0;
            foreach (var field in Airfields.Values)
            {
                block.WriteBlock("af_" + i, field.SaveTo);
                i++;
            }

            block.WriteInt32("sortie_count", Sorties.Count);
            i = 0;
            foreach (var sortie in Sorties.Values)
            {
                block.WriteBlock("as_" + i, sortie.SaveTo);
                i++;
            }

            block.WriteInt32("sam_count", SamBatteries.Count);
            i = 0;
            foreach (var battery in SamBatteries.Values)
            {
                block.WriteBlock("ab_" + i, battery.SaveTo);
                i++;
            }

            block.WriteInt32("event_count", Events.Count);
            for (i = 0; i < Events.Count; i++)
            {
                AirEvent e = Events[i];
                block.WriteBlock("ae_" + i, b =>
                {
                    b.WriteString("type", e.Type);
                    b.WriteUInt32("unit", e.UnitId);
                    b.WriteUInt32("other", e.OtherId);
                    b.WriteInt32("bp", e.ValueBp);
                    b.WriteInt64("tick", e.Tick);
                });
            }
        }

        public static void LoadFrom(KeyedBlockReader block, AirCombatSystem system)
        {
            if (block == null || system == null)
            {
                throw new ArgumentNullException(block == null ? "block" : "system");
            }
            if (block.GetInt32("air_version", 0) != AirConstants.SaveVersion)
            {
                return;
            }

            system.Airfields.Clear();
            system.Sorties.Clear();
            system.SamBatteries.Clear();
            system.Events.Clear();

            int count = block.GetInt32("airfield_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (block.TryGetBlock("af_" + i, out var b))
                {
                    AirfieldState field = AirfieldState.LoadFrom(b);
                    system.Airfields[field.SiteId] = field;
                }
            }
            count = block.GetInt32("sortie_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (block.TryGetBlock("as_" + i, out var b))
                {
                    AirSortieState sortie = AirSortieState.LoadFrom(b);
                    system.Sorties[sortie.UnitId] = sortie;
                    system.AirApi.RegisterSortie(sortie.UnitId, sortie.PolityId);
                }
            }
            count = block.GetInt32("sam_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (block.TryGetBlock("ab_" + i, out var b))
                {
                    SamBatteryState battery = SamBatteryState.LoadFrom(b);
                    system.SamBatteries[battery.BatteryId] = battery;
                }
            }
            count = block.GetInt32("event_count", 0);
            for (int i = 0; i < count; i++)
            {
                if (block.TryGetBlock("ae_" + i, out var b))
                {
                    system.Events.Add(new AirEvent(b.GetString("type"), b.GetUInt32("unit"),
                        b.GetUInt32("other"), b.GetInt32("bp"), b.GetInt64("tick")));
                }
            }
        }
    }

    /// <summary>Deterministic integer tuning knobs, no floats in saves.</summary>
    public sealed class AirSettings
    {
        public int LaunchCostScaleBp = CivisConstants.BasisPointsMax;
    }
}
