using System;
using System.Collections.Generic;
using Wsii.Civis.Core;

namespace Wsii.Civis.Core.Tests
{
    /// <summary>
    /// Slice-1/2/3 tests folded in from the main line. They exercise the compatibility
    /// adapters layered over canonical Civis types; canonical tests stay in Program.cs.
    /// </summary>
    public static class FoldedSliceTests
    {
        private static int _checks;

        public static int Run()
        {
            TestSlice1TileGridCultureAndEmergentDiplomacy();
            TestSlice2InventorySpoilageTradeAndSupplyInterdiction();
            TestSlice3LandCombatAndLittoralNavy();
            return _checks;
        }

        private static void SliceAssert(bool condition, string message)
        {
            _checks++;
            if (!condition) throw new InvalidOperationException("ASSERTION FAILED: " + message);
        }

        private static void SliceAssertThrows<TException>(Action action, string message) where TException : Exception
        {
            _checks++;
            try { action(); }
            catch (TException) { return; }
            throw new InvalidOperationException("ASSERTION FAILED (no throw): " + message);
        }

        private static void TestSlice1TileGridCultureAndEmergentDiplomacy()
        {
            // 1. Dynamic TileGrid: vanilla 14,336m vs MapExt2 57,344m (4x4)
            var vanillaGrid = new TileGrid(14336f, 23);
            var extGrid = new TileGrid(57344f, 46);
            SliceAssert(Math.Abs(vanillaGrid.TileSizeMeters - (14336f / 23f)) < 0.01f, "Vanilla TileSizeMeters matches 14336/23");
            SliceAssert(Math.Abs(extGrid.TileSizeMeters - (57344f / 46f)) < 0.01f, "MapExt2 TileSizeMeters scales dynamically");

            var centerTile = new TileCoord(11, 11);
            var worldPos = vanillaGrid.TileToWorldCenter(centerTile);
            SliceAssert(vanillaGrid.WorldToTile(worldPos).Equals(centerTile), "WorldToTile(TileToWorldCenter) round-trips");
            SliceAssert(TileGrid.AreAdjacent(new TileCoord(4, 4), new TileCoord(5, 4)), "Orthogonal tiles adjacent");
            SliceAssert(!TileGrid.AreAdjacent(new TileCoord(4, 4), new TileCoord(5, 5)), "Diagonal tiles not orthogonal-adjacent");

            int adjCount = TileGrid.CountBorderAdjacencies(
                new[] { new TileCoord(4, 4) },
                new[] { new TileCoord(5, 4), new TileCoord(4, 5) });
            SliceAssert(adjCount == 2, "CountBorderAdjacencies counts 2 shared orthogonal edges");

            // 2. Civis N2 CultureProfile (integer RMS distance + peace bias)
            SliceAssert(CultureProfileSliceShim.CulturalDistanceMilli(42, 42) == 0, "Identical culture seed has 0 distance");
            int dist12 = CultureProfileSliceShim.CulturalDistanceMilli(20261121u, 20261199u);
            int bias12 = CultureProfileSliceShim.CulturePeaceBias(20261121u, 20261199u);
            SliceAssert(dist12 > 0 && dist12 <= 1000, "Distinct seeds have positive bounded cultural distance");
            SliceAssert(bias12 >= 0 && bias12 <= 3000, "CulturePeaceBias bounded in [0..3000]");

            // 3. @slice-1 Neutral Coexistence soak (10+ days untouched, zero waves/war)
            var world = new CivisWorldState { WorldSizeMeters = 57344f, GridDimension = 46 };
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s1-lord-1",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                Name = "Baroness Vane",
                PolityType = PolityType.Lord,
                TileX = 4,
                TileY = 4
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s1-lord-2",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 2,
                Name = "Archduke Kael",
                PolityType = PolityType.Lord,
                TileX = 18,
                TileY = 18
            });

            for (int day = 0; day < 12; day++)
            {
                world.CurrentTick += 24;
                DiplomacyEngine.AdvanceDay(world, world.GetTileGrid());
            }

            SliceAssert(world.GetOrCreateRelation(0, 1).State == DiplomaticState.Cooperative && world.GetOrCreateRelation(0, 1).Standing == 0,
                "Player-Lord 1 remains Cooperative standing 0 after 12-day soak");
            SliceAssert(world.GetOrCreateRelation(0, 2).State == DiplomaticState.Cooperative && world.GetOrCreateRelation(0, 2).Standing == 0,
                "Player-Lord 2 remains Cooperative standing 0 after 12-day soak");
            SliceAssert(world.GetOrCreateRelation(1, 2).State == DiplomaticState.Cooperative,
                "Lord-vs-Lord starts and stays Cooperative when distant");

            // 4. 4-Signal Emergent Diplomacy: Trade boosts standing, Tribute posts double-entry, Border forts escalate unless OpenBorders
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s1-trade-0-1",
                Type = "diplomacy.propose_treaty",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                SourcePolityId = 0,
                TargetPolityId = 1,
                TreatyType = TreatyType.Trade
            });

            // Add timed Tribute treaty on (0,1) expiring in 2 days
            var rel01 = world.GetOrCreateRelation(0, 1);
            rel01.Treaties.Add(new TreatyRecord
            {
                TreatyId = 9001,
                Type = TreatyType.Tribute,
                Status = TreatyStatus.Active,
                SignedTick = world.CurrentTick,
                ExpirationTick = world.CurrentTick + 48,
                TributeMinorPerCycle = 10000
            });

            long p0Before = world.Polities[0].TreasuryMinor;
            long p1Before = world.Polities[1].TreasuryMinor;
            world.CurrentTick += 24;
            var day1 = DiplomacyEngine.AdvanceDay(world, world.GetTileGrid());
            SliceAssert(day1.TributeTransfers == 1, "Tribute transfer executed once");
            SliceAssert(world.Polities[0].TreasuryMinor == p0Before + 10000 && world.Polities[1].TreasuryMinor == p1Before - 10000,
                "Tribute updates both treasuries cleanly");
            SliceAssert(rel01.Standing > 0, "Active Trade treaty increases standing");

            world.CurrentTick += 24;
            var day2 = DiplomacyEngine.AdvanceDay(world, world.GetTileGrid());
            SliceAssert(day2.TreatiesExpired >= 1 && rel01.Treaties[1].Status == TreatyStatus.Expired,
                "Timed treaty expires at ExpirationTick");

            // Border friction from adjacent Fort escalates (1,2) until OpenBorders cools it
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s1-fort-1",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                SourcePolityId = 1,
                SiteId = 410,
                SiteType = SiteType.Fort,
                TileX = 17,
                TileY = 18
            });
            for (int d = 0; d < 8; d++)
            {
                world.CurrentTick += 24;
                DiplomacyEngine.AdvanceDay(world, world.GetTileGrid());
            }

            var rel12 = world.GetOrCreateRelation(1, 2);
            SliceAssert(rel12.BorderTensionMilli >= 500 && rel12.State == DiplomaticState.Strained,
                "Border Fort next to neighbor escalates relation to Strained");

            // OpenBorders treaty cools border tension cleanly
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s1-openborders-1-2",
                Type = "diplomacy.propose_treaty",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                SourcePolityId = 1,
                TargetPolityId = 2,
                TreatyType = TreatyType.OpenBorders
            });
            int tensionBeforeOpenBorders = rel12.BorderTensionMilli;
            world.CurrentTick += 24;
            DiplomacyEngine.AdvanceDay(world, world.GetTileGrid());
            SliceAssert(rel12.BorderTensionMilli < tensionBeforeOpenBorders, "OpenBorders reduces border tension");

            // Shared enemy boosts standing between Player (0) and Lord (1)
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s1-raider-3",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                SourcePolityId = 3,
                Name = "Forest Raiders",
                PolityType = PolityType.Raider,
                TileX = 6,
                TileY = 4
            });
            int standingBeforeSharedEnemy = rel01.Standing;
            world.CurrentTick += 24;
            DiplomacyEngine.AdvanceDay(world, world.GetTileGrid());
            SliceAssert(rel01.Standing > standingBeforeSharedEnemy, "Shared Raider enemy + Trade boosts standing");

            // 5. WarGoal AnnexTile + ClearRaiders + MapExt2 KeyedCodec persistence
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s1-kael-fob",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                SourcePolityId = 2,
                SiteId = 420,
                SiteType = SiteType.AuxBase,
                TileX = 15,
                TileY = 15
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s1-annex-peace",
                Type = "diplomacy.negotiate_peace",
                ExpectedRevision = world.Commands.Revision,
                RequestedTick = world.CurrentTick,
                SourcePolityId = 0,
                TargetPolityId = 2,
                SiteId = 420,
                WarGoalType = WarGoalType.AnnexTile
            });
            SliceAssert(world.Sites[420].OwnerPolityId == 0 && world.Polities[0].OwnedTiles.Contains(new TileCoord(15, 15)),
                "AnnexTile peace transfers AuxBase and tile permanently to Player");

            int standingLord1BeforeRaiderClear = rel01.Standing;
            DiplomacyEngine.ResolveWarGoalAndSignPeace(world, 0, 3, WarGoalType.ClearRaiders, world.Polities[3].HqSiteId);
            SliceAssert(rel01.Standing == standingLord1BeforeRaiderClear + 100, "Clearing RaiderCamp grants +100 standing to nearby Neutral Lord");

            bool prevStrict = KeyedCodec.StrictTagMismatch;
            try
            {
                KeyedCodec.StrictTagMismatch = true;
                string before = world.ComputeStateChecksum();
                using (var ms = new MemoryKeyedStream())
                {
                    world.Save(ms);
                    ms.ResetForRead();
                    CivisWorldState loaded = CivisWorldState.Load(ms);
                    SliceAssert(loaded.WorldSizeMeters == 57344f && loaded.GridDimension == 46, "MapExt2 grid metadata persisted");
                    SliceAssert(string.Equals(before, loaded.ComputeStateChecksum(), StringComparison.Ordinal), "Slice 1 state checksum matches across save/load");
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevStrict;
            }
        }

        private static void TestSlice2InventorySpoilageTradeAndSupplyInterdiction()
        {
            // 1. FIFO ordering + atomic rollback + spoilage book-to-lot conservation
            var world = new CivisWorldState();
            int initialFood = world.Inventory.QuantityAtSite(100, "food");
            SliceAssert(initialFood == 100, "Genesis food lot seeded at Player HQ 100");
            world.AssertAllInvariants();

            // Atomic shortfall rollback: attempting to consume 9999 food leaves store untouched
            bool shortOk = world.Inventory.ConsumeFifo("polity:0", 100, "food", 9999, out _, out _);
            SliceAssert(!shortOk && world.Inventory.QuantityAtSite(100, "food") == 100,
                "FIFO shortfall rolls back atomically");

            // Cold-chain spoilage: 2 warm ticks grace, 3rd tick spoils ceil(10%)
            world.Inventory.AddLot("polity:0", "site:100", 100, "medicine", 50, 4500, 0, "lot-med-cold");
            world.Ledger.Post("polity:0", "inventory", "opening_equity", 50 * 4500, "med_stock", 0);
            world.Inventory.AdvanceSpoilage(world.Ledger, 1, coldChainAvailable: false);
            world.Inventory.AdvanceSpoilage(world.Ledger, 2, coldChainAvailable: false);
            SliceAssert(world.Inventory.QuantityAtSite(100, "medicine") == 50, "Cold-chain 2-tick warm grace preserves medicine");
            long spoiledMinor = world.Inventory.AdvanceSpoilage(world.Ledger, 3, coldChainAvailable: false);
            SliceAssert(spoiledMinor == 5 * 4500 && world.Inventory.QuantityAtSite(100, "medicine") == 45,
                "Cold-chain 3rd warm tick spoils ceil(10%) = 5 units");
            world.AssertAllInvariants();

            // 2. BDD Scenario: TradePact -> physical TradeConvoy -> positive treasury delta for both polities
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s2-lord-1",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                Name = "Baroness Vane",
                PolityType = PolityType.Lord,
                TileX = 4,
                TileY = 4,
                TreasuryMinor = 50000000
            });
            uint vaneHq = world.Polities[1].HqSiteId;
            world.Inventory.AddLot("polity:1", "site:" + vaneHq, vaneHq, "industrial_goods", 80, 1500, 0, "lot-vane-ind");
            world.Ledger.Post("polity:1", "inventory", "opening_equity", 80 * 1500, "vane_stock", 0);

            world.Routes.AddEdge("road-100-vane", 100, vaneHq, travelTicks: 2);
            world.Routes.AddEdge("road-100-alt", 100, 102, travelTicks: 2);
            world.Routes.AddEdge("road-alt-vane", 102, vaneHq, travelTicks: 2);

            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s2-trade-0-1",
                Type = "diplomacy.propose_treaty",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 1,
                TreatyType = TreatyType.Trade
            });

            long p0BeforeTrade = world.Polities[0].TreasuryMinor;
            long p1BeforeTrade = world.Polities[1].TreasuryMinor;
            int standingBeforeTrade = world.GetOrCreateRelation(0, 1).Standing;

            var tradeConvoy = ConvoyService.DispatchTradeConvoy(world, 1, 0, vaneHq, 100, "industrial_goods", 40);
            SliceAssert(tradeConvoy.Status == ConvoyStatus.InTransit, "TradeConvoy dispatched in transit");
            SliceAssert(world.Inventory.QuantityAtSite(vaneHq, "industrial_goods") == 40, "Seller site stock moved into transit custody");

            // Tick 1: still in transit; Tick 2: arrives at Player HQ 100
            ConvoyService.AdvanceTick(world);
            SliceAssert(tradeConvoy.Status == ConvoyStatus.InTransit, "TradeConvoy still in transit on tick 1");
            ConvoyService.AdvanceTick(world);
            SliceAssert(tradeConvoy.Status == ConvoyStatus.Returning, "TradeConvoy arrived and entered Returning on tick 2");
            SliceAssert(world.Inventory.QuantityAtSite(100, "industrial_goods") == 40, "Buyer HQ physically received 40 units");
            SliceAssert(world.Polities[0].TreasuryMinor > p0BeforeTrade && world.Polities[1].TreasuryMinor > p1BeforeTrade,
                "Both polities record positive integer treasury delta on TradeConvoy arrival");
            SliceAssert(world.Ledger.Balance("polity:0", "escrow") == 0, "Buyer escrow cleared to zero");
            SliceAssert(world.GetOrCreateRelation(0, 1).Standing > standingBeforeTrade, "TradeConvoy increases standing");

            ConvoyService.AdvanceTick(world);
            ConvoyService.AdvanceTick(world);
            SliceAssert(tradeConvoy.Status == ConvoyStatus.Returned, "TradeConvoy vehicle returned after return leg");

            // 3. BDD Scenario: Road closure holds convoy (F1 oracle), Reroute top-up, and Raider ambush
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s2-aux-102",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                SiteId = 102,
                SiteType = SiteType.AuxBase,
                TileX = 12,
                TileY = 11
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s2-fob-103",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                SiteId = 103,
                SiteType = SiteType.FOB,
                TileX = 13,
                TileY = 11
            });
            world.Routes.AddEdge("road-100-103", 100, 103, travelTicks: 2);
            world.Routes.AddEdge("road-102-103", 102, 103, travelTicks: 3);

            var supplyConvoy = ConvoyService.DispatchSupplyConvoy(world, 0, 100, 103, "food", 20);
            SliceAssert(supplyConvoy.Status == ConvoyStatus.InTransit && supplyConvoy.TotalOutboundTicks == 2,
                "SupplyConvoy takes direct 2-tick route initially");

            // Close direct road -> convoy transitions to Held for 2 ticks (F1 oracle)
            world.Routes.SetEdgeClosed("road-100-103", true);
            ConvoyService.AdvanceTick(world);
            ConvoyService.AdvanceTick(world);
            SliceAssert(supplyConvoy.Status == ConvoyStatus.Held && supplyConvoy.HoldTicks == 2 && supplyConvoy.RemainingEdgeTicks == 2,
                "Closed edge holds convoy without decrementing RemainingEdgeTicks");

            // Reroute via 100 -> 102 -> 103 (travelTicks 2 + 3 = 5) with escrow top-up
            long escrowBeforeReroute = supplyConvoy.EscrowMinor;
            SliceAssert(ConvoyService.RerouteConvoy(world, supplyConvoy.ConvoyId), "RerouteConvoy succeeds on alternate path");
            SliceAssert(supplyConvoy.Status == ConvoyStatus.InTransit && supplyConvoy.EscrowMinor > escrowBeforeReroute,
                "Reroute resumes InTransit and tops up escrow");

            for (int t = 0; t < 5; t++)
            {
                ConvoyService.AdvanceTick(world);
            }

            SliceAssert(supplyConvoy.Status == ConvoyStatus.Returning && world.Inventory.QuantityAtSite(103, "food") == 20,
                "Rerouted SupplyConvoy physically delivers 20 food to FOB 103");

            // Raider ambush on TradeConvoy: zero phantom payment & exact conservation
            var ambushedTrade = ConvoyService.DispatchTradeConvoy(world, 1, 0, vaneHq, 100, "industrial_goods", 10);
            long vaneTreasuryBeforeAmbush = world.Polities[1].TreasuryMinor;
            SliceAssert(ConvoyService.InterdictConvoy(world, ambushedTrade.ConvoyId, 99), "Raider interdicts TradeConvoy");
            SliceAssert(ambushedTrade.Status == ConvoyStatus.Interdicted, "Ambushed convoy marked Interdicted");
            SliceAssert(world.Polities[1].TreasuryMinor == vaneTreasuryBeforeAmbush, "Zero phantom payment to seller on interdiction");
            world.AssertAllInvariants();

            // 4. BDD Scenario: Physical supply interdiction starves enemy Ironhand FOB
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s2-ironhand",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                Name = "Ironhand Dominion",
                PolityType = PolityType.Lord,
                TileX = 2,
                TileY = 18,
                TreasuryMinor = 60000000
            });
            uint ironHq = world.Polities[3].HqSiteId;
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s2-iron-fob",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                SiteId = 301,
                SiteType = SiteType.FOB,
                TileX = 5,
                TileY = 15
            });
            world.Inventory.AddLot("polity:3", "site:" + ironHq, ironHq, "heavy_ordnance", 200, 5000, 0, "lot-iron-hq");
            world.Inventory.AddLot("polity:3", "site:301", 301, "small_arms_ammo", 160, 2500, 0, "lot-iron-fob");
            world.Ledger.Post("polity:3", "inventory", "opening_equity", (200 * 5000L) + (160 * 2500L), "iron_stock", 0);
            world.Sites[301].SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(301);
            SliceAssert(world.Sites[301].SupplyLevelBp == 8000, "Ironhand FOB starts at 8000 bp supply");

            world.Routes.AddEdge("road-iron-fob", ironHq, 301, travelTicks: 2);
            var ironSupply = ConvoyService.DispatchSupplyConvoy(world, 3, ironHq, 301, "heavy_ordnance", 80);
            SliceAssert(ConvoyService.InterdictConvoy(world, ironSupply.ConvoyId, 0), "Player intercepts Ironhand SupplyConvoy");

            // Sustained combat drains FOB 301 completely -> 0 bp -> cannot rearm/spawn
            SliceAssert(ConvoyService.ConsumeSiteCombatSupply(world, 301, "small_arms_ammo", 160), "FOB expends remaining ammo in combat");
            SliceAssert(world.Sites[301].SupplyLevelBp == 0, "FOB SupplyLevelBp drops to 0");
            SliceAssert(!ConvoyService.CanSiteSpawnOrRearm(world, 301), "Starved FOB cannot spawn or rearm");

            // New physical convoy restores FOB capability
            var reliefConvoy = ConvoyService.DispatchSupplyConvoy(world, 3, ironHq, 301, "heavy_ordnance", 60);
            // Save & load mid-transit with StrictTagMismatch = true
            bool prevStrict = KeyedCodec.StrictTagMismatch;
            try
            {
                KeyedCodec.StrictTagMismatch = true;
                string before = world.ComputeStateChecksum();
                using (var ms = new MemoryKeyedStream())
                {
                    world.Save(ms);
                    ms.ResetForRead();
                    CivisWorldState loaded = CivisWorldState.Load(ms);
                    SliceAssert(string.Equals(before, loaded.ComputeStateChecksum(), StringComparison.Ordinal),
                        "Slice 2 Save/Load checksum matches with active lots, routes, and in-transit convoy");
                    loaded.AssertAllInvariants();

                    ConvoyService.AdvanceTick(loaded);
                    ConvoyService.AdvanceTick(loaded);
                    SliceAssert(loaded.Sites[301].SupplyLevelBp > 0 && ConvoyService.CanSiteSpawnOrRearm(loaded, 301),
                        "Delivered relief SupplyConvoy restores FOB rearm/spawn capability after reload");
                    SliceAssert(loaded.Convoys[reliefConvoy.ConvoyId].Status == ConvoyStatus.Returning,
                        "Relief convoy enters Returning after reload");
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevStrict;
            }
        }

        private static void TestSlice3LandCombatAndLittoralNavy()
        {
            var world = new CivisWorldState();
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-neutral-vane",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                Name = "Baroness Vane",
                PolityType = PolityType.Lord,
                TileX = 4,
                TileY = 4
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-ironhand",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                Name = "Ironhand Dominion",
                PolityType = PolityType.Lord,
                TileX = 2,
                TileY = 18
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-iron-aux",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                SiteId = 310,
                SiteType = SiteType.AuxBase,
                Name = "Ironhand Coastal Outpost",
                TileX = 6,
                TileY = 12
            });

            // 1. Units & ROE: hold fire on Neutral Lord, engage hostile Lord
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p0-inf",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5001,
                SiteId = 100,
                UnitClass = UnitClass.Infantry,
                Order = UnitOrder.CaptureSite
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p0-armor",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5002,
                SiteId = 100,
                UnitClass = UnitClass.Armor,
                Order = UnitOrder.AttackMove
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p0-arty",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5003,
                SiteId = 100,
                UnitClass = UnitClass.Artillery,
                Order = UnitOrder.Bombard
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p1-vane-inf",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                UnitId = 5101,
                UnitClass = UnitClass.Infantry,
                Order = UnitOrder.Hold
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p3-garrison",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5301,
                SiteId = 310,
                UnitClass = UnitClass.Infantry,
                Order = UnitOrder.Hold
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p3-tank",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5302,
                SiteId = 310,
                UnitClass = UnitClass.Armor,
                Order = UnitOrder.Hold
            });

            var neutralRoe = LandCombatEngine.ResolveEngagement(world, 5002, 5101);
            SliceAssert(!neutralRoe.Engaged && neutralRoe.Reason == "roe-hold-fire", "Land ROE holds fire against Neutral Lord");

            // Flip Player <-> Ironhand to ActiveConflict
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-war-0-3",
                Type = "god.whisper_of_war",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 3,
                SiteId = 310,
                WarGoalType = WarGoalType.AnnexTile
            });

            // Armor frontal protection vs Infantry small arms vs Rear shot
            int frontArmorDmg = LandCombatEngine.EvaluateArmorMultiplierBp(UnitClass.Infantry, UnitClass.Armor, SliceArmorZone.Front);
            int rearArmorDmg = LandCombatEngine.EvaluateArmorMultiplierBp(UnitClass.Armor, UnitClass.Armor, SliceArmorZone.Rear);
            SliceAssert(frontArmorDmg == 1500 && rearArmorDmg == 14000, "Directional RHA armor multipliers match spec");

            // Urban cover reduces damage to Infantry
            var openHit = LandCombatEngine.ResolveEngagement(world, 5002, 5301, defenderBuildingDensity: 0, defenderInFort: false);
            int openDmg = openHit.DamageDealtBp;
            world.Units[5301].HealthBp = 10000;
            world.Units[5301].MoraleBp = 10000;
            var urbanHit = LandCombatEngine.ResolveEngagement(world, 5002, 5301, defenderBuildingDensity: 6, defenderInFort: true);
            SliceAssert(urbanHit.Engaged && urbanHit.DamageDealtBp < openDmg, "Urban cover reduces incoming Infantry damage");

            // Armor alone cannot capture BaseSite; defended BaseSite blocks Infantry capture until garrison breaks to RTB
            SliceAssert(!LandCombatEngine.AdvanceSiteCapture(world, 5002, 310), "Armor alone cannot capture BaseSite");
            SliceAssert(!LandCombatEngine.AdvanceSiteCapture(world, 5001, 310), "Active garrison blocks Infantry capture");

            // Suppress & break garrison morale below 2000 -> breaks to RTB (never despawns)
            for (int volley = 0; volley < 4 && world.Units[5301].Order != UnitOrder.RTB; volley++)
            {
                LandCombatEngine.ResolveEngagement(world, 5003, 5301, defenderBuildingDensity: 4, defenderInFort: false);
            }

            SliceAssert(world.Units[5301].Order == UnitOrder.RTB && world.Units[5301].HealthBp > 0,
                "Broken Infantry garrison retreats via RTB without despawning");
            SliceAssert(world.Events.Exists(e => e.StartsWith("combat.counter_battery.signature.v1:", StringComparison.Ordinal)),
                "Artillery firing emits counter-battery radar signature");

            // Break or destroy remaining defending Armor 5302 at site 310 before Infantry can capture
            for (int shot = 0; shot < 5 && world.Units[5302].HealthBp > 0 && world.Units[5302].Order != UnitOrder.RTB; shot++)
            {
                LandCombatEngine.ResolveEngagement(world, 5002, 5302, hitZone: SliceArmorZone.Rear);
            }

            // Capture outpost intact with Infantry once all defenders are broken/cleared
            for (int tick = 0; tick < 8 && world.Sites[310].OwnerPolityId != 0; tick++)
            {
                SliceAssert(LandCombatEngine.AdvanceSiteCapture(world, 5001, 310, stepBp: 2500), "Infantry advances site capture");
            }

            SliceAssert(world.Sites[310].OwnerPolityId == 0 && world.Polities[0].OwnedTiles.Contains(new TileCoord(6, 12)),
                "Infantry captures hostile Auxiliary Outpost intact");

            // Zero-A* ray-fan direct drive detours around obstacle
            var startPos = new Vec3(0f, 0f, 0f);
            var targetPos = new Vec3(0f, 0f, 100f);
            var step = LandCombatEngine.ComputeDirectDriveStep(startPos, targetPos, 20f, p => Math.Abs(p.X) < 3f && p.Z > 5f);
            SliceAssert(Math.Abs(step.X) >= 3f && step.Z > 0f, "DirectDrive detours cleanly around frontal obstacle");

            // 2. Littoral Navy & Amphibious Operations
            var waterGrid = new SliceWaterNavGrid(23);
            waterGrid.SetCell(3, 17, depthMeters: 9.0f, slopeDegrees: 0f);
            waterGrid.SetCell(4, 17, depthMeters: 6.0f, slopeDegrees: 0f);
            waterGrid.SetCell(5, 17, depthMeters: 3.0f, slopeDegrees: 0f);
            waterGrid.SetCell(6, 17, depthMeters: 0.1f, slopeDegrees: 8.0f, isBeachhead: true);  // valid beach
            waterGrid.SetCell(6, 16, depthMeters: 0.1f, slopeDegrees: 28.0f, isBeachhead: true); // steep cliff >= 15 deg

            SliceAssert(waterGrid.CanNavigate(UnitClass.Carrier, new TileCoord(3, 17)), "Carrier navigates 9m deep water");
            SliceAssert(!waterGrid.CanNavigate(UnitClass.Carrier, new TileCoord(4, 17)), "Carrier blocked from 6m water (draft 8m)");
            SliceAssert(waterGrid.CanNavigate(UnitClass.Frigate, new TileCoord(4, 17)), "Frigate navigates 6m coastal channel (draft 5m)");
            SliceAssert(!waterGrid.CanNavigate(UnitClass.Frigate, new TileCoord(5, 17)), "Frigate blocked from 3m shallow bay");
            SliceAssert(waterGrid.CanNavigate(UnitClass.LandingCraft, new TileCoord(5, 17)), "LandingCraft navigates 3m shallow bay (draft 2m)");
            SliceAssert(waterGrid.IsValidBeachhead(new TileCoord(6, 17)) && !waterGrid.IsValidBeachhead(new TileCoord(6, 16)),
                "Beachhead requires slope < 15 deg");

            SliceAssert(waterGrid.FindWaterPath(UnitClass.LandingCraft, new TileCoord(3, 17), new TileCoord(6, 17), out var lcuPath)
                && lcuPath.Count == 4, "LandingCraft finds 4-cell water path to beachhead");

            // Embark & Disembark Infantry
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p3-marines",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5303,
                UnitClass = UnitClass.Infantry,
                Order = UnitOrder.Hold
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p3-lcu",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5304,
                UnitClass = UnitClass.LandingCraft,
                Order = UnitOrder.Hold
            });

            SliceAssert(NavalEngine.EmbarkUnit(world, 5304, 5303) && world.Units[5304].EmbarkedUnitId == 5303, "Infantry embarks onto LandingCraft");
            SliceAssert(!NavalEngine.DisembarkAtBeachhead(world, waterGrid, 5304, new TileCoord(6, 16)), "Reject disembark on steep cliff >= 15 deg");
            SliceAssert(NavalEngine.DisembarkAtBeachhead(world, waterGrid, 5304, new TileCoord(6, 17)), "LandingCraft disembarks Infantry at valid beachhead");
            SliceAssert(world.Units[5304].EmbarkedUnitId == 0 && world.Units[5303].Order == UnitOrder.AttackMove,
                "Disembarked Infantry takes AttackMove order and craft clears EmbarkedUnitId");

            // Mid-transit LandingCraft sinking destroys embarked platoon with zero orphaned entities
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p3-marines-2",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5305,
                UnitClass = UnitClass.Infantry,
                Order = UnitOrder.Hold
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p3-lcu-2",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5306,
                UnitClass = UnitClass.LandingCraft,
                Order = UnitOrder.Hold
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-p0-frigate",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5004,
                UnitClass = UnitClass.Frigate,
                Order = UnitOrder.Patrol
            });
            SliceAssert(NavalEngine.EmbarkUnit(world, 5306, 5305), "Second marine unit embarks");
            SliceAssert(NavalEngine.ResolveNavalStrike(world, 5004, 5306, 10000), "Player Frigate sinks enemy LandingCraft mid-transit");
            SliceAssert(world.Units[5306].HealthBp == 0 && world.Units[5306].EmbarkedUnitId == 0 && !world.Units.ContainsKey(5305),
                "Sinking loaded LandingCraft destroys embarked unit cleanly with zero orphans");

            // Frigate NGFS shore bombardment + Peace treaty with AnnexTile (no game-over)
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-iron-port",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                SiteId = 311,
                SiteType = SiteType.Port,
                TileX = 7,
                TileY = 17
            });
            SliceAssert(NavalEngine.ResolveShoreBombardment(world, 5004, 311, 2000) && world.Sites[311].HealthBp == 8000,
                "Frigate NGFS shore bombardment damages hostile Port");

            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s3-peace-annex",
                Type = "diplomacy.negotiate_peace",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 3,
                SiteId = 311,
                WarGoalType = WarGoalType.AnnexTile
            });
            SliceAssert(world.Sites[311].OwnerPolityId == 0 && world.GetOrCreateRelation(0, 3).State == DiplomaticState.Cooperative,
                "Peace treaty transfers annexed coastal Port permanently without game-over");

            bool prevStrict = KeyedCodec.StrictTagMismatch;
            try
            {
                KeyedCodec.StrictTagMismatch = true;
                string before = world.ComputeStateChecksum();
                using (var ms = new MemoryKeyedStream())
                {
                    world.Save(ms);
                    ms.ResetForRead();
                    CivisWorldState loaded = CivisWorldState.Load(ms);
                    SliceAssert(string.Equals(before, loaded.ComputeStateChecksum(), StringComparison.Ordinal),
                        "Slice 3 Save/Load checksum matches with standing Land/Sea units and captured bases");
                    loaded.AssertAllInvariants();
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevStrict;
            }
        }
    }
}
