const path = require("path");

/**
 * CS2 UI convention: React/react-dom, cs2/* virtual modules and cohtml are
 * provided by the game at runtime (externalsType: "window"). The bundle is
 * a UMD library whose default export is the ModRegistrar.
 */
module.exports = function (env, argv) {
  const production = !!(env && env.production);
  return {
    mode: production ? "production" : "development",
    entry: path.resolve(__dirname, "src/index.tsx"),
    output: {
      path: path.resolve(__dirname, "dist"),
      filename: "main.js",
      library: { type: "umd", export: "default" },
      globalObject: "this"
    },
    externalsType: "window",
    externals: {
      react: "React",
      "react-dom": "ReactDOM",
      "cs2/api": "cs2api",
      "cs2/modding": "cs2modding",
      "cs2/ui": "cs2ui",
      "cs2/bindings": "cs2bindings",
      "cs2/input": "cs2input",
      "cs2/l10n": "cs2l10n",
      "cohtml/cohtml": "cohtml"
    },
    resolve: {
      extensions: [".ts", ".tsx", ".js"]
    },
    module: {
      rules: [
        {
          test: /\.tsx?$/,
          use: [{ loader: "ts-loader", options: { compilerOptions: { noEmit: false } } }],
          exclude: /node_modules/
        }
      ]
    },
    devtool: production ? false : "source-map",
    performance: { hints: false }
  };
};
