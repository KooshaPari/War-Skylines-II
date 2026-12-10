using System;
using System.Collections.Generic;
using System.Linq;
using Wsii.Civis.Core.Air;
using Wsii.Civis.Core.Naval;
using Wsii.Civis.Core.Planning;

namespace Wsii.Civis.Core.Tests
{
    /// <summary>WBS 4.1 planner checks. Self-contained so Program.Main only needs one call.</summary>
    public static class PlannerTests
    {
        private static int _checks;

        public static int Run()
        {
            _checks = 0;

            TestPeacetimeGrowthTradeAndCommandSymmetry();
            TestBorderStagingIsVisibleAndNonSuicidal();
            TestCombinedArmsWarExecution();
            TestRationalPeaceAndPersistence();

            return _checks;
        }

        private static void TestPeacetimeGrowthTradeAndCommandSymmetry()
        {
            CivisWorldState world = NewWorld();
            var lord = world.Polities[1];
            lord.OwnedTiles.Add(new TileCoord(12, 10));
            lord.SupplyLevelForTest();
            var neighbor = world.Polities[2];
            neighbor.OwnedTiles.Add(new TileCoord(14, 10));
            world.Sites[101].SupplyLevelBp = 8000;
            world.GetOrCreateRelation(1, 2).State = DiplomaticState.Cooperative;

            var planner = new LordAiPlannerSystem(world);
            PlannerTickResult result = planner.Tick(0);
            Assert(result.PolitiesPlanned == 2, "player polity is excluded; both AI lords are planned");
            Assert(result.ActionsRejected == 0, "every peacetime action passes the shared command barrier");
            Assert(result.TaxesCollected == 2, "each AI lord collects tile taxes");
            Assert(result.GarrisonsPlanned == 2, "defensive garrisons are built inside budget");
            Assert(result.TradePactsPlanned > 0, "cooperative connected neighbors get trade pacts");
            Assert(result.ConvoysPlanned > 0, "under-supplied sites receive supply convoys");
            Assert(planner.Decisions.Any(d => d.Kind == "tax" && d.PolityId == 1), "tax decision is observable");
            Assert(planner.Decisions.Any(d => d.Kind == "garrison" && d.PolityId == 1), "garrison decision is observable");
            Assert(planner.Decisions.Any(d => d.Kind == "trade_pact" && d.PolityId == 1), "trade decision is observable");
            Assert(planner.Decisions.Any(d => d.Kind == "supply_convoy" && d.PolityId == 1),
                "supply convoy decision is observable");
            Assert(world.Relations[new PolityPair(1, 2)].TradeVolumeDeliveredMinor > 0,
                "trade delivery is recorded through the canonical world command");

            // Replaying the same tick is idempotent: identical decisions, no duplicate commands.
            long revision = world.Commands.Revision;
            PlannerTickResult replay = planner.Tick(0);
            Assert(replay.ActionsSubmitted == 0 && world.Commands.Revision == revision,
                "same tick is a no-op, not a second budget spend");

            // Every planner command uses the player's schema, actor-neutral envelope and ledger.
            var symmetric = new CivisCommandEnvelope
            {
                CommandId = "player/equivalence/0",
                ActorKind = CommandActorKind.Player,
                SourcePolityId = 1,
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                Type = "unit.issue_order",
                UnitId = 5000,
                Order = UnitOrder.Hold
            };
            Assert(world.AdmitAndApply(symmetric).Status == CommandAdmissionStatus.Accepted,
                "a player command on the same path is admitted with the same rules");
            world.Ledger.AssertInvariants();
            Assert(world.Ledger.CheckBalanced().Count == 0, "planner spending keeps the ledger balanced");
        }

        private static void TestBorderStagingIsVisibleAndNonSuicidal()
        {
            CivisWorldState world = NewWorld();
            DiplomaticRelationState rel = world.GetOrCreateRelation(1, 2);
            rel.State = DiplomaticState.Strained;
            rel.BorderTensionMilli = 400;
            uint garrison = AddUnit(world, 1, UnitClass.Infantry, new TileCoord(12, 10), UnitOrder.Hold);
            AddUnit(world, 1, UnitClass.Armor, new TileCoord(11, 10), UnitOrder.Hold);

            var planner = new LordAiPlannerSystem(world);
            PlannerTickResult result = planner.Tick(0);
            Assert(planner.Memory[1].Mode == PlannerMode.BorderStaging, "strained relation selects border staging");
            Assert(result.StagingOrders >= 2, "garrisons move toward the visible border staging zone");
            Assert(planner.Decisions.Any(d => d.Kind == "border_staging"), "staging emits observable decisions");
            Assert(world.Units[garrison].Order == UnitOrder.AttackMove, "standings forces advance on border");
            Assert(planner.DomainCommands.Any(c => c.Kind == "land.advance" && c.UnitId == garrison),
                "staging exposes a domain command for the Mod adapter");
            Assert(rel.State != DiplomaticState.ActiveConflict,
                "strained diplomacy never triggers an undeclared suicide rush");
        }

        private static void TestCombinedArmsWarExecution()
        {
            CivisWorldState world = NewWorld();
            DiplomaticRelationState rel = world.GetOrCreateRelation(1, 2);
            rel.State = DiplomaticState.ActiveConflict;
            rel.WarGoalInitiatorId = 1;
            rel.ActiveWarGoal = WarGoalType.AnnexTile;
            rel.WarGoalTargetSiteId = 102;

            uint infantry = AddUnit(world, 1, UnitClass.Infantry, new TileCoord(12, 10), UnitOrder.Hold);
            uint armor = AddUnit(world, 1, UnitClass.Armor, new TileCoord(12, 10), UnitOrder.Hold);
            uint artillery = AddUnit(world, 1, UnitClass.Artillery, new TileCoord(12, 10), UnitOrder.Hold);
            uint landing = AddUnit(world, 1, UnitClass.LandingCraft, new TileCoord(12, 10), UnitOrder.Hold);
            uint frigate = AddUnit(world, 1, UnitClass.Frigate, new TileCoord(12, 10), UnitOrder.Hold);
            uint fighter = AddUnit(world, 1, UnitClass.Fighter, new TileCoord(12, 10), UnitOrder.Hold);
            uint sead = AddUnit(world, 1, UnitClass.SEAD, new TileCoord(12, 10), UnitOrder.Hold);

            var water = new TestWaterDepthField(1200);
            var shore = new TestShorelineSampler();
            world.AttachCombat(new FlatTerrainHeightField(), new NoUrbanCoverSampler(),
                new CivisStore(new CivisGoodsCatalog()));
            var grid = new WaterNavGrid(WorldGrid.DefaultWidth * 10, WorldGrid.DefaultHeight * 10, water, shore);
            world.AttachNavy(grid, world.Inventory);
            AirCombatSystem air = world.AttachAir();
            air.AddAirfield(103);
            foreach (uint airUnitId in new[] { fighter, sead })
            {
                air.EnsureSortie(airUnitId);
                AirSortieState sortie = air.Sorties[airUnitId];
                sortie.HomeSiteId = 103;
                sortie.Phase = AirSortiePhase.Landed;
                air.Sorties[airUnitId] = sortie;
                world.Inventory.Add("polity:1", "polity:1", "site:103", "fuel",
                    AirConstants.FuelUnitsPerLaunch * 2L, 500L, 0);
                world.Inventory.Add("polity:1", "polity:1", "site:103", "air_munitions",
                    AirConstants.MunitionsPerLaunch * 2L, 9000L, 0);
            }
            world.Navy.EnsureUnit(landing);
            world.Navy.EnsureUnit(frigate);

            var planner = new LordAiPlannerSystem(world);
            PlannerTickResult result = planner.Tick(0);
            Assert(planner.Memory[1].Mode == PlannerMode.War, "active conflict selects war execution");
            Assert(result.ActionsRejected == 0, "war execution obeys the same command barrier");
            Assert(world.Units[infantry].Order == UnitOrder.CaptureSite, "infantry assaults the goal");
            Assert(world.Units[armor].Order == UnitOrder.CaptureSite, "armor supports the assault");
            Assert(world.Units[artillery].Order == UnitOrder.Bombard, "artillery prepares the breach");
            Assert(world.Units[landing].Order == UnitOrder.AmphibiousAssault, "landing craft execute amphibious assault");
            Assert(planner.DomainCommands.Any(c => c.Kind == "navy.amphibious" && c.UnitId == landing
                && c.EscortUnitId == frigate), "landing craft are paired with frigate escort");
            Assert(world.Units[fighter].Order == UnitOrder.CAP, "fighters fly CAP from the owned airfield");
            Assert(world.Units[sead].Order == UnitOrder.SEAD, "SEAD aircraft suppress enemy air defense");
            Assert(world.Units[frigate].Order == UnitOrder.Bombard || world.Units[frigate].Order == UnitOrder.EscortConvoy,
                "frigate supports NGFS or convoy escort");
            Assert(planner.DomainCommands.Any(c => c.Kind == "land.artillery")
                && planner.DomainCommands.Any(c => c.Kind == "air.cap")
                && planner.DomainCommands.Any(c => c.Kind == "air.sead"),
                "combined arms domain commands cover land, sea and air");
            Assert(result.SupplyEscorts >= 1, "own supply convoy protection is planned");
            Assert(world.Combat.Units[infantry].CaptureTargetSiteId == 102u,
                "infantry receives capture target in land combat runtime");
            Assert(world.Navy.Units[landing].DestinationCell.HasValue,
                "landing craft receives a navigable naval destination");
            Assert(world.Navy.Units.ContainsKey(frigate) && world.Navy.Units[frigate].DestinationCell.HasValue,
                "frigate escort follows the landing force");
            Assert(air.Sorties[fighter].IsAirborne && air.Sorties[sead].IsAirborne,
                "CAP and SEAD sorties launch from the registered airfield");
        }

        private static void TestRationalPeaceAndPersistence()
        {
            CivisWorldState world = NewWorld();
            DiplomaticRelationState rel = world.GetOrCreateRelation(1, 2);
            rel.State = DiplomaticState.ActiveConflict;
            rel.WarGoalInitiatorId = 1;
            rel.ActiveWarGoal = WarGoalType.DemilitarizeSite;
            rel.WarGoalTargetSiteId = 101;
            world.Sites[101].OwnerPolityId = 2; // captured enemy goal site
            world.Polities[1].OwnedTiles.Add(world.Sites[101].Tile);

            var planner = new LordAiPlannerSystem(world);
            PlannerTickResult achieved = planner.Tick(0);
            Assert(planner.Memory[1].Mode == PlannerMode.Peace, "achieved war goal selects peace planner");
            Assert(achieved.PeaceOffers == 1, "achieved goal emits one concrete peace offer");
            Assert(rel.State == DiplomaticState.Cooperative, "peace offer uses the canonical negotiation command");
            Assert(planner.Decisions.Any(d => d.Kind == "peace" && d.Reason == "goal_achieved"),
                "peace rationale is observable");

            // Supply collapse leads to status-quo peace, after the negotiation cooldown.
            CivisWorldState collapsedWorld = NewWorld();
            DiplomaticRelationState collapsedRel = collapsedWorld.GetOrCreateRelation(1, 2);
            collapsedRel.State = DiplomaticState.ActiveConflict;
            collapsedRel.WarGoalInitiatorId = 1;
            collapsedRel.ActiveWarGoal = WarGoalType.AnnexTile;
            collapsedRel.WarGoalTargetSiteId = 102;
            collapsedWorld.Sites[101].SupplyLevelBp = 0;
            collapsedWorld.Sites[103].SupplyLevelBp = 0;
            var collapsedPlanner = new LordAiPlannerSystem(collapsedWorld);
            PlannerTickResult collapse = collapsedPlanner.Tick(0);
            Assert(collapse.PeaceOffers == 1, "supply collapse emits status-quo peace");
            Assert(collapsedPlanner.Decisions.Any(d => d.Kind == "peace" && d.Reason == "supply_collapse"),
                "collapse rationale is observable");
            Assert(collapsedRel.State == DiplomaticState.Cooperative, "collapse peace ends the war");

            // Planner memory and decisions round-trip through the keyed codec.
            using (var stream = new MemoryKeyedStream())
            {
                var writer = new KeyedBlockWriter();
                planner.SaveTo(writer);
                writer.FlushTo(stream);
                stream.ResetForRead();
                KeyedBlockReader reader = KeyedBlockReader.ReadFrom(stream);
                LordAiPlannerSystem restored = LordAiPlannerSystem.LoadFrom(reader, world);
                Assert(restored.Memory[1].Mode == PlannerMode.Peace, "planner memory survives save/load");
                Assert(restored.Decisions.Count == planner.Decisions.Count, "decision ledger survives save/load");
                Assert(restored.Decisions[0].Canonical() == planner.Decisions[0].Canonical(),
                    "decision canonical form is stable across save/load");
            }
        }

        private static CivisWorldState NewWorld()
        {
            var world = new CivisWorldState();
            world.Polities[1] = new PolityState
            {
                PolityId = 1, Name = "Baroness Vane", Type = PolityType.Lord, HqSiteId = 101,
                Flags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled,
                TreasuryMinor = 50000000
            };
            world.Polities[2] = new PolityState
            {
                PolityId = 2, Name = "Ironhand", Type = PolityType.Lord, HqSiteId = 102,
                Flags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled,
                TreasuryMinor = 50000000
            };
            world.Polities[1].OwnedTiles.Add(new TileCoord(12, 11));
            world.Polities[2].OwnedTiles.Add(new TileCoord(13, 11));
            world.Sites[101] = new BaseSiteState
            {
                SiteId = 101, Name = "Vane Keep", Type = SiteType.MainHQ, OwnerPolityId = 1,
                Tile = new TileCoord(12, 11), SupplyLevelBp = 8000
            };
            world.Sites[102] = new BaseSiteState
            {
                SiteId = 102, Name = "Ironhand FOB", Type = SiteType.FOB, OwnerPolityId = 2,
                Tile = new TileCoord(13, 11), SupplyLevelBp = 8000
            };
            world.Sites[103] = new BaseSiteState
            {
                SiteId = 103, Name = "Vane Airfield", Type = SiteType.Airfield, OwnerPolityId = 1,
                Tile = new TileCoord(12, 10), SupplyLevelBp = CivisConstants.BasisPointsMax,
                HealthBp = 10000
            };
            world.Ledger.Post("polity:1", "cash", "opening_equity", 100000000L, "planner_test_fund", 0);
            world.Ledger.Post("polity:2", "cash", "opening_equity", 100000000L, "planner_test_fund", 0);
            return world;
        }

        private static uint AddUnit(CivisWorldState world, uint polity, UnitClass unitClass,
            TileCoord tile, UnitOrder order)
        {
            uint id = 5000u + (uint)world.Units.Count;
            world.Units[id] = new UnitGroupState
            {
                UnitId = id, PolityId = polity, Class = unitClass,
                Domain = unitClass == UnitClass.Fighter || unitClass == UnitClass.SEAD
                    ? Domain.Air : unitClass == UnitClass.Frigate || unitClass == UnitClass.LandingCraft
                        ? Domain.Sea : Domain.Land,
                Tile = tile, Order = order, HealthBp = 10000, SupplyBp = 10000,
                HomeSiteId = polity == 1 ? 101u : 102u
            };
            return id;
        }

        private static void Assert(bool condition, string message)
        {
            _checks++;
            if (!condition)
            {
                throw new InvalidOperationException("PLANNER ASSERTION FAILED: " + message);
            }
        }
    }

    internal static class PolityStateTestExtensions
    {
        // Documents that supply is carried on BaseSiteState; no-op keeps the test setup explicit.
        internal static void SupplyLevelForTest(this PolityState polity) { }
    }
}
