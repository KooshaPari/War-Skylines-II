using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Wsii.Civis.Core;
using Wsii.Civis.Mod.TestBridge;

namespace Wsii.Civis.TestBridge.Tests
{
    public static class Program
    {
        private static int _checks;

        public static int Main(string[] args)
        {
            if (args != null && args.Length == 1 && args[0] == "--serve")
            {
                return HeadlessHost.Serve();
            }

            var world = new CivisWorldState();
            int speed = -1;
            int replacements = 0;
            var runtime = new CivisBridgeRuntime(
                () => world,
                () => 42,
                () => 7,
                value => speed = value,
                _ => replacements++,
                "0.1.0",
                "civis.cok");

            TestPrefixAndOptIn();
            TestHealthContract(runtime, ref world);
            TestStateContract(runtime, ref world);
            TestCommandAdmissionAndRelationContract(runtime, ref world);
            TestRejectionAndUnknownRoute(runtime, ref world);
            TestSpeed(runtime, ref speed);
            TestSaveRoundTrip(runtime, ref world, ref replacements);
            TestThreadSafeQueueDrain(runtime);

            Console.WriteLine("PASS Wsii.Civis.TestBridge.Tests checks=" + _checks);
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

        private static JsonElement Get(JsonElement obj, string name)
        {
            if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out JsonElement value))
            {
                throw new InvalidOperationException("MISSING FIELD: " + name);
            }

            return value;
        }

        private static string Str(JsonElement obj, string name)
        {
            return Get(obj, name).GetString();
        }

        private static long Num(JsonElement obj, string name)
        {
            return Get(obj, name).GetInt64();
        }

        private static bool Boolean(JsonElement obj, string name)
        {
            return Get(obj, name).GetBoolean();
        }

        private static JsonDocument Json(CivisBridgeResponse response)
        {
            Assert(!string.IsNullOrEmpty(response.Json), "response has JSON body");
            return JsonDocument.Parse(response.Json);
        }

        private static void TestPrefixAndOptIn()
        {
            Assert(CivisBridgeRuntime.Prefix == "http://127.0.0.1:8643/", "loopback-only prefix");
            Assert(CivisBridgeRuntime.EnableFlagName == "civis_test_bridge.flag", "opt-in flag name");
            Assert(!CivisBridgeRuntime.ShouldEnableBridge(null, _ => null), "disabled by default");
            Assert(CivisBridgeRuntime.ShouldEnableBridge(null, key => key == "CIVIS_TEST_BRIDGE" ? "1" : null),
                "enabled by env var");
            string dir = Path.Combine(Path.GetTempPath(), "civis-bridge-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                File.WriteAllText(Path.Combine(dir, CivisBridgeRuntime.EnableFlagName), string.Empty);
                Assert(CivisBridgeRuntime.ShouldEnableBridge(dir, _ => null), "enabled by flag file");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        private static void TestHealthContract(CivisBridgeRuntime runtime, ref CivisWorldState world)
        {
            CivisBridgeResponse response = runtime.Handle(new CivisBridgeRequest("GET", "/civis/health", null));
            Assert(response.StatusCode == 200, "health status 200");
            using (JsonDocument doc = Json(response))
            {
                JsonElement body = doc.RootElement;
                Assert(Boolean(body, "ok"), "health ok true");
                Assert(Str(body, "mod_version") == "0.1.0", "health mod_version");
                Assert(Str(body, "save_name") == "civis.cok", "health save_name");
                Assert(Num(body, "tick") == 42, "health tick");
                Assert(Num(body, "mod_end_ticks") == 7, "health modification end ticks");
                Assert(!string.IsNullOrEmpty(Str(body, "state_checksum")), "health checksum");
            }
        }

        private static void TestStateContract(CivisBridgeRuntime runtime, ref CivisWorldState world)
        {
            CivisBridgeResponse response = runtime.Handle(new CivisBridgeRequest("GET", "/civis/state", null));
            Assert(response.StatusCode == 200, "state status 200");
            using (JsonDocument doc = Json(response))
            {
                JsonElement body = doc.RootElement;
                Assert(Boolean(body, "ledger_invariant_ok"), "state ledger invariant");
                Assert(Boolean(body, "match_end_screen") == false, "state no match end screen");
                Assert(Boolean(body, "soak_bounded"), "state soak bounded");
                Assert(Boolean(body, "find_it_installed") == false, "state Find It absent");
                Assert(Get(body, "convoys").GetArrayLength() == 0, "state convoys array");
                Assert(Get(body, "combat_damage_events").GetArrayLength() == 0, "state combat events array");
                Assert(Get(body, "wave_timer_events").GetArrayLength() == 0, "state wave events array");
                Assert(Get(body, "unhandled_exceptions").GetArrayLength() == 0, "state exception array");
                Assert(Get(body, "polities").GetArrayLength() >= 1, "state includes seeded player polity");
                Assert(Get(body, "treaties").GetArrayLength() == 0, "state treaties array");
            }
        }

        private static void TestCommandAdmissionAndRelationContract(CivisBridgeRuntime runtime, ref CivisWorldState world)
        {
            Assert(world.Commands.Revision == 0, "initial revision");
            long tick = world.CurrentTick;
            long revision = world.Commands.Revision;

            string spawn = Envelope(
                "bridge-spawn-1",
                "god.spawn_polity",
                revision,
                tick,
                "\"source_polity_id\":1,\"tile_x\":4,\"tile_y\":4,\"polity_type\":\"Lord\"");
            CivisBridgeResponse spawned = runtime.Handle(new CivisBridgeRequest("POST", "/civis/god", spawn));
            Assert(spawned.StatusCode == 200, "spawn accepted");
            using (JsonDocument doc = Json(spawned))
            {
                Assert(Str(doc.RootElement, "status") == "Accepted", "spawn status Accepted");
                Assert(Num(doc.RootElement, "revision") == 1, "spawn revision incremented");
            }

            Assert(world.Polities.ContainsKey(1), "polity 1 spawned");
            Assert(world.Relations.ContainsKey(new PolityPair(0, 1)), "relation created for new polity");

            string whisper = Envelope(
                "bridge-whisper-0-1",
                "god.whisper_of_war",
                world.Commands.Revision,
                world.CurrentTick,
                "\"source_polity_id\":0,\"target_polity_id\":1,\"war_goal_type\":\"AnnexTile\"");
            CivisBridgeResponse war = runtime.Handle(new CivisBridgeRequest("POST", "/civis/god", whisper));
            Assert(war.StatusCode == 200, "whisper accepted");
            JsonElement relation = FindRelation(war, 0, 1);
            Assert(Str(relation, "state") == "ActiveConflict", "whisper flips relation to ActiveConflict");
            Assert(Str(relation, "casus_belli") == "GodIntervention", "whisper records GodIntervention");

            CivisBridgeResponse replay = runtime.Handle(new CivisBridgeRequest("POST", "/civis/god", whisper));
            using (JsonDocument doc = Json(replay))
            {
                Assert(replay.StatusCode == 200, "duplicate replay accepted idempotently");
                Assert(Str(doc.RootElement, "status") == "Replayed", "duplicate status Replayed");
            }

            string peace = Envelope(
                "bridge-peace-0-1",
                "god.force_peace",
                world.Commands.Revision,
                world.CurrentTick,
                "\"source_polity_id\":0,\"target_polity_id\":1");
            CivisBridgeResponse peaceResponse = runtime.Handle(new CivisBridgeRequest("POST", "/civis/command", peace));
            Assert(peaceResponse.StatusCode == 200, "force peace accepted");
            JsonElement peaceful = FindRelation(peaceResponse, 0, 1);
            Assert(Str(peaceful, "state") == "Cooperative", "force peace sets Cooperative");
            Assert(Num(peaceful, "standing") >= 200, "force peace standing at least 200");
            Assert(Str(peaceful, "casus_belli") == "None", "force peace clears casus belli");
        }

        private static void TestRejectionAndUnknownRoute(CivisBridgeRuntime runtime, ref CivisWorldState world)
        {
            string rejected = Envelope(
                "bridge-unsupported",
                "god.unsupported",
                world.Commands.Revision,
                world.CurrentTick,
                string.Empty);
            CivisBridgeResponse response = runtime.Handle(new CivisBridgeRequest("POST", "/civis/god", rejected));
            Assert(response.StatusCode == 400, "unsupported command rejected with 400");
            using (JsonDocument doc = Json(response))
            {
                Assert(Str(doc.RootElement, "status").StartsWith("Rejected:", StringComparison.Ordinal),
                    "rejected status prefix");
            }

            CivisBridgeResponse missing = runtime.Handle(new CivisBridgeRequest("GET", "/civis/unknown", null));
            Assert(missing.StatusCode == 404, "unknown route 404");
        }

        private static void TestSpeed(CivisBridgeRuntime runtime, ref int speed)
        {
            CivisBridgeResponse response = runtime.Handle(
                new CivisBridgeRequest("POST", "/civis/sim/speed", "{\"speed\":99,\"ticks\":600}"));
            Assert(response.StatusCode == 200, "speed status 200");
            Assert(speed == 3, "speed clamped to 3");
            using (JsonDocument doc = Json(response))
            {
                Assert(Boolean(doc.RootElement, "ok"), "speed ok true");
                Assert(Num(doc.RootElement, "ticks") == 600, "speed tick count echoed");
            }
        }

        private static void TestSaveRoundTrip(CivisBridgeRuntime runtime, ref CivisWorldState world, ref int replacements)
        {
            string before = world.ComputeStateChecksum();
            CivisBridgeResponse response = runtime.Handle(
                new CivisBridgeRequest("POST", "/civis/save-roundtrip", "{}"));
            Assert(response.StatusCode == 200, "save roundtrip status 200");
            Assert(replacements == 1, "restored world replaced once");
            using (JsonDocument doc = Json(response))
            {
                Assert(Boolean(doc.RootElement, "ok"), "save roundtrip ok true");
                Assert(Boolean(doc.RootElement, "checksum_match"), "save roundtrip checksum match");
                Assert(Str(doc.RootElement, "checksum_before") == before, "checksum before matches state");
                Assert(Str(doc.RootElement, "post_load_validation") == "ok", "post load validation ok");
            }
        }

        private static void TestThreadSafeQueueDrain(CivisBridgeRuntime runtime)
        {
            var runtimeStates = new List<CivisWorldState>();
            var localRuntime = new CivisBridgeRuntime(
                () =>
                {
                    lock (runtimeStates)
                    {
                        return runtimeStates.Count > 0 ? runtimeStates[0] : null;
                    }
                },
                () => 0,
                () => 0,
                _ => { },
                _ => { });

            Assert(localRuntime.Handle(new CivisBridgeRequest("GET", "/civis/health", null)).StatusCode == 503,
                "world unavailable is 503");
            lock (runtimeStates)
            {
                runtimeStates.Add(new CivisWorldState());
            }

            Assert(localRuntime.Handle(new CivisBridgeRequest("GET", "/civis/health", null)).StatusCode == 200,
                "world available after queue update");
            Assert(runtime.Handle(new CivisBridgeRequest("GET", "/civis/health", null)).StatusCode == 200,
                "runtime still serves after roundtrip");
        }

        private static JsonElement FindRelation(CivisBridgeResponse response, uint source, uint target)
        {
            using (JsonDocument doc = Json(response))
            {
                foreach (JsonElement relation in Get(doc.RootElement, "diplomatic_relations").EnumerateArray())
                {
                    if (Num(relation, "source_polity_id") == source
                        && Num(relation, "target_polity_id") == target)
                    {
                        return relation.Clone();
                    }
                }
            }

            throw new InvalidOperationException("MISSING RELATION: " + source + "," + target);
        }

        private static string Envelope(
            string commandId,
            string type,
            long revision,
            long tick,
            string payloadFields)
        {
            string payload = string.IsNullOrEmpty(payloadFields) ? string.Empty : "," + payloadFields;
            return "{\"schema\":\"civitas.p1.command\",\"version\":1,"
                + "\"city_id\":\"civitas.p1:city/metropolis_under_strain\","
                + "\"command_id\":\"" + commandId + "\","
                + "\"actor\":{\"kind\":\"god\",\"id\":\"civis-bdd-runner\"},"
                + "\"expected_revision\":" + revision + ",\"requested_tick\":" + tick + ","
                + "\"type\":\"" + type + "\",\"payload\":{}" + payload + "}";
        }
    }
}
