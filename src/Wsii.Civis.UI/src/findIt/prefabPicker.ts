/**
 * Soft-wrapped Find It prefab picker (WBS 2.2 / 03_DIPLOMACY_AND_WORLDBOX.md §3).
 *
 * The C# side (SandboxGodSystem.OnCreate) probes loaded assemblies for Find It
 * (TDW, PDX 77240) and binds reflection delegates to its async Prefab Picker
 * (SelectPrefab / GetSelectedPrefabs). On the TS side we only see a `call`
 * binding: if it resolves with a non-empty list we use those prefabs; on any
 * absence, rejection, or empty result we fall back to the built-in vanilla /
 * BaseSite marker list (AC-19 graceful degradation). No hard dependency, no
 * throw, the God Toolbar keeps working.
 *
 * This file is game-agnostic and unit tested with a fake adapter.
 */
import { GameAdapter } from "../adapter/GameAdapter";

/** Compact built-in fallback: vanilla CS2 civic/industrial/military + site markers. */
export const BUILTIN_PREFABS: string[] = [
  "cs2:CityHall01",
  "cs2:Firehouse01",
  "cs2:PoliceStation01",
  "cs2:Hospital01",
  "cs2:Warehouse01",
  "cs2:IndustrialBuilding01",
  "cs2:Substation01",
  "cs2:RadioTower01",
  "civis:AuxBase",
  "civis:FOB",
  "civis:Port",
  "civis:NavalBase",
  "civis:Airfield",
  "civis:SupplyDepot",
  "civis:Fort",
  "civis:RaiderCamp"
];

export type PickerSource = "findit" | "builtin";

export interface PrefabSelection {
  source: PickerSource;
  prefabIds: string[];
}

/** Pure resolver: sanitise a Find It result, falling back when it is unusable. */
export function resolvePrefabSelection(
  findItResult: unknown,
  fallback: string[] = BUILTIN_PREFABS
): PrefabSelection {
  const valid: string[] = [];
  if (Array.isArray(findItResult)) {
    for (let i = 0; i < findItResult.length; i += 1) {
      const entry = findItResult[i];
      if (typeof entry === "string" && entry.length > 0 && valid.indexOf(entry) < 0) {
        valid.push(entry);
      }
    }
  }
  if (valid.length > 0) {
    return { source: "findit", prefabIds: valid };
  }
  return { source: "builtin", prefabIds: fallback.slice(0) };
}

/** Open the picker through the adapter; never throws to the toolbar. */
export async function pickPrefab(adapter: GameAdapter): Promise<PrefabSelection> {
  try {
    const result = await adapter.pickPrefab();
    return resolvePrefabSelection(result);
  } catch (error) {
    return { source: "builtin", prefabIds: BUILTIN_PREFABS.slice(0) };
  }
}
