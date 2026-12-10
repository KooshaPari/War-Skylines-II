/**
 * Deterministic CommandLedger v1 envelope construction.
 *
 * command_id is derived from a monotonically increasing per-session sequence
 * plus an explicit user action label (never Math.random / wall clock), so the
 * same click replayed by a BDD test produces the same idempotency key.
 */
import {
  COMMAND_SCHEMA,
  COMMAND_VERSION,
  DEFAULT_CITY_ID,
  CommandActor,
  CommandEnvelope,
  CommandPayload,
  CommandType,
  isSupportedCommandType
} from "./types";

export interface CommandContext {
  expectedRevision: number;
  requestedTick: number;
  cityId?: string;
  actor?: CommandActor;
}

export const GOD_ACTOR: CommandActor = { kind: "god", id: "sandbox_toolbar" };

export class CommandBuilder {
  private sequence = 0;

  /** Reset only for tests / BDD replay from a known state. */
  reset(sequence: number): void {
    this.sequence = sequence < 0 ? 0 : Math.floor(sequence);
  }

  nextSequence(): number {
    const value = this.sequence;
    this.sequence += 1;
    return value;
  }

  build(
    type: CommandType,
    action: string,
    payload: CommandPayload,
    context: CommandContext
  ): CommandEnvelope {
    if (!isSupportedCommandType(type)) {
      throw new Error("unsupported-command-type:" + type);
    }
    if (!action || action.length === 0) {
      throw new Error("missing-action-label");
    }
    if (context.expectedRevision < 0) {
      throw new Error("negative-revision");
    }
    if (context.requestedTick < 0) {
      throw new Error("negative-tick");
    }
    const seq = this.nextSequence();
    return {
      schema: COMMAND_SCHEMA,
      version: COMMAND_VERSION,
      city_id: context.cityId || DEFAULT_CITY_ID,
      command_id: "cmd-" + action + "-" + seq.toString(10),
      actor: context.actor || GOD_ACTOR,
      expected_revision: context.expectedRevision,
      requested_tick: context.requestedTick,
      type: type,
      payload: payload
    };
  }
}

/** Stable canonical payload string, mirroring CivisCommandLedger.BuildCanonicalPayload. */
export function canonicalPayload(payload: CommandPayload): string {
  const keys = [
    "source_polity_id",
    "target_polity_id",
    "site_id",
    "site_type",
    "unit_id",
    "unit_class",
    "order",
    "treaty_type",
    "war_goal_type",
    "tile_x",
    "tile_y",
    "aggression_bp",
    "prefab_id"
  ];
  const parts: string[] = [];
  for (let i = 0; i < keys.length; i += 1) {
    const value = (payload as Record<string, unknown>)[keys[i]];
    parts.push(value === undefined ? "" : String(value));
  }
  return parts.join("|");
}
