/**
 * CS2 UI module entry. The game imports the UMD bundle and calls the default
 * export (ModRegistrar) with the module registry. We mount the God Toolbar as
 * a React component appended to the GameTopLeft HUD slot (no compiled-bundle
 * string patching, per docs/civis-mvp/00_AGENT_BRIEF.md §5).
 */
import * as React from "react";
import { ModRegistrar } from "cs2/modding";
import { createGameAdapter } from "./adapter/GameAdapter";
import { CommandBuilder } from "./commands/builder";
import { GodToolbar } from "./components/GodToolbar";

const adapter = createGameAdapter();
const builder = new CommandBuilder();

function CivisGodToolbarRoot(): React.ReactElement {
  return <GodToolbar adapter={adapter} builder={builder} />;
}

const register: ModRegistrar = function (moduleRegistry) {
  moduleRegistry.append("GameTopLeft", CivisGodToolbarRoot);
};

export default register;
export { adapter, builder, CivisGodToolbarRoot };
