import { bindValue, trigger } from "cs2/api";

/**
 * Single source of truth mirrored 1:1 with src/Wsii.Civis.Core/CivisBindingNames.cs.
 * Verified automatically by scripts/check-coherent-ui.mjs.
 */
export const CIVIS_GROUP = "WsiiCivis" as const;

export const CIVIS_VALUE_BINDINGS = {
  WorldSummary: "worldSummary",
  Polities: "polities",
  Relations: "relations",
  GodToolbarState: "godToolbarState",
  FindItAvailable: "findItAvailable",
  PrefabCatalog: "prefabCatalog",
  SupplyOverlay: "supplyOverlay",
} as const;

export const CIVIS_TRIGGERS = {
  SpawnPolity: "spawnPolity",
  PlaceBaseSite: "placeBaseSite",
  PaintTile: "paintTile",
  SpawnUnit: "spawnUnit",
  WhisperOfWar: "whisperOfWar",
  ForcePeace: "forcePeace",
  TriggerRebellion: "triggerRebellion",
  SetPolityFlags: "setPolityFlags",
  ProposeTreaty: "proposeTreaty",
  NegotiatePeace: "negotiatePeace",
  OpenFindItPicker: "openFindItPicker",
} as const;

export const worldSummary$ = bindValue<string>(CIVIS_GROUP, CIVIS_VALUE_BINDINGS.WorldSummary, "{}");
export const polities$ = bindValue<string>(CIVIS_GROUP, CIVIS_VALUE_BINDINGS.Polities, "[]");
export const relations$ = bindValue<string>(CIVIS_GROUP, CIVIS_VALUE_BINDINGS.Relations, "[]");
export const godToolbarState$ = bindValue<string>(CIVIS_GROUP, CIVIS_VALUE_BINDINGS.GodToolbarState, "{}");
export const findItAvailable$ = bindValue<boolean>(CIVIS_GROUP, CIVIS_VALUE_BINDINGS.FindItAvailable, false);
export const prefabCatalog$ = bindValue<string>(CIVIS_GROUP, CIVIS_VALUE_BINDINGS.PrefabCatalog, "[]");
export const supplyOverlay$ = bindValue<string>(CIVIS_GROUP, CIVIS_VALUE_BINDINGS.SupplyOverlay, "{}");

export type CivisTriggerKey = typeof CIVIS_TRIGGERS[keyof typeof CIVIS_TRIGGERS];

export function invokeCivisTrigger(name: CivisTriggerKey, payload: Record<string, unknown>): void {
  trigger(CIVIS_GROUP, name, JSON.stringify(payload));
}
