import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const UI_ROOT = path.resolve(__dirname, "..");
const REPO_ROOT = path.resolve(UI_ROOT, "../..");
const DEFAULT_CS_BINDINGS = path.join(REPO_ROOT, "src/Wsii.Civis.Core/CivisBindingNames.cs");
const DEFAULT_TS_BINDINGS = path.join(UI_ROOT, "src/bindings.ts");
const DEFAULT_SRC_DIR = path.join(UI_ROOT, "src");

const CSS_RULES = [
  { id: "no-css-gap", re: /(?:^|[\s;{])(?:row-|column-)?gap\s*:/im, msg: "Coherent Chrome-49 forbids CSS gap/row-gap/column-gap; use explicit margins." },
  { id: "no-backdrop-filter", re: /(?:-webkit-)?backdrop-filter\s*:/i, msg: "Coherent Chrome-49 forbids backdrop-filter." },
  { id: "no-inset", re: /(?:^|[\s;{])inset(?:-(?:block|inline)(?:-(?:start|end))?)?\s*:/im, msg: "Coherent Chrome-49 forbids CSS inset; use top/left/right/bottom." },
  { id: "no-position-sticky", re: /position\s*:\s*sticky\b/i, msg: "Coherent Chrome-49 forbids position: sticky." },
  { id: "no-linear-gradient", re: /linear-gradient\s*\(/i, msg: "Coherent Chrome-49 forbids linear-gradient." },
  { id: "no-unsupported-props", re: /(?:aspect-ratio|accent-color|overscroll-behavior|font-variant-numeric)\s*:/i, msg: "Coherent Chrome-49 does not support aspect-ratio, accent-color, overscroll-behavior, or font-variant-numeric." },
  { id: "no-transition-all", re: /transition\s*:\s*all\b/i, msg: "Coherent Chrome-49 forbids transition: all; transition specific properties." },
  { id: "no-hex-alpha", re: /#[0-9a-fA-F]{8}\b/, msg: "Coherent Chrome-49 forbids 8-digit #rrggbbaa hex alpha; use rgba(...)." },
  { id: "no-px-em-vh-vw", re: /\b\d+(?:\.\d+)?(?:px|em|vh|vw)\b/i, msg: "Coherent Chrome-49 UI must use rem or % units, not px/em/vh/vw." }
];

const TS_RULES = [
  { id: "no-inline-backdrop", re: /backdropFilter\s*:/, msg: "Coherent Chrome-49 forbids backdropFilter." },
  { id: "no-inline-gap", re: /(?:^|[\s,{])(?:rowG|columnG|g)ap\s*:/m, msg: "Coherent Chrome-49 forbids CSS gap in inline styles." },
  { id: "no-div-svg-onclick", re: /<(?:div|svg|g)\b[^>]*\bonClick=/i, msg: "Use <button type=\"button\"> instead of clickable div/svg/g." },
  { id: "no-hex-alpha-ts", re: /["']#[0-9a-fA-F]{8}["']/, msg: "Coherent Chrome-49 forbids 8-digit hex alpha strings." }
];

export function lintCssText(content, fileLabel = "style.css") {
  const errors = [];
  for (const rule of CSS_RULES) {
    if (rule.re.test(content)) {
      errors.push(`${fileLabel}: [${rule.id}] ${rule.msg}`);
    }
  }
  return errors;
}

export function lintTsText(content, fileLabel = "component.tsx", allowRawGroupLiteral = false) {
  const errors = [];
  for (const rule of TS_RULES) {
    if (rule.re.test(content)) {
      errors.push(`${fileLabel}: [${rule.id}] ${rule.msg}`);
    }
  }
  if (!allowRawGroupLiteral && /["']WsiiCivis["']/.test(content)) {
    errors.push(`${fileLabel}: [no-raw-binding-group] Raw "WsiiCivis" binding group literal outside src/bindings.ts.`);
  }
  return errors;
}

export function extractCsBindingConstants(csText) {
  const constants = new Map();
  const re = /public\s+const\s+string\s+(\w+)\s*=\s*"([^"]+)"\s*;/g;
  let m;
  while ((m = re.exec(csText)) !== null) {
    constants.set(m[1], m[2]);
  }
  return constants;
}

export function extractTsBindingConstants(tsText) {
  const constants = new Map();
  const groupMatch = tsText.match(/export\s+const\s+CIVIS_GROUP\s*=\s*"([^"]+)"/);
  if (groupMatch) {
    constants.set("Group", groupMatch[1]);
  }
  const propRe = /(?:^|[\s{,])(\w+)\s*:\s*"([^"]+)"/gm;
  let m;
  while ((m = propRe.exec(tsText)) !== null) {
    constants.set(m[1], m[2]);
  }
  return constants;
}

export function checkBindingParity(csText, tsText) {
  const cs = extractCsBindingConstants(csText);
  const ts = extractTsBindingConstants(tsText);
  const errors = [];

  if (cs.size === 0) {
    errors.push("CivisBindingNames.cs yielded 0 constants.");
  }
  for (const [k, v] of cs.entries()) {
    if (!ts.has(k)) {
      errors.push(`Binding key '${k}' present in C# CivisBindingNames.cs is missing from TS bindings.ts.`);
    } else if (ts.get(k) !== v) {
      errors.push(`Binding key '${k}' mismatch: C#="${v}" vs TS="${ts.get(k)}".`);
    }
  }
  for (const [k, v] of ts.entries()) {
    if (!cs.has(k)) {
      errors.push(`Binding key '${k}' ("${v}") present in TS bindings.ts is missing from C# CivisBindingNames.cs.`);
    }
  }
  return errors;
}

function walkFiles(dir) {
  const out = [];
  for (const entry of fs.readdirSync(dir, { withFileTypes: true })) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) {
      out.push(...walkFiles(full));
    } else {
      out.push(full);
    }
  }
  return out;
}

export function checkCoherentUi({
  srcDir = DEFAULT_SRC_DIR,
  csBindingsPath = DEFAULT_CS_BINDINGS,
  tsBindingsPath = DEFAULT_TS_BINDINGS,
} = {}) {
  const errors = [];
  const files = walkFiles(srcDir);
  for (const file of files) {
    const rel = path.relative(UI_ROOT, file);
    const content = fs.readFileSync(file, "utf8");
    if (file.endsWith(".css")) {
      errors.push(...lintCssText(content, rel));
    } else if (file.endsWith(".ts") || file.endsWith(".tsx")) {
      const isBindings = path.resolve(file) === path.resolve(tsBindingsPath);
      errors.push(...lintTsText(content, rel, isBindings));
    }
  }

  const csText = fs.readFileSync(csBindingsPath, "utf8");
  const tsText = fs.readFileSync(tsBindingsPath, "utf8");
  errors.push(...checkBindingParity(csText, tsText));
  return { ok: errors.length === 0, filesChecked: files.length, errors };
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const result = checkCoherentUi();
  if (!result.ok) {
    for (const err of result.errors) {
      console.error("FAIL", err);
    }
    process.exit(1);
  }
  console.log(`PASS check-coherent-ui files=${result.filesChecked} errors=0`);
}
