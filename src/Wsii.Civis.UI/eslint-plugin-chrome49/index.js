/**
 * eslint-plugin-chrome49
 *
 * Exactly 45 deterministic static rules that keep Wsii.Civis.UI source
 * compatible with the Coherent GT (Chromium ~49) engine used by Cities
 * Skylines II (WBS 2.2 / docs/civis-mvp/00_AGENT_BRIEF.md section 5).
 *
 * Surfaces covered:
 *   1. CSS/SCSS declarations and values (banned modern properties/units).
 *   2. TSX/JSX authoring (no inline modern CSS, no raw bindings).
 *   3. Binding discipline (central constants, deterministic ids).
 *
 * RULE_NAMES.length === 45 is asserted by tests/chrome49-rules.test.ts.
 */

"use strict";

function source(context) {
  return context.getSourceCode ? context.getSourceCode() : context.sourceCode;
}

function filename(context) {
  return context.getFilename ? context.getFilename() : context.filename || "";
}

function isBindingsFile(context) {
  return /[\\/](?:bindings|constants)\.[jt]sx?$/.test(filename(context));
}

/** A rule that inspects every string literal (and template quasi) for a banned pattern. */
function cssPatternRule(pattern, description, message) {
  return {
    meta: { type: "problem", docs: { description: description }, schema: [], messages: { violation: message } },
    create: function (context) {
      function check(node, text) {
        var m = pattern.exec(text);
        if (m) {
          context.report({ node: node, messageId: "violation", data: { detail: m[0] } });
        }
      }
      return {
        Literal: function (node) {
          if (typeof node.value === "string") check(node, node.value);
        },
        TemplateLiteral: function (node) {
          check(node, node.quasis.map(function (q) { return q.value.raw; }).join(""));
        }
      };
    }
  };
}

/** Simple visitor rule helper. */
function visitorRule(description, message, visitors) {
  return {
    meta: { type: "problem", docs: { description: description }, schema: [], messages: { violation: message } },
    create: function (context) {
      var wrapped = {};
      Object.keys(visitors).forEach(function (key) {
        wrapped[key] = function (node) { visitors[key](node, context); };
      });
      return wrapped;
    }
  };
}

function reportIf(context, condition, node) {
  if (condition) context.report({ node: node, messageId: "violation" });
}

var rules = {};

/* ---- 1..23: banned CSS constructs / units (Chrome-49) --------------------- */
var BANNED_CSS = [
  ["gap", /\b(?:row-gap|column-gap|gap)\s*:/i, "banned gap property"],
  ["backdrop-filter", /\b(?:-webkit-)?backdrop-filter\s*:/i, "banned backdrop-filter"],
  ["inset", /\binset\s*:/i, "banned inset shorthand"],
  ["position-sticky", /position\s*:\s*sticky/i, "banned position: sticky"],
  ["linear-gradient", /linear-gradient\s*\(/i, "banned linear-gradient"],
  ["aspect-ratio", /aspect-ratio\s*:/i, "banned aspect-ratio"],
  ["accent-color", /accent-color\s*:/i, "banned accent-color"],
  ["overscroll-behavior", /overscroll-behavior\s*:/i, "banned overscroll-behavior"],
  ["font-variant-numeric", /font-variant-numeric\s*:/i, "banned font-variant-numeric"],
  ["transition-all", /transition\s*:[^;]*\ball\b/i, "banned transition: all"],
  ["eight-digit-hex", /#(?:[0-9a-fA-F]{8})\b/, "banned 8-digit hex alpha"],
  ["px-unit", /(?:\d|\.)\s*px\b/, "banned px unit"],
  ["em-unit", /(?:\d|\.)\s*em\b/, "banned em unit"],
  ["vh-unit", /(?:\d|\.)\s*vh\b/, "banned vh unit"],
  ["vw-unit", /(?:\d|\.)\s*vw\b/, "banned vw unit"],
  ["object-fit", /object-fit\s*:/i, "banned object-fit"],
  ["grid-template", /grid-template-(?:areas|columns|rows)\s*:/i, "banned grid-template"],
  ["place-items", /place-(?:items|content|self)\s*:/i, "banned place-* alignment"],
  ["mask", /\bmask(?:-image)?\s*:/i, "banned mask"],
  ["clip-path", /clip-path\s*:/i, "banned clip-path"],
  ["will-change", /will-change\s*:/i, "banned will-change"],
  ["contain", /contain\s*:/i, "banned contain"],
  ["filter-function", /\b(?:blur|brightness|contrast|drop-shadow|hue-rotate|saturate|sepia)\s*\(/i, "banned raw filter function"]
];
BANNED_CSS.forEach(function (entry) {
  rules[entry[0]] = cssPatternRule(entry[1], "Chrome-49: " + entry[2], "Coherent Chrome-49 forbids " + entry[2] + ": {{detail}}");
});

/* ---- 24..27: required Chrome-49 CSS patterns ------------------------------ */
rules["require-webkit-filter"] = visitorRule("Prefer -webkit-filter", "Use -webkit-filter instead of filter for Chrome-49", {
  Literal: function (node, context) {
    reportIf(context, typeof node.value === "string" && /(?:^|[;])\s*filter\s*:/i.test(node.value), node);
  }
});
rules["require-webkit-user-select"] = visitorRule("Prefer -webkit-user-select", "Use -webkit-user-select instead of user-select for Chrome-49", {
  Literal: function (node, context) {
    reportIf(context, typeof node.value === "string" && /(?:^|[;])\s*user-select\s*:/i.test(node.value), node);
  }
});
rules["require-flex-min-height-zero"] = visitorRule("Flex scroll containers need min-height: 0", "Chrome-49 flex scroll containers need explicit min-height: 0", {
  Literal: function (node, context) {
    var text = typeof node.value === "string" ? node.value : "";
    reportIf(context, /overflow\s*:\s*(?:auto|scroll)/i.test(text) && /display\s*:\s*flex/i.test(text) && !/min-height\s*:\s*0/i.test(text), node);
  }
});
rules["require-explicit-margin"] = visitorRule("Use margins instead of gap", "Chrome-49 layout requires explicit margins instead of gap", {
  Literal: function (node, context) {
    reportIf(context, typeof node.value === "string" && /\bgap\s*:/i.test(node.value), node);
  }
});

/* ---- 28..29: binding discipline ------------------------------------------ */
rules["no-raw-binding-literal"] = visitorRule("Binding names must be constants", "Use a constant from bindings.ts instead of a raw binding string", {
  CallExpression: function (node, context) {
    if (isBindingsFile(context)) return;
    var c = node.callee;
    if (!c || c.type !== "Identifier" || ["bindValue", "trigger", "call"].indexOf(c.name) < 0) return;
    var first = node.arguments && node.arguments[0];
    reportIf(context, first && first.type === "Literal" && typeof first.value === "string", node);
  }
});
rules["no-engine-event-literal"] = visitorRule("Engine event names must be constants", "Use a constant from bindings.ts instead of a raw engine event name", {
  CallExpression: function (node, context) {
    if (isBindingsFile(context)) return;
    var c = node.callee;
    if (!c || c.type !== "MemberExpression" || !c.object || c.object.type !== "Identifier" || c.object.name !== "engine") return;
    if (!c.property || ["on", "off", "trigger", "call"].indexOf(c.property.name) < 0) return;
    var first = node.arguments && node.arguments[0];
    reportIf(context, first && first.type === "Literal" && typeof first.value === "string", node);
  }
});

/* ---- 30..45: Chrome-49 syntax guards ------------------------------------- */
rules["no-inline-style-object"] = visitorRule("No inline style objects", "Move inline styles into the scoped Chrome-49 stylesheet", {
  JSXAttribute: function (node, context) { reportIf(context, node.name && node.name.name === "style", node); }
});
rules["no-styled-components"] = visitorRule("No CSS-in-JS", "Chrome-49 UI must use static stylesheets, not CSS-in-JS", {
  ImportDeclaration: function (node, context) {
    var src = typeof node.source.value === "string" ? node.source.value : "";
    reportIf(context, /styled-components|emotion|@mui\/styles/i.test(src), node);
  }
});
rules["no-object-spread-in-jsx"] = visitorRule("No object spread in JSX props", "Avoid object spread in JSX props on Chrome-49", {
  JSXSpreadAttribute: function (node, context) { reportIf(context, true, node); }
});
rules["no-optional-chaining"] = visitorRule("No optional chaining", "Optional chaining is not supported by Chrome-49; use explicit null checks", {
  ChainExpression: function (node, context) { reportIf(context, true, node); }
});
rules["no-nullish-coalescing"] = visitorRule("No nullish coalescing", "Nullish coalescing is not supported by Chrome-49", {
  LogicalExpression: function (node, context) { reportIf(context, node.operator === "??", node); }
});
rules["no-class-static-block"] = visitorRule("No class static blocks", "Class static blocks are not supported by Chrome-49", {
  StaticBlock: function (node, context) { reportIf(context, true, node); }
});
rules["no-private-class-field"] = visitorRule("No private class fields", "Private class fields are not supported by Chrome-49", {
  PropertyDefinition: function (node, context) { reportIf(context, node.key && node.key.type === "PrivateIdentifier", node); }
});
rules["no-top-level-await"] = visitorRule("No top-level await", "Top-level await is not supported by Chrome-49", {
  AwaitExpression: function (node, context) {
    var ancestors = context.getAncestors ? context.getAncestors() : [];
    var inFunction = ancestors.some(function (a) {
      return ["FunctionDeclaration", "FunctionExpression", "ArrowFunctionExpression"].indexOf(a.type) >= 0;
    });
    reportIf(context, !inFunction, node);
  }
});
rules["no-dynamic-import"] = visitorRule("No dynamic import", "Dynamic import() is not supported by Chrome-49", {
  ImportExpression: function (node, context) { reportIf(context, true, node); }
});
rules["no-bigint-literal"] = visitorRule("No BigInt", "BigInt is not supported by Chrome-49", {
  Literal: function (node, context) { reportIf(context, node.bigint !== undefined, node); }
});
rules["no-numeric-separator"] = visitorRule("No numeric separators", "Numeric separators are not supported by Chrome-49", {
  Literal: function (node, context) {
    if (typeof node.value !== "number") return;
    reportIf(context, source(context).getText(node).indexOf("_") >= 0, node);
  }
});
rules["no-async-generator"] = visitorRule("No async generators", "Async generators are not supported by Chrome-49", {
  FunctionDeclaration: function (node, context) { reportIf(context, node.async && node.generator, node); }
});
rules["no-for-await-of"] = visitorRule("No for-await-of", "for-await-of is not supported by Chrome-49", {
  ForOfStatement: function (node, context) { reportIf(context, node.await, node); }
});
rules["no-rest-spread-props"] = visitorRule("No object rest/spread", "Object rest/spread is not supported by Chrome-49", {
  ObjectExpression: function (node, context) {
    (node.properties || []).forEach(function (p) {
      reportIf(context, p.type === "SpreadElement" || p.type === "ExperimentalSpreadProperty", p);
    });
  }
});
rules["no-exponentiation-operator"] = visitorRule("No exponentiation operator", "Exponentiation operator is not supported by Chrome-49", {
  BinaryExpression: function (node, context) { reportIf(context, node.operator === "**", node); }
});
rules["no-raw-source-in-jsx"] = visitorRule("Wrap user-visible strings", "Wrap user-visible strings with translate()", {
  JSXText: function (node, context) {
    if (isBindingsFile(context)) return;
    reportIf(context, node.value && node.value.trim().length > 12, node);
  }
});

var RULE_NAMES = Object.keys(rules);

module.exports = {
  rules: rules,
  RULE_NAMES: RULE_NAMES,
  configs: {
    recommended: {
      plugins: ["chrome49"],
      rules: (function () {
        var enabled = {};
        RULE_NAMES.forEach(function (name) { enabled["chrome49/" + name] = "error"; });
        return enabled;
      })()
    }
  }
};
