const path = require("path");
const MiniCssExtractPlugin = require("mini-css-extract-plugin");

const MOD = require("../Wsii.Civis.Mod/mod.json");
const CSII_USERDATAPATH = process.env.CSII_USERDATAPATH || "";
const OUTPUT_DIR = CSII_USERDATAPATH
  ? `${CSII_USERDATAPATH}/Mods/${MOD.id}`.replace(/\\/g, "/")
  : path.resolve(__dirname, "../../artifacts/Civis/UI");

module.exports = (_env, argv) => {
  const isDev = argv.mode === "development" || process.env.MODE === "dev";
  return {
    mode: isDev ? "development" : "production",
    entry: path.resolve(__dirname, "src/index.tsx"),
    output: {
      path: OUTPUT_DIR,
      filename: `${MOD.id}.mjs`,
      library: { type: "module" }
    },
    experiments: { outputModule: true },
    externalsType: "window",
    externals: {
      react: "React",
      "react-dom": "ReactDOM",
      "cs2/api": "cs2/api",
      "cs2/bindings": "cs2/bindings",
      "cs2/l10n": "cs2/l10n",
      "cs2/modding": "cs2/modding",
      "cs2/ui": "cs2/ui",
      "cohtml/cohtml": "cohtml/cohtml"
    },
    resolve: {
      extensions: [".tsx", ".ts", ".js"]
    },
    module: {
      rules: [
        {
          test: /\.tsx?$/,
          use: "ts-loader",
          exclude: /node_modules/
        },
        {
          test: /\.css$/,
          use: [
            MiniCssExtractPlugin.loader,
            {
              loader: "css-loader",
              options: {
                modules: {
                  localIdentName: "[local]_[hash:base64:3]"
                }
              }
            }
          ]
        }
      ]
    },
    plugins: [
      new MiniCssExtractPlugin({
        filename: `${MOD.id}.css`
      })
    ]
  };
};
