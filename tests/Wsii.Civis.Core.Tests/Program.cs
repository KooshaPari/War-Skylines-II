using System;
using System.IO;
using Wsii.Civis.Core;

namespace Wsii.Civis.Core.Tests
{
    public static class Program
    {
        private static int _checks;

        public static int Main()
        {
            TestPolityPairAndDiplomaticRules();
            TestLedgerInvariantsAndRejections();
            TestCommandLedgerIdempotency();
            TestWorldStateCoexistenceWhisperPeaceRebellionAndBreach();
            TestKeyedSerializationRoundTripAndStrictMode();
            TestSlice1TileGridCultureAndEmergentDiplomacy();
            TestSlice2InventorySpoilageTradeAndSupplyInterdiction();
            TestSlice3LandCombatAndLittoralNavy();
            TestSlice4AirbasesIadsLordAiAndContinuousSoak();

            Console.WriteLine("PASS Wsii.Civis.Core.Tests checks=" + _checks);
            return 0;
        }

        private static void Assert(bool condition, string message)
        {
            _checks++;
            if (!condition)
            {
                throw new InvalidOperationException("ASSERTION FAILED: " + message);
            }
        }

        private static void AssertThrows<TException>(Action action, string message) where TException : Exception
        {
            _checks++;
            try
            {
                action();
            }
            catch (TException)
            {
                return;
            }

            throw new InvalidOperationException("EXPECTED " + typeof(TException).Name + ": " + message);
        }

        private static void TestPolityPairAndDiplomaticRules()
        {
            var p1 = new PolityPair(5, 1);
            var p2 = new PolityPair(1, 5);
            Assert(p1.Lo == 1 && p1.Hi == 5, "PolityPair orders Lo < Hi");
            Assert(p1.Equals(p2), "PolityPair equality is symmetric");
            Assert(p1.Contains(5) && !p1.Contains(2), "PolityPair Contains");
            AssertThrows<ArgumentException>(() => _ = new PolityPair(3, 3), "PolityPair rejects self-pair");

            Assert(DiplomaticStateRules.TradeAvailabilityMilli(DiplomaticState.Cooperative) == 1000, "Cooperative trade milli 1000");
            Assert(DiplomaticStateRules.TradeAvailabilityMilli(DiplomaticState.ActiveConflict) == 0, "ActiveConflict trade milli 0");
            Assert(DiplomaticStateRules.HoldsFire(DiplomaticState.Cooperative), "Cooperative holds fire");
            Assert(DiplomaticStateRules.HoldsFire(DiplomaticState.Strained), "Strained holds fire");
            Assert(!DiplomaticStateRules.HoldsFire(DiplomaticState.ActiveConflict), "ActiveConflict opens fire");
        }

        private static void TestLedgerInvariantsAndRejections()
        {
            var ledger = new CivisLedger();
            ledger.Post("polity:0", "cash", "opening_equity", 10000, "init", 0);
            ledger.Post("polity:0", "escrow", "cash", 2500, "convoy_escrow", 1);
            ledger.AssertInvariants();

            Assert(ledger.Balance("polity:0", "cash") == 7500, "Cash reduced by escrow");
            Assert(ledger.Balance("polity:0", "escrow") == 2500, "Escrow held positive");
            Assert(ledger.OwnerTotal("polity:0") == 0, "Zero-sum holds per owner");

            AssertThrows<LedgerException>(
                () => ledger.Post("polity:0", "expense", "cash", 99999, "overdraft", 2),
                "Overdrafting cash asset rejected");
            AssertThrows<LedgerException>(
                () => ledger.Post("polity:0", "cash", "opening_equity", 0, "zero", 2),
                "Non-positive posting rejected");
            AssertThrows<LedgerException>(
                () => ledger.Post("polity:0", "crypto_magic", "cash", 10, "unknown", 2),
                "Unknown account rejected");
        }

        private static void TestCommandLedgerIdempotency()
        {
            var ledger = new CivisCommandLedger();

            var valid = new CivisCommandEnvelope
            {
                CommandId = "cmd-1",
                Type = "god.spawn_polity",
                ExpectedRevision = 0,
                RequestedTick = 0,
                SourcePolityId = 1,
                TileX = 4,
                TileY = 4
            };
            var r1 = ledger.Admit(valid, 0);
            Assert(r1.Status == CommandAdmissionStatus.Accepted && ledger.Revision == 1, "First command accepted");

            var replay = new CivisCommandEnvelope
            {
                CommandId = "cmd-1",
                Type = "god.spawn_polity",
                ExpectedRevision = 0,
                RequestedTick = 0,
                SourcePolityId = 1,
                TileX = 4,
                TileY = 4
            };
            var r2 = ledger.Admit(replay, 0);
            Assert(r2.Status == CommandAdmissionStatus.Replayed && r2.Reason == "duplicate-id", "Exact duplicate replays");

            var conflict = new CivisCommandEnvelope
            {
                CommandId = "cmd-1",
                Type = "god.spawn_polity",
                ExpectedRevision = 1,
                RequestedTick = 0,
                SourcePolityId = 1,
                TileX = 9,
                TileY = 9
            };
            var r3 = ledger.Admit(conflict, 0);
            Assert(r3.Status == CommandAdmissionStatus.Rejected && r3.Reason == "payload-conflict:cmd-1", "Payload conflict rejected");

            var stale = new CivisCommandEnvelope
            {
                CommandId = "cmd-2",
                Type = "god.whisper_of_war",
                ExpectedRevision = 0,
                RequestedTick = 0
            };
            var r4 = ledger.Admit(stale, 0);
            Assert(r4.Status == CommandAdmissionStatus.Rejected && r4.Reason.StartsWith("stale-revision:", StringComparison.Ordinal), "Stale revision rejected");

            var pastTick = new CivisCommandEnvelope
            {
                CommandId = "cmd-3",
                Type = "god.whisper_of_war",
                ExpectedRevision = 1,
                RequestedTick = 2
            };
            var r5 = ledger.Admit(pastTick, 5);
            Assert(r5.Status == CommandAdmissionStatus.Rejected && r5.Reason.StartsWith("past-tick:", StringComparison.Ordinal), "Past tick rejected");

            var badType = new CivisCommandEnvelope
            {
                CommandId = "cmd-4",
                Type = "teleport.wave",
                ExpectedRevision = 1,
                RequestedTick = 5
            };
            var r6 = ledger.Admit(badType, 5);
            Assert(r6.Status == CommandAdmissionStatus.Rejected && r6.Reason.StartsWith("unsupported-type:", StringComparison.Ordinal), "Unsupported type rejected");

            var missingId = new CivisCommandEnvelope
            {
                CommandId = "",
                Type = "god.whisper_of_war",
                ExpectedRevision = 1,
                RequestedTick = 5
            };
            var r7 = ledger.Admit(missingId, 5);
            Assert(r7.Status == CommandAdmissionStatus.Rejected && r7.Reason == "missing-id", "Missing ID rejected");
        }

        private static void TestWorldStateCoexistenceWhisperPeaceRebellionAndBreach()
        {
            var world = new CivisWorldState();
            Assert(world.Polities.ContainsKey(0), "Player polity seeded");

            // Spawn Baroness Vane (1) and Archduke Kael (2) neutral-by-default
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "spawn-1",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                Name = "Baroness Vane",
                PolityType = PolityType.Lord,
                TileX = 4,
                TileY = 4
            }).Status == CommandAdmissionStatus.Accepted, "Spawn Lord 1");

            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "spawn-2",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 2,
                Name = "Archduke Kael",
                PolityType = PolityType.Lord,
                TileX = 18,
                TileY = 18
            }).Status == CommandAdmissionStatus.Accepted, "Spawn Lord 2");

            var rel01 = world.GetOrCreateRelation(0, 1);
            var rel12 = world.GetOrCreateRelation(1, 2);
            Assert(rel01.State == DiplomaticState.Cooperative && rel01.Standing == 0, "Lord 1 spawns Cooperative standing 0");
            Assert(rel12.State == DiplomaticState.Cooperative && rel12.Standing == 0, "Lord 1 vs Lord 2 starts Cooperative standing 0");

            // Spawn combat unit for Lord 1 with AttackMove
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "unit-1",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                UnitId = 5001,
                UnitClass = UnitClass.Infantry,
                Order = UnitOrder.AttackMove
            }).Status == CommandAdmissionStatus.Accepted, "Spawn unit for Lord 1");

            // WhisperOfWar between Lord 1 and Lord 2
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "whisper-1-2",
                Type = "god.whisper_of_war",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                TargetPolityId = 2,
                WarGoalType = WarGoalType.AnnexTile
            }).Status == CommandAdmissionStatus.Accepted, "WhisperOfWar 1->2");

            Assert(rel12.State == DiplomaticState.ActiveConflict && rel12.ActiveCasusBelli == CasusBelli.GodIntervention, "WhisperOfWar activates conflict");

            // ForcePeace reverts relation to Cooperative and active combat units to RTB
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "peace-1-2",
                Type = "god.force_peace",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                TargetPolityId = 2
            }).Status == CommandAdmissionStatus.Accepted, "ForcePeace 1-2");

            Assert(rel12.State == DiplomaticState.Cooperative && rel12.Standing >= 200, "ForcePeace restores Cooperative >= 200");
            Assert(world.Units[5001].Order == UnitOrder.RTB, "ForcePeace reverts active combat orders to RTB");

            // TriggerRebellion splits outer FOB into new LocalFaction in ActiveConflict
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "place-fob",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 2,
                SiteId = 250,
                SiteType = SiteType.FOB,
                Name = "Kael Outer FOB",
                TileX = 16,
                TileY = 16
            }).Status == CommandAdmissionStatus.Accepted, "Place outer FOB for Lord 2");

            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "rebel-fob",
                Type = "god.trigger_rebellion",
                ExpectedRevision = world.Commands.Revision,
                SiteId = 250
            }).Status == CommandAdmissionStatus.Accepted, "TriggerRebellion on FOB 250");

            uint rebelId = world.Sites[250].OwnerPolityId;
            Assert(rebelId != 2 && world.Polities[rebelId].Type == PolityType.LocalFaction, "FOB transfers to new LocalFaction");
            Assert(world.GetOrCreateRelation(2, rebelId).State == DiplomaticState.ActiveConflict, "Rebel faction starts at war with former owner");

            // NonAggression treaty breach triggers -500 standing penalty and Broken treaty
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "nap-0-1",
                Type = "diplomacy.propose_treaty",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 1,
                TreatyType = TreatyType.NonAggression
            }).Status == CommandAdmissionStatus.Accepted, "Sign NonAggression 0-1");

            int legBefore = world.Polities[0].LegitimacyMilli;
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "breach-0-1",
                Type = "diplomacy.declare_war",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 1
            }).Status == CommandAdmissionStatus.Accepted, "Breach NonAggression treaty");

            Assert(rel01.Standing == CivisConstants.BreachReputationPenalty, "Treaty breach applies -500 standing penalty");
            Assert(rel01.Treaties[0].Status == TreatyStatus.Broken, "Breached treaty marked Broken");
            Assert(world.Polities[0].LegitimacyMilli < legBefore, "Breach reduces initiator legitimacy");
            world.Ledger.AssertInvariants();
        }

        private static void TestKeyedSerializationRoundTripAndStrictMode()
        {
            var world = new CivisWorldState();
            world.CurrentTick = 42;
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "rt-spawn-1",
                Type = "god.spawn_polity",
                ExpectedRevision = 0,
                RequestedTick = 42,
                SourcePolityId = 1,
                Name = "Vane",
                PolityType = PolityType.Lord,
                TileX = 4,
                TileY = 4
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "rt-war-0-1",
                Type = "god.whisper_of_war",
                ExpectedRevision = 1,
                RequestedTick = 42,
                SourcePolityId = 0,
                TargetPolityId = 1
            });

            string checksumBefore = world.ComputeStateChecksum();
            bool prevStrict = KeyedCodec.StrictTagMismatch;
            try
            {
                KeyedCodec.StrictTagMismatch = true;
                using (var stream = new MemoryKeyedStream())
                {
                    world.Save(stream);
                    stream.ResetForRead();
                    CivisWorldState restored = CivisWorldState.Load(stream);
                    string checksumAfter = restored.ComputeStateChecksum();
                    Assert(string.Equals(checksumBefore, checksumAfter, StringComparison.Ordinal), "Save/Load preserves exact SHA-256 checksum");
                    Assert(restored.Commands.Revision == 2, "Restored CommandLedger revision");
                    Assert(restored.GetOrCreateRelation(0, 1).State == DiplomaticState.ActiveConflict, "Restored conflict state");
                }

                // Version mismatch throws loudly
                using (var badVerStream = new MemoryKeyedStream())
                {
                    var badBlock = new KeyedBlockWriter();
                    badBlock.WriteInt32(CivisConstants.RootVersionKey, 999);
                    badBlock.FlushTo(badVerStream);
                    badVerStream.ResetForRead();
                    AssertThrows<InvalidOperationException>(() => CivisWorldState.Load(badVerStream), "Bad save version throws");
                }

                // StrictTagMismatch throws on type drift; non-strict skips and returns fallback
                using (var driftStream = new MemoryKeyedStream())
                {
                    var writer = new KeyedBlockWriter();
                    writer.WriteFloat32("treasury", 123.5f);
                    writer.WriteString("unknown_future_field", "ignored");
                    writer.FlushTo(driftStream);

                    driftStream.ResetForRead();
                    var strictBlock = KeyedBlockReader.ReadFrom(driftStream);
                    AssertThrows<InvalidDataException>(() => strictBlock.TryGetInt64("treasury", out _), "StrictTagMismatch catches F32->I64 drift");

                    KeyedCodec.StrictTagMismatch = false;
                    driftStream.ResetForRead();
                    var lenientBlock = KeyedBlockReader.ReadFrom(driftStream);
                    Assert(lenientBlock.GetInt64("treasury", 77) == 77, "Lenient mode falls back safely on drifted tag");
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevStrict;
            }
        }

        private static void TestSlice1TileGridCultureAndEmergentDiplomacy()
        {
            // 1. Dynamic TileGrid: vanilla 14,336m vs MapExt2 57,344m (4x4)
            var vanillaGrid = new TileGrid(14336f, 23);
            var extGrid = new TileGrid(57344f, 46);
            Assert(Math.Abs(vanillaGrid.TileSizeMeters - (14336f / 23f)) < 0.01f, "Vanilla TileSizeMeters matches 14336/23");
            Assert(Math.Abs(extGrid.TileSizeMeters - (57344f / 46f)) < 0.01f, "MapExt2 TileSizeMeters scales dynamically");

            var centerTile = new TileCoord(11, 11);
            var worldPos = vanillaGrid.TileToWorldCenter(centerTile);
            Assert(vanillaGrid.WorldToTile(worldPos).Equals(centerTile), "WorldToTile(TileToWorldCenter) round-trips");
            Assert(TileGrid.AreAdjacent(new TileCoord(4, 4), new TileCoord(5, 4)), "Orthogonal tiles adjacent");
            Assert(!TileGrid.AreAdjacent(new TileCoord(4, 4), new TileCoord(5, 5)), "Diagonal tiles not orthogonal-adjacent");

            int adjCount = TileGrid.CountBorderAdjacencies(
                new[] { new TileCoord(4, 4) },
                new[] { new TileCoord(5, 4), new TileCoord(4, 5) });
            Assert(adjCount == 2, "CountBorderAdjacencies counts 2 shared orthogonal edges");

            // 2. Civis N2 CultureProfile (integer RMS distance + peace bias)
            Assert(CultureProfile.CulturalDistanceMilli(42, 42) == 0, "Identical culture seed has 0 distance");
            int dist12 = CultureProfile.CulturalDistanceMilli(20261121u, 20261199u);
            int bias12 = CultureProfile.CulturePeaceBias(20261121u, 20261199u);
            Assert(dist12 > 0 && dist12 <= 1000, "Distinct seeds have positive bounded cultural distance");
            Assert(bias12 >= 0 && bias12 <= 3000, "CulturePeaceBias bounded in [0..3000]");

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

            Assert(world.GetOrCreateRelation(0, 1).State == DiplomaticState.Cooperative && world.GetOrCreateRelation(0, 1).Standing == 0,
                "Player-Lord 1 remains Cooperative standing 0 after 12-day soak");
            Assert(world.GetOrCreateRelation(0, 2).State == DiplomaticState.Cooperative && world.GetOrCreateRelation(0, 2).Standing == 0,
                "Player-Lord 2 remains Cooperative standing 0 after 12-day soak");
            Assert(world.GetOrCreateRelation(1, 2).State == DiplomaticState.Cooperative,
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
            Assert(day1.TributeTransfers == 1, "Tribute transfer executed once");
            Assert(world.Polities[0].TreasuryMinor == p0Before + 10000 && world.Polities[1].TreasuryMinor == p1Before - 10000,
                "Tribute updates both treasuries cleanly");
            Assert(rel01.Standing > 0, "Active Trade treaty increases standing");

            world.CurrentTick += 24;
            var day2 = DiplomacyEngine.AdvanceDay(world, world.GetTileGrid());
            Assert(day2.TreatiesExpired >= 1 && rel01.Treaties[1].Status == TreatyStatus.Expired,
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
            Assert(rel12.BorderTensionMilli >= 500 && rel12.State == DiplomaticState.Strained,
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
            Assert(rel12.BorderTensionMilli < tensionBeforeOpenBorders, "OpenBorders reduces border tension");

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
            Assert(rel01.Standing > standingBeforeSharedEnemy, "Shared Raider enemy + Trade boosts standing");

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
            Assert(world.Sites[420].OwnerPolityId == 0 && world.Polities[0].OwnedTiles.Contains(new TileCoord(15, 15)),
                "AnnexTile peace transfers AuxBase and tile permanently to Player");

            int standingLord1BeforeRaiderClear = rel01.Standing;
            DiplomacyEngine.ResolveWarGoalAndSignPeace(world, 0, 3, WarGoalType.ClearRaiders, world.Polities[3].HqSiteId);
            Assert(rel01.Standing == standingLord1BeforeRaiderClear + 100, "Clearing RaiderCamp grants +100 standing to nearby Neutral Lord");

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
                    Assert(loaded.WorldSizeMeters == 57344f && loaded.GridDimension == 46, "MapExt2 grid metadata persisted");
                    Assert(string.Equals(before, loaded.ComputeStateChecksum(), StringComparison.Ordinal), "Slice 1 state checksum matches across save/load");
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
            Assert(initialFood == 100, "Genesis food lot seeded at Player HQ 100");
            world.AssertAllInvariants();

            // Atomic shortfall rollback: attempting to consume 9999 food leaves store untouched
            bool shortOk = world.Inventory.ConsumeFifo("polity:0", 100, "food", 9999, out _, out _);
            Assert(!shortOk && world.Inventory.QuantityAtSite(100, "food") == 100,
                "FIFO shortfall rolls back atomically");

            // Cold-chain spoilage: 2 warm ticks grace, 3rd tick spoils ceil(10%)
            world.Inventory.AddLot("polity:0", "site:100", 100, "medicine", 50, 4500, 0, "lot-med-cold");
            world.Ledger.Post("polity:0", "inventory", "opening_equity", 50 * 4500, "med_stock", 0);
            world.Inventory.AdvanceSpoilage(world.Ledger, 1, coldChainAvailable: false);
            world.Inventory.AdvanceSpoilage(world.Ledger, 2, coldChainAvailable: false);
            Assert(world.Inventory.QuantityAtSite(100, "medicine") == 50, "Cold-chain 2-tick warm grace preserves medicine");
            long spoiledMinor = world.Inventory.AdvanceSpoilage(world.Ledger, 3, coldChainAvailable: false);
            Assert(spoiledMinor == 5 * 4500 && world.Inventory.QuantityAtSite(100, "medicine") == 45,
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
            Assert(tradeConvoy.Status == ConvoyStatus.InTransit, "TradeConvoy dispatched in transit");
            Assert(world.Inventory.QuantityAtSite(vaneHq, "industrial_goods") == 40, "Seller site stock moved into transit custody");

            // Tick 1: still in transit; Tick 2: arrives at Player HQ 100
            ConvoyService.AdvanceTick(world);
            Assert(tradeConvoy.Status == ConvoyStatus.InTransit, "TradeConvoy still in transit on tick 1");
            ConvoyService.AdvanceTick(world);
            Assert(tradeConvoy.Status == ConvoyStatus.Returning, "TradeConvoy arrived and entered Returning on tick 2");
            Assert(world.Inventory.QuantityAtSite(100, "industrial_goods") == 40, "Buyer HQ physically received 40 units");
            Assert(world.Polities[0].TreasuryMinor > p0BeforeTrade && world.Polities[1].TreasuryMinor > p1BeforeTrade,
                "Both polities record positive integer treasury delta on TradeConvoy arrival");
            Assert(world.Ledger.Balance("polity:0", "escrow") == 0, "Buyer escrow cleared to zero");
            Assert(world.GetOrCreateRelation(0, 1).Standing > standingBeforeTrade, "TradeConvoy increases standing");

            ConvoyService.AdvanceTick(world);
            ConvoyService.AdvanceTick(world);
            Assert(tradeConvoy.Status == ConvoyStatus.Returned, "TradeConvoy vehicle returned after return leg");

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
            Assert(supplyConvoy.Status == ConvoyStatus.InTransit && supplyConvoy.TotalOutboundTicks == 2,
                "SupplyConvoy takes direct 2-tick route initially");

            // Close direct road -> convoy transitions to Held for 2 ticks (F1 oracle)
            world.Routes.SetEdgeClosed("road-100-103", true);
            ConvoyService.AdvanceTick(world);
            ConvoyService.AdvanceTick(world);
            Assert(supplyConvoy.Status == ConvoyStatus.Held && supplyConvoy.HoldTicks == 2 && supplyConvoy.RemainingEdgeTicks == 2,
                "Closed edge holds convoy without decrementing RemainingEdgeTicks");

            // Reroute via 100 -> 102 -> 103 (travelTicks 2 + 3 = 5) with escrow top-up
            long escrowBeforeReroute = supplyConvoy.EscrowMinor;
            Assert(ConvoyService.RerouteConvoy(world, supplyConvoy.ConvoyId), "RerouteConvoy succeeds on alternate path");
            Assert(supplyConvoy.Status == ConvoyStatus.InTransit && supplyConvoy.EscrowMinor > escrowBeforeReroute,
                "Reroute resumes InTransit and tops up escrow");

            for (int t = 0; t < 5; t++)
            {
                ConvoyService.AdvanceTick(world);
            }

            Assert(supplyConvoy.Status == ConvoyStatus.Returning && world.Inventory.QuantityAtSite(103, "food") == 20,
                "Rerouted SupplyConvoy physically delivers 20 food to FOB 103");

            // Raider ambush on TradeConvoy: zero phantom payment & exact conservation
            var ambushedTrade = ConvoyService.DispatchTradeConvoy(world, 1, 0, vaneHq, 100, "industrial_goods", 10);
            long vaneTreasuryBeforeAmbush = world.Polities[1].TreasuryMinor;
            Assert(ConvoyService.InterdictConvoy(world, ambushedTrade.ConvoyId, 99), "Raider interdicts TradeConvoy");
            Assert(ambushedTrade.Status == ConvoyStatus.Interdicted, "Ambushed convoy marked Interdicted");
            Assert(world.Polities[1].TreasuryMinor == vaneTreasuryBeforeAmbush, "Zero phantom payment to seller on interdiction");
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
            Assert(world.Sites[301].SupplyLevelBp == 8000, "Ironhand FOB starts at 8000 bp supply");

            world.Routes.AddEdge("road-iron-fob", ironHq, 301, travelTicks: 2);
            var ironSupply = ConvoyService.DispatchSupplyConvoy(world, 3, ironHq, 301, "heavy_ordnance", 80);
            Assert(ConvoyService.InterdictConvoy(world, ironSupply.ConvoyId, 0), "Player intercepts Ironhand SupplyConvoy");

            // Sustained combat drains FOB 301 completely -> 0 bp -> cannot rearm/spawn
            Assert(ConvoyService.ConsumeSiteCombatSupply(world, 301, "small_arms_ammo", 160), "FOB expends remaining ammo in combat");
            Assert(world.Sites[301].SupplyLevelBp == 0, "FOB SupplyLevelBp drops to 0");
            Assert(!ConvoyService.CanSiteSpawnOrRearm(world, 301), "Starved FOB cannot spawn or rearm");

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
                    Assert(string.Equals(before, loaded.ComputeStateChecksum(), StringComparison.Ordinal),
                        "Slice 2 Save/Load checksum matches with active lots, routes, and in-transit convoy");
                    loaded.AssertAllInvariants();

                    ConvoyService.AdvanceTick(loaded);
                    ConvoyService.AdvanceTick(loaded);
                    Assert(loaded.Sites[301].SupplyLevelBp > 0 && ConvoyService.CanSiteSpawnOrRearm(loaded, 301),
                        "Delivered relief SupplyConvoy restores FOB rearm/spawn capability after reload");
                    Assert(loaded.Convoys[reliefConvoy.ConvoyId].Status == ConvoyStatus.Returning,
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
            Assert(!neutralRoe.Engaged && neutralRoe.Reason == "roe-hold-fire", "Land ROE holds fire against Neutral Lord");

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
            int frontArmorDmg = LandCombatEngine.EvaluateArmorMultiplierBp(UnitClass.Infantry, UnitClass.Armor, ArmorZone.Front);
            int rearArmorDmg = LandCombatEngine.EvaluateArmorMultiplierBp(UnitClass.Armor, UnitClass.Armor, ArmorZone.Rear);
            Assert(frontArmorDmg == 1500 && rearArmorDmg == 14000, "Directional RHA armor multipliers match spec");

            // Urban cover reduces damage to Infantry
            var openHit = LandCombatEngine.ResolveEngagement(world, 5002, 5301, defenderBuildingDensity: 0, defenderInFort: false);
            int openDmg = openHit.DamageDealtBp;
            world.Units[5301].HealthBp = 10000;
            world.Units[5301].MoraleBp = 10000;
            var urbanHit = LandCombatEngine.ResolveEngagement(world, 5002, 5301, defenderBuildingDensity: 6, defenderInFort: true);
            Assert(urbanHit.Engaged && urbanHit.DamageDealtBp < openDmg, "Urban cover reduces incoming Infantry damage");

            // Armor alone cannot capture BaseSite; defended BaseSite blocks Infantry capture until garrison breaks to RTB
            Assert(!LandCombatEngine.AdvanceSiteCapture(world, 5002, 310), "Armor alone cannot capture BaseSite");
            Assert(!LandCombatEngine.AdvanceSiteCapture(world, 5001, 310), "Active garrison blocks Infantry capture");

            // Suppress & break garrison morale below 2000 -> breaks to RTB (never despawns)
            for (int volley = 0; volley < 4 && world.Units[5301].Order != UnitOrder.RTB; volley++)
            {
                LandCombatEngine.ResolveEngagement(world, 5003, 5301, defenderBuildingDensity: 4, defenderInFort: false);
            }

            Assert(world.Units[5301].Order == UnitOrder.RTB && world.Units[5301].HealthBp > 0,
                "Broken Infantry garrison retreats via RTB without despawning");
            Assert(world.Events.Exists(e => e.StartsWith("combat.counter_battery.signature.v1:", StringComparison.Ordinal)),
                "Artillery firing emits counter-battery radar signature");

            // Break or destroy remaining defending Armor 5302 at site 310 before Infantry can capture
            for (int shot = 0; shot < 5 && world.Units[5302].HealthBp > 0 && world.Units[5302].Order != UnitOrder.RTB; shot++)
            {
                LandCombatEngine.ResolveEngagement(world, 5002, 5302, hitZone: ArmorZone.Rear);
            }

            // Capture outpost intact with Infantry once all defenders are broken/cleared
            for (int tick = 0; tick < 8 && world.Sites[310].OwnerPolityId != 0; tick++)
            {
                Assert(LandCombatEngine.AdvanceSiteCapture(world, 5001, 310, stepBp: 2500), "Infantry advances site capture");
            }

            Assert(world.Sites[310].OwnerPolityId == 0 && world.Polities[0].OwnedTiles.Contains(new TileCoord(6, 12)),
                "Infantry captures hostile Auxiliary Outpost intact");

            // Zero-A* ray-fan direct drive detours around obstacle
            var startPos = new Vec3(0f, 0f, 0f);
            var targetPos = new Vec3(0f, 0f, 100f);
            var step = LandCombatEngine.ComputeDirectDriveStep(startPos, targetPos, 20f, p => Math.Abs(p.X) < 3f && p.Z > 5f);
            Assert(Math.Abs(step.X) >= 3f && step.Z > 0f, "DirectDrive detours cleanly around frontal obstacle");

            // 2. Littoral Navy & Amphibious Operations
            var waterGrid = new WaterNavGrid(23);
            waterGrid.SetCell(3, 17, depthMeters: 9.0f, slopeDegrees: 0f);
            waterGrid.SetCell(4, 17, depthMeters: 6.0f, slopeDegrees: 0f);
            waterGrid.SetCell(5, 17, depthMeters: 3.0f, slopeDegrees: 0f);
            waterGrid.SetCell(6, 17, depthMeters: 0.1f, slopeDegrees: 8.0f, isBeachhead: true);  // valid beach
            waterGrid.SetCell(6, 16, depthMeters: 0.1f, slopeDegrees: 28.0f, isBeachhead: true); // steep cliff >= 15 deg

            Assert(waterGrid.CanNavigate(UnitClass.Carrier, new TileCoord(3, 17)), "Carrier navigates 9m deep water");
            Assert(!waterGrid.CanNavigate(UnitClass.Carrier, new TileCoord(4, 17)), "Carrier blocked from 6m water (draft 8m)");
            Assert(waterGrid.CanNavigate(UnitClass.Frigate, new TileCoord(4, 17)), "Frigate navigates 6m coastal channel (draft 5m)");
            Assert(!waterGrid.CanNavigate(UnitClass.Frigate, new TileCoord(5, 17)), "Frigate blocked from 3m shallow bay");
            Assert(waterGrid.CanNavigate(UnitClass.LandingCraft, new TileCoord(5, 17)), "LandingCraft navigates 3m shallow bay (draft 2m)");
            Assert(waterGrid.IsValidBeachhead(new TileCoord(6, 17)) && !waterGrid.IsValidBeachhead(new TileCoord(6, 16)),
                "Beachhead requires slope < 15 deg");

            Assert(waterGrid.FindWaterPath(UnitClass.LandingCraft, new TileCoord(3, 17), new TileCoord(6, 17), out var lcuPath)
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

            Assert(NavalEngine.EmbarkUnit(world, 5304, 5303) && world.Units[5304].EmbarkedUnitId == 5303, "Infantry embarks onto LandingCraft");
            Assert(!NavalEngine.DisembarkAtBeachhead(world, waterGrid, 5304, new TileCoord(6, 16)), "Reject disembark on steep cliff >= 15 deg");
            Assert(NavalEngine.DisembarkAtBeachhead(world, waterGrid, 5304, new TileCoord(6, 17)), "LandingCraft disembarks Infantry at valid beachhead");
            Assert(world.Units[5304].EmbarkedUnitId == 0 && world.Units[5303].Order == UnitOrder.AttackMove,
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
            Assert(NavalEngine.EmbarkUnit(world, 5306, 5305), "Second marine unit embarks");
            Assert(NavalEngine.ResolveNavalStrike(world, 5004, 5306, 10000), "Player Frigate sinks enemy LandingCraft mid-transit");
            Assert(world.Units[5306].HealthBp == 0 && world.Units[5306].EmbarkedUnitId == 0 && !world.Units.ContainsKey(5305),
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
            Assert(NavalEngine.ResolveShoreBombardment(world, 5004, 311, 2000) && world.Sites[311].HealthBp == 8000,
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
            Assert(world.Sites[311].OwnerPolityId == 0 && world.GetOrCreateRelation(0, 3).State == DiplomaticState.Cooperative,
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
                    Assert(string.Equals(before, loaded.ComputeStateChecksum(), StringComparison.Ordinal),
                        "Slice 3 Save/Load checksum matches with standing Land/Sea units and captured bases");
                    loaded.AssertAllInvariants();
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevStrict;
            }
        }

        private static void TestSlice4AirbasesIadsLordAiAndContinuousSoak()
        {
            var world = new CivisWorldState
            {
                WorldSizeMeters = 57344f,
                GridDimension = 23
            };
            var grid = world.GetTileGrid();

            // Spawn Neutral Lord Baroness Vane (1) and Lord Ironhand (3)
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-spawn-vane",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                Name = "Baroness Vane",
                PolityType = PolityType.Lord,
                TileX = 4,
                TileY = 4,
                PolityFlags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-spawn-iron",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                Name = "Ironhand Dominion",
                PolityType = PolityType.Lord,
                TileX = 2,
                TileY = 18,
                PolityFlags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled
            });

            uint vaneHq = world.Polities[1].HqSiteId;
            uint ironHq = world.Polities[3].HqSiteId;

            // Player Airfield (120) & SAM Fort (121); Vane Airfield (220) & starved AuxBase (221); Ironhand Airfield (320) & FOB SAM (321)
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p0-airfield",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                SiteId = 120,
                SiteType = SiteType.Airfield,
                TileX = 11,
                TileY = 12
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p0-sam",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                SiteId = 121,
                SiteType = SiteType.Fort,
                TileX = 10,
                TileY = 11
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p1-airfield",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                SiteId = 220,
                SiteType = SiteType.Airfield,
                TileX = 5,
                TileY = 4
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p1-aux",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                SiteId = 221,
                SiteType = SiteType.AuxBase,
                TileX = 6,
                TileY = 5
            });
            world.Sites[221].SupplyLevelBp = 500;

            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p3-airfield",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                SiteId = 320,
                SiteType = SiteType.Airfield,
                TileX = 3,
                TileY = 18
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p3-fob",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                SiteId = 321,
                SiteType = SiteType.FOB,
                TileX = 5,
                TileY = 16
            });

            // Seed FIFO air_munitions & fuel at Player Airfield (120) and Vane HQ / Ironhand Airfield
            world.Inventory.AddLot("polity:0", "site:120", 120, "air_munitions", 10, 8000, 0, "s4-p0-airmun");
            world.Inventory.AddLot("polity:0", "site:120", 120, "fuel", 20, 1800, 0, "s4-p0-fuel");
            world.Ledger.Post("polity:0", "inventory", "opening_equity", (10 * 8000) + (20 * 1800), "s4_p0_stock", 0);
            world.Sites[120].SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(120);

            world.Inventory.AddLot("polity:1", "site:" + vaneHq, vaneHq, "small_arms_ammo", 40, 2500, 0, "s4-p1-ammo");
            world.Inventory.AddLot("polity:1", "site:" + vaneHq, vaneHq, "fuel", 20, 1800, 0, "s4-p1-fuel");
            world.Ledger.Post("polity:1", "inventory", "opening_equity", (40 * 2500) + (20 * 1800), "s4_p1_stock", 0);
            world.Sites[vaneHq].SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(vaneHq);
            world.Sites[220].SupplyLevelBp = 6000;

            world.Inventory.AddLot("polity:3", "site:320", 320, "air_munitions", 10, 8000, 0, "s4-p3-airmun");
            world.Ledger.Post("polity:3", "inventory", "opening_equity", 10 * 8000, "s4_p3_stock", 0);
            world.Sites[320].SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(320);

            world.Routes.AddEdge("vane-hq-aux", vaneHq, 221, 3);
            world.Routes.AddEdge("p0-vane-road", 100, vaneHq, 5);

            // Spawn air, naval, and land units
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-u-p0-cas",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5101,
                UnitClass = UnitClass.CAS,
                SiteId = 120,
                Order = UnitOrder.Hold
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-u-p0-strike",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5103,
                UnitClass = UnitClass.Bomber,
                SiteId = 120,
                Order = UnitOrder.Hold
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-u-p1-recon",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                UnitId = 5102,
                UnitClass = UnitClass.Recon,
                SiteId = 220,
                Order = UnitOrder.Recon
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-u-p3-armor",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5301,
                UnitClass = UnitClass.Armor,
                SiteId = 321,
                Order = UnitOrder.AttackMove
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-u-p3-fighter",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5302,
                UnitClass = UnitClass.Fighter,
                SiteId = 320,
                Order = UnitOrder.Hold
            });

            // 1. Neutral IADS ROE: track Cooperative Baroness Vane Recon without firing; check Airspace warning & treaty
            var neutralTrack = AirCombatEngine.EvaluateIadsEngagement(world, 0, 121, 5102);
            Assert(neutralTrack.Tracked && !neutralTrack.Fired && neutralTrack.Reason == "roe-hold-fire",
                "Player IADS tracks Cooperative Baroness Vane Recon but holds fire");

            var reconWarn = AirCombatEngine.ResolveAirMission(world, 5102, 0, 120);
            Assert(reconWarn.Executed && reconWarn.AirspaceWarningIssued,
                "Unauthorized Neutral Recon over Player Airfield emits airspace warning");

            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-vane-airspace",
                Type = "diplomacy.propose_treaty",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 1,
                TreatyType = TreatyType.Airspace
            });
            var reconClear = AirCombatEngine.ResolveAirMission(world, 5102, 0, 120);
            Assert(reconClear.Executed && !reconClear.AirspaceWarningIssued,
                "Active Airspace treaty authorizes Neutral Recon without warning");

            // 2. CAS sortie against Ironhand Armor + FOB SAM engagement & countermeasures
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-war-iron",
                Type = "diplomacy.declare_war",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 3,
                SiteId = 320,
                WarGoalType = WarGoalType.DemilitarizeSite
            });
            Assert(AirCombatEngine.LaunchSortie(world, 5101, UnitOrder.CAS, out _), "Player CAS sortie launches from supplied Airfield");
            var casHit = AirCombatEngine.ResolveAirMission(world, 5101, 5301, 0);
            Assert(casHit.Executed && casHit.DamageDealtBp == 2800 && world.Units[5301].HealthBp == 7200,
                "CAS damages hostile Ironhand Armor");

            var samEvade = AirCombatEngine.EvaluateIadsEngagement(world, 3, 321, 5101, 2800, 10000);
            Assert(samEvade.Fired && samEvade.CountermeasureEvaded && world.Units[5101].HealthBp == 10000
                && world.Events.Contains("air.countermeasures.deployed.v1:5101"),
                "FOB SAM fires back, deploys countermeasures, and evasion blocks hit");
            var samHit = AirCombatEngine.EvaluateIadsEngagement(world, 3, 321, 5101, 2800, 0);
            Assert(samHit.Fired && samHit.TargetHit && world.Units[5101].HealthBp == 7200
                && world.Events.Contains("air.iads.engaged.v1:3:5101"),
                "FOB SAM hits when countermeasures fail");

            // 3. Destroying Ironhand Airfield physically halts new sorties from that Airfield
            Assert(AirCombatEngine.LaunchSortie(world, 5103, UnitOrder.Strike, out _), "Strike bomber launches");
            AirCombatEngine.ResolveAirMission(world, 5103, 0, 320);
            AirCombatEngine.ResolveAirMission(world, 5103, 0, 320);
            Assert(world.Sites[320].HealthBp == 0, "Strike reduces Ironhand Airfield HealthBp to 0");
            Assert(!AirCombatEngine.CanLaunchSortie(world, 5302, out string airReason) && airReason == "airfield-destroyed",
                "Destroyed Ironhand Airfield physically blocks launching sorties");

            // 4. Floating Carrier air basing: launch succeeds while alive, sinking Carrier blocks sorties
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p0-carrier",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5005,
                UnitClass = UnitClass.Carrier,
                Order = UnitOrder.Patrol
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p0-cap",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5104,
                UnitClass = UnitClass.Fighter,
                SiteId = 5005,
                Order = UnitOrder.Hold
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p3-frigate",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5309,
                UnitClass = UnitClass.Frigate,
                Order = UnitOrder.AttackMove
            });
            Assert(AirCombatEngine.CanLaunchSortie(world, 5104, out _), "Healthy Carrier supports air sorties");
            Assert(NavalEngine.ResolveNavalStrike(world, 5309, 5005, 10000), "Enemy Frigate sinks Carrier");
            Assert(!AirCombatEngine.CanLaunchSortie(world, 5104, out string carrierReason) && carrierReason == "carrier-sunk",
                "Sunk Carrier blocks future sorties");

            // 5. RTB & rearm consumes physical FIFO air_munitions and fuel while conserving Ledger invariants
            int preAirMun = world.Inventory.QuantityAtSite(120, "air_munitions");
            int preFuel = world.Inventory.QuantityAtSite(120, "fuel");
            Assert(AirCombatEngine.ExecuteAirRtbAndRearm(world, 5101, 2, 2), "Player CAS executes RTB and rearms");
            Assert(world.Inventory.QuantityAtSite(120, "air_munitions") == preAirMun - 2
                && world.Inventory.QuantityAtSite(120, "fuel") == preFuel - 2
                && world.Units[5101].AmmoBp == CivisConstants.BasisPointsMax
                && world.Units[5101].Order == UnitOrder.Hold,
                "RTB rearm deducts physical air_munitions & fuel and resets CAS to Hold");
            world.AssertAllInvariants();

            // 6. Peacetime Lord AI resupply/trade, NonAggression breach penalty, Wartime AI push & rational peace
            var vaneDecisions = LordAiPlanner.EvaluatePolity(world, grid, 1);
            bool vaneResupplied = false;
            for (int i = 0; i < vaneDecisions.Count; i++)
            {
                if (vaneDecisions[i].Action == "dispatch_resupply" && vaneDecisions[i].TargetSiteId == 221)
                {
                    vaneResupplied = true;
                }
            }

            Assert(vaneResupplied, "Neutral Lord AI dispatches internal resupply convoy to low-supply AuxBase");
            Assert(world.GetOrCreateRelation(0, 1).State == DiplomaticState.Cooperative,
                "Peacetime Lord AI never attacks Cooperative Player");

            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-vane-nonagg",
                Type = "diplomacy.propose_treaty",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 1,
                TreatyType = TreatyType.NonAggression
            });
            int preLegit = world.Polities[0].LegitimacyMilli;
            int preStanding = world.GetOrCreateRelation(0, 1).Standing;
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-breach-vane",
                Type = "diplomacy.declare_war",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 1,
                WarGoalType = WarGoalType.AnnexTile
            });
            Assert(world.GetOrCreateRelation(0, 1).Standing == ContractMath.Clamp(preStanding + CivisConstants.BreachReputationPenalty, CivisConstants.StandingMin, CivisConstants.StandingMax),
                "Breaching NonAggression applies BREACH_REPUTATION_PENALTY (-500)");
            Assert(world.Polities[0].LegitimacyMilli == preLegit - 150,
                "Breaching NonAggression reduces initiator legitimacy");
            Assert(world.Events.Exists(e => e.StartsWith("diplomacy.treaty.broken.v1:", StringComparison.Ordinal)),
                "Breaching NonAggression emits diplomacy.treaty.broken.v1 event");

            // Ironhand has healthy FOB/HQ supply while AtWar -> AI coordinates combined-arms push
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "s4-p3-infantry-push",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 3,
                UnitId = 5308,
                UnitClass = UnitClass.Infantry,
                SiteId = 321,
                Order = UnitOrder.Hold
            });
            world.Sites[ironHq].SupplyLevelBp = 5000;
            world.Sites[321].SupplyLevelBp = 5000;
            var ironPushDecisions = LordAiPlanner.EvaluatePolity(world, grid, 3);
            bool ironPushed = false;
            for (int i = 0; i < ironPushDecisions.Count; i++)
            {
                if (ironPushDecisions[i].Action == "combined_arms_push")
                {
                    ironPushed = true;
                }
            }

            Assert(ironPushed && world.Units[5308].Order == UnitOrder.CaptureSite,
                "ActiveConflict AI Lord orders idle Infantry to CaptureSite combined-arms push");

            // Ironhand has low supply (<1500) -> AI rationally negotiates peace instead of endless war
            world.Sites[ironHq].SupplyLevelBp = 200;
            world.Sites[321].SupplyLevelBp = 200;
            var ironPeaceDecisions = LordAiPlanner.EvaluatePolity(world, grid, 3);
            bool ironNegotiated = false;
            for (int i = 0; i < ironPeaceDecisions.Count; i++)
            {
                if (ironPeaceDecisions[i].Action == "negotiate_peace")
                {
                    ironNegotiated = true;
                }
            }

            Assert(ironNegotiated && world.GetOrCreateRelation(0, 3).State == DiplomaticState.Cooperative,
                "Collapsed-supply AI Lord negotiates rational Peace cleanly");

            // 7. 500-tick continuous multi-polity soak with strict KeyedCodec round-trip & supply overlay check
            for (int tick = 1; tick <= 500; tick++)
            {
                world.CurrentTick = tick;
                ConvoyService.AdvanceTick(world);
                if (tick % 60 == 0)
                {
                    DiplomacyEngine.AdvanceDay(world, grid);
                    LordAiPlanner.EvaluateAll(world, grid);
                    world.Inventory.AdvanceSpoilage(world.Ledger, tick, coldChainAvailable: true);
                    world.PruneTransientState(maxEvents: 256, maxCompletedConvoys: 128);
                }

                world.AssertAllInvariants();
            }

            Assert(world.Events.Count <= 256, "PruneTransientState bounds event growth across 500-tick soak");
            string overlayJson = world.BuildSupplyOverlayJson();
            Assert(overlayJson.Contains("\"world_size_meters\":57344") && overlayJson.Contains("\"sites\":["),
                "Supply overlay JSON reports MapExt2 57344m scale and sites");

            bool prevStrict = KeyedCodec.StrictTagMismatch;
            try
            {
                KeyedCodec.StrictTagMismatch = true;
                string before = world.ComputeStateChecksum();
                using (var ms = new MemoryKeyedStream())
                {
                    world.Save(ms);
                    ms.ResetForRead();
                    CivisWorldState restored = CivisWorldState.Load(ms);
                    Assert(string.Equals(before, restored.ComputeStateChecksum(), StringComparison.Ordinal),
                        "500-tick continuous soak Save/Load checksum matches under strict KeyedCodec");
                    restored.AssertAllInvariants();
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevStrict;
            }
        }
    }
}
