import { describe, expect, it } from "vitest";
import {
  BUILTIN_PREFABS,
  pickPrefab,
  resolvePrefabSelection
} from "../src/findIt/prefabPicker";
import { GameAdapter } from "../src/adapter/GameAdapter";

function fakeAdapter(result: unknown): GameAdapter {
  return {
    pickPrefab: async function () { return result as string[]; }
  } as unknown as GameAdapter;
}

function throwingAdapter(): GameAdapter {
  return {
    pickPrefab: async function () { throw new Error("FindIt assembly not loaded"); }
  } as unknown as GameAdapter;
}

describe("Find It reflection picker fallback (AC-19)", function () {
  it("uses Find It prefabs when the reflection bridge returns results", function () {
    const selection = resolvePrefabSelection(["cs2:Barracks01", "civis:Fort"]);
    expect(selection.source).toBe("findit");
    expect(selection.prefabIds).toEqual(["cs2:Barracks01", "civis:Fort"]);
  });

  it("deduplicates and drops non-string entries", function () {
    const selection = resolvePrefabSelection(["cs2:A", "cs2:A", 42, "", null, "cs2:B"]);
    expect(selection.source).toBe("findit");
    expect(selection.prefabIds).toEqual(["cs2:A", "cs2:B"]);
  });

  it("falls back to built-in list on absent, empty, or malformed results", function () {
    const absent = resolvePrefabSelection(undefined);
    const empty = resolvePrefabSelection([]);
    const malformed = resolvePrefabSelection({ nope: true });
    expect(absent.source).toBe("builtin");
    expect(absent.prefabIds).toEqual(BUILTIN_PREFABS);
    expect(empty.prefabIds).toEqual(BUILTIN_PREFABS);
    expect(malformed.prefabIds).toEqual(BUILTIN_PREFABS);
    // The fallback list must never be the same mutable array instance.
    expect(absent.prefabIds).not.toBe(BUILTIN_PREFABS);
  });

  it("does not throw when the adapter call rejects (Find It not installed)", async function () {
    const selection = await pickPrefab(throwingAdapter());
    expect(selection.source).toBe("builtin");
    expect(selection.prefabIds.length).toBeGreaterThan(0);
  });

  it("resolves through the adapter happy path", async function () {
    const selection = await pickPrefab(fakeAdapter(["civis:RaiderCamp"]));
    expect(selection.source).toBe("findit");
    expect(selection.prefabIds).toEqual(["civis:RaiderCamp"]);
  });
});
