import { describe, expect, it } from "vitest";
import { createRequire } from "node:module";

const require = createRequire(import.meta.url);

describe("chrome49 ESLint rule set", function () {
  it("exposes exactly 45 enabled rules (WBS 2.2 Tier-1 hard gate)", function () {
    const plugin = require("../eslint-plugin-chrome49");
    expect(plugin.RULE_NAMES.length).toBe(45);
    const enabled = plugin.configs.recommended.rules;
    expect(Object.keys(enabled).length).toBe(45);
    for (let i = 0; i < plugin.RULE_NAMES.length; i += 1) {
      expect(enabled["chrome49/" + plugin.RULE_NAMES[i]]).toBe("error");
    }
  });
});
