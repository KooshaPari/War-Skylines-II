import { describe, expect, it } from "vitest";
import { CommandBuilder, canonicalPayload } from "../src/commands/builder";
import {
  COMMAND_SCHEMA,
  COMMAND_VERSION,
  DEFAULT_CITY_ID,
  isGodCommandType,
  isSupportedCommandType
} from "../src/commands/types";

describe("CommandBuilder v1 envelopes", function () {
  it("builds a schema-valid god command envelope", function () {
    const builder = new CommandBuilder();
    const envelope = builder.build(
      "god.whisper_of_war",
      "whisper",
      { source_polity_id: 1, target_polity_id: 3, war_goal_type: "AnnexTile" },
      { expectedRevision: 0, requestedTick: 12 }
    );

    expect(envelope.schema).toBe(COMMAND_SCHEMA);
    expect(envelope.version).toBe(COMMAND_VERSION);
    expect(envelope.city_id).toBe(DEFAULT_CITY_ID);
    expect(envelope.command_id).toBe("cmd-whisper-0");
    expect(envelope.actor).toEqual({ kind: "god", id: "sandbox_toolbar" });
    expect(envelope.expected_revision).toBe(0);
    expect(envelope.requested_tick).toBe(12);
    expect(envelope.type).toBe("god.whisper_of_war");
    expect(envelope.payload).toEqual({
      source_polity_id: 1,
      target_polity_id: 3,
      war_goal_type: "AnnexTile"
    });
  });

  it("produces deterministic, gap-free idempotency keys", function () {
    const builder = new CommandBuilder();
    const a = builder.build("god.force_peace", "peace", {}, { expectedRevision: 1, requestedTick: 15 });
    const b = builder.build("god.force_peace", "peace", {}, { expectedRevision: 1, requestedTick: 15 });
    expect(a.command_id).toBe("cmd-peace-0");
    expect(b.command_id).toBe("cmd-peace-1");

    // A replay from a known state must reconstruct the same key.
    builder.reset(0);
    const replay = builder.build("god.force_peace", "peace", {}, { expectedRevision: 1, requestedTick: 15 });
    expect(replay.command_id).toBe(a.command_id);
    expect(replay).toEqual(a);
  });

  it("rejects unsupported types, missing labels, and negative context", function () {
    const builder = new CommandBuilder();
    expect(function () {
      builder.build("not.a.command" as never, "x", {}, { expectedRevision: 0, requestedTick: 0 });
    }).toThrow("unsupported-command-type");
    expect(function () {
      builder.build("god.paint_tile", "", {}, { expectedRevision: 0, requestedTick: 0 });
    }).toThrow("missing-action-label");
    expect(function () {
      builder.build("god.paint_tile", "paint", {}, { expectedRevision: -1, requestedTick: 0 });
    }).toThrow("negative-revision");
    expect(function () {
      builder.build("god.paint_tile", "paint", {}, { expectedRevision: 0, requestedTick: -1 });
    }).toThrow("negative-tick");
  });

  it("canonicalises payloads in stable field order (CommandLedger parity)", function () {
    const a = canonicalPayload({ source_polity_id: 1, target_polity_id: 3, war_goal_type: "AnnexTile" });
    const b = canonicalPayload({ war_goal_type: "AnnexTile", target_polity_id: 3, source_polity_id: 1 });
    expect(a).toBe(b);
    expect(a).toBe("1|3|||||||AnnexTile||||");
  });
});

describe("command type admission surface", function () {
  it("recognises all god actions and supported ledger types", function () {
    expect(isGodCommandType("god.spawn_polity")).toBe(true);
    expect(isGodCommandType("diplomacy.declare_war")).toBe(false);
    expect(isSupportedCommandType("diplomacy.declare_war")).toBe(true);
    expect(isSupportedCommandType("logistics.dispatch_convoy")).toBe(true);
    expect(isSupportedCommandType("unit.issue_order")).toBe(true);
    expect(isSupportedCommandType("nope")).toBe(false);
  });
});
