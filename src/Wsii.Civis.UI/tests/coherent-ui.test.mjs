import test from "node:test";
import assert from "node:assert/strict";
import {
  checkBindingParity,
  checkCoherentUi,
  lintCssText,
  lintTsText,
} from "../scripts/check-coherent-ui.mjs";

test("Wsii.Civis.UI source passes all Chrome-49 Coherent UI rules and C# binding parity", () => {
  const result = checkCoherentUi();
  assert.equal(result.ok, true, `Unexpected Coherent UI violations: ${result.errors.join("; ")}`);
  assert.ok(result.filesChecked >= 5, "Expected >= 5 UI files checked");
});

test("Coherent Chrome-49 CSS linter rejects forbidden properties and units", () => {
  assert.ok(lintCssText(".a { gap: 1rem; }").some((e) => e.includes("no-css-gap")));
  assert.ok(lintCssText(".a { backdrop-filter: blur(1rem); }").some((e) => e.includes("no-backdrop-filter")));
  assert.ok(lintCssText(".a { inset: 0; }").some((e) => e.includes("no-inset")));
  assert.ok(lintCssText(".a { position: sticky; }").some((e) => e.includes("no-position-sticky")));
  assert.ok(lintCssText(".a { background: linear-gradient(#000, #fff); }").some((e) => e.includes("no-linear-gradient")));
  assert.ok(lintCssText(".a { transition: all 0.2s; }").some((e) => e.includes("no-transition-all")));
  assert.ok(lintCssText(".a { color: #2B6CB0FF; }").some((e) => e.includes("no-hex-alpha")));
  assert.ok(lintCssText(".a { width: 120px; }").some((e) => e.includes("no-px-em-vh-vw")));
});

test("Coherent Chrome-49 TS linter rejects clickable div and raw WsiiCivis literals", () => {
  assert.ok(lintTsText("<div onClick={fn} />", "Bad.tsx", false).some((e) => e.includes("no-div-svg-onclick")));
  assert.ok(lintTsText('trigger("WsiiCivis", "whisperOfWar")', "Bad.tsx", false).some((e) => e.includes("no-raw-binding-group")));
});

test("C# <-> TS binding parity checker catches drift", () => {
  const cs = `
    public const string Group = "WsiiCivis";
    public const string WorldSummary = "worldSummary";
  `;
  const tsMismatch = `
    export const CIVIS_GROUP = "WsiiCivis" as const;
    export const CIVIS_VALUE_BINDINGS = { WorldSummary: "wrongName" } as const;
  `;
  const errs = checkBindingParity(cs, tsMismatch);
  assert.ok(errs.some((e) => e.includes("mismatch")));
});
