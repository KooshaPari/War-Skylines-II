/**
 * Type stubs for the virtual modules the CS2 Gameface runtime injects.
 * Only the surface used by Wsii.Civis.UI is declared. The real modules are
 * provided by the game at bundle load time (see webpack externals).
 */
declare module "cs2/api" {
  export interface ValueBinding<T> {
    readonly value: T;
    subscribe(listener?: (value: T) => void): { dispose(): void };
    dispose(): void;
  }
  export function bindValue<T>(group: string, name: string, fallbackValue?: T): ValueBinding<T>;
  export function useValue<V>(binding: ValueBinding<V>): V;
  export function trigger(group: string, name: string, ...args: unknown[]): void;
  export function call<T>(group: string, name: string, ...args: unknown[]): Promise<T>;
}

declare module "cs2/modding" {
  export interface ModuleRegistry {
    get(modulePath: string, exportName: string): unknown;
    add(modulePath: string, module: Record<string, unknown>): void;
    override(modulePath: string, exportName: string, newValue: unknown): void;
    extend(modulePath: string, exportNameOrSCSSValue: string, extendCb?: (component: unknown) => unknown): void;
    append(target: AppendHookTarget, component: unknown, index?: number): void;
    find(query: string | RegExp): Array<[string, ...string[]]>;
    registry: Map<string, Record<string, unknown>>;
    reset(): void;
  }
  export type AppendHookTarget = "Menu" | "Editor" | "Game" | "GameTopLeft" | "GameTopRight" | "GameBottomRight";
  export type ModRegistrar = (moduleRegistry: ModuleRegistry) => void;
}

declare module "cs2/ui" {
  import * as React from "react";
  export const Button: React.ComponentType<Record<string, unknown>>;
  export const Panel: React.ComponentType<Record<string, unknown>>;
  export const Tooltip: React.ComponentType<Record<string, unknown>>;
}

declare module "cohtml/cohtml" {
  export const engine: {
    on(name: string, handler: (...args: unknown[]) => void): void;
    off(name: string, handler: (...args: unknown[]) => void): void;
    trigger(name: string, ...args: unknown[]): void;
    call<T>(name: string, ...args: unknown[]): Promise<T>;
    translate(key: string): string;
  };
}
