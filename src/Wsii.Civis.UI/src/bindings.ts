/**
 * Central binding / event name constants. This is the ONLY file allowed to
 * contain raw binding literals (enforced by chrome49/no-raw-binding-literal and
 * chrome49/no-engine-event-literal). Components import from here.
 *
 * Names mirror the C# UISystemBase registrations in Wsii.Civis.Mod. The
 * throttle floor (250-500 ms, LastValueCell change detection) is documented
 * in docs/civis-mvp/00_AGENT_BRIEF.md section 5.
 */
export const BIND_GROUP = "civis.god";

export const BINDING_NAMES = {
  revision: "revision",
  tick: "tick",
  selectedPolity: "selected_polity",
  selectedTool: "selected_tool",
  status: "status"
} as const;

export const TRIGGER_NAMES = {
  submitCommand: "submit_command",
  selectTool: "select_tool",
  pickPrefab: "pick_prefab"
} as const;

export const ENGINE_EVENTS = {
  prefabPicked: "civis::god.prefabPicked",
  commandAdmitted: "civis::god.commandAdmitted"
} as const;

export const TRIGGER_GROUP = "civis.god";

/** Minimum publication interval in milliseconds for high-frequency bindings. */
export const BINDING_THROTTLE_MS = 250;
