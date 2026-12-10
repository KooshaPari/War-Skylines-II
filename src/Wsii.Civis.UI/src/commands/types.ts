/**
 * Canonical command types, aligned 1:1 with docs/civis-mvp/schemas/god_command.schema.json.
 * No game types leak into this file. It is platform-free and unit tested.
 */

export const COMMAND_SCHEMA = "civitas.p1.command" as const;
export const COMMAND_VERSION = 1 as const;
export const DEFAULT_CITY_ID = "civitas.p1:city/metropolis_under_strain" as const;

export type ActorKind = "player" | "delegate" | "god";

export type CommandType =
  | "god.spawn_polity"
  | "god.place_base_site"
  | "god.paint_tile"
  | "god.spawn_unit"
  | "god.whisper_of_war"
  | "god.force_peace"
  | "god.trigger_rebellion"
  | "god.set_relation"
  | "god.set_polity_flags"
  | "diplomacy.propose_treaty"
  | "diplomacy.declare_war"
  | "diplomacy.negotiate_peace"
  | "logistics.dispatch_convoy"
  | "logistics.reroute_convoy"
  | "unit.issue_order";

export interface CommandActor {
  kind: ActorKind;
  id: string;
}

export interface CommandPayload {
  source_polity_id?: number;
  target_polity_id?: number;
  site_id?: number;
  site_type?: string;
  unit_id?: number;
  unit_class?: string;
  order?: string;
  treaty_type?: string;
  war_goal_type?: string;
  tile_x?: number;
  tile_y?: number;
  aggression_bp?: number;
  prefab_id?: string;
}

/** The v1 envelope admitted by CommandLedger and POST /civis/{god,command}. */
export interface CommandEnvelope {
  schema: typeof COMMAND_SCHEMA;
  version: typeof COMMAND_VERSION;
  city_id: string;
  command_id: string;
  actor: CommandActor;
  expected_revision: number;
  requested_tick: number;
  type: CommandType;
  payload: CommandPayload;
}

export interface AdmissionResult {
  status: "Accepted" | "Replayed" | "Rejected";
  reason: string;
}

export const GOD_COMMAND_TYPES: CommandType[] = [
  "god.spawn_polity",
  "god.place_base_site",
  "god.paint_tile",
  "god.spawn_unit",
  "god.whisper_of_war",
  "god.force_peace",
  "god.trigger_rebellion",
  "god.set_relation",
  "god.set_polity_flags"
];

export function isGodCommandType(type: string): boolean {
  return GOD_COMMAND_TYPES.indexOf(type as CommandType) >= 0;
}

export function isSupportedCommandType(type: string): boolean {
  return GOD_COMMAND_TYPES.indexOf(type as CommandType) >= 0
    || type === "diplomacy.propose_treaty"
    || type === "diplomacy.declare_war"
    || type === "diplomacy.negotiate_peace"
    || type === "logistics.dispatch_convoy"
    || type === "logistics.reroute_convoy"
    || type === "unit.issue_order";
}
