/**
 * WorldBox-style God Toolbar. Every click constructs a validated
 * civitas.p1.command v1 envelope and submits it through the single adapter.
 * Works while paused: the C# side admits at ModificationEnd.
 */
import * as React from "react";
import { useValue } from "cs2/api";
import { GameAdapter } from "../adapter/GameAdapter";
import { CommandBuilder } from "../commands/builder";
import { CommandPayload, CommandType } from "../commands/types";
import { pickPrefab } from "../findIt/prefabPicker";

export interface GodToolbarProps {
  adapter: GameAdapter;
  builder: CommandBuilder;
}

interface ToolSpec {
  id: string;
  type: CommandType;
  labelKey: string;
  labelFallback: string;
  payload: CommandPayload;
}

const TOOLS: ToolSpec[] = [
  {
    id: "spawn_polity",
    type: "god.spawn_polity",
    labelKey: "WsiiCivis.God.SpawnPolity",
    labelFallback: "Spawn Polity",
    payload: { tile_x: 0, tile_y: 0 }
  },
  {
    id: "place_base_site",
    type: "god.place_base_site",
    labelKey: "WsiiCivis.God.PlaceBaseSite",
    labelFallback: "Place Base Site",
    payload: { site_type: "AuxBase", tile_x: 0, tile_y: 0 }
  },
  {
    id: "paint_tile",
    type: "god.paint_tile",
    labelKey: "WsiiCivis.God.PaintTile",
    labelFallback: "Paint Tile",
    payload: { tile_x: 0, tile_y: 0 }
  },
  {
    id: "spawn_unit",
    type: "god.spawn_unit",
    labelKey: "WsiiCivis.God.SpawnUnit",
    labelFallback: "Spawn Unit",
    payload: { unit_class: "Infantry", tile_x: 0, tile_y: 0 }
  },
  {
    id: "whisper_of_war",
    type: "god.whisper_of_war",
    labelKey: "WsiiCivis.God.WhisperOfWar",
    labelFallback: "Whisper of War",
    payload: { war_goal_type: "AnnexTile" }
  },
  {
    id: "force_peace",
    type: "god.force_peace",
    labelKey: "WsiiCivis.God.ForcePeace",
    labelFallback: "Force Peace",
    payload: { treaty_type: "Peace" }
  },
  {
    id: "trigger_rebellion",
    type: "god.trigger_rebellion",
    labelKey: "WsiiCivis.God.TriggerRebellion",
    labelFallback: "Trigger Rebellion",
    payload: { site_type: "FOB" }
  },
  {
    id: "set_relation",
    type: "god.set_relation",
    labelKey: "WsiiCivis.God.SetRelation",
    labelFallback: "Set Relation",
    payload: {}
  },
  {
    id: "set_polity_flags",
    type: "god.set_polity_flags",
    labelKey: "WsiiCivis.God.SetPolityFlags",
    labelFallback: "Polity Flags",
    payload: { aggression_bp: 3000 }
  }
];

export function GodToolbar(props: GodToolbarProps): React.ReactElement {
  const adapter = props.adapter;
  const revision = useValue(adapter.revision$());
  const tick = useValue(adapter.tick$());
  const status = useValue(adapter.status$());
  const selectedTool = useValue(adapter.selectedTool$());

  function issue(spec: ToolSpec): void {
    const envelope = props.builder.build(spec.type, spec.id, spec.payload, {
      expectedRevision: revision,
      requestedTick: tick
    });
    adapter.submit(envelope);
  }

  function onCustomStamp(): void {
    const promise = pickPrefab(adapter);
    promise.then(function (selection) {
      // Commit through the same CommandLedger path as any other god action.
      const payload: CommandPayload = { prefab_id: selection.prefabIds[0], tile_x: 0, tile_y: 0 };
      const envelope = props.builder.build("god.place_base_site", "custom_stamp", payload, {
        expectedRevision: revision,
        requestedTick: tick
      });
      adapter.submit(envelope);
    });
  }

  const buttons: React.ReactElement[] = [];
  for (let i = 0; i < TOOLS.length; i += 1) {
    const spec = TOOLS[i];
    buttons.push(
      <button
        key={spec.id}
        type="button"
        className="civis-god-button"
        onClick={function () { issue(spec); }}
      >
        {adapter.translate(spec.labelKey, spec.labelFallback)}
      </button>
    );
  }

  return (
    <div className="civis-god-toolbar">
      <div className="civis-god-header">
        <span>{adapter.translate("WsiiCivis.God.Title", "Civis God Tools")}</span>
        <span className="civis-god-status">{status}</span>
      </div>
      <div className="civis-god-buttons">{buttons}</div>
      <button type="button" className="civis-god-button" onClick={onCustomStamp}>
        {adapter.translate("WsiiCivis.God.CustomStamp", "Custom Stamp (Find It)")}
      </button>
      <div className="civis-god-footer">
        {adapter.translate("WsiiCivis.God.Tool", "Tool")}: {selectedTool} rev {revision.toString(10)} tick {tick.toString(10)}
      </div>
    </div>
  );
}
