using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Wsii.Civis.Core.Naval;

namespace Wsii.Civis.Core
{
    public sealed class PolityState
    {
        public uint PolityId;
        public string Name = string.Empty;
        public PolityType Type;
        public uint HqSiteId;
        public long TreasuryMinor;
        public int AggressionBp;
        public int LegitimacyMilli = 800;
        public int GlobalStanding; // BREACH_REPUTATION_PENALTY applies here as well as pairwise standing
        public int UnrestMilli = 100;
        public int CohesionMilli = 800;
        public string ColorHex = "#2B6CB0";
        public PolityFlags Flags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled;
        public uint CultureSeed = 20261121;
        public readonly SortedSet<TileCoord> OwnedTiles = new SortedSet<TileCoord>();
    }

    public sealed class BaseSiteState
    {
        public uint SiteId;
        public string Name = string.Empty;
        public SiteType Type;
        public uint OwnerPolityId;
        public TileCoord Tile;
        public Vec3 WorldPosition;
        public int HealthBp = CivisConstants.BasisPointsMax;
        public int MaxHealth = 10000;
        public int SupplyLevelBp = 8000;
        public int CaptureProgressBp = CivisConstants.BasisPointsMax;
        public uint CapturingPolityId = uint.MaxValue;
        public byte GarrisonCap = 8;
        public string PrefabId = "cs2:CityHall01";
    }

    public sealed class TreatyRecord
    {
        public uint TreatyId;
        public TreatyType Type;
        public TreatyStatus Status = TreatyStatus.Active;
        public long SignedTick;
        public long ExpirationTick = -1;
        public int TradeRatioLoBp = 5000;
        public int TradeRatioHiBp = 5000;
        public int TariffBp;
        public long TributeMinorPerCycle;
        public int CycleTicks;
        public bool MilitaryAccess;
        public bool CivilianTransit;
        public bool AirspaceAccess;
        public bool RadarSharing;
        public bool MutualDefense;
    }

    public sealed class DiplomaticRelationState
    {
        public PolityPair Pair;
        public DiplomaticState State = DiplomaticState.Cooperative;
        public int Standing;
        public int BorderTensionMilli;
        public long LastUpdatedTick;
        public long LastCadenceTick;
        public int WarscoreBp;
        public uint WarGoalInitiatorId;
        public long TradeVolumeDeliveredMinor;
        public CasusBelli ActiveCasusBelli = CasusBelli.None;
        public WarGoalType ActiveWarGoal = WarGoalType.None;
        public uint WarGoalTargetSiteId;
        public uint WarGoalInitiatorPolityId = uint.MaxValue;
        public readonly List<TreatyRecord> Treaties = new List<TreatyRecord>();
    }

    public sealed class UnitGroupState
    {
        public uint UnitId;
        public uint PolityId;
        public Domain Domain;
        public UnitClass Class;
        public string ArchetypeId = "civis.land.infantry_platoon_v1";
        public uint HomeSiteId;
        public TileCoord Tile;
        public Vec3 WorldPosition;
        public int HealthBp = CivisConstants.BasisPointsMax;
        public int MoraleBp = CivisConstants.BasisPointsMax;
        public int AmmoBp = CivisConstants.BasisPointsMax;
        public int SupplyBp = CivisConstants.BasisPointsMax;
        public UnitOrder Order = UnitOrder.Hold;
        public byte SubEntityCount = 8;
        public byte ActiveSubEntities = 8;
        public uint EmbarkedUnitId;
    }

    /// <summary>
    /// Authoritative, zero-Unity continuous Civis world state supporting deterministic execution,
    /// double-entry ledger invariants, keyed persistence, and live HTTP test inspection.
    /// </summary>
    public sealed class CivisWorldState
    {
        public string CityId
        {
            get { return Commands.ExpectedCityId; }
            set { Commands.ExpectedCityId = value; }
        }

        public long CurrentTick { get; set; }

        // Folded-in main slice scaling/convoy state (canonical core types remain authoritative).
        public float WorldSizeMeters { get; set; } = 14336f;
        public int GridDimension { get; set; } = 23;
        public uint NextConvoyId { get; private set; } = 7000;
        public readonly SortedDictionary<uint, SliceConvoyState> Convoys =
            new SortedDictionary<uint, SliceConvoyState>();
        public readonly RouteNetwork Routes = new RouteNetwork();

        public uint AllocateConvoyId()
        {
            while (Convoys.ContainsKey(NextConvoyId)) NextConvoyId++;
            return NextConvoyId++;
        }

        public uint AllocateTreatyId()
        {
            while (HasTreatyId(NextTreatyId))
            {
                NextTreatyId++;
            }

            return NextTreatyId++;
        }

        private bool HasTreatyId(uint treatyId)
        {
            foreach (var rel in Relations.Values)
            {
                for (int i = 0; i < rel.Treaties.Count; i++)
                {
                    if (rel.Treaties[i].TreatyId == treatyId)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public void AssertAllInvariants()
        {
            Ledger.AssertInvariants();
            foreach (uint pid in Polities.Keys)
            {
                string ownerKey = "polity:" + pid;
                long bookInv = Ledger.Balance(ownerKey, "inventory");
                long lotInv = Inventory == null ? 0L : Inventory.ValueMinor(ownerKey);
                if (bookInv != lotInv)
                {
                    throw new LedgerException(
                        "Book-to-lot inventory mismatch for " + ownerKey + ": ledger=" + bookInv + " lots=" + lotInv);
                }
            }
        }

        public TileGrid GetTileGrid() { return new TileGrid(WorldSizeMeters, GridDimension); }

        public uint NextPolityId { get; private set; } = 1;
        public uint NextSiteId { get; private set; } = 100;
        public uint NextTreatyId { get; private set; } = 1000;
        public uint NextUnitId { get; private set; } = 5000;

        public readonly SortedDictionary<uint, PolityState> Polities = new SortedDictionary<uint, PolityState>();
        public readonly SortedDictionary<uint, BaseSiteState> Sites = new SortedDictionary<uint, BaseSiteState>();
        public readonly SortedDictionary<PolityPair, DiplomaticRelationState> Relations =
            new SortedDictionary<PolityPair, DiplomaticRelationState>();
        public readonly SortedDictionary<uint, UnitGroupState> Units = new SortedDictionary<uint, UnitGroupState>();
        public readonly List<string> Events = new List<string>();

        public readonly CivisLedger Ledger = new CivisLedger();
        public readonly CivisCommandLedger Commands = new CivisCommandLedger();

        /// <summary>Optional WBS 3.1 combat runtime. The Mod host attaches real terrain/cover
        /// adapters; headless tests use the deterministic defaults from Load().</summary>
        public LandCombatSystem Combat { get; private set; }
        public CivisStore Inventory { get; private set; }

        /// <summary>Optional WBS 3.2 naval runtime in its own namespace. The Mod host attaches
        /// real WaterSystem/TerrainSystem adapters; headless tests use the deterministic fields.
        /// Air (WBS 3.3) owns its own runtime; this lane only exposes basing/ROE hooks.</summary>
        public NavalCombatSystem Navy { get; private set; }

        /// <summary>Optional WBS 3.3 air runtime, attached by the Mod or headless tests.</summary>
        public Air.AirCombatSystem Air { get; private set; }

        public Air.AirCombatSystem AttachAir(Air.ITerrainFlightAvoidance flight = null)
        {
            if (Inventory == null)
            {
                Inventory = new CivisStore(new CivisGoodsCatalog());
            }
            if (Air == null)
            {
                Air = new Air.AirCombatSystem(this, Inventory, Ledger, flight);
            }
            return Air;
        }

        public LandCombatSystem AttachCombat(ITerrainHeightField terrain,
            IUrbanCoverSampler cover, CivisStore inventory)
        {
            Inventory = inventory ?? new CivisStore(new CivisGoodsCatalog());
            Combat = new LandCombatSystem(this, terrain ?? new FlatTerrainHeightField(),
                cover ?? new NoUrbanCoverSampler(), Inventory, Ledger);
            return Combat;
        }

        public NavalCombatSystem AttachNavy(WaterNavGrid grid, CivisStore inventory)
        {
            Navy = new NavalCombatSystem(this, grid ?? WaterNavGrid.Default(),
                inventory ?? Inventory ?? new CivisStore(new CivisGoodsCatalog()), Ledger);
            return Navy;
        }

        public CivisWorldState()
        {
            EnsurePlayerPolitySeeded();
        }

        public void EnsurePlayerPolitySeeded()
        {
            if (Polities.ContainsKey(0))
            {
                return;
            }

            var player = new PolityState
            {
                PolityId = 0,
                Name = "Player Metropolis",
                Type = PolityType.Player,
                HqSiteId = 100,
                TreasuryMinor = 100000000,
                AggressionBp = 2500,
                Flags = PolityFlags.TradeEnabled
            };
            player.OwnedTiles.Add(new TileCoord(11, 11));
            Polities[0] = player;

            Sites[100] = new BaseSiteState
            {
                SiteId = 100,
                Name = "Player Main HQ",
                Type = SiteType.MainHQ,
                OwnerPolityId = 0,
                Tile = new TileCoord(11, 11),
                PrefabId = "cs2:CityHall01"
            };
            NextSiteId = 101;
            Ledger.Post("polity:0", "cash", "opening_equity", player.TreasuryMinor, "genesis", 0);

            // Folded in from main: physical genesis stock at Player HQ so slice-2 convoy tests
            // have real lots to consume. Canonical CivisStore remains the inventory authority.
            if (Inventory == null)
            {
                Inventory = new CivisStore(new CivisGoodsCatalog());
            }
            Inventory.Add("polity:0", "site:100", "site:100", "food", 100, 1200, 0);
            Inventory.Add("polity:0", "site:100", "site:100", "small_arms_ammo", 100, 2500, 0);
            Ledger.Post("polity:0", "inventory", "opening_equity", 370000, "genesis_stock", 0);
            Sites[100].SupplyLevelBp = Inventory.ComputeSiteSupplyLevelBp(100);
        }

        public DiplomaticRelationState GetOrCreateRelation(uint a, uint b)
        {
            var pair = new PolityPair(a, b);
            if (Relations.TryGetValue(pair, out var rel))
            {
                return rel;
            }

            bool hasRaider =
                (Polities.TryGetValue(a, out var pa) && pa.Type == PolityType.Raider)
                || (Polities.TryGetValue(b, out var pb) && pb.Type == PolityType.Raider);

            rel = new DiplomaticRelationState
            {
                Pair = pair,
                State = hasRaider ? DiplomaticState.ActiveConflict : DiplomaticState.Cooperative,
                Standing = hasRaider ? -600 : 0,
                LastUpdatedTick = CurrentTick,
                ActiveCasusBelli = hasRaider ? CasusBelli.RetaliationStrike : CasusBelli.None
            };
            Relations[pair] = rel;
            return rel;
        }

        public CommandAdmissionResult AdmitAndApply(CivisCommandEnvelope cmd)
        {
            var admission = Commands.Admit(cmd, CurrentTick);
            if (admission.Status != CommandAdmissionStatus.Accepted)
            {
                return admission;
            }

            switch (cmd.Type)
            {
                case "god.spawn_polity":
                    ApplySpawnPolity(cmd);
                    break;
                case "god.place_base_site":
                    ApplyPlaceBaseSite(cmd);
                    break;
                case "god.paint_tile":
                    ApplyPaintTile(cmd);
                    break;
                case "god.spawn_unit":
                    ApplySpawnUnit(cmd);
                    break;
                case "god.whisper_of_war":
                    ApplyWhisperOfWar(cmd);
                    break;
                case "god.force_peace":
                    ApplyForcePeace(cmd);
                    break;
                case "god.trigger_rebellion":
                    ApplyTriggerRebellion(cmd);
                    break;
                case "god.set_relation":
                    ApplySetRelation(cmd);
                    break;
                case "god.set_polity_flags":
                    ApplySetPolityFlags(cmd);
                    break;
                case "diplomacy.propose_treaty":
                    ApplySignTreaty(cmd);
                    break;
                case "diplomacy.declare_war":
                    ApplyDeclareWar(cmd, CasusBelli.TerritorialDispute);
                    break;
                case "diplomacy.set_warscore":
                    ApplySetWarscore(cmd);
                    break;
                case "logistics.record_trade_delivery":
                    ApplyRecordTradeDelivery(cmd);
                    break;
                case "diplomacy.negotiate_peace":
                    // Folded in from main: war-goal peace resolves and transfers territory;
                    // plain peace keeps canonical ForcePeace semantics.
                    if (cmd.WarGoalType != WarGoalType.None)
                    {
                        DiplomacyEngine.ResolveWarGoalAndSignPeace(this, cmd.SourcePolityId,
                            cmd.TargetPolityId, cmd.WarGoalType, cmd.SiteId);
                    }
                    else
                    {
                        ApplyForcePeace(cmd);
                    }
                    break;
                case "unit.issue_order":
                    if (Units.TryGetValue(cmd.UnitId, out var unit))
                    {
                        unit.Order = cmd.Order;
                    }
                    break;
            }

            return admission;
        }

        private void ApplySpawnPolity(CivisCommandEnvelope cmd)
        {
            uint pid = cmd.SourcePolityId != 0 ? cmd.SourcePolityId : NextPolityId++;
            while (Polities.ContainsKey(pid))
            {
                pid = NextPolityId++;
            }

            if (pid >= NextPolityId)
            {
                NextPolityId = pid + 1;
            }

            uint siteId = cmd.SiteId != 0 ? cmd.SiteId : NextSiteId++;
            while (Sites.ContainsKey(siteId))
            {
                siteId = NextSiteId++;
            }

            if (siteId >= NextSiteId)
            {
                NextSiteId = siteId + 1;
            }

            var tile = new TileCoord(cmd.TileX, cmd.TileY);
            var polity = new PolityState
            {
                PolityId = pid,
                Name = string.IsNullOrWhiteSpace(cmd.Name) ? "Polity-" + pid : cmd.Name,
                Type = cmd.PolityType,
                HqSiteId = siteId,
                TreasuryMinor = cmd.TreasuryMinor > 0 ? cmd.TreasuryMinor : 50000000,
                AggressionBp = ContractMath.Clamp(cmd.AggressionBp, 0, CivisConstants.BasisPointsMax),
                Flags = cmd.PolityFlags
            };
            polity.OwnedTiles.Add(tile);
            Polities[pid] = polity;

            Sites[siteId] = new BaseSiteState
            {
                SiteId = siteId,
                Name = polity.Name + " HQ",
                Type = cmd.PolityType == PolityType.Raider ? SiteType.RaiderCamp : SiteType.MainHQ,
                OwnerPolityId = pid,
                Tile = tile,
                PrefabId = string.IsNullOrWhiteSpace(cmd.PrefabId) ? "cs2:IndustrialManufacturing01" : cmd.PrefabId
            };

            Ledger.Post("polity:" + pid, "cash", "opening_equity", polity.TreasuryMinor, "spawn_polity", CurrentTick);

            foreach (uint otherId in Polities.Keys)
            {
                if (otherId != pid)
                {
                    GetOrCreateRelation(pid, otherId);
                }
            }
        }

        private void ApplyPlaceBaseSite(CivisCommandEnvelope cmd)
        {
            if (!Polities.TryGetValue(cmd.SourcePolityId, out var owner))
            {
                return;
            }

            uint siteId = cmd.SiteId != 0 ? cmd.SiteId : NextSiteId++;
            while (Sites.ContainsKey(siteId))
            {
                siteId = NextSiteId++;
            }

            if (siteId >= NextSiteId)
            {
                NextSiteId = siteId + 1;
            }

            var tile = new TileCoord(cmd.TileX, cmd.TileY);
            owner.OwnedTiles.Add(tile);
            Sites[siteId] = new BaseSiteState
            {
                SiteId = siteId,
                Name = string.IsNullOrWhiteSpace(cmd.Name) ? cmd.SiteType + "-" + siteId : cmd.Name,
                Type = cmd.SiteType,
                OwnerPolityId = owner.PolityId,
                Tile = tile,
                PrefabId = string.IsNullOrWhiteSpace(cmd.PrefabId) ? "civis:BaseSite01" : cmd.PrefabId
            };
        }

        private void ApplyPaintTile(CivisCommandEnvelope cmd)
        {
            var tile = new TileCoord(cmd.TileX, cmd.TileY);
            foreach (var p in Polities.Values)
            {
                p.OwnedTiles.Remove(tile);
            }

            if (Polities.TryGetValue(cmd.TargetPolityId, out var owner))
            {
                owner.OwnedTiles.Add(tile);
            }
        }

        private void ApplySpawnUnit(CivisCommandEnvelope cmd)
        {
            if (!Polities.ContainsKey(cmd.SourcePolityId))
            {
                return;
            }

            uint uid = cmd.UnitId != 0 ? cmd.UnitId : NextUnitId++;
            while (Units.ContainsKey(uid))
            {
                uid = NextUnitId++;
            }

            if (uid >= NextUnitId)
            {
                NextUnitId = uid + 1;
            }

            uint homeSite = cmd.SiteId;
            if (homeSite == 0 && Polities.TryGetValue(cmd.SourcePolityId, out var polity))
            {
                homeSite = polity.HqSiteId;
            }

            Units[uid] = new UnitGroupState
            {
                UnitId = uid,
                PolityId = cmd.SourcePolityId,
                Domain = InferDomain(cmd.UnitClass),
                Class = cmd.UnitClass,
                HomeSiteId = homeSite,
                Tile = new TileCoord(cmd.TileX, cmd.TileY),
                Order = cmd.Order
            };
        }

        private void ApplyWhisperOfWar(CivisCommandEnvelope cmd)
        {
            if (cmd.SourcePolityId == cmd.TargetPolityId)
            {
                return;
            }

            ApplyDeclareWar(cmd, CasusBelli.GodIntervention);
        }

        private void ApplySetRelation(CivisCommandEnvelope cmd)
        {
            if (cmd.SourcePolityId == cmd.TargetPolityId)
            {
                return;
            }

            var rel = GetOrCreateRelation(cmd.SourcePolityId, cmd.TargetPolityId);
            DiplomaticState desired = DiplomacyFsm.IsValidState(cmd.RelationState)
                ? cmd.RelationState
                : DiplomaticState.Cooperative;
            if (DiplomacyFsm.CanTransition(rel.State, desired))
            {
                rel.State = desired;
            }

            rel.Standing = ContractMath.Clamp(
                cmd.RelationStanding,
                CivisConstants.StandingMin,
                CivisConstants.StandingMax);
            rel.LastUpdatedTick = CurrentTick;
            if (desired == DiplomaticState.Alliance)
            {
                EnsureActiveTreaty(rel, TreatyType.Alliance);
            }
        }

        private void ApplySetWarscore(CivisCommandEnvelope cmd)
        {
            if (cmd.SourcePolityId == cmd.TargetPolityId)
            {
                return;
            }

            var rel = GetOrCreateRelation(cmd.SourcePolityId, cmd.TargetPolityId);
            rel.WarscoreBp = ContractMath.Clamp(cmd.WarscoreBp, 0, CivisConstants.BasisPointsMax);
            rel.LastUpdatedTick = CurrentTick;
        }

        private void ApplyRecordTradeDelivery(CivisCommandEnvelope cmd)
        {
            if (cmd.SourcePolityId == cmd.TargetPolityId)
            {
                return;
            }

            var rel = GetOrCreateRelation(cmd.SourcePolityId, cmd.TargetPolityId);
            rel.TradeVolumeDeliveredMinor += Math.Max(0, cmd.TributeMinorPerCycle);
            rel.LastUpdatedTick = CurrentTick;
        }

        private void ApplyDeclareWar(CivisCommandEnvelope cmd, CasusBelli casus)
        {
            if (cmd.SourcePolityId == cmd.TargetPolityId)
            {
                return;
            }

            CasusBelli effective = cmd.CasusBelli != CasusBelli.None ? cmd.CasusBelli : casus;
            var rel = GetOrCreateRelation(cmd.SourcePolityId, cmd.TargetPolityId);
            bool breachedBindingTreaty = false;
            for (int i = 0; i < rel.Treaties.Count; i++)
            {
                var t = rel.Treaties[i];
                if (t.Status == TreatyStatus.Active
                    && (t.Type == TreatyType.Peace
                        || t.Type == TreatyType.NonAggression
                        || t.Type == TreatyType.DefensivePact
                        || t.Type == TreatyType.Alliance))
                {
                    t.Status = TreatyStatus.Broken;
                    breachedBindingTreaty = true;
                }
            }

            rel.State = DiplomacyFsm.DeclareWar(rel.State);
            rel.ActiveCasusBelli = effective;
            rel.ActiveWarGoal = cmd.WarGoalType == WarGoalType.None ? WarGoalType.AnnexTile : cmd.WarGoalType;
            rel.WarGoalTargetSiteId = cmd.SiteId;
            rel.WarGoalInitiatorId = cmd.SourcePolityId;
            rel.WarGoalInitiatorPolityId = cmd.SourcePolityId;
            rel.WarscoreBp = ContractMath.Clamp(cmd.WarscoreBp, 0, CivisConstants.BasisPointsMax);
            rel.LastUpdatedTick = CurrentTick;

            if (breachedBindingTreaty)
            {
                rel.Standing = ContractMath.Clamp(
                    rel.Standing + CivisConstants.BreachReputationPenalty,
                    CivisConstants.StandingMin,
                    CivisConstants.StandingMax);

                if (Polities.TryGetValue(cmd.SourcePolityId, out var initiator))
                {
                    initiator.LegitimacyMilli = ContractMath.Clamp(initiator.LegitimacyMilli - 150, 0, CivisConstants.MilliMax);
                    initiator.GlobalStanding = ContractMath.Clamp(
                        initiator.GlobalStanding + CivisConstants.GlobalBreachStandingPenalty,
                        CivisConstants.StandingMin,
                        CivisConstants.StandingMax);
                }

                Events.Add("diplomacy.treaty.broken.v1:" + rel.Pair);
            }
            else
            {
                rel.Standing = Math.Min(rel.Standing, -300);
            }
        }

        private void ApplyForcePeace(CivisCommandEnvelope cmd)
        {
            if (cmd.SourcePolityId == cmd.TargetPolityId)
            {
                return;
            }

            var rel = GetOrCreateRelation(cmd.SourcePolityId, cmd.TargetPolityId);
            rel.State = DiplomacyFsm.ForcePeace(rel.State);
            rel.Standing = Math.Max(rel.Standing, 200);
            rel.BorderTensionMilli = 0;
            rel.ActiveCasusBelli = CasusBelli.None;
            rel.ActiveWarGoal = WarGoalType.None;
            rel.WarGoalTargetSiteId = 0;
            rel.WarscoreBp = 0;
            rel.WarGoalInitiatorId = 0;
            rel.WarGoalInitiatorPolityId = uint.MaxValue;
            rel.LastUpdatedTick = CurrentTick;
            EnsureActiveTreaty(rel, TreatyType.Peace);

            foreach (var unit in Units.Values)
            {
                if (unit.PolityId == cmd.SourcePolityId || unit.PolityId == cmd.TargetPolityId)
                {
                    if (IsActiveCombatOrder(unit.Order))
                    {
                        unit.Order = UnitOrder.RTB;
                    }
                }
            }
        }

        private void ApplyTriggerRebellion(CivisCommandEnvelope cmd)
        {
            if (!Sites.TryGetValue(cmd.SiteId, out var site) || site.Type == SiteType.MainHQ)
            {
                return;
            }

            uint oldOwnerId = site.OwnerPolityId;
            uint rebelId = NextPolityId++;
            while (Polities.ContainsKey(rebelId))
            {
                rebelId = NextPolityId++;
            }

            var rebel = new PolityState
            {
                PolityId = rebelId,
                Name = "Rebels of " + site.Name,
                Type = PolityType.LocalFaction,
                HqSiteId = site.SiteId,
                TreasuryMinor = 10000000,
                AggressionBp = 6500,
                Flags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled
            };
            rebel.OwnedTiles.Add(site.Tile);
            Polities[rebelId] = rebel;

            if (Polities.TryGetValue(oldOwnerId, out var oldOwner))
            {
                oldOwner.OwnedTiles.Remove(site.Tile);
            }

            site.OwnerPolityId = rebelId;
            Ledger.Post("polity:" + rebelId, "cash", "opening_equity", rebel.TreasuryMinor, "rebellion", CurrentTick);

            var rel = GetOrCreateRelation(oldOwnerId, rebelId);
            rel.State = DiplomaticState.ActiveConflict;
            rel.Standing = -600;
            rel.ActiveCasusBelli = CasusBelli.TerritorialDispute;
            rel.LastUpdatedTick = CurrentTick;
        }

        private void ApplySetPolityFlags(CivisCommandEnvelope cmd)
        {
            if (Polities.TryGetValue(cmd.SourcePolityId, out var polity))
            {
                polity.Flags = cmd.PolityFlags;
                polity.AggressionBp = ContractMath.Clamp(cmd.AggressionBp, 0, CivisConstants.BasisPointsMax);
            }
        }

        private void ApplySignTreaty(CivisCommandEnvelope cmd)
        {
            if (cmd.SourcePolityId == cmd.TargetPolityId)
            {
                return;
            }

            var rel = GetOrCreateRelation(cmd.SourcePolityId, cmd.TargetPolityId);
            bool loIsSource = rel.Pair.Lo == cmd.SourcePolityId;
            rel.Treaties.Add(new TreatyRecord
            {
                TreatyId = AllocateTreatyId(),
                Type = cmd.TreatyType,
                Status = TreatyStatus.Active,
                SignedTick = CurrentTick,
                ExpirationTick = cmd.CycleTicks > 0 ? CurrentTick + cmd.CycleTicks : -1,
                TradeRatioLoBp = ContractMath.Clamp(
                    loIsSource ? cmd.TradeRatioLoBp : cmd.TradeRatioHiBp, 0, CivisConstants.BasisPointsMax),
                TradeRatioHiBp = ContractMath.Clamp(
                    loIsSource ? cmd.TradeRatioHiBp : cmd.TradeRatioLoBp, 0, CivisConstants.BasisPointsMax),
                TariffBp = ContractMath.Clamp(cmd.TariffBp, 0, CivisConstants.BasisPointsMax),
                TributeMinorPerCycle = Math.Max(0, cmd.TributeMinorPerCycle),
                CycleTicks = Math.Max(0, cmd.CycleTicks),
                CivilianTransit = cmd.CivilianTransit,
                RadarSharing = cmd.RadarSharing,
                MutualDefense = cmd.MutualDefense,
                MilitaryAccess = cmd.MilitaryAccess
                    || cmd.TreatyType == TreatyType.OpenBorders
                    || cmd.TreatyType == TreatyType.Alliance,
                AirspaceAccess = cmd.AirspaceAccess
                    || cmd.TreatyType == TreatyType.Airspace
                    || cmd.TreatyType == TreatyType.Alliance
                    || cmd.TreatyType == TreatyType.Vassalage
            });
            rel.LastUpdatedTick = CurrentTick;
        }

        private TreatyRecord EnsureActiveTreaty(DiplomaticRelationState rel, TreatyType type)
        {
            foreach (var t in rel.Treaties)
            {
                if (t.Type == type && (t.Status == TreatyStatus.Active || t.Status == TreatyStatus.Proposed))
                {
                    return t;
                }
            }

            var created = new TreatyRecord
            {
                TreatyId = AllocateTreatyId(),
                Type = type,
                Status = TreatyStatus.Active,
                SignedTick = CurrentTick,
                MutualDefense = type == TreatyType.Alliance || type == TreatyType.DefensivePact,
                MilitaryAccess = type == TreatyType.OpenBorders || type == TreatyType.Alliance,
                CivilianTransit = type == TreatyType.OpenBorders || type == TreatyType.Alliance,
                AirspaceAccess = type == TreatyType.Airspace || type == TreatyType.Alliance,
                RadarSharing = type == TreatyType.Airspace || type == TreatyType.Alliance
            };
            rel.Treaties.Add(created);
            return created;
        }

        private static bool HasBindingTreaty(DiplomaticRelationState rel)
        {
            foreach (var t in rel.Treaties)
            {
                if (t.Status == TreatyStatus.Active
                    && (t.Type == TreatyType.Peace
                        || t.Type == TreatyType.NonAggression
                        || t.Type == TreatyType.DefensivePact
                        || t.Type == TreatyType.Alliance))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool HasOpenBorders(DiplomaticRelationState rel)
        {
            foreach (var t in rel.Treaties)
            {
                if (t.Status == TreatyStatus.Active
                    && (t.Type == TreatyType.OpenBorders || t.Type == TreatyType.Alliance)
                    && t.MilitaryAccess)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// WBS 2.1 emergent diplomacy cadence. Derives all four observable signals directly from
        /// on-map state, updates pairwise standing/tension, and advances the reused 8-state FSM.
        /// No scripted timers and no floating point; DiplomacyLocked polities are skipped.
        /// </summary>
        public DiplomacyCadenceResult RunDiplomacyCadence(bool force = false)
        {
            int updated = 0;
            int locked = 0;
            int transitions = 0;

            if (!force && (Relations.Count == 0 || CurrentTick < CivisConstants.DiplomacyCadenceTicks))
            {
                return new DiplomacyCadenceResult(0, 0, 0);
            }

            var tileOwner = BuildTileOwnerMap();
            var pairList = new List<DiplomaticRelationState>(Relations.Values);
            for (int i = 0; i < pairList.Count; i++)
            {
                var rel = pairList[i];
                if (!force && CurrentTick - rel.LastCadenceTick < CivisConstants.DiplomacyCadenceTicks)
                {
                    continue;
                }

                if (!Polities.TryGetValue(rel.Pair.Lo, out var lo) || !Polities.TryGetValue(rel.Pair.Hi, out var hi))
                {
                    continue;
                }

                if ((lo.Flags & PolityFlags.DiplomacyLocked) != 0
                    || (hi.Flags & PolityFlags.DiplomacyLocked) != 0)
                {
                    locked++;
                    continue;
                }

                // Signal 1: border friction from adjacent owned tiles + near-border military/Forts.
                var friction = new BorderFrictionSignals
                {
                    AdjacentBorderEdges = CountAdjacentBorderEdges(lo, hi, tileOwner),
                    MilitaryUnitsNearBorder = CountNearBorderUnits(rel.Pair, tileOwner),
                    FortsNearBorder = CountNearBorderForts(rel.Pair, tileOwner)
                };
                bool openBorders = HasOpenBorders(rel);
                int tensionDelta = DiplomacySignals.BorderFrictionTensionDelta(friction, openBorders);
                int tension = ContractMath.Clamp(
                    rel.BorderTensionMilli + tensionDelta - CivisConstants.TensionDecayPerCadenceMilli,
                    0,
                    CivisConstants.MilliMax);

                // Signal 2: trade interdependence from convoys delivered since the previous cadence.
                long delivered = rel.TradeVolumeDeliveredMinor;
                int tradeBonus = DiplomacySignals.TradeStandingBonus(delivered);
                rel.TradeVolumeDeliveredMinor = 0;

                // Signal 3: shared enemies actively at war with both members of the pair.
                int sharedEnemies = CountSharedEnemies(rel.Pair);
                int sharedEnemyBonus = DiplomacySignals.SharedEnemyStandingBonus(sharedEnemies);

                // Signal 4: cultural distance produces a peace-threshold bias in [0, 3000] bp.
                int cultureDistance = CultureProfile.FromSeed(lo.CultureSeed).DistanceMilliTo(CultureProfile.FromSeed(hi.CultureSeed));
                int peaceBiasBp = DiplomacySignals.PeaceThresholdBiasBp(cultureDistance);

                // Cultural bias only raises the war threshold; it never injects standing.
                // Neutral Lords with no friction/trade/shared enemies therefore stay at standing 0.
                int netStanding = tradeBonus + sharedEnemyBonus - (tensionDelta / 4);
                if (netStanding == 0 && rel.Standing != 0)
                {
                    netStanding = rel.Standing > 0 ? -1 : 1; // gentle decay toward baseline 0
                }

                rel.Standing = ContractMath.Clamp(
                    rel.Standing + netStanding,
                    CivisConstants.StandingMin,
                    CivisConstants.StandingMax);
                rel.BorderTensionMilli = tension;

                DiplomaticState next = DiplomacyFsm.NextOnCadence(
                    rel.State, tension, rel.Standing, peaceBiasBp, HasBindingTreaty(rel));
                if (next != rel.State)
                {
                    rel.State = next;
                    transitions++;
                    Events.Add("diplomacy.state.v1:" + rel.Pair + ":" + next);
                }

                rel.LastCadenceTick = CurrentTick;
                rel.LastUpdatedTick = CurrentTick;
                updated++;
            }

            return new DiplomacyCadenceResult(updated, locked, transitions);
        }

        private Dictionary<TileCoord, uint> BuildTileOwnerMap()
        {
            var map = new Dictionary<TileCoord, uint>();
            foreach (var polity in Polities.Values)
            {
                foreach (var tile in polity.OwnedTiles)
                {
                    map[tile] = polity.PolityId;
                }
            }

            return map;
        }

        private static int CountAdjacentBorderEdges(
            PolityState lo, PolityState hi, Dictionary<TileCoord, uint> tileOwner)
        {
            int edges = 0;
            foreach (var tile in lo.OwnedTiles)
            {
                if (IsAdjacentToOwner(tile, hi.PolityId, tileOwner))
                {
                    edges++;
                }
            }

            return edges;
        }

        private static bool IsAdjacentToOwner(TileCoord tile, uint owner, Dictionary<TileCoord, uint> tileOwner)
        {
            return IsOwnedBy(tile.X - 1, tile.Y, owner, tileOwner)
                || IsOwnedBy(tile.X + 1, tile.Y, owner, tileOwner)
                || IsOwnedBy(tile.X, tile.Y - 1, owner, tileOwner)
                || IsOwnedBy(tile.X, tile.Y + 1, owner, tileOwner);
        }

        private static bool IsWithinOneTileOfOwner(TileCoord tile, uint owner, Dictionary<TileCoord, uint> tileOwner)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dy = -1; dy <= 1; dy++)
                {
                    if (IsOwnedBy(tile.X + dx, tile.Y + dy, owner, tileOwner))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsOwnedBy(int x, int y, uint owner, Dictionary<TileCoord, uint> tileOwner)
        {
            return x >= 0 && y >= 0
                && tileOwner.TryGetValue(new TileCoord(x, y), out uint actual)
                && actual == owner;
        }

        private int CountNearBorderUnits(PolityPair pair, Dictionary<TileCoord, uint> tileOwner)
        {
            int count = 0;
            foreach (var unit in Units.Values)
            {
                uint foe = unit.PolityId == pair.Lo ? pair.Hi
                    : unit.PolityId == pair.Hi ? pair.Lo
                    : uint.MaxValue;
                if (foe != uint.MaxValue && IsWithinOneTileOfOwner(unit.Tile, foe, tileOwner))
                {
                    count++;
                }
            }

            return count;
        }

        private int CountNearBorderForts(PolityPair pair, Dictionary<TileCoord, uint> tileOwner)
        {
            int count = 0;
            foreach (var site in Sites.Values)
            {
                if (site.Type != SiteType.Fort)
                {
                    continue;
                }

                uint foe = site.OwnerPolityId == pair.Lo ? pair.Hi
                    : site.OwnerPolityId == pair.Hi ? pair.Lo
                    : uint.MaxValue;
                if (foe != uint.MaxValue && IsWithinOneTileOfOwner(site.Tile, foe, tileOwner))
                {
                    count++;
                }
            }

            return count;
        }

        private int CountSharedEnemies(PolityPair pair)
        {
            int shared = 0;
            foreach (var other in Relations.Values)
            {
                if (other.Pair.Equals(pair) || other.State != DiplomaticState.ActiveConflict)
                {
                    continue;
                }

                if (!other.Pair.Contains(pair.Lo) && !other.Pair.Contains(pair.Hi))
                {
                    continue;
                }

                uint third = other.Pair.Contains(pair.Lo)
                    ? (other.Pair.Lo == pair.Lo ? other.Pair.Hi : other.Pair.Lo)
                    : (other.Pair.Lo == pair.Hi ? other.Pair.Hi : other.Pair.Lo);

                foreach (var candidate in Relations.Values)
                {
                    if (candidate.Pair.Equals(pair) || candidate.State != DiplomaticState.ActiveConflict
                        || !candidate.Pair.Contains(third))
                    {
                        continue;
                    }

                    uint candidateFoe = candidate.Pair.Lo == third ? candidate.Pair.Hi : candidate.Pair.Lo;
                    if (candidateFoe == pair.Lo || candidateFoe == pair.Hi)
                    {
                        shared++;
                        break;
                    }
                }
            }

            return shared;
        }

        public void Save(IKeyedWriter writer)
        {
            var root = new KeyedBlockWriter();
            root.WriteInt32(CivisConstants.RootVersionKey, CivisConstants.SaveFormatVersion);
            root.WriteInt64("current_tick", CurrentTick);
            root.WriteFloat32("world_size_m", WorldSizeMeters);
            root.WriteInt32("grid_dimension", GridDimension);
            root.WriteUInt32("next_convoy_id", NextConvoyId);
            root.WriteUInt32("next_polity_id", NextPolityId);
            root.WriteUInt32("next_site_id", NextSiteId);
            root.WriteUInt32("next_treaty_id", NextTreatyId);
            root.WriteUInt32("next_unit_id", NextUnitId);

            root.WriteBlock("commands", Commands.SaveTo);

            root.WriteInt32("polity_count", Polities.Count);
            int pIdx = 0;
            foreach (var p in Polities.Values)
            {
                root.WriteBlock("polity_" + pIdx, b =>
                {
                    b.WriteUInt32("id", p.PolityId);
                    b.WriteString("name", p.Name);
                    b.WriteByte("type", (byte)p.Type);
                    b.WriteUInt32("hq_site_id", p.HqSiteId);
                    b.WriteInt64("treasury_minor", p.TreasuryMinor);
                    b.WriteInt32("aggression_bp", p.AggressionBp);
                    b.WriteInt32("legitimacy_milli", p.LegitimacyMilli);
                    b.WriteInt32("global_standing", p.GlobalStanding);
                    b.WriteInt32("unrest_milli", p.UnrestMilli);
                    b.WriteInt32("cohesion_milli", p.CohesionMilli);
                    b.WriteString("color_hex", p.ColorHex);
                    b.WriteInt32("flags", (int)p.Flags);
                    b.WriteUInt32("culture_seed", p.CultureSeed);
                    b.WriteInt32("tile_count", p.OwnedTiles.Count);
                    int tIdx = 0;
                    foreach (var tile in p.OwnedTiles)
                    {
                        b.WriteInt32("tx_" + tIdx, tile.X);
                        b.WriteInt32("ty_" + tIdx, tile.Y);
                        tIdx++;
                    }
                });
                pIdx++;
            }

            root.WriteInt32("site_count", Sites.Count);
            int sIdx = 0;
            foreach (var s in Sites.Values)
            {
                root.WriteBlock("site_" + sIdx, b =>
                {
                    b.WriteUInt32("id", s.SiteId);
                    b.WriteString("name", s.Name);
                    b.WriteByte("type", (byte)s.Type);
                    b.WriteUInt32("owner_polity_id", s.OwnerPolityId);
                    b.WriteInt32("tx", s.Tile.X);
                    b.WriteInt32("ty", s.Tile.Y);
                    b.WriteFloat32("wx", s.WorldPosition.X);
                    b.WriteFloat32("wy", s.WorldPosition.Y);
                    b.WriteFloat32("wz", s.WorldPosition.Z);
                    b.WriteInt32("health_bp", s.HealthBp);
                    b.WriteInt32("max_health", s.MaxHealth);
                    b.WriteInt32("supply_bp", s.SupplyLevelBp);
                    b.WriteInt32("capture_bp", s.CaptureProgressBp);
                    b.WriteUInt32("capturing_polity", s.CapturingPolityId);
                    b.WriteByte("garrison_cap", s.GarrisonCap);
                    b.WriteString("prefab_id", s.PrefabId);
                });
                sIdx++;
            }

            root.WriteInt32("relation_count", Relations.Count);
            int rIdx = 0;
            foreach (var r in Relations.Values)
            {
                root.WriteBlock("rel_" + rIdx, b =>
                {
                    b.WriteUInt32("lo", r.Pair.Lo);
                    b.WriteUInt32("hi", r.Pair.Hi);
                    b.WriteByte("state", (byte)r.State);
                    b.WriteInt32("standing", r.Standing);
                    b.WriteInt32("tension_milli", r.BorderTensionMilli);
                    b.WriteInt64("updated_tick", r.LastUpdatedTick);
                    b.WriteInt64("cadence_tick", r.LastCadenceTick);
                    b.WriteInt32("warscore_bp", r.WarscoreBp);
                    b.WriteUInt32("goal_initiator", r.WarGoalInitiatorId);
                    b.WriteUInt32("goal_initiator_polity", r.WarGoalInitiatorPolityId);
                    b.WriteInt64("trade_volume", r.TradeVolumeDeliveredMinor);
                    b.WriteByte("casus", (byte)r.ActiveCasusBelli);
                    b.WriteByte("goal", (byte)r.ActiveWarGoal);
                    b.WriteUInt32("goal_site", r.WarGoalTargetSiteId);
                    b.WriteInt32("treaty_count", r.Treaties.Count);
                    for (int t = 0; t < r.Treaties.Count; t++)
                    {
                        var tr = r.Treaties[t];
                        b.WriteBlock("treaty_" + t, tb =>
                        {
                            tb.WriteUInt32("id", tr.TreatyId);
                            tb.WriteByte("type", (byte)tr.Type);
                            tb.WriteByte("status", (byte)tr.Status);
                            tb.WriteInt64("signed_tick", tr.SignedTick);
                            tb.WriteInt64("exp_tick", tr.ExpirationTick);
                            tb.WriteInt32("ratio_lo_bp", tr.TradeRatioLoBp);
                            tb.WriteInt32("ratio_hi_bp", tr.TradeRatioHiBp);
                            tb.WriteInt32("tariff_bp", tr.TariffBp);
                            tb.WriteInt64("tribute", tr.TributeMinorPerCycle);
                            tb.WriteInt32("cycle_ticks", tr.CycleTicks);
                            tb.WriteBool("mil_access", tr.MilitaryAccess);
                            tb.WriteBool("civ_transit", tr.CivilianTransit);
                            tb.WriteBool("air_access", tr.AirspaceAccess);
                            tb.WriteBool("radar_share", tr.RadarSharing);
                            tb.WriteBool("mut_def", tr.MutualDefense);
                        });
                    }
                });
                rIdx++;
            }

            root.WriteInt32("unit_count", Units.Count);
            int uIdx = 0;
            foreach (var u in Units.Values)
            {
                root.WriteBlock("unit_" + uIdx, b =>
                {
                    b.WriteUInt32("id", u.UnitId);
                    b.WriteUInt32("polity_id", u.PolityId);
                    b.WriteByte("domain", (byte)u.Domain);
                    b.WriteByte("class", (byte)u.Class);
                    b.WriteString("archetype", u.ArchetypeId);
                    b.WriteUInt32("home_site", u.HomeSiteId);
                    b.WriteInt32("ux", u.Tile.X);
                    b.WriteInt32("uy", u.Tile.Y);
                    b.WriteFloat32("wx", u.WorldPosition.X);
                    b.WriteFloat32("wy", u.WorldPosition.Y);
                    b.WriteFloat32("wz", u.WorldPosition.Z);
                    b.WriteInt32("health_bp", u.HealthBp);
                    b.WriteInt32("morale_bp", u.MoraleBp);
                    b.WriteInt32("ammo_bp", u.AmmoBp);
                    b.WriteInt32("supply_bp", u.SupplyBp);
                    b.WriteByte("order", (byte)u.Order);
                    b.WriteByte("sub_count", u.SubEntityCount);
                    b.WriteByte("sub_active", u.ActiveSubEntities);
                    b.WriteUInt32("embarked", u.EmbarkedUnitId);
                });
                uIdx++;
            }

            root.WriteInt32("posting_count", Ledger.Postings.Count);
            for (int i = 0; i < Ledger.Postings.Count; i++)
            {
                var post = Ledger.Postings[i];
                root.WriteBlock("post_" + i, b =>
                {
                    b.WriteString("owner", post.OwnerId);
                    b.WriteString("debit", post.DebitAccount);
                    b.WriteString("credit", post.CreditAccount);
                    b.WriteInt64("amount", post.AmountMinor);
                    b.WriteString("memo", post.Memo);
                    b.WriteInt64("tick", post.Tick);
                });
            }

            if (Inventory != null)
            {
                root.WriteBlock("inventory", Inventory.SaveTo);
            }

            root.WriteBlock("routes", Routes.SaveTo);

            root.WriteInt32("convoy_count", Convoys.Count);
            int cIdx = 0;
            foreach (var c in Convoys.Values)
            {
                root.WriteBlock("convoy_" + cIdx, b =>
                {
                    b.WriteUInt32("id", c.ConvoyId);
                    b.WriteByte("kind", (byte)c.Kind);
                    b.WriteUInt32("owner", c.OwnerPolityId);
                    b.WriteUInt32("counterparty", c.CounterpartyPolityId);
                    b.WriteUInt32("origin", c.OriginSiteId);
                    b.WriteUInt32("dest", c.DestSiteId);
                    b.WriteString("good", c.GoodId);
                    b.WriteInt32("qty", c.Quantity);
                    b.WriteInt64("unit_cost", c.UnitCostMinor);
                    b.WriteInt64("escrow", c.EscrowMinor);
                    b.WriteInt32("edge_idx", c.CurrentEdgeIndex);
                    b.WriteInt32("rem_edge_ticks", c.RemainingEdgeTicks);
                    b.WriteInt32("total_ticks", c.TotalOutboundTicks);
                    b.WriteInt32("ret_ticks", c.ReturnRemainingTicks);
                    b.WriteInt32("hold_ticks", c.HoldTicks);
                    b.WriteByte("status", (byte)c.Status);
                    b.WriteInt32("route_len", c.RouteEdgeIds.Count);
                    for (int re = 0; re < c.RouteEdgeIds.Count; re++)
                    {
                        b.WriteString("re_" + re, c.RouteEdgeIds[re]);
                    }
                });
                cIdx++;
            }

            if (Combat != null)
            {
                root.WriteBlock("combat", Combat.SaveTo);
            }

            if (Navy != null)
            {
                root.WriteBlock("navy", Navy.SaveTo);
            }
            if (Air != null)
            {
                root.WriteBlock("air", Air.SaveTo);
            }

            root.FlushTo(writer);
        }

        public static CivisWorldState Load(IKeyedReader reader)
        {
            var root = KeyedBlockReader.ReadFrom(reader);
            int version = root.GetInt32(CivisConstants.RootVersionKey, -1);
            if (version != CivisConstants.SaveFormatVersion)
            {
                throw new InvalidOperationException(
                    "Unsupported Civis save format version: " + version + " (expected " + CivisConstants.SaveFormatVersion + ").");
            }

            var world = new CivisWorldState();
            world.Polities.Clear();
            world.Sites.Clear();
            world.Relations.Clear();
            world.Units.Clear();
            world.Ledger.Clear();

            world.CurrentTick = root.GetInt64("current_tick", 0);
            world.WorldSizeMeters = root.GetFloat32("world_size_m", 14336f);
            world.GridDimension = root.GetInt32("grid_dimension", 23);
            world.NextConvoyId = root.GetUInt32("next_convoy_id", 7000);
            world.NextPolityId = root.GetUInt32("next_polity_id", 1);
            world.NextSiteId = root.GetUInt32("next_site_id", 100);
            world.NextTreatyId = root.GetUInt32("next_treaty_id", 1000);
            world.NextUnitId = root.GetUInt32("next_unit_id", 5000);

            if (root.TryGetBlock("commands", out var cmdBlock))
            {
                world.Commands.LoadFrom(cmdBlock);
            }

            int pCount = root.GetInt32("polity_count", 0);
            for (int i = 0; i < pCount; i++)
            {
                if (root.TryGetBlock("polity_" + i, out var b))
                {
                    var p = new PolityState
                    {
                        PolityId = b.GetUInt32("id"),
                        Name = b.GetString("name"),
                        Type = (PolityType)b.GetByte("type"),
                        HqSiteId = b.GetUInt32("hq_site_id"),
                        TreasuryMinor = b.GetInt64("treasury_minor"),
                        AggressionBp = b.GetInt32("aggression_bp"),
                        LegitimacyMilli = b.GetInt32("legitimacy_milli"),
                        GlobalStanding = b.GetInt32("global_standing", 0),
                        UnrestMilli = b.GetInt32("unrest_milli"),
                        CohesionMilli = b.GetInt32("cohesion_milli"),
                        ColorHex = b.GetString("color_hex", "#2B6CB0"),
                        Flags = (PolityFlags)b.GetInt32("flags"),
                        CultureSeed = b.GetUInt32("culture_seed")
                    };
                    int tCount = b.GetInt32("tile_count", 0);
                    for (int t = 0; t < tCount; t++)
                    {
                        p.OwnedTiles.Add(new TileCoord(b.GetInt32("tx_" + t), b.GetInt32("ty_" + t)));
                    }

                    world.Polities[p.PolityId] = p;
                }
            }

            int sCount = root.GetInt32("site_count", 0);
            for (int i = 0; i < sCount; i++)
            {
                if (root.TryGetBlock("site_" + i, out var b))
                {
                    var s = new BaseSiteState
                    {
                        SiteId = b.GetUInt32("id"),
                        Name = b.GetString("name"),
                        Type = (SiteType)b.GetByte("type"),
                        OwnerPolityId = b.GetUInt32("owner_polity_id"),
                        Tile = new TileCoord(b.GetInt32("tx"), b.GetInt32("ty")),
                        WorldPosition = new Vec3(b.GetFloat32("wx"), b.GetFloat32("wy"), b.GetFloat32("wz")),
                        HealthBp = b.GetInt32("health_bp"),
                        MaxHealth = b.GetInt32("max_health"),
                        SupplyLevelBp = b.GetInt32("supply_bp"),
                        CaptureProgressBp = b.GetInt32("capture_bp"),
                        CapturingPolityId = b.GetUInt32("capturing_polity", uint.MaxValue),
                        GarrisonCap = b.GetByte("garrison_cap"),
                        PrefabId = b.GetString("prefab_id")
                    };
                    world.Sites[s.SiteId] = s;
                }
            }

            int rCount = root.GetInt32("relation_count", 0);
            for (int i = 0; i < rCount; i++)
            {
                if (root.TryGetBlock("rel_" + i, out var b))
                {
                    var pair = new PolityPair(b.GetUInt32("lo"), b.GetUInt32("hi"));
                    var r = new DiplomaticRelationState
                    {
                        Pair = pair,
                        State = (DiplomaticState)b.GetByte("state"),
                        Standing = b.GetInt32("standing"),
                        BorderTensionMilli = b.GetInt32("tension_milli"),
                        LastUpdatedTick = b.GetInt64("updated_tick"),
                        LastCadenceTick = b.GetInt64("cadence_tick", 0),
                        WarscoreBp = b.GetInt32("warscore_bp", 0),
                        WarGoalInitiatorId = b.GetUInt32("goal_initiator", 0),
                        WarGoalInitiatorPolityId = b.GetUInt32("goal_initiator_polity", uint.MaxValue),
                        TradeVolumeDeliveredMinor = b.GetInt64("trade_volume", 0),
                        ActiveCasusBelli = (CasusBelli)b.GetByte("casus"),
                        ActiveWarGoal = (WarGoalType)b.GetByte("goal"),
                        WarGoalTargetSiteId = b.GetUInt32("goal_site")
                    };
                    int tCount = b.GetInt32("treaty_count", 0);
                    for (int t = 0; t < tCount; t++)
                    {
                        if (b.TryGetBlock("treaty_" + t, out var tb))
                        {
                            r.Treaties.Add(new TreatyRecord
                            {
                                TreatyId = tb.GetUInt32("id"),
                                Type = (TreatyType)tb.GetByte("type"),
                                Status = (TreatyStatus)tb.GetByte("status"),
                                SignedTick = tb.GetInt64("signed_tick"),
                                ExpirationTick = tb.GetInt64("exp_tick", -1),
                                TradeRatioLoBp = tb.GetInt32("ratio_lo_bp", 5000),
                                TradeRatioHiBp = tb.GetInt32("ratio_hi_bp", 5000),
                                TariffBp = tb.GetInt32("tariff_bp", 0),
                                TributeMinorPerCycle = tb.GetInt64("tribute", 0),
                                CycleTicks = tb.GetInt32("cycle_ticks", 0),
                                MilitaryAccess = tb.GetBool("mil_access"),
                                CivilianTransit = tb.GetBool("civ_transit"),
                                AirspaceAccess = tb.GetBool("air_access"),
                                RadarSharing = tb.GetBool("radar_share"),
                                MutualDefense = tb.GetBool("mut_def")
                            });
                        }
                    }

                    world.Relations[pair] = r;
                }
            }

            int uCount = root.GetInt32("unit_count", 0);
            for (int i = 0; i < uCount; i++)
            {
                if (root.TryGetBlock("unit_" + i, out var b))
                {
                    var u = new UnitGroupState
                    {
                        UnitId = b.GetUInt32("id"),
                        PolityId = b.GetUInt32("polity_id"),
                        Domain = (Domain)b.GetByte("domain"),
                        Class = (UnitClass)b.GetByte("class"),
                        ArchetypeId = b.GetString("archetype"),
                        HomeSiteId = b.GetUInt32("home_site"),
                        Tile = new TileCoord(b.GetInt32("ux", 0), b.GetInt32("uy", 0)),
                        WorldPosition = new Vec3(b.GetFloat32("wx"), b.GetFloat32("wy"), b.GetFloat32("wz")),
                        HealthBp = b.GetInt32("health_bp"),
                        MoraleBp = b.GetInt32("morale_bp"),
                        AmmoBp = b.GetInt32("ammo_bp"),
                        SupplyBp = b.GetInt32("supply_bp"),
                        Order = (UnitOrder)b.GetByte("order"),
                        SubEntityCount = b.GetByte("sub_count"),
                        ActiveSubEntities = b.GetByte("sub_active"),
                        EmbarkedUnitId = b.GetUInt32("embarked")
                    };
                    world.Units[u.UnitId] = u;
                }
            }

            int postCount = root.GetInt32("posting_count", 0);
            for (int i = 0; i < postCount; i++)
            {
                if (root.TryGetBlock("post_" + i, out var b))
                {
                    world.Ledger.Post(
                        b.GetString("owner"),
                        b.GetString("debit"),
                        b.GetString("credit"),
                        b.GetInt64("amount"),
                        b.GetString("memo"),
                        b.GetInt64("tick"));
                }
            }

            world.Ledger.AssertInvariants();

            if (root.Contains("inventory") && root.TryGetBlock("inventory", out var invBlock))
            {
                world.Inventory = CivisStore.LoadFrom(invBlock, new CivisGoodsCatalog());
            }

            if (root.TryGetBlock("routes", out var routesBlock))
            {
                world.Routes.LoadFrom(routesBlock);
            }

            int convoyCount = root.GetInt32("convoy_count", 0);
            for (int i = 0; i < convoyCount; i++)
            {
                if (!root.TryGetBlock("convoy_" + i, out var b)) continue;
                var c = new SliceConvoyState
                {
                    ConvoyId = b.GetUInt32("id"),
                    Kind = (SliceConvoyKind)b.GetByte("kind"),
                    OwnerPolityId = b.GetUInt32("owner"),
                    CounterpartyPolityId = b.GetUInt32("counterparty"),
                    OriginSiteId = b.GetUInt32("origin"),
                    DestSiteId = b.GetUInt32("dest"),
                    GoodId = b.GetString("good"),
                    Quantity = b.GetInt32("qty"),
                    UnitCostMinor = b.GetInt64("unit_cost"),
                    EscrowMinor = b.GetInt64("escrow"),
                    CurrentEdgeIndex = b.GetInt32("edge_idx"),
                    RemainingEdgeTicks = b.GetInt32("rem_edge_ticks"),
                    TotalOutboundTicks = b.GetInt32("total_ticks"),
                    ReturnRemainingTicks = b.GetInt32("ret_ticks"),
                    HoldTicks = b.GetInt32("hold_ticks"),
                    Status = (ConvoyStatus)b.GetByte("status")
                };
                int rLen = b.GetInt32("route_len", 0);
                for (int re = 0; re < rLen; re++)
                {
                    c.RouteEdgeIds.Add(b.GetString("re_" + re));
                }
                world.Convoys[c.ConvoyId] = c;
            }

            if (root.Contains("combat") && root.TryGetBlock("combat", out var combatBlock))
            {
                world.AttachCombat(new FlatTerrainHeightField(), new NoUrbanCoverSampler(),
                    world.Inventory ?? new CivisStore(new CivisGoodsCatalog()));
                LandCombatSystem.LoadFrom(combatBlock, world.Combat);
            }

            if (root.Contains("navy") && root.TryGetBlock("navy", out var navyBlock))
            {
                var restoredNavy = NavalCombatSystem.LoadFrom(navyBlock, world,
                    world.Inventory ?? new CivisStore(new CivisGoodsCatalog()));
                if (restoredNavy != null)
                {
                    world.Navy = restoredNavy;
                }
            }
            if (root.Contains("air") && root.TryGetBlock("air", out var airBlock))
            {
                global::Wsii.Civis.Core.Air.AirCombatSystem.LoadFrom(airBlock, world.AttachAir());
            }

            return world;
        }

        public string ComputeStateChecksum()
        {
            using (var stream = new MemoryKeyedStream())
            {
                Save(stream);
                byte[] bytes = stream.ToArray();
                using (var sha = SHA256.Create())
                {
                    byte[] hash = sha.ComputeHash(bytes);
                    var sb = new StringBuilder(hash.Length * 2);
                    for (int i = 0; i < hash.Length; i++)
                    {
                        sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                    }

                    return sb.ToString();
                }
            }
        }

        public string ToJsonSummary()
        {
            var sb = new StringBuilder();
            sb.Append('{');
            sb.Append("\"city_id\":\"").Append(EscapeJson(CityId)).Append("\",");
            sb.Append("\"current_tick\":").Append(CurrentTick).Append(',');
            sb.Append("\"revision\":").Append(Commands.Revision).Append(',');
            sb.Append("\"state_checksum\":\"").Append(ComputeStateChecksum()).Append("\",");

            bool ledgerOk = true;
            try
            {
                Ledger.AssertInvariants();
            }
            catch (LedgerException)
            {
                ledgerOk = false;
            }

            sb.Append("\"ledger_invariant_ok\":").Append(ledgerOk ? "true" : "false").Append(',');
            sb.Append("\"polities\":[");
            int idx = 0;
            foreach (var p in Polities.Values)
            {
                if (idx++ > 0) sb.Append(',');
                sb.Append("{\"polity_id\":").Append(p.PolityId)
                    .Append(",\"name\":\"").Append(EscapeJson(p.Name)).Append('"')
                    .Append(",\"polity_type\":\"").Append(p.Type).Append('"')
                    .Append(",\"treasury_minor\":").Append(p.TreasuryMinor)
                    .Append('}');
            }
            sb.Append("],");

            sb.Append("\"base_sites\":[");
            idx = 0;
            foreach (var s in Sites.Values)
            {
                if (idx++ > 0) sb.Append(',');
                sb.Append("{\"site_id\":").Append(s.SiteId)
                    .Append(",\"site_type\":\"").Append(s.Type).Append('"')
                    .Append(",\"owner_polity_id\":").Append(s.OwnerPolityId)
                    .Append('}');
            }
            sb.Append("],");

            sb.Append("\"diplomatic_relations\":[");
            idx = 0;
            foreach (var r in Relations.Values)
            {
                if (idx++ > 0) sb.Append(',');
                sb.Append("{\"polity_lo\":").Append(r.Pair.Lo)
                    .Append(",\"polity_hi\":").Append(r.Pair.Hi)
                    .Append(",\"diplomatic_state\":\"").Append(r.State).Append('"')
                    .Append(",\"standing\":").Append(r.Standing)
                    .Append(",\"border_tension_milli\":").Append(r.BorderTensionMilli)
                    .Append(",\"warscore_bp\":").Append(r.WarscoreBp)
                    .Append(",\"active_casus_belli\":\"").Append(r.ActiveCasusBelli).Append('"')
                    .Append(",\"active_war_goal\":\"").Append(r.ActiveWarGoal).Append('"')
                    .Append('}');
            }
            sb.Append("],");

            sb.Append("\"unit_groups\":[");
            idx = 0;
            foreach (var u in Units.Values)
            {
                if (idx++ > 0) sb.Append(',');
                sb.Append("{\"unit_id\":").Append(u.UnitId)
                    .Append(",\"polity_id\":").Append(u.PolityId)
                    .Append(",\"unit_class\":\"").Append(u.Class).Append('"')
                    .Append(",\"order\":\"").Append(u.Order).Append('"')
                    .Append('}');
            }
            sb.Append(']');
            sb.Append('}');
            return sb.ToString();
        }

        public void PruneTransientState(int maxEvents = 512, int maxCompletedConvoys = 256)
        {
            if (maxEvents >= 0 && Events.Count > maxEvents)
            {
                Events.RemoveRange(0, Events.Count - maxEvents);
            }

            if (maxCompletedConvoys >= 0)
            {
                var completedIds = new List<uint>();
                foreach (var kv in Convoys)
                {
                    var st = kv.Value.Status;
                    if (st == ConvoyStatus.Returned
                        || st == ConvoyStatus.Interdicted
                        || st == ConvoyStatus.Cancelled)
                    {
                        completedIds.Add(kv.Key);
                    }
                }

                int excess = completedIds.Count - maxCompletedConvoys;
                for (int i = 0; i < excess; i++)
                {
                    Convoys.Remove(completedIds[i]);
                }
            }
        }

        public string BuildSupplyOverlayJson()
        {
            int activeConvoys = 0;
            foreach (var c in Convoys.Values)
            {
                if (c.Status == ConvoyStatus.InTransit
                    || c.Status == ConvoyStatus.Held
                    || c.Status == ConvoyStatus.Returning)
                {
                    activeConvoys++;
                }
            }

            var sb = new StringBuilder();
            sb.Append('{');
            sb.Append("\"world_size_meters\":").Append(((int)WorldSizeMeters).ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"grid_dimension\":").Append(GridDimension.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"active_convoys\":").Append(activeConvoys.ToString(CultureInfo.InvariantCulture)).Append(',');
            sb.Append("\"sites\":[");
            int idx = 0;
            foreach (var s in Sites.Values)
            {
                if (idx++ > 0) sb.Append(',');
                bool operational = ConvoyService.CanSiteSpawnOrRearm(this, s.SiteId);
                sb.Append("{\"site_id\":").Append(s.SiteId.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"owner_polity_id\":").Append(s.OwnerPolityId.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"site_type\":\"").Append(s.Type).Append('"')
                    .Append(",\"tile_x\":").Append(s.Tile.X.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"tile_y\":").Append(s.Tile.Y.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"health_bp\":").Append(s.HealthBp.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"supply_level_bp\":").Append(s.SupplyLevelBp.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"operational\":").Append(operational ? "true" : "false")
                    .Append('}');
            }
            sb.Append("]}");
            return sb.ToString();
        }

        private static Domain InferDomain(UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.PatrolCraft:
                case UnitClass.Frigate:
                case UnitClass.Carrier:
                case UnitClass.LandingCraft:
                    return Domain.Sea;
                case UnitClass.Fighter:
                case UnitClass.CAS:
                case UnitClass.SEAD:
                case UnitClass.Bomber:
                case UnitClass.Recon:
                    return Domain.Air;
                default:
                    return Domain.Land;
            }
        }

        private static bool IsActiveCombatOrder(UnitOrder order)
        {
            return order == UnitOrder.AttackMove
                || order == UnitOrder.CaptureSite
                || order == UnitOrder.Bombard
                || order == UnitOrder.AmphibiousAssault
                || order == UnitOrder.CAS
                || order == UnitOrder.SEAD
                || order == UnitOrder.Strike;
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}
