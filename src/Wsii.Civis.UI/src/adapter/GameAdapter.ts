/**
 * The ONLY module that touches game-provided modules (cs2/api, cohtml).
 * All other UI code depends on the GameAdapter interface, so it stays pure
 * and unit-testable with a fake adapter.
 */
import { bindValue, trigger, call, ValueBinding } from "cs2/api";
import { engine } from "cohtml/cohtml";
import {
  BIND_GROUP,
  BINDING_NAMES,
  TRIGGER_GROUP,
  TRIGGER_NAMES,
  ENGINE_EVENTS
} from "../bindings";
import { AdmissionResult, CommandEnvelope } from "../commands/types";

export interface GodState {
  revision: number;
  tick: number;
  selectedTool: string;
  selectedPolity: number;
  status: string;
}

export interface GameAdapter {
  revision$(): ValueBinding<number>;
  tick$(): ValueBinding<number>;
  selectedTool$(): ValueBinding<string>;
  selectedPolity$(): ValueBinding<number>;
  status$(): ValueBinding<string>;
  submit(envelope: CommandEnvelope): void;
  selectTool(tool: string): void;
  onPrefabPicked(handler: (prefabId: string) => void): () => void;
  onCommandAdmitted(handler: (result: AdmissionResult) => void): () => void;
  pickPrefab(): Promise<string[]>;
  translate(key: string, fallback: string): string;
}

export class Cs2GameAdapter implements GameAdapter {
  revision$(): ValueBinding<number> {
    return bindValue<number>(BIND_GROUP, BINDING_NAMES.revision, 0);
  }

  tick$(): ValueBinding<number> {
    return bindValue<number>(BIND_GROUP, BINDING_NAMES.tick, 0);
  }

  selectedTool$(): ValueBinding<string> {
    return bindValue<string>(BIND_GROUP, BINDING_NAMES.selectedTool, "");
  }

  selectedPolity$(): ValueBinding<number> {
    return bindValue<number>(BIND_GROUP, BINDING_NAMES.selectedPolity, 0);
  }

  status$(): ValueBinding<string> {
    return bindValue<string>(BIND_GROUP, BINDING_NAMES.status, "idle");
  }

  submit(envelope: CommandEnvelope): void {
    trigger(TRIGGER_GROUP, TRIGGER_NAMES.submitCommand, JSON.stringify(envelope));
  }

  selectTool(tool: string): void {
    trigger(TRIGGER_GROUP, TRIGGER_NAMES.selectTool, tool);
  }

  onPrefabPicked(handler: (prefabId: string) => void): () => void {
    const listener = function (prefabId: unknown) { handler(String(prefabId)); };
    engine.on(ENGINE_EVENTS.prefabPicked, listener);
    return function () { engine.off(ENGINE_EVENTS.prefabPicked, listener); };
  }

  onCommandAdmitted(handler: (result: AdmissionResult) => void): () => void {
    const listener = function (raw: unknown) {
      const parsed = typeof raw === "string" ? JSON.parse(raw) : raw;
      handler(parsed as AdmissionResult);
    };
    engine.on(ENGINE_EVENTS.commandAdmitted, listener);
    return function () { engine.off(ENGINE_EVENTS.commandAdmitted, listener); };
  }

  pickPrefab(): Promise<string[]> {
    return call<string[]>(TRIGGER_GROUP, TRIGGER_NAMES.pickPrefab);
  }

  translate(key: string, fallback: string): string {
    const translated = engine.translate(key);
    return translated === key ? fallback : translated;
  }
}

/** A fresh adapter instance. Safe to call once per module registration. */
export function createGameAdapter(): GameAdapter {
  return new Cs2GameAdapter();
}
