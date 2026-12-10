# Wsii.Civis.UI

WorldBox-style God Toolbar + Find It prefab picker for Cities Skylines II, WBS 2.2.

Stack: React 18 + TypeScript + Webpack 5 (`externalsType: "window"` for `react`,
`react-dom`, `cs2/*`, `cohtml/cohtml`), Vitest, and a local 45-rule Chrome-49
ESLint plugin. In-game load is **NOT_RUN** on this mac; the authoritative
smoke test is an in-engine load with `--uiDeveloperMode`.

## Layout

- `src/index.tsx` - default `ModRegistrar`; appends the toolbar to `GameTopLeft`.
- `src/adapter/GameAdapter.ts` - the only file touching `cs2/api` / `cohtml`.
  Everything else depends on the `GameAdapter` interface, so UI logic is pure.
- `src/commands/` - deterministic `civitas.p1.command` v1 envelope builder,
  aligned with `docs/civis-mvp/schemas/god_command.schema.json` and
  `Wsii.Civis.Core.CivisCommandLedger.BuildCanonicalPayload`.
- `src/findIt/prefabPicker.ts` - soft-wrapped picker. Absent/rejected/empty
  Find It result falls back to a compact built-in prefab list (AC-19).
- `src/bindings.ts` - sole home of raw binding/event names (lint-enforced).
- `src/styles/civis-god.css` - Chrome-49-safe CSS (rem/%, explicit margins,
  `min-height: 0` on flex scroll containers, `-webkit-user-select`).
- `eslint-plugin-chrome49/` - exactly 45 rules: banned CSS props/units,
  required prefixes, binding discipline, and Chrome-49 syntax guards.
- `mod.json` - registers the UI component; `dependencies: ["WsiiCivis"]`.

## Verification (mac)

```
npm install
npm run lint       # all 45 chrome49 rules
npm run typecheck  # tsc --noEmit
npm test           # command construction + Find It fallback + 45-rule guard
npm run build      # webpack production bundle -> dist/main.js
```

`node_modules/` and `dist/` are ignored by the module `.gitignore`.

## In-game (NOT_RUN, needs Windows + CS2)

C# side (`Wsii.Civis.Mod`, another lane) must publish the matching
`civis.god` ValueBindings/TriggerBindings and reflection-bind Find It in
`SandboxGodSystem.OnCreate`. Then `dotnet build -c Release` should copy
`dist/main.js` into the mod deploy directory alongside `mod.json`, and a live
load with `--uiDeveloperMode` (Chrome Debugger `http://localhost:9444`)
confirms mount and no unsupported-CSS parser warnings.
