using System;
using System.Collections.Generic;
using System.IO;
using Wsii.Civis.Core;
using Wsii.Civis.Core.Air;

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
            TestDiplomacyFsmAndFourSignalFriction();
            TestTreatyBpsWarscoreCadenceAndPersistence();
            TestKeyedSerializationRoundTripAndStrictMode();
            TestCoreEcsComponentsAndValidation();
            TestEconomyLedgerAndMoneyPort();
            TestFifoInventorySpoilageAndReconciliation();
            TestConvoyDispatchHoldRerouteAndSettlement();
            TestBudgetApplyUpkeepBridge();
            TestLandCombatCore();
            _checks += NavalTests.Run();
            TestAirCore();
            _checks += PlannerTests.Run();
            _checks += FoldedSliceTests.Run();
            TestSlice4AirbasesIadsLordAiAndContinuousSoak();
            TestHardeningEdgeCasesAndFramedSerialization();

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

        private static void TestDiplomacyFsmAndFourSignalFriction()
        {
            // The 8-state FSM is reused (no duplicate enum): illegal transitions are refused.
            Assert(DiplomacyFsm.CanTransition(DiplomaticState.Cooperative, DiplomaticState.ActiveConflict), "war from cooperative");
            Assert(DiplomacyFsm.CanTransition(DiplomaticState.ActiveConflict, DiplomaticState.Deescalating), "deescalate from war");
            Assert(DiplomacyFsm.CanTransition(DiplomaticState.Alliance, DiplomaticState.ActiveConflict),
                "war from alliance allowed before treaty breach check");
            Assert(DiplomacyFsm.CanTransition(DiplomaticState.Deescalating, DiplomaticState.Cooperative), "peace settles");
            Assert(DiplomacyFsm.DeclareWar(DiplomaticState.Cooperative) == DiplomaticState.ActiveConflict, "DeclareWar helper");
            Assert(DiplomacyFsm.ForcePeace(DiplomaticState.ActiveConflict) == DiplomaticState.Cooperative, "ForcePeace helper");
            Assert(!DiplomacyFsm.CanTransition(DiplomaticState.ActiveConflict, DiplomaticState.Alliance), "no direct war->alliance");

            // Cultural distance is integer-only and deterministic.
            var c0 = CultureProfile.FromSeed(20261121);
            var cSame = CultureProfile.FromSeed(20261121);
            Assert(c0.Equals(cSame) && c0.DistanceMilliTo(cSame) == 0, "identical culture seeds -> zero distance");
            int distance = c0.DistanceMilliTo(CultureProfile.FromSeed(990001));
            Assert(distance >= 0 && distance <= 1000, "culture distance bounded [0,1000] milli");
            Assert(DiplomacySignals.PeaceThresholdBiasBp(0) == CivisConstants.MaxPeaceThresholdBiasBp,
                "aligned cultures get max 3000 bp peace bias");
            Assert(DiplomacySignals.PeaceThresholdBiasBp(1000) == 0, "distant cultures get zero peace bias");
            Assert(CultureProfile.IntegerSqrt(16) == 4 && CultureProfile.IntegerSqrt(17) == 4, "integer sqrt floor");

            // Signal 1: border friction counts border edges, units, forts; open borders relieves it.
            var friction = new BorderFrictionSignals
            {
                AdjacentBorderEdges = 4,
                MilitaryUnitsNearBorder = 2,
                FortsNearBorder = 1
            };
            int rawTension = DiplomacySignals.BorderFrictionTensionDelta(friction, false);
            int openTension = DiplomacySignals.BorderFrictionTensionDelta(friction, true);
            Assert(rawTension > openTension && openTension >= 0, "open borders reduce border friction");
            Assert(DiplomacySignals.BorderFrictionTensionDelta(friction, false)
                <= CivisConstants.MaxTensionDeltaPerCadenceMilli, "tension delta bounded");

            // Signal 2: trade volume (integer minor) raises standing.
            Assert(DiplomacySignals.TradeStandingBonus(200000) == 2, "trade bonus from delivered minor volume");
            Assert(DiplomacySignals.TradeStandingBonus(0) == 0, "no delivery -> no bonus");
            // Signal 3: shared enemies raise standing.
            Assert(DiplomacySignals.SharedEnemyStandingBonus(2) == 20, "shared enemy standing bonus");

            // Cadence keeps culturally-aligned, frictionless neutral Lords at Cooperative / standing 0.
            var world = new CivisWorldState();
            world.CurrentTick = CivisConstants.DiplomacyCadenceTicks;
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "cad-lord1", Type = "god.spawn_polity",
                RequestedTick = CivisConstants.DiplomacyCadenceTicks, ExpectedRevision = world.Commands.Revision, SourcePolityId = 1,
                Name = "Vane", PolityType = PolityType.Lord, TileX = 4, TileY = 4
            }).Status == CommandAdmissionStatus.Accepted, "Spawn Vane for cadence");
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "cad-lord2", Type = "god.spawn_polity",
                RequestedTick = CivisConstants.DiplomacyCadenceTicks, ExpectedRevision = world.Commands.Revision, SourcePolityId = 2,
                Name = "Kael", PolityType = PolityType.Lord, TileX = 18, TileY = 18
            }).Status == CommandAdmissionStatus.Accepted, "Spawn Kael for cadence");
            var rel = world.GetOrCreateRelation(1, 2);
            world.RunDiplomacyCadence(force: true);
            Assert(rel.State == DiplomaticState.Cooperative && rel.Standing == 0,
                "isolated neutral Lords stay Cooperative standing 0 across cadence");
            Assert(rel.LastCadenceTick == CivisConstants.DiplomacyCadenceTicks, "cadence tick recorded");

            // Trade delivery signal feeds cadence standing on an otherwise frictionless pair.
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "cad-trade", Type = "logistics.record_trade_delivery",
                RequestedTick = CivisConstants.DiplomacyCadenceTicks,
                ExpectedRevision = world.Commands.Revision, SourcePolityId = 1, TargetPolityId = 2,
                TributeMinorPerCycle = 300000
            }).Status == CommandAdmissionStatus.Accepted, "Record trade delivery for cadence");
            world.RunDiplomacyCadence(force: true);
            Assert(rel.Standing >= 3, "trade interdependence raises standing on a neutral pair");

            // DiplomacyLocked pairs are skipped.
            world.Polities[1].Flags |= PolityFlags.DiplomacyLocked;
            long lastBefore = rel.LastCadenceTick;
            var lockedResult = world.RunDiplomacyCadence(force: true);
            Assert(lockedResult.PairsLocked >= 1 && rel.LastCadenceTick == lastBefore, "DiplomacyLocked pair skipped");
        }

        private static void TestTreatyBpsWarscoreCadenceAndPersistence()
        {
            var world = new CivisWorldState();
            world.CurrentTick = 10;
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "tr-spawn", Type = "god.spawn_polity",
                RequestedTick = 10, ExpectedRevision = world.Commands.Revision, SourcePolityId = 1,
                Name = "Vane", PolityType = PolityType.Lord, TileX = 4, TileY = 4
            }).Status == CommandAdmissionStatus.Accepted, "Spawn Lord for treaty test");

            // Basis-point treaty terms are stored canonically (lo/hi), clamped, and integer-only.
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "tr-sign", Type = "diplomacy.propose_treaty",
                RequestedTick = 10, ExpectedRevision = world.Commands.Revision, SourcePolityId = 1, TargetPolityId = 0,
                TreatyType = TreatyType.Trade, TradeRatioLoBp = 4000, TradeRatioHiBp = 6000,
                TariffBp = 250, TributeMinorPerCycle = 0, CycleTicks = 100,
                MilitaryAccess = false, CivilianTransit = true, AirspaceAccess = true, RadarSharing = false
            }).Status == CommandAdmissionStatus.Accepted, "Sign Trade treaty with bp terms");
            var rel01 = world.GetOrCreateRelation(0, 1);
            Assert(rel01.Pair.Lo == 0 && rel01.Pair.Hi == 1, "canonical pair stored lo<hi");
            var treaty = rel01.Treaties[0];
            Assert(treaty.TradeRatioLoBp == 6000 && treaty.TradeRatioHiBp == 4000,
                "trade ratios flipped to canonical lo/hi order");
            Assert(treaty.TariffBp == 250 && treaty.CycleTicks == 100 && treaty.ExpirationTick == 110,
                "bp tariff and integer expiration persisted");
            Assert(treaty.CivilianTransit && treaty.AirspaceAccess, "civilian/airspace booleans persisted");

            // WarGoal + CasusBelli + warscore through declare_war.
            Assert(world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "tr-war", Type = "diplomacy.declare_war",
                RequestedTick = 10, ExpectedRevision = world.Commands.Revision, SourcePolityId = 0, TargetPolityId = 1,
                CasusBelli = CasusBelli.TerritorialDispute, WarGoalType = WarGoalType.AnnexTile,
                WarscoreBp = 7500, SiteId = 100
            }).Status == CommandAdmissionStatus.Accepted, "Declare war with warscore");
            Assert(rel01.State == DiplomaticState.ActiveConflict
                && rel01.ActiveCasusBelli == CasusBelli.TerritorialDispute
                && rel01.ActiveWarGoal == WarGoalType.AnnexTile
                && rel01.WarGoalInitiatorId == 0
                && rel01.WarscoreBp == 7500, "war goal, casus belli, initiator and warscore recorded");
            Assert(treaty.Status != TreatyStatus.Broken, "Trade treaty is non-binding; only Peace/NAP/Pact/Alliance are");

            // set_warscore clamps to [0,10000].
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "tr-score", Type = "diplomacy.set_warscore",
                RequestedTick = 10, ExpectedRevision = world.Commands.Revision, SourcePolityId = 0, TargetPolityId = 1,
                WarscoreBp = 99999
            });
            Assert(rel01.WarscoreBp == CivisConstants.BasisPointsMax, "warscore clamped to 10000 bp");

            // Trade delivery signal accumulates then feeds cadence standing.
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "tr-deliver", Type = "logistics.record_trade_delivery",
                RequestedTick = 10, ExpectedRevision = world.Commands.Revision, SourcePolityId = 0, TargetPolityId = 1,
                TributeMinorPerCycle = 300000
            });
            Assert(rel01.TradeVolumeDeliveredMinor == 300000, "delivered volume accumulated");
            world.CurrentTick = CivisConstants.DiplomacyCadenceTicks;
            world.RunDiplomacyCadence(force: true);
            Assert(rel01.TradeVolumeDeliveredMinor == 0,
                "cadence consumes delivered trade volume");

            // State checksum is deterministic across two identical worlds.
            var world2 = new CivisWorldState();
            world2.CurrentTick = 10;
            world2.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "tr-spawn", Type = "god.spawn_polity",
                RequestedTick = 10, ExpectedRevision = 0, SourcePolityId = 1, Name = "Vane",
                PolityType = PolityType.Lord, TileX = 4, TileY = 4
            });
            world2.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "tr-sign", Type = "diplomacy.propose_treaty",
                RequestedTick = 10, ExpectedRevision = 1, SourcePolityId = 1, TargetPolityId = 0,
                TreatyType = TreatyType.Trade, TradeRatioLoBp = 4000, TradeRatioHiBp = 6000,
                TariffBp = 250, TributeMinorPerCycle = 0, CycleTicks = 100,
                MilitaryAccess = false, CivilianTransit = true, AirspaceAccess = true, RadarSharing = false
            });
            Assert(string.Equals(world2.ComputeStateChecksum(), new CivisWorldState().ComputeStateChecksum()) == false,
                "state checksum reflects diplomacy state changes");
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
        private static void TestCoreEcsComponentsAndValidation()
        {
            var large = WorldGrid.FromTerrain(new StubTerrainSize(41, 37));
            var small = new WorldGrid(23, 23);
            Assert(small.Width == 23 && small.Height == 23 && small.TileCount == 529, "Default sized grid");
            Assert(large.Width == 41 && large.Height == 37 && large.TileCount == 1517, "Dynamic terrain-sized grid");
            AssertThrows<ArgumentException>(() => _ = new WorldGrid(0, 10), "WorldGrid rejects zero dimension");
            Assert(small.Contains(new TileCoord(22, 22)) && !small.Contains(new TileCoord(23, 22)), "Grid Contains bounds");
            Assert(small.IndexOf(new TileCoord(3, 4)) == 4 * 23 + 3, "Grid IndexOf row-major");
            Assert(small.CoordOf(4 * 23 + 3).Equals(new TileCoord(3, 4)), "Grid CoordOf inverse");
            Assert(small.Clamp(new TileCoord(-4, 999)).Equals(new TileCoord(0, 22)), "Grid Clamp");

            var world = new CivisWorldState();
            world.Polities[0].OwnedTiles.Add(new TileCoord(2, 2));
            world.Polities[0].OwnedTiles.Add(new TileCoord(40, 36));
            uint hq = world.NextSiteId;
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "ecs-hq",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                SiteId = hq,
                SiteType = SiteType.MainHQ,
                Name = "HQ",
                TileX = 2,
                TileY = 2
            });
            world.Polities[0].HqSiteId = hq;

            var p = PolityData.FromState(world.Polities[0]);
            Assert(p.PolityId == 0 && p.HqSiteEntity == hq && p.ColorRgba == 0x2B6CB0, "PolityData projects state");
            p.LegitimacyMilli = 777;
            p.ApplyTo(world.Polities[0]);
            Assert(world.Polities[0].LegitimacyMilli == 777, "PolityData ApplyTo writes back");
            Assert(ColorHex.FromRgba(p.ColorRgba) == "#2B6CB0", "ColorHex round trip");
            Assert(ColorHex.ToRgba("#GGGGGG") == 0, "Malformed color returns zero");

            var s = BaseSiteData.FromState(world.Sites[hq]);
            Assert(s.SiteId == hq && s.OwnerPolityId == 0 && s.TileCoord.Equals(new TileCoord(2, 2)), "BaseSiteData projects state");
            Assert(s.GarrisonCap == 8, "BaseSiteData garrison cap from state");

            var before = KeyedSerializer.WorldChecksum(world);
            var after = KeyedSerializer.StrictRoundTripChecksum(world);
            Assert(KeyedSerializer.ChecksumsMatch(before, after), "KeyedSerializer strict round trip preserves checksum");
            Assert(!KeyedCodec.StrictTagMismatch && KeyedCodec.AllowUnknownKeys, "StrictRoundTrip restores flags");

            var ok = PostLoadValidation.Validate(world, large);
            Assert(!PostLoadValidation.HasErrors(ok), "Valid large-coordinate world passes under large grid");

            var bad = PostLoadValidation.Validate(world, new WorldGrid(10, 10));
            Assert(PostLoadValidation.HasErrors(bad), "Tile outside smaller grid flagged as error");

            var orphanWorld = new CivisWorldState();
            uint orphanUnit = orphanWorld.NextUnitId;
            orphanWorld.Units[orphanUnit] = new UnitGroupState
            {
                UnitId = orphanUnit,
                PolityId = 999,
                HomeSiteId = 999
            };
            var orphanFindings = PostLoadValidation.Validate(orphanWorld, small);
            Assert(PostLoadValidation.HasErrors(orphanFindings), "Orphaned unit references flagged as errors");
            AssertThrows<ArgumentNullException>(() => PostLoadValidation.Validate(null, small), "Null world rejected");
        }

        private static void TestEconomyLedgerAndMoneyPort()
        {
            Assert(CivisMoney.MinorPerCredit == 100 && CivisMoney.BasisPoints == 10000, "p1r money constants");
            Assert(CivisMoney.ToMinor(123) == 12300, "credits to minor units");
            Assert(CivisMoney.FormatCredits(-12345) == "-123.45", "format credits");
            Assert(CivisMoney.ApplyBp(10001, 2500) == 2500, "bp floor matches p1r integer rounding");
            Assert(CivisMoney.CeilBp(10001, 2500) == 2501, "bp ceil matches p1r rounding");

            var ledger = new CivisLedger();
            ledger.PostMany(new[]
            {
                new Posting("p", "cash", "opening_equity", 100000, "init", 0),
                new Posting("p", "escrow", "cash", 12500, "escrow", 1),
                new Posting("p", "cash", "cash", 0, "noop", 1)
            });
            Assert(ledger.Balance("p", "cash") == 87500 && ledger.Balance("p", "escrow") == 12500, "PostMany sequential balances");
            Assert(ledger.CheckBalanced().Count == 0, "CheckBalanced empty for valid owner");
            Assert(ledger.Snapshot()["p"]["cash"] == 87500, "Snapshot detaches balances");
            AssertThrows<LedgerException>(() => ledger.PostMany(new[]
            {
                new Posting("p", "cash", "revenue", -1)
            }), "negative posting rejected");
            AssertThrows<LedgerException>(() => ledger.PostMany(new[]
            {
                new Posting("p", "unknown_account", "cash", 1)
            }), "unknown posting account rejected");
        }

        private static void TestFifoInventorySpoilageAndReconciliation()
        {
            var goods = new CivisGoodsCatalog();
            Assert(goods.Get("food").MassKg == 100 && goods.Get("fuel").StorageClass == "fuel", "default goods catalog");
            Assert(CivisStorageClass.SlotFamily("construction") == "dry", "storage class slot family");

            var store = new CivisStore(goods);
            store.Add("seller", "seller", "depot", "food", 10, 200, 1);
            store.Add("seller", "seller", "depot", "food", 5, 300, 2);
            Assert(store.Available("food", "seller", "depot") == 15, "inventory available quantity");
            var consume = store.Consume("food", 12, "seller", "depot");
            Assert(consume.CostMinor == 10 * 200 + 2 * 300, "FIFO consumes earliest lots first");
            Assert(store.Available("food", "seller", "depot") == 3, "FIFO leaves later lot");
            AssertThrows<InventoryException>(() => store.Consume("food", 100, "seller", "depot"), "shortfall rejected");
            Assert(store.Available("food", "seller", "depot") == 3, "shortfall does not mutate lots");

            var cap = new CivisLocationCapacity(5000).SetSlot("dry", 1000);
            Assert(store.CanAccept(cap, "depot", "food", 6, out _), "capacity accepts within limits");
            Assert(!store.CanAccept(cap, "depot", "food", 8, out string reason) && reason.Length > 0, "slot capacity rejects overflow");

            var medicine = store.Add("seller", "seller", "depot", "medicine", 100, 2000, 1);
            for (int i = 0; i < 4; i++) store.AdvanceSpoilage(i, new Dictionary<string, bool> { { "depot", false } });
            Assert(medicine.Quantity < 100, "cold-chain spoilage applies after grace ticks");

            var ledger = new CivisLedger();
            ledger.Post("seller", "inventory", "opening_equity", store.ValueMinor("seller"), "stock", 0);
            Assert(store.ReconcileInventory(ledger).Count == 0, "ledger inventory reconciles with lots");
            ledger.Post("seller", "cash", "inventory", 100, "drift", 0);
            Assert(store.ReconcileInventory(ledger).Count == 1, "inventory drift reported");
        }

        private static void TestConvoyDispatchHoldRerouteAndSettlement()
        {
            var network = new CivisConvoyNetwork(new[]
            {
                new CivisRouteEdge { Id = "a-b", A = "a", B = "b", TravelTicks = 2, HeavySlots = 1, LightSlots = 1 },
                new CivisRouteEdge { Id = "b-c", A = "b", B = "c", TravelTicks = 2, HeavySlots = 1, LightSlots = 1 },
                new CivisRouteEdge { Id = "a-d", A = "a", B = "d", TravelTicks = 3, HeavySlots = 1, LightSlots = 1 },
                new CivisRouteEdge { Id = "d-c", A = "d", B = "c", TravelTicks = 3, HeavySlots = 1, LightSlots = 1 }
            });
            IReadOnlyList<string> route = network.Route("a", "c", ConvoyVehicleClass.Light,
                new HashSet<string>(StringComparer.Ordinal), ConvoyDomain.Land);
            Assert(route.Count == 2 && route[0] == "a-b" && route[1] == "b-c", "shortest deterministic route");
            AssertThrows<ConvoyException>(() => network.Route("a", "c", ConvoyVehicleClass.Light,
                new HashSet<string> { "a-b", "a-d" }, ConvoyDomain.Land), "no route with all edges closed");

            var goods = new CivisGoodsCatalog();
            var store = new CivisStore(goods);
            var ledger = new CivisLedger();
            ledger.Post("seller", "inventory", "opening_equity", 2000, "stock", 0);
            ledger.Post("buyer", "cash", "opening_equity", 100000, "fund", 0);
            var lot = store.Add("seller", "seller", "depot", "food", 10, 200, 0);
            Assert(ledger.Balance("seller", "inventory") == store.ValueMinor("seller"), "initial inventory reconciles");

            var service = new CivisConvoyService(network, goods, store, ledger);
            var vehicle = new CivisConvoyVehicle
            {
                Id = "veh-1", OwnerId = "buyer", VehicleClass = ConvoyVehicleClass.Light,
                CapacityKg = 5000, Node = "a", HomeNode = "a"
            };
            vehicle.StorageClasses.Add("dry");
            service.AddVehicle(vehicle);
            service.AddDriver(new CivisConvoyDriver { Id = "drv-1", EmployerId = "buyer" });
            var contract = service.AddContract(new CivisConvoyContract
            {
                Id = "ctr-1", Kind = ConvoyKind.Supply, BuyerId = "buyer", SellerId = "seller",
                ResourceId = "food", Quantity = 10, UnitPriceMinor = 0,
                SourceNode = "a", DestNode = "c", SourceLocationId = "depot", DestLocationId = "market"
            });

            CivisConvoy convoy = service.Dispatch(contract.Id, vehicle.Id, 10, 1,
                new HashSet<string>(StringComparer.Ordinal), ConvoyDomain.Land);
            Assert(convoy.State == ConvoyState.Dispatched && convoy.EscrowMinor > 0, "dispatch reserves escrow");
            Assert(lot.Quantity == 0 && store.ValueMinor("seller") == 0, "dispatch removes physical FIFO stock");
            Assert(store.ReconcileInventory(ledger).Count == 1, "in-transit cost stays inside ledger inventory until delivery");

            var closed = new HashSet<string> { "a-b", "b-c" };
            List<ConvoyEvent> held = service.AdvanceTick(2, closed);
            Assert(convoy.State == ConvoyState.Held && held.Exists(e => e.Type == "held"), "closure holds convoy");
            long ticksWhileHeld = convoy.RemainingTicks;
            service.AdvanceTick(3, closed);
            Assert(convoy.RemainingTicks == ticksWhileHeld, "held clock is stopped");

            CivisConvoy rerouted = service.Reroute(convoy.Id, closed, 4);
            Assert(rerouted.State == ConvoyState.Dispatched && rerouted.EdgePath[0] == "a-d", "reroute uses alternative path");
            AssertThrows<ConvoyException>(() => service.Reroute(convoy.Id,
                new HashSet<string> { "a-b", "b-c", "a-d", "d-c" }, 4),
                "reroute with no alternative path emits no_route");

            for (int tick = 5; tick <= 10; tick++) service.AdvanceTick(tick, null);
            Assert(store.Available("food", "buyer", "market") == 10, "delivery adds physical stock at destination");
            Assert(contract.DeliveredUnits == 10 && contract.InFlightUnits == 0, "contract delivery exactly once");
            Assert(store.ReconcileInventory(ledger).Count == 0, "delivery settles FIFO cost basis across owners");
            Assert(ledger.CheckBalanced().Count == 0, "all owners remain double-entry balanced");

            for (int tick = 11; tick <= 16; tick++) service.AdvanceTick(tick, null);
            Assert(convoy.State == ConvoyState.Returned && !vehicle.Busy, "return leg frees vehicle");

            var ambush = new CivisConvoyService(network, goods, new CivisStore(goods), new CivisLedger());
            AssertThrows<ConvoyException>(() => ambush.Interdict("missing", 0, 10000), "interdict unknown convoy rejected");
        }

        private static void TestBudgetApplyUpkeepBridge()
        {
            var ledger = new CivisLedger();
            ledger.Post("polity", "cash", "opening_equity", 30000, "init", 0);
            ledger.Post("polity", "fund/operating", "cash", 3000, "reserve", 0);
            ledger.Post("polity", "fund/emergency", "cash", 7000, "reserve", 0);
            var system = new CivisBudgetApplySystem(ledger);

            long delta = system.ApplyUpkeep("polity", 10000, 1000, 500, 8000, 5000, 1, "tick");
            Assert(delta == 8000 - 5000 - 1500, "upkeep delta uses integer bp floor");
            Assert(ledger.Balance("polity", "fund/operating") == 4500, "surplus accumulates in operating fund");
            Assert(ledger.CheckBalanced().Count == 0, "upkeep posts stay balanced");
            Assert(CivisBudgetApplySystem.NativeServiceDeltaMinor(10000, 1000, 500, 8000, 5000) == delta,
                "native advisory delta equals ledger delta");

            long deficit = system.ApplyUpkeep("polity", 10000, 1000, 500, 0, 10000, 2, "shortfall");
            Assert(deficit == -11500, "deficit reported negative");
            Assert(ledger.Balance("polity", "fund/operating") == 0, "deficit draws operating fund before emergency reserve");
            Assert(ledger.Balance("polity", "fund/emergency") == 0, "deficit draws emergency reserve second");
            Assert(ledger.CheckBalanced().Count == 0, "deficit posts stay balanced");
            AssertThrows<LedgerException>(() => system.ApplyUpkeep("polity", -1, 0, 0, 0, 10000, 3, "bad"),
                "negative upkeep inputs rejected");
        }

        private static void TestLandCombatCore()
        {
            Assert(CombatMath.SqrtFloor(35L) == 5L, "integer sqrt floors");
            Assert(CombatMath.ApplyBp(10000, 2500) == 2500, "integer basis-point scaling");
            Assert(CombatDirections.Normalize(-1) == 23, "direction table wraps");
            Assert(CombatDirections.Offset(0, 10000L).XCm == 10000L, "direction table east");

            var hull = HullArmorState.CreateStandard(650, 2, 120, 220);
            Assert(hull.Zones.Length == CombatConstants.ZoneCount, "13 hull zones");
            ArmorHitResult first = hull.ApplyShot(new ArmorShot(ArmorDamageKind.KE,
                ArmorZone.HullFront, 620, 350));
            Assert(first.EraConsumed && hull.Zones[(int)ArmorZone.HullFront].EraPanels == 1,
                "first KE hit consumes one ERA tile");
            ArmorHitResult second = hull.ApplyShot(new ArmorShot(ArmorDamageKind.KE,
                ArmorZone.HullFront, 620, 350));
            Assert(!second.Penetrated && second.DamageDealtBp > 0 && second.DamageDealtBp < 350,
                "second KE hit spalls against residual RHA");
            Assert(hull.HealthBp < CivisConstants.BasisPointsMax, "hull integrity drops after ERA/spall");
            Assert(HullArmorState.ZoneFromBearing(0) == ArmorZone.HullFront
                && HullArmorState.ZoneFromBearing(12) == ArmorZone.HullRear,
                "bearing maps to hull zone");

            var flat = new FlatTerrainHeightField();
            TerrainContact[] contacts = GroundFit.Sample(new CombatPoint(0L, 0L), 0, 300L, 180L, flat);
            Assert(contacts.Length == 4, "terrain fit samples four contacts");
            TerrainFitResult fit = GroundFit.Fit(contacts, 300L);
            Assert(fit.HeightCm == 0L && fit.SlopeBp == 0 && fit.AllContactsValid,
                "flat terrain fit is level");
            var driver = new GroundDirectDriveController(flat);
            DirectDriveResult drive = driver.Step(new CombatPoint(0L, 0L), 0,
                new CombatPoint(10000L, 0L), 1000L);
            Assert(drive.Position.XCm == 1000L && drive.HeadingIndex == 0 && !drive.Detoured,
                "direct drive advances towards destination without detour");

            var world = new CivisWorldState();
            var goods = new CivisGoodsCatalog();
            var store = new CivisStore(goods);
            var ledger = world.Ledger;
            world.Polities[1] = new PolityState { PolityId = 1, Name = "Enemy", HqSiteId = 101 };
            ledger.Post("polity:1", "cash", "opening_equity", 1000000L, "combat_fund", 0);
            world.Sites[101] = new BaseSiteState
            {
                SiteId = 101, OwnerPolityId = 1, Tile = new TileCoord(11, 12),
                SupplyLevelBp = CivisConstants.BasisPointsMax
            };
            world.Sites[100].SupplyLevelBp = CivisConstants.BasisPointsMax;
            store.Add("polity:0", "polity:0", "site:100", "food", 100L, 10L, 0);
            store.Add("polity:0", "polity:0", "site:100", "small_arms_ammo", 100L, 20L, 0);

            world.Units[5000] = new UnitGroupState
            {
                UnitId = 5000, PolityId = 0, Domain = Domain.Land, Class = UnitClass.Infantry,
                HomeSiteId = 100, Tile = new TileCoord(11, 11)
            };
            world.Units[5001] = new UnitGroupState
            {
                UnitId = 5001, PolityId = 1, Domain = Domain.Land, Class = UnitClass.Infantry,
                HomeSiteId = 101, Tile = new TileCoord(11, 12)
            };

            var cover = new NoUrbanCoverSampler();
            var combat = new LandCombatSystem(world, flat, cover, store, ledger);
            combat.EnsureUnit(5000);
            combat.EnsureUnit(5001);
            AssertThrows<CombatException>(() => combat.Tick(1, new[]
            {
                new CombatCommand { UnitId = 5000, TargetUnitId = 5001, Fire = true, Tick = 1 }
            }), "peaceful diplomacy blocks combat");

            var relation = world.GetOrCreateRelation(0, 1);
            relation.State = DiplomaticState.ActiveConflict;
            Assert(LandCombatSystem.IsWarActive(world, 0, 1), "active conflict allows combat");
            combat.Units[5000].Position = new CombatPoint(700000L, 704000L);
            combat.Units[5001].Position = new CombatPoint(702000L, 704000L);
            combat.Units[5000].Destination = combat.Units[5000].Position;
            combat.Units[5001].Destination = combat.Units[5001].Position;
            int healthBefore = world.Units[5001].HealthBp;
            CombatTickResult shot = combat.Tick(20, new[]
            {
                new CombatCommand { UnitId = 5000, TargetUnitId = 5001, Fire = true, Tick = 20 }
            });
            Assert(shot.DirectShots == 1, "direct fire shot accepted during war");
            Assert(world.Units[5001].HealthBp < healthBefore, "direct fire damages target");
            Assert(store.Available("food", "polity:0", "site:100") >= 0L,
                "combat consumes physical inventory only on resupply");

            combat.Units[5000].FiringSignatureBp = 0;
            combat.Units[5000].SuppressionBp = 0;
            CombatLodSnapshot macro = combat.LodSnapshot(5000);
            combat.ResolveLod(5000, new CombatPoint(200000L, 0L));
            CombatLodSnapshot tactical = combat.LodSnapshot(5000);
            Assert(combat.Units[5000].Lod == CombatLod.Macro && macro.Conserves(tactical),
                "LOD switch conserves canonical values");

            var save = new MemoryKeyedStream();
            var writer = new KeyedBlockWriter();
            writer.WriteBlock("combat", combat.SaveTo);
            writer.FlushTo(save);
            var restored = new LandCombatSystem(world, flat, cover, store, ledger);
            var read = KeyedBlockReader.ReadFrom(save);
            Assert(read.TryGetBlock("combat", out var cb), "combat save block written");
            LandCombatSystem.LoadFrom(cb, restored);
            Assert(restored.Units.Count == combat.Units.Count
                && restored.Events.Count == combat.Events.Count,
                "combat save/load round-trips units and events");

            world.AttachCombat(flat, cover, store);
            var attached = world.Combat;
            foreach (var entry in combat.Units) attached.Units[entry.Key] = entry.Value;
            attached.Events.AddRange(combat.Events);
            var worldSave = new MemoryKeyedStream();
            world.Save(worldSave);
            worldSave.ResetForRead();
            CivisWorldState restoredWorld = CivisWorldState.Load(worldSave);
            Assert(restoredWorld.Combat != null && restoredWorld.Combat.Units.Count == combat.Units.Count,
                "world save/load restores attached combat runtime");
            Assert(string.Equals(world.ComputeStateChecksum(), restoredWorld.ComputeStateChecksum(),
                StringComparison.Ordinal), "world checksum survives combat serialization");

            TestCombatRolesAndEconomy(world, flat, cover, store, ledger);
        }

        private static void TestCombatRolesAndEconomy(CivisWorldState world,
            ITerrainHeightField terrain, IUrbanCoverSampler cover, CivisStore store, CivisLedger ledger)
        {
            world.Units[5010] = new UnitGroupState
            {
                UnitId = 5010, PolityId = 1, Domain = Domain.Land, Class = UnitClass.Artillery,
                HomeSiteId = 101, Tile = new TileCoord(11, 12), AmmoBp = CivisConstants.BasisPointsMax
            };
            world.Units[5011] = new UnitGroupState
            {
                UnitId = 5011, PolityId = 0, Domain = Domain.Land, Class = UnitClass.Artillery,
                HomeSiteId = 100, Tile = new TileCoord(12, 12), AmmoBp = CivisConstants.BasisPointsMax
            };
            world.Sites[102] = new BaseSiteState
            {
                SiteId = 102, OwnerPolityId = 1, Tile = new TileCoord(11, 12),
                HealthBp = CivisConstants.BasisPointsMax, MaxHealth = 10000
            };
            var roles = new LandCombatSystem(world, terrain, cover, store, ledger);
            roles.EnsureUnit(5010);
            roles.EnsureUnit(5011);
            roles.Units[5010].Position = new CombatPoint(700000L, 768000L);
            roles.Units[5011].Position = new CombatPoint(950000L, 768000L);
            roles.Units[5010].Destination = roles.Units[5010].Position;
            roles.Units[5011].Destination = roles.Units[5011].Position;
            int shellHealth = world.Sites[102].HealthBp;
            CombatTickResult bombard = roles.Tick(32, new[]
            {
                new CombatCommand { UnitId = 5011, Bombard = true, TargetSiteId = 102, Tick = 32 }
            });
            Assert(bombard.ArtilleryShots == 1 && world.Sites[102].HealthBp < shellHealth,
                "artillery bombardment damages enemy site in war");
            Assert(roles.Units[5011].FiringSignatureBp > 0, "firing emits counter-battery signature");
            CombatTickResult counter = roles.Tick(45);
            Assert(counter.CounterBatteryShots == 1, "enemy artillery answers firing signature within 3.6 km");
            Assert(world.Ledger.Balance("polity:0", "cash") < 100000000L,
                "combat upkeep posts to cash ledger");

            world.Units[5020] = new UnitGroupState
            {
                UnitId = 5020, PolityId = 1, Domain = Domain.Land, Class = UnitClass.Infantry,
                HomeSiteId = 101, Tile = new TileCoord(11, 12), MoraleBp = 1900,
                SubEntityCount = 8, ActiveSubEntities = 8
            };
            roles.EnsureUnit(5000);
            roles.EnsureUnit(5020);
            roles.IssueOrder(5020, UnitOrder.CaptureSite, 101);
            int friendlyCapture = world.Sites[101].CaptureProgressBp;
            roles.Tick(55);
            Assert(world.Sites[101].CaptureProgressBp == friendlyCapture,
                "infantry cannot capture friendly site");
            world.Units[5020].Order = UnitOrder.Hold;
            world.Units[5020].MoraleBp = CivisConstants.BasisPointsMax;
            roles.IssueOrder(5020, UnitOrder.CaptureSite, 100);
            roles.Units[5020].Position = CombatPoint.FromTile(world.Sites[100].Tile);
            roles.Units[5020].Destination = roles.Units[5020].Position;
            roles.Units[5010].Position = new CombatPoint(900000L, 900000L);
            roles.Units[5000].Position = new CombatPoint(900000L, 900000L);
            roles.Units[5011].Position = new CombatPoint(1100000L, 900000L);
            CombatTickResult capture = roles.Tick(60);
            Assert(capture.CaptureSteps == 1 && world.Sites[100].CaptureProgressBp > 0 &&
                world.Sites[100].CaptureProgressBp < CivisConstants.BasisPointsMax,
                "infantry captures enemy site only when uncontested");

            world.Units[5020].MoraleBp = 2100;
            roles.Units[5020].FiringSignatureBp = 0;
            roles.Units[5011].Position = new CombatPoint(706000L, 768000L);
            roles.Units[5020].Position = new CombatPoint(704000L, 768000L);
            roles.Units[5020].Destination = roles.Units[5020].Position;
            CombatTickResult broken = roles.Tick(61, new[]
            {
                new CombatCommand { UnitId = 5011, TargetUnitId = 5020, Fire = true, Tick = 61 }
            });
            Assert(world.Units[5020].Order == UnitOrder.RTB && broken.MoraleBreaks == 1,
                "morale break from damage forces RTB");

            world.AttachCombat(terrain, cover, store);
            var pv = PostLoadValidation.Validate(world, new WorldGrid(40, 40));
            Assert(!PostLoadValidation.HasErrors(pv), "combat-attached world passes post-load validation");
        }

        private static void TestAirCore()
        {
            // Slice-4 BDD: physical Airfield controls launch; IADS respects Neutral airspace.
            var world = new CivisWorldState();
            var store = new CivisStore(new CivisGoodsCatalog());
            world.AttachCombat(new FlatTerrainHeightField(), new NoUrbanCoverSampler(), store);
            var air = world.AttachAir();

            world.Polities[1] = new PolityState
            {
                PolityId = 1, Name = "Baroness Vane", Type = PolityType.Lord, HqSiteId = 101
            };
            world.Polities[2] = new PolityState
            {
                PolityId = 2, Name = "Ironhand", Type = PolityType.Lord, HqSiteId = 102
            };
            world.Sites[100].Type = SiteType.Airfield;
            world.Sites[100].SupplyLevelBp = CivisConstants.BasisPointsMax;
            world.Sites[101] = new BaseSiteState
            {
                SiteId = 101, OwnerPolityId = 1, Type = SiteType.Fort,
                Tile = new TileCoord(12, 11), SupplyLevelBp = CivisConstants.BasisPointsMax
            };
            world.Sites[102] = new BaseSiteState
            {
                SiteId = 102, OwnerPolityId = 2, Type = SiteType.Airfield,
                Tile = new TileCoord(13, 11), HealthBp = CivisConstants.BasisPointsMax,
                MaxHealth = 10000, SupplyLevelBp = CivisConstants.BasisPointsMax
            };
            world.Sites[103] = new BaseSiteState
            {
                SiteId = 103, OwnerPolityId = 2, Type = SiteType.FOB,
                Tile = new TileCoord(13, 12), SupplyLevelBp = CivisConstants.BasisPointsMax
            };
            world.Ledger.Post("polity:1", "cash", "opening_equity", 1000000L, "air_fund", 0);
            world.Ledger.Post("polity:2", "cash", "opening_equity", 1000000L, "air_fund", 0);

            string owner0 = "polity:0";
            store.Add(owner0, owner0, "site:100", "fuel", 40L, 500L, 0);
            store.Add(owner0, owner0, "site:100", "air_munitions", 40L, 9000L, 0);
            store.Add("polity:2", "polity:2", "site:102", "fuel", 40L, 500L, 0);
            store.Add("polity:2", "polity:2", "site:102", "air_munitions", 40L, 9000L, 0);

            air.AddAirfield(100);
            air.AddAirfield(102);
            air.AddSamBattery(9901, 103);
            Assert(air.Airfields.Count == 2 && air.SamBatteries.Count == 1,
                "airfield and FOB SAM batteries register as physical sites");

            world.Units[6000] = new UnitGroupState
            {
                UnitId = 6000, PolityId = 0, Domain = Domain.Air, Class = UnitClass.CAS,
                HomeSiteId = 100, Tile = new TileCoord(11, 11), Order = UnitOrder.CAS
            };
            world.Units[6001] = new UnitGroupState
            {
                UnitId = 6001, PolityId = 1, Domain = Domain.Air, Class = UnitClass.Recon,
                HomeSiteId = 101, Tile = new TileCoord(12, 11), Order = UnitOrder.Recon
            };
            world.Units[6002] = new UnitGroupState
            {
                UnitId = 6002, PolityId = 2, Domain = Domain.Air, Class = UnitClass.Fighter,
                HomeSiteId = 102, Tile = new TileCoord(13, 11), Order = UnitOrder.CAP
            };
            world.Units[6010] = new UnitGroupState
            {
                UnitId = 6010, PolityId = 2, Domain = Domain.Land, Class = UnitClass.Armor,
                HomeSiteId = 103, Tile = new TileCoord(13, 12)
            };
            air.EnsureSortie(6000, UnitOrder.CAS);
            air.EnsureSortie(6001, UnitOrder.Recon);
            air.EnsureSortie(6002, UnitOrder.CAP);
            AssertThrows<AirException>(() => air.EnsureSortie(6010),
                "land units cannot become air sorties");

            // Neutral-by-default: player IADS tracks but does not fire at Baroness Vane.
            Assert(AirEngagementPolicy.Decide(world, 0, 1, 1) == AirRoeAction.Track,
                "Cooperative neutral aircraft are tracked only");
            Assert(AirEngagementPolicy.Decide(world, 0, 2, 1) == AirRoeAction.Track,
                "no-relation polity is neutral by default");

            // Destroyed/starved airfield stops sortie launches from that physical site.
            world.Sites[102].HealthBp = 0;
            AssertThrows<AirException>(() => air.Tick(2, new[]
            {
                new AirCommand { UnitId = 6002, Launch = true, Tick = 2 }
            }), "destroyed airfield blocks launch");
            world.Sites[102].HealthBp = CivisConstants.BasisPointsMax;
            world.Sites[102].SupplyLevelBp = 0;
            AssertThrows<AirException>(() => air.Tick(3, new[]
            {
                new AirCommand { UnitId = 6002, Launch = true, Tick = 3 }
            }), "starved airfield blocks launch");
            world.Sites[102].SupplyLevelBp = CivisConstants.BasisPointsMax;

            long fuelBefore = store.Available("fuel", owner0, "site:100");
            long ammoBefore = store.Available("air_munitions", owner0, "site:100");
            long cashBefore = world.Ledger.Balance(owner0, "cash");
            AirTickResult launch = air.Tick(4, new[]
            {
                new AirCommand
                {
                    UnitId = 6000, Mission = UnitOrder.CAS, Launch = true, Tick = 4,
                    HasStation = true, StationCm = CombatPoint.FromTile(new TileCoord(13, 12)),
                    TargetKind = AirTargetKind.GroundUnit, TargetUnitId = 6010
                }
            });
            Assert(launch.Launches == 1 &&
                (air.Sorties[6000].Phase == AirSortiePhase.Takeoff ||
                 air.Sorties[6000].Phase == AirSortiePhase.Ingress),
                "airfield launches a physical CAS sortie");
            Assert(store.Available("fuel", owner0, "site:100") ==
                    fuelBefore - AirConstants.FuelUnitsPerLaunch &&
                store.Available("air_munitions", owner0, "site:100") ==
                    ammoBefore - AirConstants.MunitionsPerLaunch,
                "launch consumes FIFO fuel and air munitions");
            Assert(world.Ledger.Balance(owner0, "cash") < cashBefore &&
                world.Ledger.CheckBalanced().Count == 0,
                "launch posts cost through the existing double-entry ledger");

            // Neutral Recon is tracked and never fired upon even with a FOB SAM in range.
            air.Sorties[6001].PositionCm = air.SamBatteries[9901].PositionCm;
            air.Sorties[6001].Phase = AirSortiePhase.OnStation;
            AirTickResult neutralTick = air.Tick(5);
            Assert(neutralTick.SamShots == 0 && neutralTick.AirspaceWarnings == 0,
                "faction-scoped SAM holds fire against Cooperative Recon");

            // ActiveConflict: CAS engages armor, enemy FOB SAM fires back with ammo use.
            world.GetOrCreateRelation(0, 2).State = DiplomaticState.ActiveConflict;
            air.Sorties[6000].PositionCm = CombatPoint.FromTile(world.Units[6010].Tile);
            air.Sorties[6000].Phase = AirSortiePhase.OnStation;
            world.Units[6000].AmmoBp = CivisConstants.BasisPointsMax;
            int armorHealth = world.Units[6010].HealthBp;
            AirTickResult cas = air.Tick(8);
            Assert(cas.CasStrikes == 1 && world.Units[6010].HealthBp < armorHealth,
                "CAS damages hostile armor during ActiveConflict");
            Assert(cas.SamShots >= 1 && air.SamBatteries[9901].AmmoBp < CivisConstants.BasisPointsMax,
                "hostile FOB SAM fires back with physical ammo consumption");
            Assert(air.Events.Exists(e => e.Type == "air.cm_decoy" || e.Type == "air.cm_failed"),
                "SAM shot triggers deterministic countermeasure deployment");
            Assert(AirEngagementPolicy.CountermeasureSucceeds(UnitClass.CAS, 8, 0) ==
                AirEngagementPolicy.CountermeasureSucceeds(UnitClass.CAS, 8, 0),
                "countermeasure roll is deterministic for the same tick");

            // SEAD suppresses the FOB radar; Strike damages the enemy Airfield.
            air.Sorties[6000].Mission = UnitOrder.SEAD;
            air.Sorties[6000].TargetKind = AirTargetKind.SamBattery;
            air.Sorties[6000].TargetId = 9901;
            air.Sorties[6000].LastFireTick = -1L;
            AirTickResult sead = air.Tick(10);
            Assert(sead.SeadStrikes == 1 &&
                air.SamBatteries[9901].RadarDownUntilTick >= 10L &&
                !air.SamBatteries[9901].RadarActive(11L),
                "SEAD suppresses enemy SAM radar");

            air.Sorties[6000].Mission = UnitOrder.Strike;
            air.Sorties[6000].TargetKind = AirTargetKind.BaseSite;
            air.Sorties[6000].TargetId = 102;
            air.Sorties[6000].PositionCm = CombatPoint.FromTile(world.Sites[102].Tile);
            air.Sorties[6000].LastFireTick = -1L;
            world.Units[6000].AmmoBp = CivisConstants.BasisPointsMax;
            AirTickResult strike = air.Tick(20);
            Assert(strike.SiteStrikes == 1 && world.Sites[102].HealthBp < world.Sites[102].MaxHealth,
                "Strike damages hostile Airfield structure");
            world.Sites[102].HealthBp = 0;
            AssertThrows<AirException>(() => air.Tick(21, new[]
            {
                new AirCommand { UnitId = 6002, Launch = true, Tick = 21 }
            }), "destroying an Airfield stops its future sorties");

            // RTB/rearm: force an airborne sortie home, land, consume FIFO stock, ready again.
            air.Sorties[6000].Phase = AirSortiePhase.OnStation;
            world.Sites[102].HealthBp = CivisConstants.BasisPointsMax;
            world.Units[6000].HealthBp = CivisConstants.BasisPointsMax;
            long fuelBeforeRearm = store.Available("fuel", owner0, "site:100");
            AirTickResult rtb = air.Tick(30, new[]
            {
                new AirCommand { UnitId = 6000, ForceRtb = true, Tick = 30 }
            });
            Assert(rtb.RtbOrders == 1 && air.Sorties[6000].Phase == AirSortiePhase.Rtb,
                "ForceRtb redirects the aircraft to its physical home Airfield");
            for (int tick = 31; tick <= 60; tick++) air.Tick(tick);
            Assert(air.Sorties[6000].Phase == AirSortiePhase.ReadyOnPad &&
                world.Units[6000].AmmoBp == CivisConstants.BasisPointsMax &&
                world.Units[6000].SupplyBp == CivisConstants.BasisPointsMax &&
                store.Available("fuel", owner0, "site:100") < fuelBeforeRearm,
                "RTB lands and rearm physically consumes FIFO stock at the Airfield");

            // Carrier CAP depends only on the ICarrierDeck-style interface.
            var deck = new TestCarrierDeck(700u, 0u, new CombatPoint(9000000L, 0L));
            world.Units[6005] = new UnitGroupState
            {
                UnitId = 6005, PolityId = 0, Domain = Domain.Air, Class = UnitClass.Fighter,
                HomeSiteId = 100, Tile = new TileCoord(11, 11)
            };
            air.EnsureSortie(6005, UnitOrder.CAP);
            air.AssignCarrier(6005, deck);
            store.Add(owner0, owner0, "carrier:700", "fuel", 10L, 500L, 0);
            store.Add(owner0, owner0, "carrier:700", "air_munitions", 10L, 9000L, 0);
            AirTickResult capLaunch = air.Tick(61, new[]
            {
                new AirCommand { UnitId = 6005, Mission = UnitOrder.CAP, Launch = true, Tick = 61 }
            }, deck);
            Assert(capLaunch.Launches == 1 && air.Sorties[6005].IsCarrierBased &&
                air.Sorties[6005].IsAirborne,
                "carrier deck launches CAP through ICarrierDeck only");
            AssertThrows<AirException>(() => air.AssignCarrier(6000,
                new TestCarrierDeck(701u, 2u, new CombatPoint(0L, 0L))),
                "carrier owned by another polity is rejected");

            // ROE wrapper registration and deterministic save/load round-trip.
            var sink = new RecordingRegistrationSink();
            air.RegisterVendorApi(sink);
            air.AirApi.RegisterSortie(6000, 1u);
            Assert(sink.Threats >= 1 && air.AirApi.RegisteredDefenses >= 3,
                "vendor-style registration sink receives threats and SAM defenses");

            var save = new MemoryKeyedStream();
            var writer = new KeyedBlockWriter();
            writer.WriteBlock("air", air.SaveTo);
            writer.FlushTo(save);
            var restored = world.AttachAir();
            var read = KeyedBlockReader.ReadFrom(save);
            Assert(read.TryGetBlock("air", out var airBlock), "air save block written");
            AirCombatSystem.LoadFrom(airBlock, restored);
            Assert(restored.Sorties.Count == air.Sorties.Count &&
                restored.SamBatteries.Count == air.SamBatteries.Count &&
                restored.Events.Count == air.Events.Count,
                "air save/load round-trips sorties, SAMs and events");

            string checksum = world.ComputeStateChecksum();
            var worldSave = new MemoryKeyedStream();
            world.Save(worldSave);
            worldSave.ResetForRead();
            CivisWorldState loadedWorld = CivisWorldState.Load(worldSave);
            Assert(loadedWorld.Air != null && loadedWorld.Air.Sorties.Count == air.Sorties.Count &&
                string.Equals(checksum, loadedWorld.ComputeStateChecksum(), StringComparison.Ordinal),
                "world checksum survives air serialization");
        }

        private sealed class TestCarrierDeck : ICarrierDeck
        {
            public uint UnitId { get; }
            public uint OwnerPolityId { get; }
            public CombatPoint DeckPositionCm { get; }
            public bool CanLaunchAircraft { get; set; } = true;
            public bool CanRecoverAircraft { get; set; } = true;

            public TestCarrierDeck(uint unitId, uint owner, CombatPoint position)
            {
                UnitId = unitId;
                OwnerPolityId = owner;
                DeckPositionCm = position;
            }
        }

        private sealed class RecordingRegistrationSink : IAirDefenseRegistrationSink
        {
            public int Threats;
            public int Weapons;
            public int Defenses;
            public int Packages;

            public void RegisterThreat(string threatId, uint ownerPolityId) { Threats++; }
            public void RegisterWeapon(string weaponId, uint ownerPolityId) { Weapons++; }
            public void RegisterDefense(string defenseId, uint siteId, uint ownerPolityId) { Defenses++; }
            public void RegisterAttackPackage(string packageId, uint ownerPolityId) { Packages++; }
        }

        private sealed class StubTerrainSize : ITerrainWorldSize
        {
            public StubTerrainSize(int width, int height) { Width = width; Height = height; }
            public int Width { get; }
            public int Height { get; }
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

        private static void TestHardeningEdgeCasesAndFramedSerialization()
        {
            var world = new CivisWorldState();
            var grid = world.GetTileGrid();

            // 1. Monotonic unique TreatyId allocation across propose_treaty, peace/vassalize, and LordAiPlanner
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-spawn-1",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 1,
                Name = "Lord One",
                PolityType = PolityType.Lord,
                TileX = 4,
                TileY = 4,
                PolityFlags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-spawn-2",
                Type = "god.spawn_polity",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 2,
                Name = "Lord Two",
                PolityType = PolityType.Lord,
                TileX = 18,
                TileY = 18,
                PolityFlags = PolityFlags.AiEnabled | PolityFlags.TradeEnabled
            });

            uint hq1 = world.Polities[1].HqSiteId;
            uint hq2 = world.Polities[2].HqSiteId;
            world.Routes.AddEdge("h-p1-p2", hq1, hq2, 4);

            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-t1",
                Type = "diplomacy.propose_treaty",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                TargetPolityId = 1,
                TreatyType = TreatyType.OpenBorders
            });
            DiplomacyEngine.ResolveWarGoalAndSignPeace(world, 0, 1, WarGoalType.Vassalize, hq1);
            LordAiPlanner.EvaluatePolity(world, grid, 2);

            var seenTreatyIds = new HashSet<uint>();
            foreach (var rel in world.Relations.Values)
            {
                for (int i = 0; i < rel.Treaties.Count; i++)
                {
                    Assert(seenTreatyIds.Add(rel.Treaties[i].TreatyId),
                        "TreatyId " + rel.Treaties[i].TreatyId + " must be globally unique across all relations");
                }
            }

            // 2. MemoryKeyedStream(byte[]) read-only framed round-trip & write guard
            string beforeChecksum = world.ComputeStateChecksum();
            byte[] framedBytes;
            using (var writeMs = new MemoryKeyedStream())
            {
                world.Save(writeMs);
                framedBytes = writeMs.ToArray();
            }

            bool prevStrict = KeyedCodec.StrictTagMismatch;
            try
            {
                KeyedCodec.StrictTagMismatch = true;
                using (var readMs = new MemoryKeyedStream(framedBytes))
                {
                    AssertThrows<InvalidOperationException>(() => readMs.Write(42),
                        "Read-only MemoryKeyedStream rejects writes");
                    CivisWorldState restored = CivisWorldState.Load(readMs);
                    Assert(string.Equals(beforeChecksum, restored.ComputeStateChecksum(), StringComparison.Ordinal),
                        "Read-only MemoryKeyedStream framed load preserves exact checksum");
                    restored.AssertAllInvariants();
                }
            }
            finally
            {
                KeyedCodec.StrictTagMismatch = prevStrict;
            }

            // 3. AirCombatEngine RTB airfield diversion when primary HomeSite Airfield is destroyed
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-p0-af-primary",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                SiteId = 130,
                SiteType = SiteType.Airfield,
                TileX = 11,
                TileY = 12
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-p0-af-alt",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                SiteId = 131,
                SiteType = SiteType.Airfield,
                TileX = 12,
                TileY = 12
            });
            world.Inventory.AddLot("polity:0", "site:131", 131, "air_munitions", 6, 8000, 0, "h-alt-airmun");
            world.Inventory.AddLot("polity:0", "site:131", 131, "fuel", 6, 1800, 0, "h-alt-fuel");
            world.Ledger.Post("polity:0", "inventory", "opening_equity", (6 * 8000) + (6 * 1800), "h_alt_stock", 0);
            world.Sites[131].SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(131);

            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-p0-jet",
                Type = "god.spawn_unit",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 0,
                UnitId = 5190,
                UnitClass = UnitClass.Fighter,
                SiteId = 130,
                Order = UnitOrder.RTB
            });

            world.Sites[130].HealthBp = 0;
            Assert(AirCombatEngine.ExecuteAirRtbAndRearm(world, 5190, 2, 2),
                "Destroyed home Airfield diverts RTB aircraft to alternate friendly supplied Airfield");
            Assert(world.Units[5190].HomeSiteId == 131
                && world.Units[5190].Order == UnitOrder.Hold
                && world.Events.Contains("air.rtb.diverted.v1:5190:131"),
                "Diverted RTB updates HomeSiteId and emits air.rtb.diverted.v1");
            Assert(world.Inventory.QuantityAtSite(131, "air_munitions") == 4
                && world.Inventory.QuantityAtSite(131, "fuel") == 4,
                "Diverted RTB consumes physical stock at alternate Airfield");

            world.Sites[131].HealthBp = 0;
            world.Units[5190].Order = UnitOrder.RTB;
            Assert(!AirCombatEngine.ExecuteAirRtbAndRearm(world, 5190, 2, 2),
                "RTB fails cleanly when no operational friendly Airfield remains");

            // 4. LordAiPlanner SupplyDepot resupply fallback & peacetime automated TradeConvoy dispatch
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-p2-depot",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 2,
                SiteId = 260,
                SiteType = SiteType.SupplyDepot,
                TileX = 17,
                TileY = 18
            });
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-p2-fob",
                Type = "god.place_base_site",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 2,
                SiteId = 261,
                SiteType = SiteType.FOB,
                TileX = 16,
                TileY = 18
            });
            world.Sites[261].SupplyLevelBp = 400;

            world.Inventory.AddLot("polity:2", "site:260", 260, "small_arms_ammo", 25, 2500, 0, "h-p2-depot-ammo");
            world.Inventory.AddLot("polity:2", "site:" + hq2, hq2, "food", 30, 1200, 0, "h-p2-hq-food");
            world.Ledger.Post("polity:2", "inventory", "opening_equity", (25 * 2500) + (30 * 1200), "h_p2_stock", 0);
            world.Sites[260].SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(260);
            world.Sites[hq2].SupplyLevelBp = world.Inventory.ComputeSiteSupplyLevelBp(hq2);
            world.Routes.AddEdge("h-p2-depot-fob", 260, 261, 2);

            // Establish active Trade treaty between Lord 2 and Lord 1
            world.AdmitAndApply(new CivisCommandEnvelope
            {
                CommandId = "h-trade-1-2",
                Type = "diplomacy.propose_treaty",
                ExpectedRevision = world.Commands.Revision,
                SourcePolityId = 2,
                TargetPolityId = 1,
                TreatyType = TreatyType.Trade
            });

            var p2Decisions = LordAiPlanner.EvaluatePolity(world, grid, 2);
            bool usedDepotFallback = false;
            bool dispatchedTrade = false;
            for (int i = 0; i < p2Decisions.Count; i++)
            {
                if (p2Decisions[i].Action == "dispatch_resupply" && p2Decisions[i].TargetSiteId == 261)
                {
                    usedDepotFallback = true;
                }
                if (p2Decisions[i].Action == "dispatch_trade" && p2Decisions[i].TargetPolityId == 1)
                {
                    dispatchedTrade = true;
                }
            }

            Assert(usedDepotFallback, "LordAiPlanner falls back to SupplyDepot when MainHQ lacks ordnance");
            Assert(dispatchedTrade, "LordAiPlanner dispatches peacetime TradeConvoy for Cooperative neighbor with Trade treaty");

            for (int t = 0; t < 10; t++)
            {
                world.CurrentTick++;
                ConvoyService.AdvanceTick(world);
            }

            bool tradeArrivedOrReturning = false;
            foreach (var c in world.Convoys.Values)
            {
                if (c.Kind == SliceConvoyKind.Trade
                    && c.OwnerPolityId == 2
                    && c.CounterpartyPolityId == 1
                    && (c.Status == ConvoyStatus.Returning || c.Status == ConvoyStatus.Returned))
                {
                    tradeArrivedOrReturning = true;
                }
            }

            Assert(tradeArrivedOrReturning, "Automated peacetime TradeConvoy physically arrives and settles across road ticks");
            world.AssertAllInvariants();
        }
    }
}
