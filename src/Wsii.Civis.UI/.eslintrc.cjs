/**
 * Tier-1 hard gate: all 45 chrome49 rules are enabled via plugin:chrome49/recommended.
 * The JS plugin lives locally at ./eslint-plugin-chrome49 so the rule set is
 * versioned with this module (CivicWarfare 45-rule port, WBS 2.2).
 */
module.exports = {
  root: true,
  env: { browser: true, es6: true, node: true },
  parser: "@typescript-eslint/parser",
  parserOptions: {
    ecmaVersion: 2015,
    sourceType: "module",
    ecmaFeatures: { jsx: true }
  },
  plugins: ["@typescript-eslint", "chrome49"],
  extends: ["plugin:chrome49/recommended", "eslint:recommended"],
  ignorePatterns: ["node_modules/", "dist/", "eslint-plugin-chrome49/"],
  rules: {
    "no-undef": "off",
    "no-unused-vars": "off",
    "@typescript-eslint/no-unused-vars": ["error", { argsIgnorePattern: "^_" }]
  }
};
